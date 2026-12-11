"""Run pinned upstream highlight predicates in isolation. Generated upstream source stays outside the product."""
import argparse
import hashlib
import json
import re
import subprocess
from pathlib import Path
from urllib.request import urlopen

import numpy as np
from PIL import Image


SOURCES = {
    'darktable': ('darktable-org/darktable/fb0eb997e62c6dd52966cd35911c74afa150e209/src/iop/overexposed.c',
                  '46ee70a0a9c6041680566049294968da79b4c4ff6551c4bb83b49e57c6acd40a'),
    'rawtherapee': ('RawTherapee/RawTherapee/db575c6690d30ce6428c0e1383bec8b8f1fb8d21/rtgui/cropwindow.cc',
                    'de0a21666b9fe089d1abd0dab83e93b0db6676fe5c39ae95d7da86ed0842ce9d')}


def reference(root, portrait, output):
    root.mkdir(exist_ok=False)
    text = {}
    for name, (url, digest) in SOURCES.items():
        with urlopen('https://raw.githubusercontent.com/' + url, timeout=30) as response:
            data = response.read()
        if hashlib.sha256(data).hexdigest() != digest: raise ValueError(f'{name} source hash')
        text[name] = data.decode()
    highlights = re.search(r'if\((img_tmp\[k \+ 0\] >= upper[^\n()]*)\)', text['darktable']).group(1)
    channels = [re.search(r'if \((\(showclippedAny \|\| show' + c + r'\) && currWS\[\d\] >= hlThreshold) \)',
                          text['rawtherapee']).group(1) for c in 'RGB']
    body = '''#include <algorithm>
#include <cmath>
#include <cstdio>
int main(){
    FILE *src=fopen("rgb.f32","rb"), *dst=fopen("masks.u8","wb"); if (!src || !dst) return 1;
    float img_tmp[3], upper=1; int k=0, hlThreshold=255; bool showclippedAny=true, showR=true,showG=true,showB=true;
    while (fread(img_tmp, sizeof(float), 3, src)==3){
        int currWS[3]; for(int i=0;i<3;i++) currWS[i]=int(std::clamp(std::nearbyint(img_tmp[i]*255.0f),0.0f,255.0f));
        unsigned char record[2]={static_cast<unsigned char>(DARKTABLE),static_cast<unsigned char>((RED)*4+(GREEN)*2+(BLUE))};
        if(fwrite(record,1,2,dst)!=2)return 2;
    } fclose(src);return fclose(dst);
}'''
    (root/'reference.cpp').write_text(body.replace('DARKTABLE',highlights).replace('RED',channels[0])
                                      .replace('GREEN',channels[1]).replace('BLUE',channels[2]),encoding='utf-8')
    subprocess.run(['cl','/nologo','/std:c++17','/W0','reference.cpp','/Fe:reference.exe'],cwd=root,check=True)
    # Independent reference for the released exposure-only PV2 node, on the real tagged photograph.
    if hashlib.sha256(portrait.read_bytes()).hexdigest() != '83cc16fe93b62460bbe5850be4872af7c4edc2f91c7dcd9e3f4d4a9eb4346769':
        raise ValueError('Unexpected photograph')
    with Image.open(portrait) as im: pixel8 = np.asarray(im.convert('RGB'))
    srgb = (pixel8.astype('f4') / np.float32(255)).astype('f8')
    linear = np.where(srgb <= .04045,srgb/12.92,((srgb+.055)/1.055)**2.4)
    luminance = np.sum(linear*np.array([.2126,.7152,.0722]),axis=2,keepdims=True)
    linear *= 8/(1+7*luminance)
    linear /= np.maximum(1,linear.max(axis=2,keepdims=True))
    encoded = np.where(linear <= .0031308,12.92*linear,1.055*linear**(1/2.4)-.055).astype('f4')
    patches = np.array([[.9999,.001,.5],[1,.3,.2],[.3,1.02,.2],[.2,.3,1],[1.1,1,.3],[1,.3,1],[.2,1,1.3],[1.2,1,1]],dtype='f4')
    samples = np.vstack([patches,encoded.reshape(-1,3)])
    samples.astype('<f4').tofile(root/'rgb.f32')
    subprocess.run([str((root/'reference.exe').resolve())],cwd=root,check=True)
    masks = np.fromfile(root/'masks.u8',dtype='u1').reshape(-1,2)
    high = ((samples >= 1)*[4,2,1]).sum(axis=1)
    if not np.array_equal(masks[:,0].astype(bool),high!=0): raise ValueError('darktable float endpoint discrepancy')
    if list(high[:8]) != [0,4,2,1,6,5,3,7] or list(masks[:8,1]) != [4,4,2,1,6,5,3,7]: raise ValueError('Unexpected controls')
    details = {'sources':{n:h for n,(_,h) in SOURCES.items()},'tested':'two upstream highlight decisions, common sRGB, post-transform',
               'patchMasks':high[:8].tolist(),'darktableAnyPatch':masks[:8,0].tolist(),'rawTherapeeQuantizedPatch':masks[:8,1].tolist(),
               'photoSize':[int(srgb.shape[1]),int(srgb.shape[0])],'photoEv':3,'floatAnyHighlights':int((high[8:]!=0).sum()),
               'darktableAnyMismatches':int(np.count_nonzero(masks[8:,0]!=(high[8:]!=0))),
               'extraPixelsAfterRoundingTo8Bit':int(np.count_nonzero((masks[8:,1]!=0)&(high[8:]==0))),
               'photoChannelMaskMismatchesAfter8Bit':int(np.count_nonzero(masks[8:,1]!=high[8:]))}
    output.write_text(json.dumps(details,indent=2)+'\n',encoding='utf-8')


if __name__ == '__main__':
    p = argparse.ArgumentParser(description=__doc__)
    for name in ('new_local_directory','portrait','output'): p.add_argument(name,type=Path)
    a = p.parse_args(); reference(a.new_local_directory,a.portrait,a.output)

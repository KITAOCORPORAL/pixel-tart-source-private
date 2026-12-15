"""Measure RC6 tool output on fixed authorized crops. Retain derived photos locally."""
import argparse
import ctypes as C
import hashlib
import json
from pathlib import Path
import subprocess

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write(path, value):
    path.write_text(json.dumps(value, indent=2, allow_nan=False)+'\n', encoding='utf-8')


def rgb_linear(x):
    return np.where(x<=.04045, x/12.92, ((x+.055)/1.055)**2.4)


def xyz_to_lab(xyz, white):
    delta = 6/29
    x = xyz/white
    f = np.where(x>delta**3,np.cbrt(x),x/(3*delta**2)+4/29)
    return np.stack((116*f[...,1]-16,500*(f[...,0]-f[...,1]),200*(f[...,1]-f[...,2])),axis=-1)


def get_features(rgb):
    linear = rgb_linear(rgb.astype(np.float64))
    xyz = linear @ np.array([[.4123907993,.3575843394,.1804807884],[.2126390059,.7151686788,.0721923154],[.0193308187,.1191947798,.9505321522]]).T
    d50 = xyz @ np.array([[1.0479297925,.0229468706,-.0501922663],[.0296278088,.9904344268,-.0170737991],[-.0092430406,.0150551915,.7518742814]]).T
    lab = xyz_to_lab(d50, np.array([.9642956764,1,.8251046025]))
    lms = linear @ np.array([[.4122214708,.5363325363,.0514459929],[.2119034982,.6806995451,.1073969566],[.0883024619,.2817188376,.6299787005]]).T
    o = np.cbrt(lms) @ np.array([[.2104542553,.7936177850,-.0040720468],[1.9779984951,-2.4285922050,.4505937099],[.0259040371,.7827717662,-.8086757660]]).T
    hue = np.degrees(np.arctan2(o[...,2], o[...,1])) % 360
    return xyz[...,1], lab, o[...,0], np.linalg.norm(o[...,1:],axis=-1), hue


def circular_delta(a,b):
    return (a-b+180)%360-180


def distribution(x):
    if not x.size:
        return None
    q = np.percentile(x,[5,50,95]); return dict(p05=float(q[0]),median=float(q[1]),p95=float(q[2]),max=float(x.max()))


class Lab(C.Structure):
    _fields_ = [('L',C.c_double),('a',C.c_double),('b',C.c_double)]


def delta_e(lcms, lab_x, lab_y):
    fn = lcms.cmsCIE2000DeltaE
    fn.argtypes = [C.POINTER(Lab),C.POINTER(Lab),C.c_double,C.c_double,C.c_double]
    fn.restype = C.c_double
    return np.array([fn(Lab(*x),Lab(*y),1,1,1) for x,y in zip(lab_x.reshape(-1,3),lab_y.reshape(-1,3),strict=True)])


def metrics(lcms, source, output):
    ys, ls, light, cs, hs = get_features(source)
    yo, lo, adj_light, co, ho = get_features(output)
    chromatic = (cs > .02) & (co > .02)
    hp_s = light-gaussian_filter(light,1.5)
    hp_o = adj_light-gaussian_filter(adj_light,1.5)
    row = dict(pixels=int(ys.size),changedPixels=int(np.count_nonzero(np.any(source!=output,axis=-1))),
               deltaE00SampleStride=4, deltaE00=distribution(delta_e(lcms,ls[::4,::4],lo[::4,::4])),
               hueShiftDegrees=distribution(abs(circular_delta(ho,hs)[chromatic])), medianChromaBefore=float(np.median(cs)), medianChromaAfter=float(np.median(co)),
               lumaBefore=distribution(ys),lumaAfter=distribution(yo),
               clippedLowChannelsBefore=np.count_nonzero(source<=0,axis=(0,1)).tolist(),clippedLowChannelsAfter=np.count_nonzero(output<=0,axis=(0,1)).tolist(),
               clippedHighChannelsBefore=np.count_nonzero(source>=1,axis=(0,1)).tolist(),clippedHighChannelsAfter=np.count_nonzero(output>=1,axis=(0,1)).tolist(),
               lightnessHighPassRmsBefore=float(np.sqrt(np.mean(hp_s**2))),lightnessHighPassRmsAfter=float(np.sqrt(np.mean(hp_o**2))),
               strongEdgeGradientP95Before=float(np.percentile(np.hypot(*np.gradient(light)),95)),strongEdgeGradientP95After=float(np.percentile(np.hypot(*np.gradient(adj_light)),95)))
    neutral = (cs<.012)&(ys>.03)&(ys<.8)
    row['nearNeutralCount']=int(np.count_nonzero(neutral))
    row['nearNeutralOutputChroma']=distribution(co[neutral])
    dark = (ys>.008)&(ys<.07)
    row['shadowChromaChange']=distribution((co-cs)[dark]); row['shadowCount']=int(np.count_nonzero(dark))
    for name, mask in [('skinMiddle',(hs>25)&(hs<80)&(cs>.05)&(light>.3)&(light<.9)),
                       ('skinDark',(hs>25)&(hs<80)&(cs>.05)&(light>.08)&(light<.3)),
                       ('skinHighlight',(hs>25)&(hs<80)&(cs>.05)&(light>.9)),
                       ('warmColourDarkSameHue',(hs>25)&(hs<80)&(cs>.05)&(light>.08)&(light<.9))]:
        row[name] = dict(count=int(np.count_nonzero(mask)),
                         hueErrorBefore=distribution(abs(circular_delta(hs,45)[mask])),hueErrorAfter=distribution(abs(circular_delta(ho,45)[mask])),
                         chromaErrorBefore=distribution(abs(cs[mask]-.1)),chromaErrorAfter=distribution(abs(co[mask]-.1)),
                         lightnessErrorBefore=distribution(abs(light[mask]-.65)),lightnessErrorAfter=distribution(abs(adj_light[mask]-.65)))
    return row


def main():
    p=argparse.ArgumentParser(description=__doc__)
    for path in ('prior_rois','candle','oriented_tiff','probe','product','sdk','output'):
        p.add_argument(path,type=Path)
    a=p.parse_args(); root=a.output.resolve(); root.mkdir(parents=True,exist_ok=False)
    manifest = json.loads((a.prior_rois/'FIXED_ROIS.json').read_text(encoding='utf-8-sig'))
    inputs=[]
    def put(id,rgb,source_hash,roi,depth):
        h,w,_=rgb.shape
        file=id+'.f32'; file_path=root/file
        rgb.astype('<f4').tofile(file_path)
        inputs.append(dict(id=id,file=file,width=w,height=h,depth=depth,sourceSha256=source_hash,coordinates=roi,inputSha256=digest(file_path)))
    for row in manifest['inputs']:
        if row['kind']!='authorized-stored-photo': continue
        file = a.prior_rois/'fixed-inputs'/row['file']
        if digest(file)!=row['encodedF32Sha256']: raise ValueError(f'Changed fixture {row["id"]}')
        rgb = np.fromfile(file, '<f4').reshape(row['height'],row['width'],3)
        put(row['id'], rgb,row['sourceSha256'],row['roi'],'16')
    with Image.open(a.candle) as img:
        assert digest(a.candle)=='83cc16fe93b62460bbe5850be4872af7c4edc2f91c7dcd9e3f4d4a9eb4346769'
        assert img.size==(960,720)
        cand=np.array(img.convert('RGB'),dtype=np.float32)/255
    for id, box in [('candle-forehead',(652,233,60,34)),('candle-dark',(85,135,210,242))]:
        x,y,w,h=box; put(id,cand[y:y+h,x:x+w],digest(a.candle),box,'8')
    import tifffile
    assert digest(a.oriented_tiff)=='15dd1d68247898f93bf3e06bed8cdfef8eb8e318cc9da0240a2220cc8b36ec3e'
    with tifffile.TiffFile(a.oriented_tiff) as tif:
        page=tif.pages[0]
        assert (page.imagewidth,page.imagelength,page.bitspersample,page.tags[274].value)==(3080,4624,16,1)
        assert hashlib.sha256(page.tags[34675].value).hexdigest()=='2b3aa1645779a9e634744faf9b01e9102b0c9b88fd6deced7934df86b949af7e'
        owner=page.asarray(out='memmap')
        for id,box in [('a7iv-upper',(1380,1000,320,320)),('a7iv-middle',(1360,1900,320,320))]:
            x,y,w,h=box; put(id,owner[y:y+h,x:x+w].astype(np.float32)/65535,digest(a.oriented_tiff),box,'16')
        del owner
    def action(id,type,**params): return dict(id=id,type=type,parameters=params)
    actions = [action('neutral','BasicTone'),action('exposure-plus2','BasicTone',exposure=2),action('highlights-minus70','BasicTone',highlights=-70),
               action('shadows-plus70','BasicTone',shadows=70),action('whites-minus50','BasicTone',whites=-50),action('blacks-plus50','BasicTone',blacks=50),
               action('contrast-plus50','BasicTone',contrast=50),action('relative-wb','WhiteBalance',temperature=28,tint=-10),
               action('saturation-plus50','BasicTone',saturation=50),action('skin-h','SkinTone',hue_uniformity=70),
               action('skin-c','SkinTone',chroma_uniformity=70),action('skin-l','SkinTone',lightness_uniformity=70),
               action('skin-hcl','SkinTone',hue_uniformity=70,chroma_uniformity=70,lightness_uniformity=70)]
    spec=dict(inputs=inputs,actions=actions);write(root/'input.json',spec)
    out=root/'product'; subprocess.run([str(a.sdk),str(a.probe),str(root/'input.json'),str(out)],check=True,cwd=root)
    lcms=C.CDLL(str((a.product/'lcms2.dll').resolve())); results=[]
    for input in inputs:
        shape=(input['height'],input['width'],3)
        base=np.fromfile(root/input['file'],'<f4').reshape(shape)
        for effect in actions:
            effect_path=out/(input['id']+'-'+effect['id']+'.f32')
            result=np.fromfile(effect_path,'<f4').reshape(shape)
            results.append(dict(input=input['id'],action=effect['id'],outputSha256=digest(effect_path),**metrics(lcms,base,result)))
        for sub_id, variant in [('before',base),('after',np.fromfile(out/(input['id']+'-skin-hcl.f32'),'<f4').reshape(shape))]:
            Image.fromarray(np.uint8(np.clip(variant,0,1)*255+.5)).save(root/(input['id']+'-100pct-'+sub_id+'.png'))
        assert all(row['changedPixels']==0 for row in results if row['action']=='neutral')
    write(root/'measurements.json',dict(packageCoreSha256=digest(a.product/'RAWSelectionAssistant.Core.dll'),lcmsSha256=digest(a.product/'lcms2.dll'),inputs=inputs,actions=actions,rows=results))


if __name__=='__main__':
    main()

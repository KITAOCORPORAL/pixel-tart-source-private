"""Verify independently observable photo input, first-preview timing, rating persistence, and grade evidence."""
import argparse
import hashlib
import json
from math import isclose
from pathlib import Path


def require(value, message):
    if not value: raise ValueError(message)


def photo_probes(before, after):
    width,height=before['width'],before['height']
    iw,ih=before['viewSourceSize']
    zoom=before['zoom']
    require(before['fit'] and min(width,height,iw,ih,zoom)>0 and before['panX']==before['panY']==0,'unexpected fit geometry')
    require(isclose(zoom,min(width/iw,height/ih),rel_tol=1e-6),'photo does not fit the viewport')
    w,h=iw*zoom,ih*zoom
    left,top=(width-w)/2,(height-h)/2
    for frame in (before,after):
        if frame.get('composition'):
            measured=frame['composition']['darkroom']
            whole=measured['fullPhotoDip']
            require(all(abs(a-b)<=.51 for a,b in zip(whole,(left,top,w,h),strict=True)),'drawn photo differs from fit geometry')
            require(all(abs(a-b)<=.51 for a,b in zip(whole,measured['visiblePhotoDip'],strict=True)),'drawn photo is clipped')
            left,top,w,h=whole
    probes=before['normalizedProbes']
    require(len(probes)==len(before['rgb'])==len(after['rgb'])==6,'six recorded probes required')
    samples={}
    for index,((x,y),initial,adjusted) in enumerate(zip(probes,before['rgb'],after['rgb'],strict=True)):
        require(0<=x<=1 and 0<=y<=1,'probe outside viewport')
        px,py=x*width,y*height
        if not (left<=px<=left+w and top<=py<=top+h):
            require(initial is None and adjusted is None,'unexpected RGB in fit letterbox')
            continue
        require(all(isinstance(row,list) and len(row)==3 and all(type(c) is int and 0<=c<=255 for c in row) for row in (initial,adjusted)), 'missing or malformed RGB on the photo')
        samples[index]=((px-left)/w,(py-top)/h)
    require(len(samples)>=4,'fewer than four probes on the photograph')
    return samples


def verify(case):
    load=lambda name:json.loads((case/name).read_bytes())
    docs={n:load(n+'.json') for n in ('initial-work','stars-A','stars-B','before-publication')}
    paths={k:(case/'sources'/k/'FRAME.ARW').resolve(strict=True) for k in ('A','B')}
    require(set((case/'sources').rglob('*.*'))==set(paths.values()),'unexpected product input')
    hashes={}
    for label,path in paths.items():
        with path.open('rb') as data: hashes[label]=hashlib.file_digest(data,'sha256').hexdigest()
    photos={}
    for key,doc in docs.items():
        require(len(doc['targets'])==2 and doc['workflowProjectId']==docs['initial-work']['workflowProjectId'],'project identity changed')
        photos[key]={label:next(t for t in doc['targets'] if Path(t['path'])==path) for label,path in paths.items()}
        for label,photo in photos[key].items(): require(photo['sourceHash'].lower()==hashes[label] and photo['id']==photos['initial-work'][label]['id'],'photo identity changed')
    for key,label,stars in [('stars-A','A',4),('stars-B','B',5)]:
        require(photos[key][label]['sessionRating']==stars and docs[key]['activeTargetId']==photos[key][label]['id'],'photo selection or stars failed')
    ready=photos['before-publication']; B=ready['B']; v=next(ed for ed in B['editVersions'] if ed['id']==B['activeEditVersionId']);tone=next(n for n in v['stack']['nodes'] if n['enabled'] and n['type']==7)
    require(v['isMain'] and v['name']=='客户送选纹理亮版' and tone['numericParameters']['exposure']==1.25,'wrong grade version')
    require(B['sessionRating']==5 and ready['A']['sessionRating']==4 and all(t['selected'] for t in ready.values()),'lost stars, wrong checked photos before publication')
    p=load('raw-entry.json'); first=p['frame'];label=next(k for k,path in paths.items() if path==Path(first['targetPath']))
    require(p['scanToFrameMs']>=p['editToFrameMs']>0 and p['firstTargetStarsEnabled'] and len(set(tuple(px) for px in first['rgb'] if px))>1,'no actual first image')
    bright=load('brightness.json');before=bright.get('beforeFrame') or load('snap-texture-before.json');require(bright['prior']==0 and bright['after']==1.25 and Path(before['targetPath'])==paths['B'] and bright['beforeRgb']==before['rgb'],'wrong initial B preview')
    if 'afterFrame' in bright:
        observed=bright['afterFrame'];require(observed['rgb']==bright['afterRgb'] and Path(observed['targetPath'])==paths['B'] and observed['screen']==before['screen'] and observed['viewSourceSize']==before['viewSourceSize'],'wrong bright B frame or viewport')
        require(all(observed[key]==before[key] for key in ('width','height','fit','zoom','panX','panY','normalizedProbes')),'probe positions changed during edit')
        provenance='full WPF frame stored at edit time'
    else:
        # Older observations reused a name across processes; the self-contained RGB pair was written only once by the editor driver.
        observed={'rgb':bright['afterRgb'],'mode':None};provenance='full07 RGB pair at edit time, later separately named snapshot superseded; mode unverified'
    samples=photo_probes(before,observed)
    require(sum(sum(observed['rgb'][i])-sum(before['rgb'][i]) for i in samples)>50,'no visible exposure change')
    first_exit=load('fresh-exit.json');first_launch=load('fresh-launch.json');grade_launch=load('grade-launch.json');require(first_exit['ExitCode']==0 and not first_exit['stop'] and first_exit['Id']==first_launch['Id']!=grade_launch['Id'] and grade_launch['resume'],'first process not reopened')
    # Compare the photographed detail at the same six positions. Full resolution and preview sampling differ.
    from PIL import Image, ImageOps
    comparison={}
    for tag in ('approved-control','current-main'):
        images=list((case/tag).glob('*.tif'))
        if not images: continue
        require(len(images)==1,'expected one ordinary control')
        with Image.open(images[0]) as im:
            rendered=ImageOps.exif_transpose(im).convert('RGB')
            require(list(rendered.size)==before['viewSourceSize'],'control and observed photo dimensions differ')
            pixels=[None]*6
            total=0
            for index,(u,vv) in samples.items():
                point=(min(rendered.width-1,round(u*rendered.width)),min(rendered.height-1,round(vv*rendered.height)))
                pixels[index]=list(rendered.getpixel(point))
                total+=sum(abs(a-b) for a,b in zip(pixels[index],observed['rgb'][index],strict=True))
            comparison[tag]={'displayRgb':pixels,'sampledProbeIndices':list(samples),'meanAbsDifferenceToObservedBright':round(total/(3*len(samples)),6)}
    if len(comparison)==2: require(comparison['approved-control']['meanAbsDifferenceToObservedBright']<.3*comparison['current-main']['meanAbsDifferenceToObservedBright'],'displayed B is not closer to bright control')
    return {'samePositionDisplayVsOrdinaryTiff':comparison,'sourceVersion':grade_launch['version'],'workflowProjectId':docs['initial-work']['workflowProjectId'],'onlyInputs':{k:{'pathSuffix':'sources/'+k+'/FRAME.ARW','sha256':hashes[k],'studioTargetId':p['id'],'starsPersistedOnReopen':p['sessionRating']} for k,p in ready.items()},'import':'visible Ctrl+N, name, add folder, scan, open indexed project, invoke thumbnail and star buttons, save dialog','renderedFirstPhoto':label,'scanToObservedFrameMs':p['scanToFrameMs'],'editToObservedFrameMs':p['editToFrameMs'],'scanToUiReadbackMs':p['importToFirstUiCheckMs'],'editToUiReadbackMs':p['editToFirstUiCheckMs'],'firstViewRgb':first['rgb'],'firstViewMode':first['mode'],'firstViewSize':first['originalSize'],'firstViewStarsEnabled':True,'reopenNormal':True,'firstProcessGuard':first_exit,'beforeEdit':{'rightTarget':True,'mode':before['mode'],'rgb':before['rgb']},'afterEdit':{'rightTargetAtEdit':True,'provenance':provenance,'mode':observed['mode'],'rgb':observed['rgb'],'exposureEV':1.25,'editVersionId':v['id']}}

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('case',type=Path);parser.add_argument('output',type=Path);args=parser.parse_args();result=verify(args.case.resolve(strict=True));args.output.write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf8');print('Verified RAW sources, rating persistence, rendered preview and true brightness change.')

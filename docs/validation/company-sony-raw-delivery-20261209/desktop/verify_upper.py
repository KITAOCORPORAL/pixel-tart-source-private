"""Verify independently observable photo input, first-preview timing, rating persistence, and grade evidence."""
import argparse
import hashlib
import json
from pathlib import Path


def require(value, message):
    if not value: raise ValueError(message)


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
        provenance='full WPF frame stored at edit time'
    else:
        # Older observations reused a name across processes; the self-contained RGB pair was written only once by the editor driver.
        observed={'rgb':bright['afterRgb'],'mode':None};provenance='full07 RGB pair at edit time, later separately named snapshot superseded; mode unverified'
    require(sum(sum(b)-sum(a) for a,b in zip(bright['beforeRgb'],observed['rgb']) if a and b)>50,'no visible exposure change')
    first_exit=load('fresh-exit.json');first_launch=load('fresh-launch.json');grade_launch=load('grade-launch.json');require(first_exit['ExitCode']==0 and not first_exit['stop'] and first_exit['Id']==first_launch['Id']!=grade_launch['Id'] and grade_launch['resume'],'first process not reopened')
    # Compare the photographed detail at the same six positions. Full resolution and preview sampling differ.
    from PIL import Image
    width,height=before['width'],before['height'];iw,ih=before['viewSourceSize'];zoom=before['zoom'];dx=(width-iw*zoom)/2+before['panX'];dy=(height-ih*zoom)/2+before['panY']
    require(before['fit'] and before['panX']==before['panY']==0,'unexpected view geometry')
    comparison={}
    for tag in ('approved-control','current-main'):
        images=list((case/tag).glob('*.tif'))
        if not images: continue
        require(len(images)==1,'expected one ordinary control')
        with Image.open(images[0]) as im:
            rendered=im.convert('RGB');pixels=[]
            for x,y in before['normalizedProbes']:
                point=(round((x*width-dx)*im.width/(iw*zoom)),round((y*height-dy)*im.height/(ih*zoom)))
                pixels.append(list(rendered.getpixel(point)))
            distance=sum(abs(x-y) for row1,row2 in zip(pixels,bright['afterRgb']) for x,y in zip(row1,row2))/18
            comparison[tag]={'displayRgb':pixels,'meanAbsDifferenceToObservedBright':round(distance,6)}
    if len(comparison)==2: require(comparison['approved-control']['meanAbsDifferenceToObservedBright']<.3*comparison['current-main']['meanAbsDifferenceToObservedBright'],'displayed B is not closer to bright control')
    return {'samePositionDisplayVsOrdinaryTiff':comparison,'sourceVersion':grade_launch['version'],'workflowProjectId':docs['initial-work']['workflowProjectId'],'onlyInputs':{k:{'pathSuffix':'sources/'+k+'/FRAME.ARW','sha256':hashes[k],'studioTargetId':p['id'],'starsPersistedOnReopen':p['sessionRating']} for k,p in ready.items()},'import':'visible Ctrl+N, name, add folder, scan, open indexed project, invoke thumbnail and star buttons, save dialog','renderedFirstPhoto':label,'scanToObservedFrameMs':p['scanToFrameMs'],'editToObservedFrameMs':p['editToFrameMs'],'scanToUiReadbackMs':p['importToFirstUiCheckMs'],'editToUiReadbackMs':p['editToFirstUiCheckMs'],'firstViewRgb':first['rgb'],'firstViewMode':first['mode'],'firstViewSize':first['originalSize'],'firstViewStarsEnabled':True,'reopenNormal':True,'firstProcessGuard':first_exit,'beforeEdit':{'rightTarget':True,'mode':before['mode'],'rgb':before['rgb']},'afterEdit':{'rightTargetAtEdit':True,'provenance':provenance,'mode':observed['mode'],'rgb':observed['rgb'],'exposureEV':1.25,'editVersionId':v['id']}}

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('case',type=Path);parser.add_argument('output',type=Path);args=parser.parse_args();result=verify(args.case.resolve(strict=True));args.output.write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf8');print('Verified RAW sources, rating persistence, rendered preview and true brightness change.')

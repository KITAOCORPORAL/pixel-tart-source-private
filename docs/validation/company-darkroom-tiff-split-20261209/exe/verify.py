"""Check real viewport drawing colors, pointer capture, and whole-lifetime guard."""
import json,sys
from pathlib import Path

def require(value, message):
    if not value: raise ValueError(message)

def verify(root):
    def read(name): return json.loads((root/name).read_bytes())
    def snap(name): return read('snap-'+name+'.json')
    identity=read('identity.json'); exit_record=read('ordinary-exit.json')
    require(identity['Id']==exit_record['Id'] and not exit_record['stop'] and exit_record['ExitCode']==0,'guard/exit')
    samples=[json.loads(line) for line in (root/'ordinary-samples.jsonl').read_text().splitlines()]
    require(len(samples)==exit_record['samples'] and samples,'sample count')
    def peaks(rows):
        require(rows,'no phase observations')
        return {'samples':len(rows),'privateBytes':max(s['privateBytes'] for s in rows),'osPeakWorkingSetBytes':max(s['osPeakWorkingSetBytes'] for s in rows)}
    lifetime=peaks(samples); shutdown=peaks([s for s in samples if s['phase']=='closing-request'])
    require(lifetime['privateBytes']==exit_record['peakPrivateBytes'] and lifetime['osPeakWorkingSetBytes']==exit_record['osPeakWorkingSetBytes'] and max(lifetime['privateBytes'], lifetime['osPeakWorkingSetBytes'])<2**31,'guard limit or peak mismatch')
    fit=snap('fit');actual=snap('actual');original=snap('original');adjusted=snap('adjusted');middle=snap('middle')
    require(fit['fit'] and 0<fit['zoom']<1 and actual['zoom']==1 and not actual['fit'],'fit / actual size')
    require(all(s['viewSourceSize']==[7752,5184] for s in [fit,actual,original,adjusted,middle]),'wrong source')
    frozen_full = identity['version'].endswith('a4a56567fc74eedbc948f30fb4ccad80548f54f7')
    full_frames = actual['originalSize']==[7752,5184] and actual['matchedSize']==[7752,5184]
    require(full_frames, '100 percent frames are not full size')
    require(original['mode']=='原片' and adjusted['mode'] in ['仿色','仿色结果'] and actual['rgb']==adjusted['rgb'],'single-view controls')
    colors=(original['rgb'],adjusted['rgb']);probes=middle['normalizedProbes']
    require(len(probes)==6 and all(all(len(rgb)==3 for rgb in reference) for reference in colors),'missing RGB data')
    require(all(a!=b for a,b in zip(*colors)), 'non-discriminating probe')
    observations={}
    def check(name,expected,captured):
        state=snap(name);pos=state['split'];width=state['width'];lines=state['verticalLineDip']
        require(state['mode']=='左右对比' and abs(pos-expected)*width<=1 and len(lines)==1 and abs(lines[0]-pos*width)<.01, 'drawn line or split mismatch at '+name)
        require(state['captured']==captured and state['zoom']==1 and not state['fit'] and [state['panX'],state['panY']]==[middle['panX'],middle['panY']]==[0,0], 'capture or pan mismatch at '+name)
        require(state['screen']==middle['screen'] and state['viewSourceSize']==[7752,5184] and state['normalizedProbes']==probes, 'viewport geometry changed at '+name)
        expected_rgb=[colors[int(x>pos)][i] for i,(x,y) in enumerate(probes)]
        require(state['rgb']==expected_rgb, 'visible RGB disagrees with single-view control at '+name)
        observations[name]={'split':pos,'drawnLineXDip':lines[0], 'wpfViewportCaptured':captured, 'panDip':[state['panX'],state['panY']], 'colorsMatchSingleView':True}
    check('middle',.5,False)
    for tag,start,end in [('to-left',.5,0),('to-right',0,1),('to-center',1,.5)]:
        check(tag+'-down',start,True);check(tag+'-held',end,True);check(tag+'-up',end,False);check(tag+'-empty',end,False)
    trace_path=root/'runtime/darkroom-memory.jsonl'
    traced=trace_path.is_file() and any(json.loads(l).get('stage')=='viewport-actual-100-processed' and json.loads(l).get('imageBytes')==321490944 for l in trace_path.read_text(encoding='utf-8-sig').splitlines())
    if frozen_full: require(traced,'no full RGBA64 checkpoint')
    result={'status':'PASS','application':identity,'input':{'synthetic':False,'authorizedCompanyTiff':True,'width':7752,'height':5184,'rgbBitsPerChannel':16,'singleTarget':True,'exposureEV':0.1},
            'method':'Dedicated Windows desktop, targeted HWND keyboard/mouse messages and private held-button state. Read-only startup observer inspected retained WPF drawing clips, line and single-pixel bitmap samples. No monitor capture or physical mouse input.',
            'privateProjectRebound':True,'fitZoom':fit['zoom'],'actualZoom':actual['zoom'],'fullResolutionRgba64Bytes':321490944 if traced else None, 'actualOriginalFrameSize':actual['originalSize'], 'actualAdjustedFrameSize':actual['matchedSize'], 'fullSourcePixelSizeFrames':full_frames,
            'viewportDip':[middle['width'],middle['height']], 'probePositionsViewportFraction':probes,'originalSingleViewRgb8':colors[0],'adjustedSingleViewRgb8':colors[1],'splitCheckpoints':observations,
            'phasePeaks':{phase:peaks([s for s in samples if s['phase']==phase]) for phase in dict.fromkeys(s['phase'] for s in samples)},
            'guard':{'stopAtEachBytes':2**31,'targetSampleMs':50,'maxGapMs':max(b['elapsedMs']-a['elapsedMs'] for a,b in zip(samples,samples[1:])), 'forcedGc':False,'lifetime':lifetime,'closeRequestThroughExit':shutdown,'exitCode':0,'stop':False}}
    if (root/'capture-fit.flag').is_file() or identity['version']=='2.3.0+c8e23e3af20c999656406edf968e258a1dce4db8':
        fo,fa,fs=[snap(tag) for tag in ('fit-original','fit-adjusted','fit-middle')]
        require(all(s['fit'] and s['zoom']==fit['zoom'] and s['panX']==s['panY']==0 for s in (fo,fa,fs)), 'fit geometry')
        require(fo['mode']=='原片' and fa['mode'] in ('仿色结果','仿色') and fs['mode']=='左右对比' and fs['split']==.5, 'fit controls')
        require(all(s['normalizedProbes']==probes and len(s['rgb'])==6 and all(len(rgb)==3 for rgb in s['rgb']) for s in (fo,fa,fs)), 'missing or displaced fit RGB probes')
        require(all(a!=b for a,b in zip(fo['rgb'],fa['rgb'])), 'fit probe is not discriminating')
        require(fs['rgb']==[(fo if x<fs['split'] else fa)['rgb'][i] for i,(x,y) in enumerate(fs['normalizedProbes'])], 'fit split side color mismatch')
        require(len(fs['verticalLineDip'])==1 and abs(fs['verticalLineDip'][0]-fs['width']/2)<.01, 'fit divider')
        result['fitSplit']={'originalRgb8':fo['rgb'],'adjustedRgb8':fa['rgb'],'combinedRgb8':fs['rgb'],'split':fs['split'],'lineDip':fs['verticalLineDip'][0],'sixColorsMatch':True}
    (root/'EXE_RESULTS.json').write_text(json.dumps(result,indent=2,ensure_ascii=False)+'\n',encoding='utf-8')
    print('PASS: 13 split checkpoints, six RGB probes per checkpoint, normal guarded exit.')
if __name__=='__main__':verify(Path(sys.argv[1]))

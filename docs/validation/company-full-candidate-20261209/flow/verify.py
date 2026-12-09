"""Verify same-window bright B edit, displayed WPF layers, separate decoded exports, and persistence."""
import argparse
import importlib.util
import json
from pathlib import Path


reference_script = Path(__file__).resolve().parents[2] / 'company-confirmed-edit-20261208/replay/verify.py'
spec = importlib.util.spec_from_file_location('confirmed_edit_verifier', reference_script)
legacy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(legacy)


def verify(root):
    report = legacy.verify(root, False)
    read, require = legacy.read, legacy.require
    accepted = read(reference_script.parent.parent / 'DELIVERY_RESULTS.json')
    require(all(report['targets'][label]['sourceSHA256'] == accepted['targets'][label]['sourceSHA256'] for label in ('A','B')), 'reference fixture differs')
    require(report['currentMainExposureEV'] == accepted['currentMainExposureEV'] and report['approvedExposureEV'] == accepted['approvedExposureEV'], 'reference edit differs')
    for tag in ('approved-control','current-control'):
        require(report['outputs'][tag]['decodedRGB'] == accepted['outputs'][tag]['decodedRGB'], tag + ': RGB differs from prior ordinary control')
    report['matchesPriorOrdinaryControls'] = {'reference': 'company-confirmed-edit-20261208/DELIVERY_RESULTS.json','sameSourceBytes':True,'approvedBDecodedRgbExact':True,'darkMainBDecodedRgbExact':True}
    phase = read(root / 'first-launch.json')
    window = read(root / 'published-bright-B-window.json')
    require(window['appPid'] == phase['Id'], 'seam window belongs to a different process')
    require(report['guards']['first']['Id'] != report['guards']['reopen']['Id'], 'process did not change across reopen')
    seed = read(root / 'initial-seed.json')
    before = read(root / 'before-publication.json')
    def active_b(doc):
        target = next(t for t in doc['targets'] if Path(t['path']) == root / 'B/FRAME.jpg')
        require(doc['activeTargetId'] == target['id'], 'B is not active')
        return next(v for v in target['editVersions'] if v['id'] == target['activeEditVersionId'])
    start, edited = active_b(seed), active_b(before)
    require(start['id'] == edited['id'] == report['approvedVersionId'] and legacy.exposure(start) == 0 and legacy.exposure(edited) == 1.25, 'B edit was not saved via the real editor')
    def snap(name): return read(root / ('snap-' + name + '.json'))
    original, adjusted, middle = map(snap, ('original', 'adjusted', 'middle'))
    probes = middle['normalizedProbes']
    require(original['mode'] == '原片' and adjusted['mode'] in ('仿色', '仿色结果'), 'expected two single-view controls')
    valid = [i for i,(a,b) in enumerate(zip(original['rgb'],adjusted['rgb'])) if a is not None and b is not None and a != b]
    require(any(probes[i][0] < .5 for i in valid) and any(probes[i][0] > .5 for i in valid),'both sides need distinguishable photo probes')
    observations = {}
    def inspect(name, intended, held):
        state = snap(name); pos = state['split']; w = state['width']
        require(state['mode'] == '左右对比' and len(state['verticalLineDip']) == 1 and abs(state['verticalLineDip'][0] - w * pos) <= .01 and abs(intended - pos)*w < 1.1, 'visible divider: ' + name)
        require(state['captured'] == held and state['panX'] == middle['panX'] == 0 and state['panY'] == middle['panY'] == 0 and state['screen']==middle['screen'] and state['zoom']==middle['zoom'], 'capture/pan geometry: ' + name)
        require(state['rgb'] == [(original if x < pos else adjusted)['rgb'][i] for i,(x,y) in enumerate(probes)], 'visible photo layers: ' + name)
        observations[name] = dict(position=pos, drawnLineDip=state['verticalLineDip'][0], captured=held, panDip=[state['panX'],state['panY']], rgb=state['rgb'])
    inspect('middle',.5,False)
    for tag,start_pos,end_pos in [('to-left',.5,0),('to-right',0,1),('to-center',1,.5)]:
        for step,pos,held in [('down',start_pos,True),('held',end_pos,True),('up',end_pos,False),('empty',end_pos,False)]: inspect(tag+'-'+step,pos,held)
    require(snap('restore-adjusted')['rgb']==adjusted['rgb'], 'restored bright preview differs')
    report['brightEdit'] = {'initialEV':0,'savedEV':1.25,'uiControl':'CompactStudioSlider-BasicTone-exposure','recipeOnPublicationMatchesEdit':True}
    report['ordinaryWindowSplit'] = dict(appPid=window['appPid'], imageId=report['targets']['B']['imageId'], editVersionId=edited['id'], sourceSize=middle['viewSourceSize'], modeBefore=adjusted['mode'],originalRgb=original['rgb'],adjustedRgb=adjusted['rgb'],probes=probes,checkpoints=observations)
    report['persistedControl'] = 'customer B bright, main B dark, manual A only'
    return report


if __name__ == '__main__':
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('case',type=Path);parser.add_argument('output',type=Path);a=parser.parse_args()
    result=verify(a.case.resolve(strict=True));a.output.write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf8')
    print('Ordinary integrated project, bright edit, splitter, customer selection, dark main, and reopened exports verified.')

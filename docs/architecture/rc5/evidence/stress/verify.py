import json, hashlib, copy, runpy, argparse, statistics, math
from pathlib import Path
here=Path(__file__).resolve().parent
previous=here/'../../../20261213/evidence'
verify=runpy.run_path(str(previous/'stress/summarize.py'))['summarize']
parser=argparse.ArgumentParser(description='Check source and every observed frame using the original drawing gates.')
parser.add_argument('root',type=Path)
parser.add_argument('manifest',type=Path)
parser.add_argument('output',type=Path)
parser.add_argument('--arrows-only', action='store_true')
parser.add_argument('--attempt', choices=['01','02'], default='01')
args=parser.parse_args()
failed = False

def failed_drawings(directory, proof, message):
    # The historic verifier raised only after checking launch, guards, hashes,
    # ratings, filter, observer PID and final frame. Report the full failure.
    read=lambda file:json.loads((directory/file).read_bytes())
    switch=read('arrows.json')
    events=[json.loads(line) for line in (directory/'drawing.jsonl').read_text('utf-8-sig').splitlines()]
    frequency=events[0]['data']['frequency']
    frames=[e for e in events if e['kind']=='draw' and e['ticks']>=switch['firstTick']]
    targets=''.join(Path(e['data']['target']).parent.name for e in frames)
    ticks=switch['ticks']
    gaps=[round((y-x)*1000/frequency,3) for x,y in zip(ticks,ticks[1:])]
    ontime=[]
    for i,t in enumerate(ticks):
        hits=[e for e in frames if t<=e['ticks']<(ticks[i+1] if i+1<len(ticks) else math.inf)]
        ontime.append(''.join(Path(e['data']['target']).parent.name for e in hits))
    return dict(status='FAIL', reason=message, expected='AB'*16, observed=targets, observedCount=len(targets),
        posted=switch['switches'],postedMs=switch['postedMs'], sameLastFrame=switch['sameLastFrame'],
        inputGapMedianMs=statistics.median(gaps), inputGapMs=gaps, drawingTargetsPerInputInterval=ontime,
        noDrawingIntervals=ontime.count(''), launchVersion=proof['mapped']['version'],
        privatePeakMiB=round(read('arrows-exit.json')['peakPrivateBytes']/2**20,2),
        osPeakWorkingSetMiB=round(read('arrows-exit.json')['osPeakWorkingSetBytes']/2**20,2),
        drawingSha256=hashlib.sha256((directory/'drawing.jsonl').read_bytes()).hexdigest(),
        resources=json.loads(directory.with_suffix('.resources.json').read_bytes()))
measurement=json.loads((previous/'rc4-MEASUREMENT.json').read_bytes())
pkg=json.loads(args.manifest.read_bytes())
report={'sourceCommit':pkg['sourceCommit'],'manifestSha256':hashlib.sha256(args.manifest.read_bytes()).hexdigest(),'clock':'QPC to retained WPF drawing, not screen scanout. GPU is whole device.', 'cases':{}}
for phase,stages in [('arrows',['fresh','arrows']),('exposure',['fresh','switch','exposure','verify1','verify2'])]:
    if args.arrows_only and phase != 'arrows': continue
    for tag in ('rc5','rc4'):
        proof=copy.deepcopy(measurement)
        if tag=='rc5':
            mapped=proof['mapped']
            mapped['version']='2.3.0+'+pkg['sourceCommit']
            mapped['images']={k:pkg['files']['GuangJing-x64/'+k]['sha256'] for k in mapped['images']}
        key=f'{tag}-{phase}'
        directory=args.root/f'stress-{key}-{args.attempt}'
        try:
            case=verify(directory,stages,proof)
        except ValueError as exc:
            if phase!='arrows' or str(exc) not in ('Missing, unexpected or late drawing','Ambiguous frame attribution'):
                raise
            failed=True
            rec=failed_drawings(directory,proof,str(exc))
            report['cases'][key]=rec
            print(key,'FAIL',rec['observedCount'],rec['observed'],rec['noDrawingIntervals'])
        else:
            print(key,'PASS',case['switch'].get('latencyMs'),case.get('releaseToFullPreviewMs'),case.get('firstPostedMoveToChangedDrawMs'))
            report['cases'][key]=dict(status='PASS',receipt=case)
with args.output.open('x',encoding='utf-8',newline='\n') as stream:
    json.dump(report,stream,indent=2,ensure_ascii=False)
    stream.write('\n')
if failed:
    raise SystemExit(1)

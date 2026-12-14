"""RC6 source-bound replay verifier. Original RC5 retained-drawing gates stay authoritative."""
import argparse, copy, hashlib, json, math, runpy, statistics
from pathlib import Path
p=argparse.ArgumentParser()
p.add_argument('case',type=Path);p.add_argument('manifest',type=Path);p.add_argument('output',type=Path)
p.add_argument('--arrows',action='store_true')
a=p.parse_args()
old=Path(__file__).resolve().parents[3]/'20261213'/'evidence'
proof=json.loads((old/'rc4-MEASUREMENT.json').read_bytes())
pkg=json.loads(a.manifest.read_bytes())
proof['mapped']['version']='2.3.0+'+pkg['sourceCommit']
proof['mapped']['images']={k:pkg['files']['GuangJing-x64/'+k]['sha256'] for k in proof['mapped']['images']}
verify=runpy.run_path(str(old/'stress'/'summarize.py'))['summarize']
stages=['fresh','arrows'] if a.arrows else ['fresh','switch','exposure','verify1','verify2']
report={'sourceCommit':pkg['sourceCommit'],'manifestSha256':hashlib.sha256(a.manifest.read_bytes()).hexdigest(),'clock':'QPC to retained WPF drawing; not display scanout'}
try:
    report.update(status='PASS',receipt=verify(a.case,stages,proof))
except ValueError as e:
    report.update(status='FAIL',reason=str(e))
    if a.arrows and str(e) in ('Missing, unexpected or late drawing','Ambiguous frame attribution'):
        sw=json.loads((a.case/'arrows.json').read_bytes())
        events=[json.loads(s) for s in (a.case/'drawing.jsonl').read_text('utf-8-sig').splitlines()]
        frames=[x for x in events if x['kind']=='draw' and x['ticks']>=sw['firstTick']]
        f=events[0]['data']['frequency']; ticks=sw['ticks']
        targets=''.join(Path(x['data']['target']).parent.name for x in frames)
        intervals=[''.join(Path(x['data']['target']).parent.name for x in frames if t<=x['ticks']<(ticks[i+1] if i+1<len(ticks) else math.inf)) for i,t in enumerate(ticks)]
        report.update(expected='AB'*16,observed=targets,observedCount=len(frames),posted=sw['switches'],sameLastFrame=sw['sameLastFrame'],inputGapMedianMs=statistics.median((y-x)*1000/f for x,y in zip(ticks,ticks[1:])),drawingTargetsPerInputInterval=intervals,noDrawingIntervals=intervals.count(''),resources=json.loads(a.case.with_suffix('.resources.json').read_bytes()),drawingSha256=hashlib.sha256((a.case/'drawing.jsonl').read_bytes()).hexdigest())
with a.output.open('x',encoding='utf-8') as out: json.dump(report,out,ensure_ascii=False,indent=2)
print(report['status'],report.get('observedCount'),report.get('reason'))
raise SystemExit(0 if report['status']=='PASS' else 1)

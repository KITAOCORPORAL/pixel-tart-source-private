"""Summarize directed drags without treating parameter movement as pixel success."""
import argparse,hashlib,json,math,statistics
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('root',type=Path);p.add_argument('output',type=Path);a=p.parse_args();out=[]
for name in ['temperature','highlights','shadows']:
 root=a.root/name;q=root/'drag-evidence'
 e=[json.loads(s) for s in (q/'drawing.jsonl').read_text('utf-8-sig').splitlines()];inp=[json.loads(s) for s in (q/'input.jsonl').read_text('utf-8-sig').splitlines()];f=e[0]['data']['frequency'];starts=[v['ticks'] for v in e if v['kind']=='drag-start'];g=[]
 for i,start in enumerate(starts):
  end=starts[i+1] if i+1<len(starts) else math.inf;group=[v for v in e if start<v['ticks']<end];rel=next(v for v in group if v['kind']=='mouse-up');changes=[v for v in group if v['kind']=='value' and v['ticks']<rel['ticks']];prior=[v for v in e if v['kind']=='draw' and v['ticks']<start][-1];draws=[v for v in group if v['kind']=='draw' and v['ticks']>=changes[0]['ticks']];changed=[v for v in draws if v['data']['rgb']!=prior['data']['rgb']];move=next(v for v in inp if v['gesture']==i and v['message']==512 and v['buttons']==1);final=draws[-1];g.append(dict(gesture=i,changedBeforeRelease=sum(v['ticks']<rel['ticks'] for v in changed),firstChangeMs=(changed[0]['ticks']-move['ticks'])*1000/f if changed else None,releaseToFinalMs=(final['ticks']-rel['ticks'])*1000/f,finalValue=final['data']['value'],releaseValue=rel['data']['value'],fullSize=[final['data']['width'],final['data']['height']],correctFinal=final['data']['value']==rel['data']['value'],staleTargetFrames=sum(Path(v['data']['target']).parent.name!='B' for v in draws),observedChangedWhileHeldFps=sum(v['ticks']<rel['ticks'] for v in changed)/((rel['ticks']-move['ticks'])/f)))
 vals=[v['firstChangeMs'] for v in g if v['firstChangeMs'] is not None];fine=[v['releaseToFinalMs'] for v in g];saved=json.loads((q/'saved.json').read_bytes());r=json.loads((root/'reopened.json').read_bytes()) if (root/'reopened.json').exists() else None
 out.append(dict(tool=name,gestures=g,firstChangeP50Ms=statistics.median(vals),firstChangeP95Ms=max(vals),releaseFinalP50Ms=statistics.median(fine),releaseFinalP95Ms=max(fine),savedValue=saved['finalValue'],persistedValue=saved['exposure'],guard=json.loads((q/'exposure-exit.json').read_bytes()),resources=json.loads(root.with_suffix('.resources.json').read_bytes()),reopen=r,version=json.loads((q/'launch.json').read_bytes())['version'],sourceLogs={x:hashlib.sha256((q/x).read_bytes()).hexdigest() for x in ['drawing.jsonl','input.jsonl','project.ptstudio.json']}))
with a.output.open('x',encoding='utf-8') as stream:json.dump(out,stream,ensure_ascii=False,indent=2)
for v in out:print(v['tool'],v['firstChangeP50Ms'],v['firstChangeP95Ms'],v['releaseFinalP50Ms'],v['releaseFinalP95Ms'],v['reopen'])



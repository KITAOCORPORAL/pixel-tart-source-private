"""Read existing perf-final05 logs, output only relative timing, fixed relative names and SHA256.
Usage: python -B slow-samples.py LOCAL_PERF_FINAL05 --check slow-samples.json
No product launch, source/image read, log rewriting or absolute path output.
"""
import argparse, hashlib, json, statistics
from pathlib import Path
SOURCE='6b5c42c532e333beef0a3a280a065aa8d8a6ef47'

def load(p): return json.loads(p.read_bytes())
def rows(p): return [json.loads(s) for s in p.read_text(encoding='utf-8-sig').splitlines() if s]
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def analyze(root, tool, ordinal):
 folder=Path('stress-exposure-final01') if tool=='exposure' else Path('tools/temperature/drag-evidence')
 drawing=rows(root/folder/'drawing.jsonl');inputs=rows(root/folder/'input.jsonl')
 launch_name='exposure-launch.json' if tool=='exposure' else 'launch.json'
 launch=load(root/folder/launch_name)
 assert launch['version']=='2.3.0+'+SOURCE
 frequency=drawing[0]['data']['frequency'];assert drawing[0]['data']['pid']==launch['Id']
 trace_name=Path('trace-exposure-final01') if tool=='exposure' else Path('tools/temperature/trace')
 trace_file=trace_name/f"preview-{launch['Id']}.jsonl";trace=rows(root/trace_file)
 assert all(e['frequency']==frequency for e in trace)
 # Actual PID appears only in the relative trace filename, never file paths or photo targets.
 paths=[folder/'drawing.jsonl',folder/'input.jsonl',folder/launch_name,trace_file]
 ms=lambda right,left:round((right-left)*1000/frequency,4)
 starts=[e for e in drawing if e['kind']=='drag-start'];contexts=[];selected=None
 for i,start in enumerate(starts):
  until=starts[i+1]['ticks'] if i+1<len(starts) else float('inf')
  group=[e for e in drawing if start['ticks']<e['ticks']<until]
  moves=[e for e in inputs if e['gesture']==i and e['message']==512 and e['buttons']==1]
  first=moves[0]['ticks'];release=next(e['ticks'] for e in group if e['kind']=='mouse-up')
  values=[e for e in group if e['kind']=='value'];draws=[e for e in group if e['kind']=='draw']
  baseline=[e for e in drawing if e['kind']=='draw' and e['ticks']<start['ticks']][-1]
  changed=next(e for e in draws if e['ticks']>=first and e['data']['rgb']!=baseline['data']['rgb'])
  pubs=[e for e in trace if first<=e['ticks']<until and e['stage'].startswith('FramePublished:')]
  fine=next(e for e in pubs if e['ticks']>=release and e['stage'].endswith(':fine'))
  gaps=[ms(b['ticks'],a['ticks']) for a,b in zip(moves,moves[1:])]
  contexts.append(dict(gesture=i+1,inputGesture=i,postedHeldMoveCount=len(moves),postedMoveIntervalMs=dict(p50=statistics.median(gaps),maximum=max(gaps)),firstMoveToFirstValueEventMs=ms(values[0]['ticks'],first),firstMoveToFirstPublicationMs=ms(pubs[0]['ticks'],first),firstChangeMs=ms(changed['ticks'],first),releaseToFirstFinePublicationMs=ms(fine['ticks'],release),finePublicationToFinalObservedDrawingMs=ms(draws[-1]['ticks'],fine['ticks']),releaseToFinalObservedDrawingMs=ms(draws[-1]['ticks'],release)))
  if i+1==ordinal:
   assert all(e['data'].get('evidence') is None and e['data'].get('pixelHash') is None for e in draws)
   no_decode=[e for e in trace if start['ticks']<=e['ticks']<until and any(s in e['stage'] for s in ('Decode','Cache','SourceIdentity'))]
   selected=dict(contexts[-1],direction='decreasing posted x' if moves[-1]['x']<moves[0]['x'] else 'increasing posted x',rawDecodeOrIdentityOrCacheStageEventsWithinGesture=len(no_decode),firstValueToFirstPublicationMs=ms(pubs[0]['ticks'],values[0]['ticks']),firstPublicationToFirstChangedDrawingMs=ms(changed['ticks'],pubs[0]['ticks']))
   if tool=='temperature':
    quality=next(e for e in group if e['kind']=='state' and e['ticks']>=release and e['data']['state']=='RenderingHighQuality')
    selected['releaseToFirstObservedRenderingHighQualityStateMs']=ms(quality['ticks'],release)
    selected['observedHighQualityStateToFinePublicationMs']=ms(fine['ticks'],quality['ticks'])
   origin=first if tool=='exposure' else release
   limit=changed['ticks'] if tool=='exposure' else draws[-1]['ticks']
   selected['relativeTimelineOrigin']='first posted held move' if tool=='exposure' else 'observed mouse-up'
   selected['relativeTimeline']=[dict(kind=e['kind'],offsetMs=ms(e['ticks'],origin),**({'state':e['data']['state']} if e['kind']=='state' else {})) for e in group if origin<=e['ticks']<=limit and e['kind'] in ('value','state','draw','drag-end','mouse-up')]
   selected['publicationsInWindow']=[dict(offsetMs=ms(e['ticks'],origin),quality=e['stage'].split(':')[-1]) for e in pubs if origin<=e['ticks']<=limit]
 assert selected is not None
 return dict(tool=tool,slowSample=selected,allGestureContext=contexts,sourceLogsSha256={p.as_posix():sha(root/p) for p in paths},measurementBoundary='FramePublished is correlated by same process/time window and proxy/fine type; standard Drawing does not retain per-object frame evidence, so this is not exact per-frame identity linkage.')

def main():
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('log_root',type=Path);p.add_argument('--check',type=Path);a=p.parse_args()
 package=load(a.log_root/'package.json');assert package['sourceCommit']==SOURCE
 output=dict(sourceCommit=SOURCE,status='READ_ONLY_RECOMPUTED',scope='Two already collected slow standard samples; no rerun, no new load, no physical display timing.',packageManifestSha256=sha(a.log_root/'package.json'),samples=[analyze(a.log_root,'exposure',2),analyze(a.log_root,'temperature',1)],interpretation=[
 'Exposure gesture 2: most excess latency occurs before the first observed slider ValueChanged. Posted move spacing is ordinary and does not explain that backlog. Time to the first parameter event includes input delivery, layout/binding/event-handler work and observer event ordering; their individual shares are unmeasured.',
 'Temperature gesture 1: a fine publication occurs 153.5937ms after observed release; final retained Drawing is observed another 36.3301ms later. Later fine publications occur at 150.8684/146.092ms; post-publication observations take 11.8765/3.3015ms. The first tail therefore includes a larger late observation interval, without proving display or render-thread latency.',
 'Standard observer runs a 12ms ContextIdle DispatcherTimer. Sampled State is not an exact render-start event. No standard draw carries RenderStartedTicks or CacheHit; task queue, worker execution, bitmap generation, Dispatcher waiting, WPF Drawing update and observer scheduling cannot be fully separated.',
 'Product pump serializes held proxy work; explicit release takes the fine branch without the ordinary 80ms/300ms quiet-period waits. Observed high-quality State at +5.6792ms is consistent with that branch, not evidence of a fixed 150ms or 300ms product debounce.',
 'Driver waits 150ms after mouse-up, then waits for settled and another 150ms before the next gesture. This is driver-side, not a blocking product wait; it cannot be subtracted from the observer timestamps. Exposure slow sample is second/reverse, not the first cold gesture. Temperature slow sample is first in its own new process; order is known but a cold-cache cause is unproven.',
 'VisibleAnalysis timing includes an asynchronous 120ms delay, cancellation and work; its duration cannot be treated as a UI blocking duration or added to render timing. NodeThumbnails overlaps early exposure processing, but current traces do not establish that it caused the preceding 80.3955ms backlog.',
 'No decode/identity/cache trace event occurs inside either selected gesture. Absence of such markers does not prove a cache hit, zero I/O, or absence of allocation/GC/system scheduling effects.'
 ])
 if a.check:
  assert load(a.check)==output,'Evidence differs from recomputed existing logs'
  print(json.dumps(dict(status='PASS',sourceCommit=SOURCE,samples=2,scope='Existing slow-sample evidence equality; no product execution'),ensure_ascii=False))
 else:print(json.dumps(output,ensure_ascii=False,indent=2))
if __name__=='__main__':main()

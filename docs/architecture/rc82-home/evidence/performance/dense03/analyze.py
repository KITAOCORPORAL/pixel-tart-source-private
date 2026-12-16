"""Summarize existing dense third-candidate evidence only; never launches an app.
Usage: python analyze.py ARTIFACT_ROOT OUTPUT_JSON
"""
from pathlib import Path
import argparse,hashlib,json,math,statistics
SOURCE='d5f856a8d6bebf41e4a9148be0aac1747d397f71'
TOOLS=('exposure','temperature','highlights','shadows')
def load(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def lines(p):return [json.loads(s) for s in p.read_text(encoding='utf-8-sig').splitlines() if s]
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def stats(a):
 s=sorted(a)
 return None if not s else dict(n=len(s),p50=statistics.median(s),p95=s[math.ceil(.95*len(s))-1],maximum=s[-1])
def pub_id(frame):return (frame.get('evidence') or {}).get('Publication')
def reversals(sequence,direction,epsilon=1e-7):
 pairs=[(a,b) for a,b in zip(sequence,sequence[1:]) if (b-a)*direction < -epsilon]
 return dict(count=len(pairs),largestOppositeStep=max([abs(b-a) for a,b in pairs],default=0),examples=[dict(previous=a,value=b) for a,b in pairs[:5]],epsilon=epsilon)
def trace_publications(trace):
 result=[]
 for e in trace:
  parts=e['stage'].split(':')
  if parts[0]=='FramePublished':
   assert len(parts)==7
   result.append(dict(ticks=e['ticks'],publication=int(parts[1]),renderRevision=int(parts[2]),inputRevision=int(parts[3]),latestInput=int(parts[4]),recipeSha256=parts[5],quality=parts[6]))
 return result

def summarize(root,reopen,tool):
 p=root/tool;r=reopen/tool
 d=lines(p/'drawing.jsonl');inputs=lines(p/'input.jsonl');renders=lines(p/'render-observed.jsonl');checks=load(p/'gesture-checks.json');launch=load(p/'launch.json');guard=load(p/'exposure-exit.json');saved=load(p/'saved.json')
 assert launch['version']=='2.3.0+'+SOURCE and d[0]['data']['pid']==launch['Id']==guard['Id']
 freq=d[0]['data']['frequency'];assert freq>0 and len(checks)==3 and all(c['dragOk'] for c in checks)
 trace_path=p/'trace'/('preview-'+str(launch['Id'])+'.jsonl');trace=lines(trace_path);assert all(t['frequency']==freq for t in trace);pubs=trace_publications(trace)
 valid_renders=[e for e in renders if 'ticks' in e];errors=[e.get('error') for e in renders if 'error' in e]
 expected_target=saved['targetId'];expected_variant=saved['variantId'];results=[]
 starts=[e for e in d if e['kind']=='drag-start'];assert len(starts)==3
 all_render_ids={pub_id(e) for e in valid_renders if pub_id(e) is not None};all_idle_ids={pub_id(e['data']) for e in d if e['kind']=='draw' and pub_id(e['data']) is not None}
 for i,check in enumerate(checks):
  start=starts[i]['ticks'];next_start=starts[i+1]['ticks'] if i<2 else math.inf
  first_move=next(e['ticks'] for e in inputs if e['gesture']==i and e['message']==512 and e['buttons']==1)
  up=[e for e in d if e['kind']=='mouse-up' and start<e['ticks']<next_start];assert len(up)==1;release=up[0]['ticks']
  group_inputs=[e for e in inputs if e['gesture']==i and e['message']==512 and e['buttons']==1];held_inputs=[e for e in group_inputs if e['ticks']<release]
  assert all(a['ticks']<=b['ticks'] for a,b in zip(inputs,inputs[1:]))
  direction=1 if check['final']>check['before'] else -1
  values=[e for e in d if e['kind']=='value' and first_move<=e['ticks']<release]
  value_sequence=[check['before']]+[e['data']['value'] for e in values]
  held_r=[e for e in valid_renders if first_move<=e['ticks']<release]
  held_d=[e for e in d if e['kind']=='draw' and first_move<=e['ticks']<release]
  held_p=[e for e in pubs if first_move<=e['ticks']<release]
  prior=next((e for e in reversed(valid_renders) if e['ticks']<first_move),None)
  changed=[e for e in held_r if prior is not None and e['pixels']!=prior['pixels']]
  first_pixel_ms=(changed[0]['ticks']-first_move)*1000/freq if changed else None
  before_hash=check['beforeFrame']['pixelHash'];after=check['afterFrame'];after_r=[e for e in valid_renders if release<=e['ticks']<next_start]
  final_r=next((e for e in after_r if e['pixels']==after['pixelHash'] and e['width']==after['width'] and e['height']==after['height'] and (e.get('evidence') or {}).get('Interactive') is False),None)
  final_d=next((e for e in d if e['kind']=='draw' and release<=e['ticks']<next_start and e['data'].get('pixelHash')==after['pixelHash'] and e['data']['width']==after['width'] and e['data']['height']==after['height']),None)
  same_size=[e for e in held_r if e['evidence'] and e['evidence']['Interactive']]
  same_size_first_delta=None
  if len(same_size)>1:
   delta=next((e for e in same_size[1:] if e['pixels']!=same_size[0]['pixels']),None)
   same_size_first_delta=None if delta is None else (delta['ticks']-first_move)*1000/freq
  render_publications={pub_id(e) for e in held_r if pub_id(e) is not None}
  never=[e['publication'] for e in held_p if e['publication'] not in all_render_ids]
  late=[e['publication'] for e in held_p if e['publication'] not in render_publications and e['publication'] in all_render_ids]
  held_ids=[pub_id(e) for e in held_r if pub_id(e) is not None]
  whole_gesture=[e for e in valid_renders if first_move<=e['ticks']<next_start]
  sequence=[pub_id(e) for e in whole_gesture if pub_id(e) is not None]
  ids_wrong=sum(e['target']!=expected_target or e['variant']!=expected_variant for e in whole_gesture)
  ev=[e['evidence'] for e in held_r if e.get('evidence')]
  pub_evidence_disagree=0
  bypub={e['publication']:e for e in pubs}
  for frame in whole_gesture:
   evidence=frame.get('evidence')
   if evidence:
    record=bypub.get(evidence['Publication'])
    if record is None or any([record['renderRevision']!=evidence['RenderRevision'],record['inputRevision']!=evidence['InputRevision'],record['latestInput']!=evidence['LatestInputAtPublication'],record['recipeSha256']!=evidence['RecipeSha256']]):pub_evidence_disagree+=1
  fine_index=whole_gesture.index(final_r) if final_r in whole_gesture else None
  after_final=whole_gesture[fine_index+1:] if fine_index is not None else []
  results.append(dict(gesture=i+1,direction='increasing' if direction>0 else 'decreasing',beforeValue=check['before'],finalValue=check['final'],heldMs=(release-first_move)*1000/freq,postedHeldMoves=len(held_inputs),postedMoveIntervalMs=stats([(b['ticks']-a['ticks'])*1000/freq for a,b in zip(held_inputs,held_inputs[1:])]),postedXReverse=reversals([e['x'] for e in held_inputs],direction),valueEventsHeld=len(values),valueReverse=reversals(value_sequence,direction),valueReversalsWithTicks=[dict(offsetFromFirstMoveMs=(e['ticks']-first_move)*1000/freq,previous=e['data']['previous'],value=e['data']['value']) for e in values if (e['data']['value']-e['data']['previous'])*direction < -1e-7],publishedWhileHeld=len(held_p),contextIdleDrawObjectsWhileHeld=len(held_d),renderingHeldDrawObjects=len(held_r),renderingDistinctFullHashes=len({e['pixels'] for e in held_r}),renderingDistinctProxyHashes=len({e['pixels'] for e in same_size}),contextIdleDistinctHashes=len({e['data']['pixelHash'] for e in held_d}),firstHashChangeObservedMs=first_pixel_ms,firstAdditionalSameProxyHashChangeMs=same_size_first_delta,firstHashChangeLimit='May include change from 1600px fine to 800px proxy; not an edit-only same-resolution color delta',releaseToFineRenderingMs=None if final_r is None else (final_r['ticks']-release)*1000/freq,releaseToFineContextIdleMs=None if final_d is None else (final_d['ticks']-release)*1000/freq,firstPublishMs=None if not held_p else (held_p[0]['ticks']-first_move)*1000/freq,heldPublicationsNeverObservedRendering=never,heldPublicationsObservedOnlyAfterRelease=late,heldPublicationsNotObservedContextIdleAnywhere=[e['publication'] for e in held_p if e['publication'] not in all_idle_ids],renderPublicationOrderRegressions=sum(a>b for a,b in zip(sequence,sequence[1:])),renderInputRevisionOrderRegressions=sum(a['InputRevision']>b['InputRevision'] for a,b in zip(ev,ev[1:])),supersededAtPublishHeld=sum(e['InputRevision']<e['LatestInputAtPublication'] for e in ev),maxInputRevisionLag=max([e['LatestInputAtPublication']-e['InputRevision'] for e in ev],default=0),wrongTargetOrVariantObservations=ids_wrong,evidenceVsPublicationMismatch=pub_evidence_disagree,afterFirstFineObservedReversions=sum(e['pixels']!=after['pixelHash'] for e in after_final),renderProbeCostMs=stats([e['cost'] for e in held_r]),renderToPublishMs=stats([(e['PublishedTicks']-e['RenderStartedTicks'])*1000/freq for e in ev]),publishToRenderingObservedMs=stats([(e['ticks']-e['evidence']['PublishedTicks'])*1000/freq for e in held_r if e.get('evidence')]),finalFrameVerified=final_r is not None and final_d is not None and check['pixelsChanged']))
 reopened=load(r/'reopened.json');rl=load(r/'exposure-launch.json');rg=load(r/'exposure-exit.json');assert rl['version']==launch['version'] and rl['Id']!=launch['Id'] and rg['Id']==rl['Id']
 reopen_ok=bool(reopened['passed'] and abs(reopened['actual']-saved['exposure'])<1e-7 and reopened['frame']['pixelHash']==checks[-1]['afterFrame']['pixelHash'] and reopened['frame']['target']==expected_target and reopened['frame']['variant']==expected_variant)
 assert all(g['wrongTargetOrVariantObservations']==g['evidenceVsPublicationMismatch']==0 for g in results)
 assert all(g['finalFrameVerified'] for g in results) and reopen_ok
 return dict(tool=tool,sourceCommit=SOURCE,pid=launch['Id'],qpcFrequency=freq,gestures=results,firstAdditionalSameProxyHashChangeMs=stats([g['firstAdditionalSameProxyHashChangeMs'] for g in results if g['firstAdditionalSameProxyHashChangeMs'] is not None]),firstHashChangeObservedMs=stats([g['firstHashChangeObservedMs'] for g in results if g['firstHashChangeObservedMs'] is not None]),releaseToFineRenderingMs=stats([g['releaseToFineRenderingMs'] for g in results if g['releaseToFineRenderingMs'] is not None]),releaseToFineContextIdleMs=stats([g['releaseToFineContextIdleMs'] for g in results if g['releaseToFineContextIdleMs'] is not None]),renderObserverErrors=errors,totalPublished=len(pubs),totalRenderingObservedWithPublication=len(all_render_ids),publicationsNeverObservedRenderingAnywhere=[e['publication'] for e in pubs if e['publication'] not in all_render_ids],pressure=dict(exitCode=guard['ExitCode'],guardTriggered=guard['stop'],peakPrivateBytes=guard['peakPrivateBytes'],peakWorkingSetBytes=guard['osPeakWorkingSetBytes'],twoGiBRespected=not guard['stop'] and max(guard['peakPrivateBytes'],guard['osPeakWorkingSetBytes'])<2**31),independentReopen=dict(pid=rl['Id'],passed=reopen_ok,valueMatches=abs(reopened['actual']-saved['exposure'])<1e-7,fullPixelsMatch=reopened['frame']['pixelHash']==checks[-1]['afterFrame']['pixelHash'],targetVariantMatch=reopened['frame']['target']==expected_target and reopened['frame']['variant']==expected_variant,exitCode=rg['ExitCode'],guardTriggered=rg['stop'],peakPrivateBytes=rg['peakPrivateBytes'],peakWorkingSetBytes=rg['osPeakWorkingSetBytes']),sourceLogSha256={n:sha(p/n) for n in ('drawing.jsonl','render-observed.jsonl','input.jsonl','gesture-checks.json','saved.json','exposure-exit.json','launch.json','exposure-samples.jsonl')},traceSha256=sha(trace_path),reopenReceiptSha256=sha(r/'reopened.json'),reopenGuardSha256=sha(r/'exposure-exit.json'))

def attempts(base):
 result=[]
 for label in ('dense03','dense03b'):
  root=base/label;groups=[]
  if not root.exists():continue
  for tool in TOOLS:
   p=root/tool
   if not p.exists():continue
   checks=load(p/'gesture-checks.json') if (p/'gesture-checks.json').exists() else []
   guard=load(p/'exposure-exit.json') if (p/'exposure-exit.json').exists() else None
   groups.append(dict(tool=tool,status='FAIL' if any(not c['dragOk'] for c in checks) or guard and guard['ExitCode']!=0 else 'complete recorded group',checks=[dict(gesture=c['gesture']+1,dragOk=c['dragOk'],observedDuringDrag=c['observedDuringDrag']) for c in checks],exitCode=guard['ExitCode'] if guard else None,guardTriggered=guard['stop'] if guard else None,phase='Third gesture failed verified expected-thumb drag' if tool=='temperature' and label=='dense03' else None,checksSha256=sha(p/'gesture-checks.json') if checks else None))
  result.append(dict(batch=label,groups=groups,bindingSha256=sha(root/'binding.json'),usedInFinalStatistics=False,note='Separate earlier attempts retained, never splice their gestures into dense-render03'))
 return result

def main():
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('artifact_root',type=Path);p.add_argument('output',type=Path);a=p.parse_args();binding=load(a.artifact_root/'dense-render03/binding.json');assert binding['sourceCommit']==SOURCE
 manifest=load(a.artifact_root/'release03/package.json');assert manifest['sourceCommit']==SOURCE and sha(a.artifact_root/'release03/package.json').upper()==binding['manifestSha256'].upper()
 assert manifest['binarySha256']==binding['binarySha256']
 results=[summarize(a.artifact_root/'dense-render03',a.artifact_root/'dense-reopen03',t) for t in TOOLS]
 output=dict(sourceCommit=SOURCE,binding={k:binding[k] for k in ('manifestSha256','binarySha256','driverSha256','observerSha256','driverSourceSha256','steps','requestedSleepMs','renderObserverSha')},scope='Existing ordinary EXE dense drag and independent reopen only; no UI launched by this analyzer',window='First posted WM_MOUSEMOVE message512 buttons1 to observed left mouse-up; first move selection is per gesture',channels=dict(publication='Product FramePublished trace, can exist without retained visual observation',rendering='CompositionTarget.Rendering reads retained photo visual only on BitmapSource identity change, hashes pixels, never invalidates/layouts',contextIdle='Existing DispatcherTimer ContextIdle retained visual observation; sparse under dense input',fullHash='Whole current bitmap bytes at its dimensions; proxy/fine hashes differ by geometry too'),limits=['Not physical display scanout or render FPS. Rendering callback samples only changed retained bitmap objects.','Publication missing at Rendering means unobserved, not proof it reached display or was wrong. Input coalescing intentionally skips queued recipe states.','During drag a completed serial frame can carry earlier input than latest; nonzero lag alone is not wrong target/recipe overwrite.','AssetId in Editor evidence is null in these runs; actual target+variant are separately observed and compared.','First fine comparison uses complete 1600x1067 hash; old five probes cannot assess highlighter changes.','Two observer channels plus hashing add work; do not merge these latencies with original standard 125ms rounds.'],results=results,earlierAttempts=attempts(a.artifact_root))
 a.output.write_text(json.dumps(output,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
 for row in results:
  print(row['tool'],'pub/render/idle/full',[(g['publishedWhileHeld'],g['renderingHeldDrawObjects'],g['contextIdleDrawObjectsWhileHeld'],g['renderingDistinctFullHashes']) for g in row['gestures']],'first',row['firstHashChangeObservedMs'],'fine',row['releaseToFineRenderingMs'],'reverse',[g['valueReverse']['count'] for g in row['gestures']],'reopen',row['independentReopen']['passed'])
if __name__=='__main__':main()

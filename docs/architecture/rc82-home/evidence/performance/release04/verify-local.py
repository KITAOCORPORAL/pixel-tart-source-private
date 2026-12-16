"""Read-only fourth-candidate standard evidence cross-check, no UI or receipt rewriting.
Usage: python verify-local.py REPO ARTIFACT_ROOT
"""
import hashlib,json,math,runpy,sys
from pathlib import Path
repo,root=map(Path,sys.argv[1:]);source='a654bd2dc92e1511fa240e637e28bd9072e9f884';base=root/'perf-final04';out=repo/'docs/architecture/rc82-home/evidence/performance/release04'
def load(p):return json.loads(p.read_bytes())
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
package=load(root/'release04/package.json');measurement=load(out/'measurements.json');binding=load(out/'binding.json');index=load(out/'inputs-checked.json')
assert package['sourceCommit']==binding['sourceCommit']==measurement['sourceCommit']==index['sourceCommit']==source
assert binding['binarySha256']==package['binarySha256'] and sha(root/'release04/package.json').lower()==binding['packageManifestSha256'].lower()
for row in measurement['results']:
 folder=index['sources'][row['tool']]['folder'];actual={n:sha(base/folder/n) for n in ('drawing.jsonl','input.jsonl','saved.json')}
 assert {k:v.lower() for k,v in index['sources'][row['tool']]['logs'].items()}==actual==row['sourceLogsSha256']
 assert row['observedSafetyChecks'] and row['twoGiBGuardRespected'] and len(row['gestures'])==(6 if row['tool']=='exposure' else 3)
 fn=runpy.run_path(str(repo/'docs/architecture/rc6/evidence/interaction/release04/summarize.py'))['summarize']
 group=base/'stress-exposure-final01' if row['tool']=='exposure' else base/'tools'/row['tool']
 assert fn(row['tool'],group,source)==row
for n in ('final01','final02'):
 report=load(out/('report-arrows-'+n+'.json'));stages=load(out/('stages-arrows-'+n+'.json'))
 assert report['status']=='PASS' and report['receipt']['rawHashesUnchanged']
 assert stages['windowsWithCorrectFrame']==32 and not stages['emptyWindows'] and stages['wrongTargetObservations']==0
 assert [r['expected'] for r in stages['rows']]==list('AB'*16)
 assert all(len(r['observed'])==1 and r['observed'][0]['target']==r['expected'] for r in stages['rows'])
 assert [r['correctFrameDelayMs'] for r in stages['rows']]==report['receipt']['switch']['inputToDrawingMs']
 assert stages['launchMatchesManifest'] and stages['observerMatchesLaunch'] and stages['traceMatchesLaunch']
enhanced=load(out/'highlights-enhanced-analysis.json');assert enhanced['version']=='2.3.0+'+source
assert len(enhanced['gestures'])==3 and all(g['fullHashDraws']==g['evidenceDraws']>0 and g['publicationOrderRegression']==0 for g in enhanced['gestures'])
capture=load(repo/'docs/architecture/rc82-home/evidence/release/capture04.json');assert binding['screenshotSource']==capture['source']=='2.3.0+'+source and binding['screenshotSha256'].lower()==capture['captureSha256'].lower() and capture['visuallyReviewed']
trace=load(out/'restored-neighbor-trace.json');assert len(trace)==2 and all(r['source']==source and any(e['stage']=='RestoredNeighborHit' for e in r['events']) for r in trace)
print(json.dumps(dict(status='PASS',sourceCommit=source,arrowRounds=2,correctDrawings=64,completeToolGestures=15,originalPerGroupSummaryRecomputed=True,sourceLogHashesChecked=12,enhancedGroups=3,screenshotBinding='same-source capture04 receipt verified'),ensure_ascii=False))

import json,runpy,sys
from pathlib import Path
repo,base,out=map(Path,sys.argv[1:]);source='d5f856a8d6bebf41e4a9148be0aac1747d397f71'
old=runpy.run_path(str(repo/'docs/architecture/rc6/evidence/interaction/release04/summarize.py'))
summary=old['summarize'];rows=[summary('exposure',base/'stress-exposure-final01',source)]
rows += [summary(tool,base/'tools'/folder,source) for tool,folder in [('temperature','temperature02'),('highlights','highlights'),('shadows','shadows')]]
result=dict(sourceCommit=source,scope='Original summarizer per complete group; temperature02 separate full replay, original temperature failure retained',temperatureOriginalFailure=dict(status='FAIL',stage='After gesture 2, Driver.Snapshot frame-request atomic File.Move UnauthorizedAccessException',original='tools/temperature',replacement='tools/temperature02',crossGestureSplice=False),clock='Original QPC to ContextIdle retained Drawing; no display scanout',results=rows)
with out.open('x',encoding='utf-8') as f:json.dump(result,f,ensure_ascii=False,indent=2)
for r in rows:print(r['tool'],r['firstChangeMs'],r['releaseToFinalMs'],r['observedSafetyChecks'],r['twoGiBGuardRespected'])

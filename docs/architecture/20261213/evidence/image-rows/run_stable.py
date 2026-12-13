import json, os, subprocess, time, hashlib
from pathlib import Path
root=Path(__file__).resolve().parent
exe=root/'bin/RowStudy.exe'
# Each pair uses the same source, normalized recipe and SHA256 streaming checksum.
# Limit whole-frame data to one 24MP float master, no full-frame output is retained.
cases=[(511,47,'tone'),(512,47,'tone'),(512,15,'tone'),(512,16,'tone'),(1600,1067,'tone'),(1600,1067,'rich'),(1600,1067,'double'),(1600,1067,'preset'),(6000,4000,'tone')]
results=root/'results-stable';results.mkdir(exist_ok=True)
for processors in [1,2,4,28]:
 for w,h,stack in cases:
  output=results/f'p{processors}-{w}x{h}-{stack}.json'
  if output.exists(): raise RuntimeError('Refuse to replace an earlier result: '+str(output))
  env=dict(os.environ,DOTNET_PROCESSOR_COUNT=str(processors),DOTNET_TieredCompilation='0')
  started=time.monotonic()
  done=subprocess.run([str(exe),str(w),str(h),stack,str(output)],env=env,cwd=root,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=100,creationflags=subprocess.CREATE_NO_WINDOW)
  if done.returncode: raise RuntimeError(f'{output.name}: exit {done.returncode}\n{done.stdout.decode(errors="replace")}')
  print(f'{output.name}: {time.monotonic()-started:.2f}s',flush=True)
rows=[]
import statistics
for file in sorted(results.glob('*.json')):
 v=json.loads(file.read_text(encoding='utf-8-sig'))
 timings={k:[r['elapsedMs'] for r in v['measurements'] if r['mode']==k] for k in ('before','current')}
 old,new=(statistics.median(timings[k]) for k in ('before','current'))
 rows.append(dict(file=file.name,sha256=hashlib.sha256(file.read_bytes()).hexdigest(),logicalProcessors=v['logicalProcessors'],width=v['width'],height=v['height'],stack=v['stack'],workers=v['currentWorkers'],beforeMedianMs=old,currentMedianMs=new,speedup=old/new,peakPrivateMiB=v['peakPrivateBytes']/1048576,peakWorkingSetMiB=v['peakWorkingSetBytes']/1048576,currentPeakScratchBytes=max(r['peakScratchAccountedBytes'] for r in v['measurements'] if r['mode']=='current'),beforePeakScratchBytes=max(r['peakScratchAccountedBytes'] for r in v['measurements'] if r['mode']=='before'),equal=v['allOutputsEqual'],pixelSha256=v['outputPixelSha256']))
(root/'SUMMARY-stable.json').write_text(json.dumps(dict(sourceCommit='53bdddd1',currentProductSource='8b11c26f1c0bae29ecd91e27576366e4bf979d75',beforeSource='8b11c26f^:src/RAWSelectionAssistant.Core/Services/Projects/HighPrecisionExportRows.cs',note='Synthetic immutable float master. Runtime logical processor count override, not CPU affinity or separate physical CPUs. TieredCompilation=0 stabilizes this controlled comparison; default tiered run retained separately. Timings include row compute, quantization and SHA256; exclude RAW decode, TIFF container and disk.',rows=rows),ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
print('SUMMARY complete',flush=True)

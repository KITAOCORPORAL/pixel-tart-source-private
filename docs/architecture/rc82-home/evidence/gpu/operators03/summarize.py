import json,statistics,sys
from pathlib import Path
root=Path(sys.argv[1]); data=json.loads((root/'run/result.json').read_text(encoding='utf-8-sig')); binding=json.loads((root/'binding.json').read_text(encoding='utf-8-sig')); guard=json.loads((root/'guard.json').read_text(encoding='utf-8-sig'))
assert data['status']=='PASS' and len(data['rows'])==27
assert data['coreSha'].lower()==binding['components']['RAWSelectionAssistant.Core.dll']
assert data['backendSha'].lower()==binding['components']['PixelTart.MatchV4.Dx12.dll']
assert data['rawHash'].lower()==binding['sourceSha256']
assert guard['exitCode']==0 and not guard['stopped'] and guard['limitBytes']==2**31
rows=[]
for r in data['rows']:
    assert len(r['times'])==3 and all(t['timing']['Backend']=='DX12-PV8' and t['timing']['Tiles']>0 for t in r['times'])
    assert all(r[k]['nonfinite']==0 and r[k]['maxScaled']<=2e-5 for k in ('raw','numeric'))
    warm=[t for t in r['times'] if not t['cold']]
    rows.append(dict(space=r['space'],operator=r['op'],operations=r['operations'],slots=r['slots'],raw=r['raw'],numeric=r['numeric'],warmMedianMs=dict(cpu=statistics.median(t['cpuMs'] for t in warm),**{k:statistics.median(t['timing'][k] for t in warm) for k in ('UploadMs','DispatchMs','ReadbackMs','TotalMs')}),peakDeviceBytes=max(t['timing']['PeakDeviceBytes'] for t in r['times'])))
summary=dict(status='PASS',sourceCommit=binding['sourceCommit'],paths=len(rows),repeatsPerPath=3,warmRepeatsPerPath=2,rawSampleCount=data['rawSampleCount'],rawSampleStride=data['rawSampleStride'],numericPointCount=data['numericPointCount'],maxAbs=max(r[k]['maxAbs'] for r in rows for k in ('raw','numeric')),maxScaled=max(r[k]['maxScaled'] for r in rows for k in ('raw','numeric')),maxRelativeAboveEpsilon=max(r[k]['maxRelativeAboveEpsilon'] for r in rows for k in ('raw','numeric')),nearZeroMaxAbs=max(r[k]['nearZeroMaxAbs'] for r in rows for k in ('raw','numeric')),nonfinite=sum(r[k]['nonfinite'] for r in rows for k in ('raw','numeric')),privatePeakMiB=guard['privatePeakBytes']/2**20,workingSetPeakMiB=guard['workingSetPeakBytes']/2**20,rows=rows,scope='Per-path two warm observations under concurrent work; host times, not GPU timestamps, UI frames, exclusive throughput or C1 equivalence. Numeric points are uncalibrated D50 fixtures; matrix-only and mixer-only kernels cannot be isolated via the published API.')
(root/'summary.json').write_text(json.dumps(summary,indent=2)+'\n',encoding='utf-8')
print(json.dumps({k:v for k,v in summary.items() if k!='rows'},indent=2))

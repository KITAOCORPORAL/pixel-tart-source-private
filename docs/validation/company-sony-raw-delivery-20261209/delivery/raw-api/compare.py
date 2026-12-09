from pathlib import Path
import json, sys
sys.path.insert(0,str(Path(__file__).resolve().parent.parent))
from pixels import digest, native, require
root=Path(sys.argv[1]).resolve(strict=True)
def read(p): return json.loads(p.read_bytes())
report={'level':'two independent, guarded Windows processes invoking the shipping product API and LibRaw, without desktop interaction','runs':{},'recipes':{}}
for phase in ('old','new'):
    guard=read(root/phase/'guard.json');require(not guard['stop'] and guard['exitCode']==0 and max(guard['peakPrivateBytes'],guard['osPeakWorkingSetBytes'])<=2*1024**3,'guard '+phase)
    report['runs'][phase]={'process':guard,'product':read(root/phase/'api.json')}
for label,ev in [('neutral',0),('approved',1.25),('dark',-1.5)]:
    paths=[root/phase/(label+'.tif') for phase in ('old','new')]; a,b=map(native,paths);require(a==b and a['format']=='TIFF' and a['bitDepth']==16,'native raster / tags differ '+label);report['recipes'][label]={'exposureEV':ev,'native':a,'oldTIFFSHA256':digest(paths[0]),'newTIFFSHA256':digest(paths[1])}
require(len({r['native']['nativeRGB'] for r in report['recipes'].values()})==3,'exposure adjustments indistinguishable')
a,b=(report['runs'][p]['product'] for p in ('old','new'));require(a['coreSHA256']!=b['coreSHA256'] and a['nativeLibRawSHA256']==b['nativeLibRawSHA256'] and a['rawSHA256']==b['rawSHA256'],'product or source identity')
(root/'RESULTS.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n',encoding='utf8');print('Three old/new RAW TIFF16 rasters, orientations and ICC profiles match at native precision.')

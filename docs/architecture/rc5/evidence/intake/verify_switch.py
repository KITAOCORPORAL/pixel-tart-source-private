"""Read-only A-to-B normal window switch evidence; never infer empty library checks pass."""
import argparse,hashlib,json,sqlite3
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--case',required=True,type=Path);p.add_argument('--output',required=True,type=Path);p.add_argument('--package',required=True,type=Path);a=p.parse_args();root=a.case.resolve()
if a.output.exists():raise FileExistsError('Never overwrite previous evidence')
def load(name):return json.loads((root/name).read_text(encoding='utf-8-sig'))
report={'status':'BLOCKED','scope':'One synthetic JPEG received into A through ordinary watch UI, switch to B while watching, verify retry disabled, reopen A and refresh; private non-input desktop, no duplicate-event injection.','checks':{}}
try:
 checks=report['checks'];stages=load('RESULTS.private.json');report['stages']=[{'stage':r['stage'],'status':r['status']}for r in stages];checks['fiveNormalUiStages']=len(stages)==5 and all(r['status']=='PASS'for r in stages)
 package=json.loads(a.package.read_text(encoding='utf-8-sig'));launch=load('launch.private.json');report['sourceCommit']=package['sourceCommit'];report['exeSha256']=launch['sha256'].lower();checks['packageAndSourceMatch']=report['exeSha256']==package['binarySha256']['KitaoPhotoSelector.exe']and package['sourceCommit']in launch['version']
 with sqlite3.connect((root/'runtime/Data/pixel-tart.db').as_uri()+'?mode=ro',uri=True)as con:
  con.row_factory=sqlite3.Row;rows=[dict(r)for r in con.execute('select * from TetherAssets')];links=[dict(r)for r in con.execute('select * from TetherAssetLibraryLinks')];ops=[dict(r)for r in con.execute('select * from CrossModuleOperations')];sessions=[dict(r)for r in con.execute('select * from TetherSessions')];checks['centralIntegrity']=con.execute('pragma integrity_check').fetchone()[0]=='ok'and not con.execute('pragma foreign_key_check').fetchall()
 checks['oneReceipt']=len(rows)==1 and rows[0]['StabilityState']=='Stable';checks['oneReadyBridgeAndOperation']=len(links)==len(ops)==1 and links[0]['State']==ops[0]['State']=='Ready';checks['stoppedAfterNormalClose']=len(sessions)==1 and sessions[0]['State']=='Stopped'
 assets={};ids={}
 for name in ['SwitchA','SwitchB']:
  library=root/(name+'.ptlibrary');databases=[f for f in library.rglob('*')if f.is_file()and f.suffix.lower()in('.db','.sqlite')];checks[name+'ExactlyOneDatabase']=len(databases)==1
  if len(databases)==1:
   ids[name]=json.loads((library/'library.manifest.json').read_text(encoding='utf-8-sig'))
   with sqlite3.connect(databases[0].as_uri()+'?mode=ro',uri=True)as con:con.row_factory=sqlite3.Row;assets[name]=[dict(r)for r in con.execute('select * from AssetItems')];checks[name+'Integrity']=con.execute('pragma integrity_check').fetchone()[0]=='ok'and not con.execute('pragma foreign_key_check').fetchall()
 checks['AHasOneAssetBHasZero']=len(assets.get('SwitchA',[]))==1 and 'SwitchB'in assets and len(assets['SwitchB'])==0;report['assetCounts']={k:len(v)for k,v in assets.items()}
 checks['bridgeKeepsAIdentity']=len(links)==1 and len(assets.get('SwitchA',[]))==1 and links[0]['AssetId']==assets['SwitchA'][0]['AssetId']
 sourceHash=hashlib.sha256((root/'sources/ARCH_0001.jpg').read_bytes()).hexdigest();checks['sourceAndAAssetHashMatch']=sourceHash==hashlib.sha256((root/'watch/SWITCH.jpg').read_bytes()).hexdigest()and len(links)==1 and links[0]['SourceContentHash'].lower()==sourceHash and len(assets.get('SwitchA',[]))==1 and assets['SwitchA'][0]['ContentHash'].lower()==sourceHash
 exit=load('exit.private.json');checks['normalExit']=exit['exited']and exit['exitCode']==0;report['status']='PASS'if len(checks)>=13 and all(checks.values())else'BLOCKED'if any(r['status']=='BLOCKED'for r in stages)else'FAIL'
except Exception as error:report['errorType']=type(error).__name__
a.output.write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n',encoding='utf-8');print(json.dumps(report,ensure_ascii=False));raise SystemExit(0 if report['status']=='PASS'else 1)

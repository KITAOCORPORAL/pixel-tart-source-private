"""Read only this isolated normal-window case and emit redacted intake evidence."""
import argparse
import hashlib
import json
import sqlite3
from pathlib import Path

p=argparse.ArgumentParser();p.add_argument('--case',required=True,type=Path);p.add_argument('--output',required=True,type=Path);p.add_argument('--watch-close',action='store_true');p.add_argument('--package',type=Path,default=Path(__file__).resolve().parents[1]/'package.json');a=p.parse_args();root=a.case.resolve()
if a.output.exists():raise FileExistsError('Never overwrite previous evidence')
def load(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
report={'status':'BLOCKED','scope':'Ordinary Windows Release executable, UIA on a private non-input desktop, one generated synthetic JPEG. Read-only SQLite/JSON verification; no database setup or hidden import commands.','checks':{}}
try:
 checks=report['checks'];stages=load(root/'RESULTS.private.json');report['stages']=[{'stage':x['stage'],'status':x['status']}for x in stages];checks['fiveNormalUiStages']=len(stages)==5 and all(x['status']=='PASS'for x in stages)
 launch=load(root/'launch.private.json');report['exeSha256']=launch['sha256'].lower();report['productVersion']=launch['version']
 package=load(a.package);report['packageSourceCommit']=package['sourceCommit'];report['matchesFinalPackage']=report['exeSha256']==package['binarySha256']['KitaoPhotoSelector.exe'];checks['matchesExplicitPackage']=report['matchesFinalPackage'];checks['versionContainsPackageCommit']=package['sourceCommit']in report['productVersion']
 db=root/'runtime/Data/pixel-tart.db'
 with sqlite3.connect(db.as_uri()+'?mode=ro',uri=True)as con:
  con.row_factory=sqlite3.Row;rows=[dict(x)for x in con.execute('select * from TetherAssets')];links=[dict(x)for x in con.execute('select * from TetherAssetLibraryLinks')];ops=[dict(x)for x in con.execute('select * from CrossModuleOperations')];projects=con.execute('select count(*) from Projects').fetchone()[0];sessions=[dict(x)for x in con.execute('select * from TetherSessions')]
  checks['centralDatabaseIntegrity']=con.execute('pragma integrity_check').fetchone()[0]=='ok'and not con.execute('pragma foreign_key_check').fetchall()
 report['receiptCount']=len(rows);report['readyBridgeCount']=sum(x['State']=='Ready'for x in links);report['operationCount']=len(ops);report['projectCount']=projects
 checks['singleFreshProjectAndReceipt']=projects==1 and len(rows)==1 and rows[0]['FileName']=='UNASSIGNED.jpg'
 checks['oneReadyBridgeNoDuplicate']=len(links)==1 and links[0]['State']=='Ready'
 checks['singleReadyIdempotentOperation']=len(ops)==1 and ops[0]['State']=='Ready'
 contexts=list((root/'runtime/Data/TetherCaptureContexts').glob('*.json'));checks['oneFrozenUnassignedContext']=len(contexts)==1 and load(contexts[0]).get('CurrentShotId')is None and load(contexts[0]).get('DiscoveryLibraryId')is None
 if a.watch_close:
  checks.pop('oneReadyBridgeNoDuplicate');checks.pop('singleReadyIdempotentOperation')
  checks['twoNormalProcessLaunches']=load(root/'first-launch.private.json')['sha256']==launch['sha256']and load(root/'first-launch.private.json')['Id']!=launch['Id']
  checks['watchCloseNoStopCommand']=load(root/'watch-close.json')['stopCommandInvoked']is False and load(root/'watch-close.json')['forcedKill']is False
  checks['singleStoppedSessionAfterReopen']=len(sessions)==1 and sessions[0]['State']=='Stopped'and sessions[0]['StoppedAtUtc']is not None
  checks['reopenNoImplicitLibraryImport']=len(links)==0 and len(ops)==0 and not list(root.glob('*.ptlibrary'))
  checks['watchReopenReceiptVerified']=load(root/'watch-reopen-done.json')['reopenedPersistedReceipt']and load(root/'watch-reopen-done.json')['normalCloseDuringWatch']
  report['normalWatchCloseMs']=load(root/'watch-close.json')['normalCloseMs']
 plans=list((root/'runtime/Data/ProjectPlanning').glob('*.planning.json'));catalogs=list((root/'runtime/Data/ProjectShots').glob('*.shots.json'))
 if len(plans)==len(catalogs)==1:
  plan=load(plans[0]);shots=load(catalogs[0])['Shots'];corrections=plan.get('CaptureCorrections')or[]
  checks['oneShotManualCorrectionFromUnassigned']=len(shots)==len(corrections)==1 and corrections[0]['TetherAssetId']==rows[0]['Id']and corrections[0].get('PreviousShotId')is None and corrections[0]['ShotId']==shots[0]['ShotId']
  report['manualCorrectionCount']=len(corrections)
 libs=[p for p in (root/'IntakeQA.ptlibrary').rglob('*')if p.is_file()and p.suffix.lower()in('.sqlite','.db')]
 if not a.watch_close:checks['exactlyOneActualLibraryDatabase']=len(libs)==1
 if len(libs)==1:
  with sqlite3.connect(libs[0].as_uri()+'?mode=ro',uri=True)as con:
   con.row_factory=sqlite3.Row;assets=[dict(x)for x in con.execute('select * from AssetItems')];checks['libraryIntegrity']=con.execute('pragma integrity_check').fetchone()[0]=='ok'and not con.execute('pragma foreign_key_check').fetchall()
  report['libraryAssetCount']=len(assets);checks['oneLibraryAssetSameIdentity']=len(assets)==1 and assets[0]['AssetId']==links[0]['AssetId']
  checks['sourceHashAndBridgeAndAssetMatch']=len(assets)==len(links)==1 and links[0]['SourceContentHash'].lower()==assets[0]['ContentHash'].lower()==sha(root/'watch/UNASSIGNED.jpg')
 checks['sourceUnchanged']=sha(root/'sources/ARCH_0001.jpg')==sha(root/'watch/UNASSIGNED.jpg');report['sourceSha256']=sha(root/'sources/ARCH_0001.jpg')
 exit=load(root/'exit.private.json');checks['normalExit']=exit['exited']and exit['exitCode']==0
 report['status']='PASS'if checks and all(checks.values())else'FAIL'
except Exception as error:report['errorType']=type(error).__name__
a.output.parent.mkdir(parents=True,exist_ok=True);a.output.write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n',encoding='utf-8');print(json.dumps(report,ensure_ascii=False));raise SystemExit(0 if report['status']=='PASS'else 1)

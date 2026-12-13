"""Read-only evidence for incomplete JPEG close; distinguish safety from recovery defect."""
import argparse
import hashlib
import json
import sqlite3
from pathlib import Path

p=argparse.ArgumentParser();p.add_argument('--case',required=True,type=Path);p.add_argument('--output',required=True,type=Path);p.add_argument('--repaired',action='store_true');p.add_argument('--package',type=Path,default=Path(__file__).resolve().parents[1]/'package.json');a=p.parse_args();root=a.case.resolve()
if a.output.exists():raise FileExistsError('Never overwrite previous evidence')
def load(name):return json.loads((root/name).read_text(encoding='utf-8-sig'))
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
report={'status':'PARTIAL','scope':'Ordinary final Windows Release on private non-input desktop, one generated synthetic JPEG with chunked first half, an open writer then delayed second half only after process exit. No product/test/database writes or forced process termination.','checks':{}}
try:
 checks=report['checks'];stages=load('RESULTS.private.json');report['stages']=[{'stage':r['stage'],'status':r['status']}for r in stages];checks['criticalFirstFiveUiStages']=len(stages)>=5 and all(r['status']=='PASS'for r in stages[:5])
 launch=load('launch.private.json');first=load('first-launch.private.json');report['exeSha256']=launch['sha256'].lower();report['productVersion']=launch['version'];checks['sameFinalExeBothLaunches']=launch['sha256']==first['sha256']
 before=load('slow-before-close.json');close=load('slow-close.json');complete=load('slow-write-completed.json');exit=load('exit.private.json')
 report['partialBytesAtClose']=close['partialBytes'];report['completedBytes']=complete['bytes'];report['closeMs']=close['normalCloseMs']
 checks['realPartialOpenWriterAndVisibleProcessing']=before['writerStillOpen']and before['visibleProcessing']==1 and before['visibleFiled']==0 and 0<before['currentBytes']<before['sourceBytes']
 checks['normalCloseBeforeSourceComplete']=close['writerStillOpen']and close['partialBytes']==before['currentBytes']and close['exitCode']==0 and not close['stopCommandInvoked']and not close['forcedKill']
 checks['completedOnlyAfterExit']=complete['completedAfterProductExit']
 checks['sourceFullBytesPreserved']=sha(root/'sources/ARCH_0001.jpg')==sha(root/'watch/DELAYED.jpg')==complete['sourceSha256']==complete['writtenSha256']and (root/'watch/DELAYED.jpg').stat().st_size==complete['bytes']
 report['driverFinalExitObserved']=exit['exited']and exit['exitCode']==0
 report['defaultRestartStatus']='UNVERIFIED; UI driver was blocked before completing default start'
 db=root/'runtime/Data/pixel-tart.db'
 with sqlite3.connect(db.as_uri()+'?mode=ro',uri=True)as con:
  con.row_factory=sqlite3.Row;rows=[dict(r)for r in con.execute('select * from TetherAssets')];sessions=[dict(r)for r in con.execute('select * from TetherSessions')];links=con.execute('select count(*) from TetherAssetLibraryLinks').fetchone()[0];ops=con.execute('select count(*) from CrossModuleOperations').fetchone()[0]
  checks['databaseIntegrity']=con.execute('pragma integrity_check').fetchone()[0]=='ok'and not con.execute('pragma foreign_key_check').fetchall()
  checks['oneProjectRetained']=con.execute('select count(*) from Projects').fetchone()[0]==1
 report['sessionStates']=[r['State']for r in sessions];report['receiptStates']=[{'fileName':r['FileName'],'stability':r['StabilityState'],'processing':r['ProcessingState'],'hasReadyTimestamp':r['ReadyAtUtc']is not None,'lastErrorCode':r['LastErrorCode']}for r in rows];report['bridgeCount']=links;report['operationCount']=ops
 checks['allSessionsStoppedNoDuplicateReceipt']=len(sessions)>=1 and all(r['State']=='Stopped'for r in sessions)and len(rows)==1
 checks['sourceNeverFalselyReadyBeforeRecheck']=len(rows)==1 and (a.repaired or (rows[0]['StabilityState']=='Probing'and rows[0]['ProcessingState']=='Pending'and rows[0]['ReadyAtUtc']is None and links==ops==0))
 contexts=list((root/'runtime/Data/TetherCaptureContexts').glob('*.json'));checks['originalContextUnassignedRetained']=len(contexts)==1 and json.loads(contexts[0].read_text()).get('CurrentShotId')is None
 checks['sameOriginalReceiptIdentity']=len(contexts)==len(rows)==1 and contexts[0].stem==rows[0]['Id'].replace('-','')
 report['safetyStatus']='PASS'if all(checks.values())else'FAIL'
 report['recoveryStatus']='FAIL'if not a.repaired and checks['sourceNeverFalselyReadyBeforeRecheck']else'UNVERIFIED'
 report['defect']='After normal close during Probing and a fully completed source, the original receipt stays Probing/Pending. Review displays SOURCE_NOT_STABLE failure and disables single retry. Full alternate recovery routes were not verified.'
 report['unverified']='Advanced ImportExisting/reconcile recovery was not completed; no claim that every possible recovery route is unavailable. No RAW, large transfer, disk full, forced crash or close-cancel tested.'
 if a.repaired:
  package=json.loads(a.package.read_text(encoding='utf-8-sig'));report['packageSourceCommit']=package['sourceCommit'];checks['matchesActualPublishedPackage']=report['exeSha256']==package['binarySha256']['KitaoPhotoSelector.exe'];checks['versionContainsPackageCommit']=package['sourceCommit']in report['productVersion']
  checks['allEightRepairStages']=len(stages)==8 and all(r['status']=='PASS'for r in stages)
  checks['normalRepairedExit']=exit['exited']and exit['exitCode']==0
  checks['sameSingleReceiptReadyAndFiled']=len(rows)==1 and rows[0]['StabilityState']=='Stable'and rows[0]['ProcessingState']=='Ready'and links==ops==1
  libraries=[p for p in (root/'IntakeQA.ptlibrary').rglob('*')if p.is_file()and p.suffix.lower()in('.sqlite','.db')]
  checks['exactlyOneActualLibraryDatabase']=len(libraries)==1
  checks['singleLibraryAsset']=False;checks['libraryIntegrity']=False;checks['bridgeAssetAndSourceShaMatch']=False
  if len(libraries)==1:
   with sqlite3.connect(libraries[0].as_uri()+'?mode=ro',uri=True)as con:
    con.row_factory=sqlite3.Row;libraryAssets=[dict(r)for r in con.execute('select * from AssetItems')];checks['singleLibraryAsset']=len(libraryAssets)==1;checks['libraryIntegrity']=con.execute('pragma integrity_check').fetchone()[0]=='ok'and not con.execute('pragma foreign_key_check').fetchall()
   with sqlite3.connect(db.as_uri()+'?mode=ro',uri=True)as con:
    con.row_factory=sqlite3.Row;bridgeRows=[dict(r)for r in con.execute('select * from TetherAssetLibraryLinks')]
   checks['bridgeAssetAndSourceShaMatch']=len(bridgeRows)==len(libraryAssets)==1 and bridgeRows[0]['State']=='Ready'and bridgeRows[0]['TetherAssetId']==rows[0]['Id']and bridgeRows[0]['AssetId']==libraryAssets[0]['AssetId']and bridgeRows[0]['SourceContentHash'].lower()==libraryAssets[0]['ContentHash'].lower()==sha(root/'watch/DELAYED.jpg')
  report['safetyStatus']='PASS'if all(checks.values())else'FAIL';report['recoveryStatus']='PASS'if all(checks.values())else'UNVERIFIED'
  report['defect']='Original failure preserved in DELAYED_OLD02/04. This run explicitly rechecks the same receipt then files exactly one asset.'
  report['defaultRestartStatus']='Not used; explicit CaptureReviewRecheck path tested.'
 report['status']='PASS'if a.repaired and report['recoveryStatus']=='PASS'else'PARTIAL'if report['safetyStatus']=='PASS'else'BLOCKED'
except Exception as error:report['errorType']=type(error).__name__
a.output.write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n',encoding='utf-8');print(json.dumps(report,ensure_ascii=False));raise SystemExit(0 if report.get('safetyStatus')=='PASS'else 1)

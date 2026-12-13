"""Read-only actual indexing close checks for one explicit synthetic workspace."""
import argparse,hashlib,json,sqlite3
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--case',required=True,type=Path);p.add_argument('--output',required=True,type=Path);p.add_argument('--package',required=True,type=Path);a=p.parse_args();root=a.case.resolve()
if a.output.exists():raise FileExistsError('Never overwrite previous evidence')
def load(name):return json.loads((root/name).read_text(encoding='utf-8-sig'))
report={'status':'BLOCKED','scope':'Ordinary final Windows UI scan then normal root close; 20001 independent paths sharing one synthetic 640x480 JPEG content. Read-only SQL observer proved task Running before close. Not portable AssetLibrary scan, RAW load, physical mouse, or completed large-library throughput.','checks':{}}
try:
 checks=report['checks'];stages=load('RESULTS.private.json');checks['twoUiStages']=len(stages)==2 and all(r['status']=='PASS'for r in stages);report['stages']=[{'stage':r['stage'],'status':r['status']}for r in stages]
 package=json.loads(a.package.read_text(encoding='utf-8-sig'));launch=load('launch.private.json');report['sourceCommit']=package['sourceCommit'];report['exeSha256']=launch['sha256'].lower();checks['binaryAndVersionMatchPackage']=report['exeSha256']==package['binarySha256']['KitaoPhotoSelector.exe']and package['sourceCommit']in launch['version']
 running=load('scan-running.json');checks['actualRunningTaskObserved']=running['observedRunningScan']and any(r[0]=='Running'and r[1]=='扫描照片文件'for r in running['states'])
 close=load('index-close.json');report['normalCloseMs']=close['normalCloseMs'];checks['normalExitWithoutExplicitTaskCancel']=close['exitCode']==0 and not close['cancelButtonInvoked']and not close['forcedKill']
 with sqlite3.connect((root/'runtime/Data/pixel-tart.db').as_uri()+'?mode=ro',uri=True)as con:
  tasks=con.execute('select State,DisplayName,LastErrorCode from Tasks').fetchall();report['taskStates']=[{'state':r[0],'name':r[1],'errorCode':r[2]}for r in tasks];checks['oneTaskDurablyCancelled']=len(tasks)==1 and tasks[0][0]=='Cancelled'and tasks[0][2]=='CancelledByUser';checks['noActiveTasksRemain']=not con.execute("select 1 from Tasks where State in('Pending','Preparing','Running','Scanning','Cancelling')").fetchall();checks['databaseIntegrity']=con.execute('pragma integrity_check').fetchone()[0]=='ok'and not con.execute('pragma foreign_key_check').fetchall();report['mediaRows']=con.execute('select count(*) from MediaFiles').fetchone()[0]
 files=list((root/'sources').glob('*.jpg'));checks['all20001SourceFilesByteIdentical']=len(files)==20001 and all(hashlib.sha256(f.read_bytes()).hexdigest()=='c6e4eafeabc0993e8a7795e39213b4a6d9626bb95dfa870d17d290f376f7f713'for f in files)
 checks['noTemporarySourceFiles']=not list((root/'sources').glob('*.tmp'));exit=load('exit.private.json');checks['ownedProcessNormalExit']=exit['exited']and exit['exitCode']==0;report['status']='PASS'if len(checks)==10 and all(checks.values())else'FAIL'
except Exception as error:report['errorType']=type(error).__name__
a.output.write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n',encoding='utf-8');print(json.dumps(report,ensure_ascii=False));raise SystemExit(0 if report['status']=='PASS'else 1)

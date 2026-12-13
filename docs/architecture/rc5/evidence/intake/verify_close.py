"""Read isolated normal window planning close evidence; never infer empty checks pass."""
import argparse,hashlib,json,sqlite3
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--case',required=True,type=Path);p.add_argument('--output',required=True,type=Path);p.add_argument('--mode',choices=['immediate','locked'],required=True);p.add_argument('--package',type=Path,default=Path(__file__).resolve().parents[1]/'package.json');a=p.parse_args();root=a.case.resolve()
if a.output.exists():raise FileExistsError('Never overwrite previous evidence')
def load(name):return json.loads((root/name).read_text(encoding='utf-8-sig'))
report={'status':'BLOCKED','scope':'Ordinary final executable, private non-input desktop, newly created synthetic planning project. UI commands and owned-window native queue only; no product/test writes or real user data.','checks':{}}
try:
 checks=report['checks'];stages=load('RESULTS.private.json');report['stages']=[{'stage':r['stage'],'status':r['status']}for r in stages];checks['fourNormalUiStages']=len(stages)==4 and all(r['status']=='PASS'for r in stages)
 launch=load('launch.private.json');first=load('first-launch.private.json');report['exeSha256']=launch['sha256'].lower();report['productVersion']=launch['version'];package=json.loads(a.package.read_text(encoding='utf-8-sig'));report['packageSourceCommit']=package['sourceCommit'];checks['sameActualFinalBinary']=first['sha256']==launch['sha256']and report['exeSha256']==package['binarySha256']['KitaoPhotoSelector.exe'];checks['versionContainsPackageCommit']=package['sourceCommit']in report['productVersion']
 record=load('locked-preserved.json'if a.mode=='locked'else'immediate-request.json');expected=record['expected'];report['mode']=a.mode
 if a.mode=='locked':checks['blockedSaveRetainedOriginalDraftAndEditableWindow']=all(record.get(k)is True for k in ['closeRefused','continuedEditing','savedBytesUnchanged','draftFileExists'])
 else:checks['queuedCloseBeforeAutosaveDelay']=record['withinAutosaveDelay']and record.get('closeQueuedMs',record.get('closeInvokeReturnedMs',1e9))<450;report['immediateTiming']=record
 reopened=load('reopened-content.json');checks['normalReopenUiAndSavedValue']=reopened['uiValueMatches']and reopened['savedValueMatches']and reopened['expected']==expected
 plans=list((root/'runtime/Data/ProjectPlanning').glob('*.planning.json'));checks['onePlanningDocument']=len(plans)==1
 if len(plans)==1:
  plan=json.loads(plans[0].read_text(encoding='utf-8-sig'));checks['exactBodyPersisted']=plan['Document']['CustomBody']==expected;checks['draftClearedAfterSuccessfulRetry']=not Path(str(plans[0])+'.draft').exists()
 with sqlite3.connect((root/'runtime/Data/pixel-tart.db').as_uri()+'?mode=ro',uri=True)as con:
  checks['singleSyntheticProject']=con.execute('select count(*) from Projects').fetchone()[0]==1;checks['databaseIntegrity']=con.execute('pragma integrity_check').fetchone()[0]=='ok'and not con.execute('pragma foreign_key_check').fetchall()
 checks['sourceSyntheticJpegUnchanged']=hashlib.sha256((root/'sources/ARCH_0001.jpg').read_bytes()).hexdigest()=='c6e4eafeabc0993e8a7795e39213b4a6d9626bb95dfa870d17d290f376f7f713'
 exit=load('exit.private.json');checks['normalFinalExit']=exit['exited']and exit['exitCode']==0
 report['status']='PASS'if len(checks)>=10 and all(checks.values())else'FAIL'
except Exception as error:report['errorType']=type(error).__name__
a.output.write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n',encoding='utf-8');print(json.dumps(report,ensure_ascii=False));raise SystemExit(0 if report['status']=='PASS'else 1)

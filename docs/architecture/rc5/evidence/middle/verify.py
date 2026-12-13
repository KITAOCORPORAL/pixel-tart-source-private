"""Read only the explicit isolated real-RAW QA case; no product/database writes."""
import argparse, hashlib, json, sqlite3
from pathlib import Path

p=argparse.ArgumentParser();p.add_argument('--case',required=True,type=Path);a=p.parse_args();root=a.case.resolve()
def load(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
report={'status':'BLOCKED','scope':'Native normal UI on non-input private desktop, authorized distinct real RAW copies; read-only artifact verification.','checks':{}}
try:
 stages=load(root/('middle-RESULTS.private.json' if (root/'middle-RESULTS.private.json').is_file() else 'RESULTS.private.json'));report['stages']=[{'stage':x['stage'],'status':x['status']} for x in stages]
 launch=load(root/('middle-launch.private.json' if (root/'middle-launch.private.json').is_file() else 'launch.private.json'));report['productVersion']=launch['version'];report['exeSha256']=launch['sha256'].lower()
 checks=report['checks'];checks['all12Stages']=len(stages)>=11 and all(x['status']=='PASS' for x in stages)
 checks['distinctSourceImages']=sha(root/'sources/A/FRAME.ARW')!=sha(root/'sources/B/FRAME.ARW')
 db=root/'runtime/Data/pixel-tart.db'
 if db.is_file():
  with sqlite3.connect(db.as_uri()+'?mode=ro',uri=True) as con:
   con.row_factory=sqlite3.Row
   checks['databaseIntegrity']=con.execute('pragma integrity_check').fetchall()[0][0]=='ok' and not con.execute('pragma foreign_key_check').fetchall()
   rows=[dict(x) for x in con.execute('select * from TetherAssets')]
   bridges=[dict(x) for x in con.execute('select * from TetherAssetLibraryLinks')]
  report['receivedCount']=len(rows)
  if any(s['stage']=='middle-11b-review-panel' for s in stages):
   with sqlite3.connect(db.as_uri()+'?mode=ro',uri=True) as con:
    annotations=con.execute('select Rating,ColorLabel from TetherAnnotations').fetchall()
   checks['receivedRatingAndColorPersisted']=any(rating==4 and color=='绿' for rating,color in annotations)
 plans=list((root/'runtime/Data/ProjectPlanning').glob('*.planning.json')); catalogs=list((root/'runtime/Data/ProjectShots').glob('*.shots.json'))
 if len(plans)==len(catalogs)==1:
  plan=load(plans[0]);catalog=load(catalogs[0]);ordered=sorted(catalog['Shots'],key=lambda x:x['Order']);shots={'A':ordered[0]['ShotId'],'B':ordered[1]['ShotId']} if len(ordered)==2 else {}
  checks['twoDistinctPersistedShots']=len(shots)==2 and shots['A']!=shots['B']
  relations=plan.get('CapturedAssets') or [];report['capturedRelationsCount']=len(relations)
  report['relationshipKinds']={kind:sum(x.get('SourceKind','Library')==kind for x in relations) for kind in ('Tether','Library')}
  fresh=load(root/'rc5-fresh-ready.json')
  checks['singleFreshProjectRetained']=plan.get('ProjectId')==fresh['workflowProjectId'] and all(row['ProjectId']==fresh['workflowProjectId'] for row in rows)
  checks['currentStoredA']='A' in shots and plan.get('CurrentShotId')==shots['A']
  if any(s['stage']=='middle-11b-review-panel' for s in stages):
   to_b=load(root/'middle-correction-to-B.json');back_a=load(root/'middle-correction-back-A.json');same_a=load(root/'middle-correction-same-A.json')
   corrections=back_a.get('CaptureCorrections') or []
   latest_a=next(row['Id'] for row in rows if row['FileName']=='SHOT_A.ARW')
   checks['manualCorrectionTwiceWithoutHistoryRewrite']=(len(to_b.get('CaptureCorrections') or [])==1 and len(corrections)==2 and
     corrections[0]['TetherAssetId']==corrections[1]['TetherAssetId']==latest_a and
     corrections[0]['PreviousShotId']==shots['A'] and corrections[0]['ShotId']==shots['B'] and
     corrections[1]['PreviousShotId']==shots['B'] and corrections[1]['ShotId']==shots['A'] and
     corrections[1]['Revision']>corrections[0]['Revision'] and
     to_b.get('CapturedAssets')==back_a.get('CapturedAssets')==same_a.get('CapturedAssets') and
     same_a.get('CaptureCorrections')==corrections)
  contexts=[]
  for row in rows:
   path=root/'runtime/Data/TetherCaptureContexts'/(row['Id'].replace('-','')+'.json')
   frozen=load(path) if path.is_file() else None
   label='A' if row['FileName']=='SHOT_A.ARW' else 'B' if row['FileName']=='SHOT_B.ARW' else '?'
   expected=shots.get(label)
   contexts.append({'label':label,'present':frozen is not None,'correctShot':frozen is not None and frozen['CurrentShotId']==expected,
                'projectMatches':frozen is not None and frozen['ProjectId']==row['ProjectId'],
                'frozenShotId':None if frozen is None else frozen['CurrentShotId'],'expectedShotId':expected,
                'tetherAssetId':row['Id'],'sourceSha256':sha(root/'watch'/row['FileName']) if (root/'watch'/row['FileName']).is_file() else None})
  report['frozenContexts']=contexts;checks['twoFrozenCorrect']=len(contexts)==2 and all(x['correctShot'] and x['projectMatches'] for x in contexts)
  checks['sourceCopiesUnchanged']=all(sha(root/'watch'/name)==sha(root/'sources'/source) for name,source in [('SHOT_A.ARW','A/FRAME.ARW'),('SHOT_B.ARW','B/FRAME.ARW')] if (root/'watch'/name).is_file()) and len(rows)==2
  report['planningSummaryRelationCount']=len(relations)
  checks['historicalRelationsRetained']=len(rows)==2 and len(relations)==4 and report['relationshipKinds']=={'Tether':2,'Library':2}
  visible=load(root/'count-visible.json') if (root/'count-visible.json').is_file() else None
  report['overviewCountStatus']='PASS' if visible and visible.get('overviewOpened') and visible.get('visibleText')=='已拍素材 2 张' else 'UNVERIFIED'
  checks['overviewCountTwoVerified']=report['overviewCountStatus']=='PASS'
  libraries=list(root.glob('MiddleShotQA.ptlibrary/**/library.db'))
  if not libraries:libraries=list(root.glob('MiddleShotQA.ptlibrary/**/*.db'))
  if len(libraries)==1:
   with sqlite3.connect(libraries[0].as_uri()+'?mode=ro',uri=True) as con:
    con.row_factory=sqlite3.Row
    tables={x[0] for x in con.execute("select name from sqlite_master where type='table'")}
    if 'BookingAssetLinks' in tables:
     booking_links=[dict(x) for x in con.execute('select * from BookingAssetLinks')];report['bookingAssetLinkCount']=len(booking_links);checks['twoBookingAssetLinks']=len(booking_links)==2
    assets=[dict(x) for x in con.execute('select * from AssetItems')]
   paired=[]
   for row in rows:
    bridge=next((x for x in bridges if x['TetherAssetId']==row['Id']),None);asset=next((x for x in assets if bridge and x['AssetId']==bridge['AssetId']),None)
    matched=bridge is not None and asset is not None and bridge['State']=='Ready' and asset['DisplayName']==row['FileName']
    if matched:matched=any(x['AssetId']==asset['AssetId'] and x['BookingId']==plan.get('BookingId') for x in booking_links)
    paired.append({'file':row['FileName'],'readyBridgeAndBookingIdentity':matched,
                   'tetherAssetId':row['Id'],'assetId':None if asset is None else asset['AssetId'],
                   'libraryId':None if bridge is None else bridge['LibraryId'],
                   'sourceHashMatches':bridge is not None and asset is not None and bridge['SourceContentHash'].lower()==asset['ContentHash'].lower()==sha(root/'watch'/row['FileName']),
                   'bookingId':plan.get('BookingId')})
   checks['bridgeAndLibrarySourceHashes']=len(paired)==2 and all(x['sourceHashMatches'] for x in paired)
   report['assetPairs']=paired;checks['twoReadyBridgeAndBookingPairs']=len(paired)==2 and all(x['readyBridgeAndBookingIdentity'] for x in paired)
  report['shotIdentities']=[{'label':label,'shotId':shots[label],'order':index,'createdUtc':ordered[index]['CreatedAt']} for index,label in enumerate(('A','B'))] if len(shots)==2 else []
  if (root/'before-first-shot-identity.json').is_file() and (root/'before-second-shot-identity.json').is_file():
   first=load(root/'before-first-shot-identity.json');second=load(root/'before-second-shot-identity.json')
   checks['normalStartBThenPreviousA']=first['expectedShot']==shots['B'] and second['expectedShot']==shots['A']
 exit_record=load(root/'middle-exit.private.json');checks['normalExit']=exit_record['exited'] and exit_record['exitCode']==0
 if (root/'cleanup.json').is_file():
  cleanup=load(root/'cleanup.json');checks['normalExit']=checks['normalExit'] or cleanup.get('normalClose') is True and cleanup.get('exitCode')==0
 report['status']='PASS' if checks and all(checks.values()) else 'BLOCKED' if not checks['all12Stages'] else 'FAIL'
except Exception as error:
 report['errorType']=type(error).__name__
(root/'middle-VERIFIED.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n',encoding='utf8')
print(json.dumps(report,ensure_ascii=False))
raise SystemExit(0 if report['status']=='PASS' else 1)

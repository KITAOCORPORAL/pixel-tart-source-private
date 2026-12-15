"""Check real RAW inputs, sent versions, locked customer state and all full-resolution exports."""
import argparse
import importlib.util
import json
from pathlib import Path
from pixels import digest, difference, display, native, one, output_image, require, texture

old = Path(__file__).resolve().parents[2] / 'company-confirmed-edit-20261208/replay/verify.py'
spec = importlib.util.spec_from_file_location('receipt_checks',old)
receipt_checks = importlib.util.module_from_spec(spec); spec.loader.exec_module(receipt_checks)
read, same_keys = receipt_checks.read, receipt_checks.same_keys


def linear_stack(version):
    require(version['processingVersion'] == 8, 'expected PV8 edit version')
    stack = version['rawDefinition']['localEdits']['stack']
    require(stack['processingVersion'] == 8 and stack['workingSpace'] == 'LinearProPhotoD50V2',
            'expected saved PV8 ProPhoto graph')
    return stack


def exposure(version):
    if version['processingVersion'] != 8:
        return receipt_checks.exposure(version)
    node = one((n for n in linear_stack(version)['nodes'] if n['enabled'] and n['type'] == 7), 'PV8 BasicTone')
    return node['numericParameters']['exposure']


def require_same_frame_shape(observed, expected, label):
    # Compare at the smaller image's scale. Independent preview resamplers round to whole pixels.
    small, large = sorted((observed, expected), key=max)
    scale = max(small) / max(large)
    require(all(abs(a - b * scale) <= 1 for a,b in zip(small,large,strict=True)),
            label+' orientation or aspect ratio changed')


def verify(case):
    base=read(case/'before-send.json');workflow=base['workflowProjectId'];report={}
    paths={k:case/'sources'/k/'FRAME.ARW' for k in 'AB'}
    def target(doc,k): return one((t for t in doc['targets'] if Path(t['path'])==paths[k]),'photo '+k)
    def current(t): return one((v for v in t['editVersions'] if v['id']==t['activeEditVersionId']), 'active version')
    identity={k:target(base,k) for k in 'AB'}; hashes={k:digest(p) for k,p in paths.items()}
    require(len(set(hashes.values()))==2 and all(identity[k]['sourceHash'].lower()==hashes[k] for k in 'AB'),'two independent real same-name RAW sources')
    approved=current(identity['B']); require(exposure(approved)==1.25,'published exposure')
    after=read(case/'after-main-change.json'); main=current(target(after,'B'))
    require(main['mainExplicit'] and main['isMain'] and main['id']!=approved['id'] and exposure(main)==-1.5,'photographer alternate dark main')
    pv8=(case/'pv8-created.json').is_file()
    if pv8:
        created=current(target(read(case/'pv8-created.json'),'B'))
        require(created['id']==approved['id'] and linear_stack(created)==linear_stack(approved),
                'publication did not retain the PV8 edit created via the color-management dialog')
        linear_stack(main)
    ws=read(case/'runtime/OnlineSelection/workspace.json');album=one(ws['Projects'],'album')['Id'];locked=one(ws['FinalResults'],'confirmed selection'); browser=read(case/'browser.json'); remote=read(case/'service-state/Data/selection-v1.json')[album]
    require(locked['IsLocked'] and remote['locked'] and locked['Revision']==remote['confirmedRevision'] and locked['SelectionVersion']==remote['version'] and locked['SelectionProjectId']==album,'confirmed revision not locked')
    archive=read(one((case/'archive').rglob('*.json'),'archived selection'))
    ids={k:browser[k+'ImageId'] for k in 'AB'}
    require(ids['A']!=ids['B'] and browser['selectedImageIds']==[ids['B']] and browser['productUIConfirmation'] and browser['locked'],'desktop customer checked exactly B')
    photos={}; controls={}; versions={}; fingerprint={}
    for k in 'AB':
        row=one((a for a in ws['Assets'] if a['Id']==ids[k]),'published online asset'); t=identity[k]; prepared=Path(row['LocalSourcePath']);side=Path(str(prepared)+'.kitao-export.json'); pre=read(side); version=same_keys(pre['SelectionVersion']);versions[k]=version
        require(row['ProjectId']==album and pre['StudioTargetId']==t['id'] and pre['EditVersionId']==t['activeEditVersionId']==version['id'] and pre['AssetId']==t['assetId'] and pre['LibraryId']==t['libraryId'] and pre['SourceHash'].lower()==hashes[k] and pre['SelectionWorkflowProjectId']==workflow and digest(prepared)==pre['OutputHash'].lower(),'prepared identity '+k)
        fingerprint[k]=receipt_checks.sent_fingerprint(side)
        for r in (locked,archive):require(one((i for i in r['Items'] if i['ImageId']==ids[k]),'customer result')['Selected']==(k=='B'),'wrong customer lock')
        require(remote['assets'][ids[k]]['selected']==(k=='B'),'wrong server selection')
        proxy=case/'service-state/Objects'/album.replace('-','')/ids[k].replace('-','')/'preview.jpg'; shown=one((v for v in browser['images'] if v['imageId']==ids[k]),'shown browser image');require(digest(proxy)==shown['encodedSHA256'],'browser preview and archived bytes differ')
        other='A' if k=='B' else 'B'; require(shown['maeTo'+k] < .25*shown['maeTo'+other],k+' display colors differ from approved render')
        control=prepared if k=='A' else output_image(case/'approved-control');controls[k]=display(control,1600)
        native_control=native(control);native_prepared=native(prepared)
        if k=='B' and native_control['format']==native_prepared['format']:
            require(native_prepared==native_control,'prepared master differs from same-recipe control '+k)
        reference=display(case/'reference'/(k+'-decoded.png')); other=display(case/'reference'/(('A' if k=='B' else 'B')+'-decoded.png'))
        # Independent RAW decoders can expose different active margins. The scene check below
        # covers content; the proxy must retain its own prepared render's aspect and orientation.
        require_same_frame_shape(shown['size'], controls[k].size, k+' displayed browser proxy')
        geometry=texture(controls[k],reference);cross=texture(controls[k],other)
        require(geometry>0.4 and geometry>cross+0.12,'source scene identity unknown '+k)
        photos[k]={'sourceSHA256':hashes[k],'targetId':t['id'],'assetId':t['assetId'],'libraryId':t['libraryId'],'publishedVersionId':version['id'],'onlineImageId':ids[k],'rating':t['sessionRating'],'selected':k=='B','prepared':native_prepared,'rawSceneCorrelation':geometry,'otherSceneCorrelation':cross,'browser':shown}
    for f in ('after-confirm.json','after-main-change.json','reopen-state.json'):
        d=read(case/f);b=target(d,'B'); require(d['workflowProjectId']==workflow and d['confirmedCustomerAlbumId']==album and d['confirmedCustomerTargetIds']==[b['id']] and not target(d,'A').get('confirmedCustomerVersion') and b['confirmedCustomerVersion']['version']==versions['B'],f+' frozen version mismatch')
        if f!='after-confirm.json': require(current(b)['id']==main['id'] and exposure(current(b))==-1.5,f+' main was replaced')
    outs={};pids=set()
    phases=[('approved-control','B',approved),('first','B',approved),('second','B',approved),('current-main','B',main),('reopen-main','B',main)]
    manual=(case/'manual-final.json').is_file()
    if manual:
        d=read(case/'manual-final.json'); active=target(d,'B')
        require(d['activeTargetId']==active['id'] and current(active)['id']==main['id'] and target(d,'A')['selected'] and not active['selected'] and active['confirmedCustomerVersion']['version']==versions['B'] and d['confirmedCustomerTargetIds']==[active['id']],'manual A, current B and frozen B must be independent')
        phases += [('a-control','A',current(identity['A'])),('manual-customer','B',approved)]
    for phase,k,v in phases:
        folder=case/phase;image=output_image(folder);side=Path(str(image)+'.kitao-export.json'); t=identity[k];r=read(side); task=read(one(folder.rglob('task.json'),phase+' task'))
        require(set(p for p in folder.iterdir() if p.is_file())=={image,side} and task==r and r['CompletionState']=='Completed' and r['OutputHash'].lower()==digest(image) and r['SourceHash'].lower()==hashes[k] and r['EditVersionId']==v['id'] and r['AssetId']==t['assetId'] and r['LibraryId']==t['libraryId'],phase+' wrong finished output or photo/version')
        pixels=native(image);recipe=r['RecipeSnapshot'];require(recipe['BitDepth']==pixels['bitDepth'] and [recipe['Width'],recipe['Height']]==pixels['size'],phase+' wrong reported geometry')
        if pv8 and k=='B':
            require(r['ProcessingVersion']==8 and same_keys(recipe['RawDefinition'])==v['rawDefinition'],phase+' wrong PV8 export recipe')
        if phase in ('first','second','manual-customer'):require(r['StudioTargetId']==t['id'] and recipe['AdjustmentFingerprint'].lower()==fingerprint[k],phase+' frozen fingerprint')
        outs[phase]=dict(pixels=pixels,taskId=r['ManagedTaskId'],outputSHA256=digest(image),assetId=r['AssetId'],targetId=t['id'],sourceSHA256=hashes[k],versionId=r['EditVersionId']);pids.add(r['ManagedTaskId'])
    require(len(pids)==len(phases) and outs['first']['pixels']==outs['second']['pixels']==outs['approved-control']['pixels'] and outs['current-main']['pixels']==outs['reopen-main']['pixels'] and outs['current-main']['pixels']!=outs['first']['pixels'],'full-precision final RAW pixels mismatch')
    if manual:
        require(outs['a-control']['pixels']==photos['A']['prepared'] and outs['manual-customer']['pixels']==outs['approved-control']['pixels'],'manual A / frozen B full-precision pair')
    dark=display(output_image(case/'current-main'),1600);delta=difference(controls['B'],dark);require(delta>5,'bright and dark photos are not measurably distinct')
    for phase in ('first','reopen'):
        u=read(case/(phase+'-after.json'));require([c['confirmed'] for c in u['cards']]==[Path(t['path'])==paths['B'] for t in base['targets']] and str(paths['B']).casefold() in u['detail'].casefold() and approved['name'] in u['detail'] and '+1.25 EV' in u['detail'],'visible frozen version details '+phase)
    recovery=(case/'continue-confirmed-launch.json').exists()
    guards={}
    for p in ['fresh','grade']+(['continue-confirmed'] if recovery else [])+['reopen']+(['manual-tail'] if manual else []):
        end=read(case/(p+'-exit.json'));start=read(case/(p+'-launch.json'))
        require(start['Id']==end['Id'] and not end['stop'] and max(end['peakPrivateBytes'],end['osPeakWorkingSetBytes'])<=2*1024**3,p+' window guard')
        if p!='grade' or not recovery: require(end['ExitCode']==0,p+' incomplete product window')
        guards[p]={'normalExit':end['ExitCode']==0,'exitCode':end['ExitCode'],'pid':end['Id'],'stop':end['stop'],'peakPrivateBytes':end['peakPrivateBytes'],'osPeakWorkingSetBytes':end['osPeakWorkingSetBytes'],'samples':end['samples']}
    require(len({s['pid'] for s in guards.values()})==len(guards),'reopen must use a fresh process')
    return dict(workflowProjectId=workflow,albumId=album,selectionVersion=remote['version'],confirmedRevision=remote['confirmedRevision'],realPhone=False,manualSelectionControlsVerified=manual,continuedOriginalLockedSession=recovery,guards=guards,browser=browser['browser'],photos=photos,approvedVersionId=approved['id'],approvedEV=1.25,currentMainVersionId=main['id'],mainEV=-1.5,brightDarkDisplayDifference=delta,outputs=outs,processingVersion=approved['processingVersion'],workingSpace=linear_stack(approved)['workingSpace'] if pv8 else None)


if __name__=='__main__':
    a=argparse.ArgumentParser(description=__doc__);a.add_argument('case',type=Path);a.add_argument('output',type=Path);args=a.parse_args();result=verify(args.case.resolve(strict=True));args.output.write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf8');print('Verified original RAW identities, confirmed snapshot, and native-precision ordinary outputs.')

import argparse
import hashlib
import json
from pathlib import Path
import re


def load(p):
    return json.loads(p.read_bytes())


def digest(p):
    with p.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def require(value, message):
    if not value:
        raise ValueError(message)


def verify(case, manifest, complete):
    version = load(manifest)
    early = load(case/'rc5-fresh-ready.json')
    saved = load(case/'rc6-intake.ptstudio.json')
    middle = load(case/'middle-VERIFIED.json')
    formal = load(case/'FORMAL.json')
    history = load(case/'HISTORY_CHAIN.json')
    delivery = load(case/'DELIVERY.json')
    require(formal['status']==middle['status']==history['status']=='PASS', 'A required stage failed')
    require(formal['sourceCommit']==version['sourceCommit'] and formal['binarySha256']==version['binarySha256'], 'Wrong product')
    project = early['workflowProjectId']
    require(all(x['workflowProjectId']==project for x in (saved,formal,history,delivery)), 'Wrong project')
    require(len(saved['targets'])==(2 if complete else 1), 'Wrong number of captures')
    captures = []
    for role in ('A','B') if complete else ('A',):
        path = (case/'watch'/('SHOT_'+role+'.ARW')).resolve(strict=True)
        target, = [t for t in saved['targets'] if Path(t['path']).resolve(strict=True)==path]
        pair, = [a for a in middle['assetPairs'] if a['file']==path.name]
        frozen, = [f for f in middle['frozenContexts'] if f['label']==role]
        require(pair['readyBridgeAndBookingIdentity'] and pair['sourceHashMatches'] and frozen['correctShot'], 'Invalid capture relation')
        require(pair['tetherAssetId']==frozen['tetherAssetId'] and pair['libraryId']==target['libraryId'] and pair['assetId']==target['assetId'], 'Wrong asset')
        require(digest(path)==digest(case/'sources'/role/'FRAME.ARW')==target['sourceHash'].lower()==frozen['sourceSha256'].lower()==formal['sourceHashes'][role], 'Source change')
        if complete:
            photo=delivery['photos'][role]
            require((target['id'],target['libraryId'],target['assetId']) == (photo['targetId'],photo['libraryId'],photo['assetId']), 'Different studio target at delivery')
            for checkpoint in ['before-send','after-confirm','after-main-change','reopen-state','project.ptstudio']:
                current=load(case/(checkpoint+'.json'))
                row,=[r for r in current['targets'] if r['id']==target['id']]
                require(current['workflowProjectId']==project and Path(row['path']).resolve()==path and all(row[k]==target[k] for k in ('assetId','libraryId','sourceHash')), 'Lost identity at '+checkpoint)
        captures.append(dict(role=role, file=path.name, studioTargetId=target['id'],tetherAssetId=pair['tetherAssetId'], libraryId=pair['libraryId'],assetId=pair['assetId'], sourceSHA256=digest(path)))
    keys=['FORMAL','DELIVERY','MEASUREMENT','HISTORY_CHAIN','middle-VERIFIED']
    result={name:load(case/(name+'.json')) for name in keys}
    result['intake']={'status':'PASS','usedSameStudioTargetsThroughDelivery':complete,'workflowProjectId':project,'sourceCommit':version['sourceCommit'],'captures':captures,'originalScreenshots':{f.name:digest(f) for f in sorted(case.glob('rc6-*.png'))},'receipts':{k:digest(case/(k+'.json')) for k in keys}}
    return result


if __name__=='__main__':
    parser=argparse.ArgumentParser(description='Check the complete join of capture, studio, customer and delivery identities.')
    parser.add_argument('case',type=Path);parser.add_argument('manifest',type=Path);parser.add_argument('output',type=Path)
    parser.add_argument('--separate-control',action='store_true',help='First package only. The delivery control used indexed A/B instead of captured A/B.')
    args=parser.parse_args(); result=verify(args.case,args.manifest,not args.separate_control)
    encoded=json.dumps(result,ensure_ascii=False,indent=2)+'\n'
    require(not re.search(r'[a-zA-Z]:[\\/]|/home/|https?://|password|token|Bearer\s|api[_-]?key',encoded,re.I), 'Private receipt data')
    with args.output.open('x',encoding='utf-8',newline='\n') as stream:
        stream.write(encoded)
    print('PASS',len(result['intake']['captures']),'captures,',len(result['DELIVERY']['outputs']),'verified outputs')

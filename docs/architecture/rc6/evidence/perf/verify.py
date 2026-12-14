"""Check both package identities and all counted outputs. Input files remain local."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import statistics


def require(value, message):
    if not value:
        raise ValueError(message)


def load(p):
    return json.loads(p.read_bytes())


def verify(root):
    ev=Path(__file__).resolve().parents[1]
    result={}
    for tag, package in [('baseline',ev.parents[1]/'rc5/evidence/package.json'), ('candidate',ev/'package.json')]:
        data=result[tag]={}
        manifest=load(package)
        images=manifest['binarySha256']
        data['sourceCommit']=manifest['sourceCommit']
        for name, path in [('single','single/'+tag),('index','index/'+tag),('paired','paired/'+tag),('sync','sync/'+tag),('thumbnails','thumbnails' if tag=='candidate' else 'paired/thumbnails'),('export','real/'+tag+'-export'),('proxy','real/'+tag+'-proxy')]:
            record=load(root/path/'RESULT.json')
            data[name]=record
            if name=='thumbnails':
                for r in record['rows']:
                    require(r['productAssemblySha256'].lower()==images['PixelTart.Modules.AssetLibrary.dll'].lower(),'Wrong thumbnail provider')
                    require(r['actualJpegDecodes']==r['size'] and r['memoryReferenceHits']==r['warmRequests']==100 and r['cancelObserved'], 'Incomplete thumbnail checks')
            else:
                require(record['coreSha256'].lower()==images['RAWSelectionAssistant.Core.dll'].lower(), 'Unexpected core '+tag+' '+name)
            if 'privatePeakBytes' in record:
                require(0<record['privatePeakBytes']<=2*1024**3, 'Memory budget '+tag+' '+name)
            if name in ('single','index','paired','sync','thumbnails'):
                require({r['size'] for r in record['rows']}=={100,500,1000,5000},'Missing size '+name)
        require(data['sync']['desktopSha256'].lower()==images['KitaoPhotoSelector.dll'].lower(), 'Unexpected desktop')
        require(all(r['selectionCount']==r['size'] and r['verifiedReopens']==10 for r in data['single']['rows']), 'Missing reopen')
        require(len(data['index']['rows'])==16 and all(r['metadataCalls']==(r['size'] if tag=='baseline' or r['pass']==1 else 0) and r['reopened']==r['size'] for r in data['index']['rows']), 'Unexpected metadata calls or count')
        for study in ('export','proxy'):
            cancel=data[study]['cancellation']
            require(cancel['cancelled'] and not cancel['committedOutputAfterCancel'] and cancel['remainingTmpFiles']==0,'Invalid cancellation')
        require(data['export']['cancellation']['retryRepeatAndBatchBytesEqual'], 'Export did not reproduce')
    def fingerprint(data):
        exports=[(fmt['format'],r['label'],r['copy'],r['width'],r['height'],r['bits'],r['pixelSha256'],r['fileSha256']) for fmt in data['export']['formats'] for r in fmt['outputs']]
        proxies=[(r['sourceSha256'],r['kind'],r['output']) for r in data['proxy']['rows']]
        require(len(exports)==12 and len(proxies)==8, 'Wrong batch size')
        return exports,proxies
    a,b=map(fingerprint,(result['baseline'],result['candidate']))
    require(a==b,'File, pixel, metadata or proxy differences')
    result['equality']={'exports':len(a[0]),'proxies':len(a[1]),'exact':True}
    copies=load(root/'copy/RESULT.json');result['copy']=copies
    require(copies['failed']==0 and len(copies['samples'])==14 and all(i['passed'] and i['afterProcessExit']=='Completed' for i in copies['samples']), 'Copy receipt failure')
    for tag in ('rc5','rc6'):
        samples=[i['result'] for i in copies['samples'] if i['result']['label']==tag]
        require(len(samples)==7 and all(i['verifiedPairs']==i['distinctStreams']==i['completed']==30 and i['contentVerified'] for i in samples), 'Missing verified copies')
        print(tag, 'copy median ms',statistics.median(i['elapsedMs'] for i in samples))
    return result


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('root',type=Path);p.add_argument('output',type=Path);args=p.parse_args()
    result=verify(args.root)
    text=json.dumps(result,ensure_ascii=False,indent=2)+'\n'
    require(not re.search(r'[a-zA-Z]:[\\/]|/home/|https?://|password|token|Bearer\s|api[_-]?key',text,re.I),'Private data in result')
    with args.output.open('x',encoding='utf-8',newline='\n') as stream:
        stream.write(text)
    print('PASS',result['equality'])

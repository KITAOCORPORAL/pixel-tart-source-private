"""Check actual visibility and hash entire WPF pixel buffers, independently of viewport layout."""
from pathlib import Path
import hashlib, json, sys


def load(p):
    return json.loads(p.read_bytes())


def digest(p):
    with p.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()


def require(value, explanation):
    if not value:
        raise ValueError(explanation)


def verify(case, replay, package):
    formal, run, end = [load(p) for p in (case/'FORMAL.json', replay/'modes-launch.json', replay/'modes-exit.json')]
    require(formal['status']=='PASS' and formal['binarySha256']==package['binarySha256'] and
            formal['sourceCommit']==package['sourceCommit'] and run['version']==formal['version'], 'Package mismatch')
    require(run['Id']==end['Id'] and run['resume'] and end['ExitCode']==0 and end['samples']>0 and not end['stop'], 'Invalid run or exit')
    before, after = [load(p/'project.ptstudio.json') for p in (case, replay)]
    require(before['workflowProjectId']==formal['workflowProjectId'] and len(before['targets'])==2, 'Expected delivered project')
    a, b = [v.pop('layout') for v in (before,after)]
    require(before==after, 'Non-layout data changed')
    changed = sorted(k for k in set(a)|set(b) if a.get(k)!=b.get(k))
    require(set(changed)<={'darkroom','r54GraphCollapsed'}, 'Unexpected other layout changes')
    image = case/'watch/SHOT_B.ARW'
    expected, = [t for t in before['targets'] if t['id']==before['activeTargetId']]
    require(Path(expected['path']).resolve()==image.resolve() and digest(image)==formal['sourceHashes']['B']==expected['sourceHash'].lower(), 'Unexpected B source')
    frames=[]
    for tag, pro, expanded in [('simple',False,False),('professional',True,True),('toggle',True,False),('restore',True,True),('return',False,False)]:
        name='rc6-'+tag
        shot = load(replay/(name+'.private.json'))
        require((pro, expanded, True)==(shot['pro'],shot['expanded'],shot['strip']), 'Wrong visible controls')
        require(Path(shot['targetPath']).resolve()==image.resolve() and shot['originalSize']==shot['matchedSize']==[1600,1067], 'Wrong rendered target')
        require(all(len(shot[k])==64 for k in ('originalHash','matchedHash')) and shot['originalHash']!=shot['matchedHash'], 'Expected two distinct full bitmap hashes')
        frames.append(dict(tag=tag, screenshot=digest(replay/(name+'.png')), **{k:shot[k] for k in ('pro','expanded','strip','originalSize','matchedSize','originalHash','matchedHash','width','height')}))
    require(len({(v['originalHash'],v['matchedHash']) for v in frames})==1, 'A complete display bitmap changed')
    require(frames[0]['height']==frames[4]['height']>frames[2]['height']>frames[1]['height']==frames[3]['height'], 'Unexpected viewport height')
    return dict(status='PASS', sourceCommit=package['sourceCommit'], project=before['workflowProjectId'], target=expected['id'],
                originalProjectNonLayoutEqual=True, changedLayoutKeys=changed, frames=frames,
                exit={k:v for k,v in end.items() if k!='Id'},
                scope='Isolated ordinary EXE, resumed delivered linear recipe. QA reads full source/edited WPF bitmaps after actual layout. No latency measurement or monitor scanout.')


if __name__=='__main__':
    case, replay, manifest, output = map(Path,sys.argv[1:])
    result=verify(case,replay,load(manifest))
    with output.open('x',encoding='utf-8',newline='\n') as f:
        json.dump(result,f,ensure_ascii=False,indent=2)
        f.write('\n')
    print('PASS',len(result['frames']),'views, unchanged complete bitmap hashes and non-layout project data')

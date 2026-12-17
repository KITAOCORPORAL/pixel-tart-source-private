"""Read complete source-bound RC83 TRX only. RC82 baseline remains six projects + separate Service4.
Equal display-name rows are paired as multisets, equal outcomes first. No tests are run.
"""
from __future__ import annotations
import argparse,collections,csv,importlib.util,json,re,sys,xml.etree.ElementTree as ET
from pathlib import Path
sys.dont_write_bytecode=True
ARCH=Path(__file__).resolve().parents[3]
spec=importlib.util.spec_from_file_location('stats83',ARCH/'rc6/evidence/tests/summarize.py')
stats=importlib.util.module_from_spec(spec);spec.loader.exec_module(stats)
BASE_SOURCE='6b5c42c532e333beef0a3a280a065aa8d8a6ef47'
BASE_COUNTS={'total':4253,'Passed':4064,'Failed':88,'NotExecuted':101}
SERVICE='PixelTart.SelectionApi.Tests'

def read_json(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def safe_relative(root,path):
    p=(root/Path(path.replace('\\','/'))).resolve()
    if not p.is_relative_to(root.resolve()) or p.is_symlink():raise ValueError('Receipt path escapes source-bound root')
    return p

def guard(path,run):
    g=read_json(path)
    if g['limitBytes']!=2**31 or g['samples']<=0:raise ValueError('Missing/invalid original 2GiB guard')
    if g['exitCode']!=run['exitCode']:raise ValueError('Guard/run exit differs')
    # Preserve stops and failures in results; never count a stopped incomplete run as success.
    return {k:g.get(k) for k in ('limitBytes','samples','stopped','reason','exitCode','seconds','privatePeakBytes','workingSetPeakBytes','observedOwnedProcesses','scope')}

def current(root,source):
    receipt,rows,missing,projects=stats.parse(root,False)
    if receipt['sourceCommit']!=source or missing or not rows:raise ValueError('Frozen source or complete six-project suite differs')
    if set(receipt.get('projects',[]))!=set(stats.legacy.PROJECTS):raise ValueError('Candidate project set differs')
    images=receipt.get('binaryImages',[])
    if not images:raise ValueError('No compiled-image binding')
    for binary in images:
        if stats.sha(safe_relative(root,binary['path']))!=binary['sha256']:raise ValueError('Compiled image changed')
    for project in stats.legacy.PROJECTS:
        if not any(Path(b['path'].replace('\\','/')).name==project+'.dll' for b in images):raise ValueError('Missing test assembly binding')
    gs=[]
    for project in stats.legacy.PROJECTS:
        folder=root/'full'/project;run=read_json(folder/'run.json')
        g=guard(folder/'guard.json',run);gs.append(dict(project=project,**g))
        expected=1 if any(x['project']==project and x['outcome']=='Failed' for x in rows) else 0
        if not g['stopped'] and run['exitCode']!=expected:raise ValueError('Run exit does not match preserved TRX verdict')
    return receipt,rows,projects,gs

def service(path,source):
    run=read_json(path.with_name('run.json'))
    if run['sourceCommit']!=source or run.get('filter','') or run['project']!=SERVICE:raise ValueError('Service source/project/filter differs')
    tree=ET.parse(path);definitions={}
    for n in tree.findall('.//{*}UnitTest'):
        method=n.find('{*}TestMethod')
        if method is not None:definitions[n.get('id')]=method.attrib
    rows=[]
    for n in tree.findall('.//{*}UnitTestResult'):
        d=definitions.get(n.get('testId'))
        if not d or n.get('outcome') not in stats.legacy.OUTCOMES:raise ValueError('Invalid service row')
        category,reason=stats.legacy.classify(n.get('outcome'),n.findtext('.//{*}Message',''),SERVICE,'service')
        rows.append(dict(run='service',project=SERVICE,**{'class':d['className']},method=d['name'],row_name=stats.public(n.get('testName','')),outcome=n.get('outcome'),category=category,reason=reason,source='service/run.trx'))
    counts=stats.legacy.counts(rows);c=tree.find('.//{*}ResultSummary/{*}Counters')
    for key,value in [('total',counts['total']),('passed',counts['Passed']),('failed',counts['Failed']),('executed',counts['Passed']+counts['Failed'])]:
        if c is None or int(c.get(key,'-1'))!=value:raise ValueError('Service TRX counter differs')
    if any(int(c.get(k,'0')) for k in ('error','timeout','aborted','inProgress','pending')) or not rows:raise ValueError('Incomplete service TRX')
    g=guard(path.with_name('guard.json'),run)
    if not g['stopped'] and run['exitCode']!=(1 if counts['Failed'] else 0):raise ValueError('Service exit/TRX differs')
    return rows,dict(sourceCommit=source,source='service/run.trx',trxSha256=stats.sha(path),runReceiptSha256=stats.sha(path.with_name('run.json')),counts=counts,guard=g,sourceBinding='run.json frozen source/filter/project plus TRX and guard; service test binary is not independently listed in the six-project candidate receipt')

def tsv(path):
    with path.open(encoding='utf-8-sig',newline='') as f:return list(stats.normalized(csv.DictReader(f,delimiter='\t')))

def baseline(folder):
    result=read_json(folder/'results.json');rows=tsv(folder/'candidate.tsv')
    if result['sourceCommit']!=BASE_SOURCE or stats.legacy.counts(rows)!=BASE_COUNTS or result['rc82']!=BASE_COUNTS:raise ValueError('Expected frozen RC82 fifth six-project baseline')
    if result['serviceSeparate']['counts']!={'total':4,'Passed':4,'Failed':0,'NotExecuted':0}:raise ValueError('Expected separate RC82 Service4')
    if len(result['guards'])!=6 or any(g['limitBytes']!=2**31 or g['samples']<=0 or g['stopped'] for g in result['guards']):raise ValueError('Baseline original guard evidence invalid')
    return rows,result

def main():
    ap=argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--root',required=True,type=Path,help='six-project tests root containing candidate.json/full/build')
    ap.add_argument('--source',required=True);ap.add_argument('--service',required=True,type=Path)
    ap.add_argument('--baseline',required=True,type=Path,help='RC82 6b5c42c5 public TSV/results directory')
    ap.add_argument('--output',required=True,type=Path);ap.add_argument('--previous',type=Path,help='optional prior RC83 public candidate.tsv/results.json directory')
    a=ap.parse_args()
    if not re.fullmatch('[0-9a-f]{40}',a.source):raise ValueError('Full frozen source SHA required')
    if a.output.exists():raise FileExistsError('Fresh public output required; preserve first attempt')
    old,oldresult=baseline(a.baseline);receipt,rows,projects,guards=current(a.root,a.source);sr,se=service(a.service,a.source)
    delta=stats.compare(old,rows,'RC82-fifth->RC83');counts=stats.legacy.counts(rows)
    changes=[r for r in delta if r['before']!=r['after']]
    result=dict(sourceCommit=a.source,baselineSourceCommit=BASE_SOURCE,configuration='ordinary Release six projects, no filter; service kept separate',
        rc82=BASE_COUNTS,rc83=counts,projects=projects,transition=dict(sorted(collections.Counter(r['before']+'->'+r['after'] for r in delta).items())),
        failureCategories=dict(collections.Counter(r['category'] for r in rows if r['outcome']=='Failed')),
        failureCategoriesByProject={p:dict(collections.Counter(r['category'] for r in rows if r['outcome']=='Failed' and r['project']==p)) for p in stats.legacy.PROJECTS},
        missingOldOccurrences=sum(r['after']=='Absent' for r in delta),addedOccurrences=sum(r['before']=='Absent' for r in delta),
        newFailureOccurrences=sum(r['after']=='Failed' and r['before']!='Failed' for r in delta),fixedFailureOccurrences=sum(r['before']=='Failed' and r['after']=='Passed' for r in delta),
        baselineTsvSha256=stats.sha(a.baseline/'candidate.tsv'),baselineResultsSha256=stats.sha(a.baseline/'results.json'),candidateReceiptSha256=stats.sha(a.root/'candidate.json'),
        binaryImages=[dict(path=b['path'].replace('\\','/'),sha256=b['sha256']) for b in receipt['binaryImages']],guards=guards,
        serviceBaseline=oldresult['serviceSeparate'],serviceSeparate=se,
        combinedConvenienceCounts={k:counts[k]+se['counts'][k] for k in counts},
        status='FAIL' if counts['Failed'] or se['counts']['Failed'] or any(g['stopped'] for g in guards+[se['guard']]) else 'PARTIAL' if counts['NotExecuted'] or se['counts']['NotExecuted'] else 'PASS',
        limitations=['Six-project score and separate Service4 remain explicit; combined counts are convenience only.','Same-name occurrences paired as multisets, equal outcomes first; no rows deduplicated.','Original full-suite failures are not replaced with independent supplemental passes.','Categories label first error text, not proven product root cause.','DPI contracts do not prove physical display acceptance.','No paths, raw exception text, machine/user names or local database contents are exported.'])
    previous_delta=None
    if a.previous:
        pr=read_json(a.previous/'results.json');previous=tsv(a.previous/'candidate.tsv')
        if not re.fullmatch('[0-9a-f]{40}',pr['sourceCommit']) or stats.legacy.counts(previous)!=pr['rc83']:raise ValueError('Prior RC83 TSV/source count differs')
        previous_delta=stats.compare(previous,rows,'prior-RC83->current-RC83');result['previous']=dict(sourceCommit=pr['sourceCommit'],counts=pr['rc83'],candidateTsvSha256=stats.sha(a.previous/'candidate.tsv'),transition=dict(sorted(collections.Counter(r['before']+'->'+r['after'] for r in previous_delta).items())))
    a.output.mkdir(parents=True,exist_ok=False)
    for name,selected in [('candidate.tsv',rows),('failed.tsv',[r for r in rows if r['outcome']=='Failed']),('not-run.tsv',[r for r in rows if r['outcome']=='NotExecuted']),('service.tsv',sr)]:stats.write_tsv(a.output/name,stats.FIELDS,selected)
    fields=list(delta[0])
    for name,selected in [('rc82-to-rc83.tsv',delta),('changes.tsv',changes),('old-failures.tsv',[r for r in delta if r['before']=='Failed']),('new-failures.tsv',[r for r in delta if r['after']=='Failed' and r['before']!='Failed'])]:stats.write_tsv(a.output/name,fields,selected)
    if previous_delta:
        stats.write_tsv(a.output/'previous-to-current.tsv',list(previous_delta[0]),previous_delta)
        stats.write_tsv(a.output/'previous-changes.tsv',list(previous_delta[0]),[r for r in previous_delta if r['before']!=r['after']])
    result['candidateTsvSha256']=stats.sha(a.output/'candidate.tsv')
    (a.output/'results.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({k:result[k] for k in ('sourceCommit','status','rc82','rc83','combinedConvenienceCounts','transition','newFailureOccurrences','fixedFailureOccurrences')},ensure_ascii=False))
if __name__=='__main__':main()

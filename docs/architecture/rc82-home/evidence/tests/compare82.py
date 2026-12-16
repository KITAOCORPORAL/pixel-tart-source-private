"""Read source-bound six-project TRX and compare every occurrence with the frozen RC8 run.
No test execution. Do not combine supplementary or service rows with the six-project score.
"""
import argparse,collections,importlib.util,json,re,sys,xml.etree.ElementTree as ET
from pathlib import Path
sys.dont_write_bytecode=True
BASE=Path(__file__).resolve().parents[3]
spec=importlib.util.spec_from_file_location('stats82',BASE/'rc6/evidence/tests/summarize.py')
stats=importlib.util.module_from_spec(spec);spec.loader.exec_module(stats)

def check(root):
    receipt,rows,missing,projects=stats.parse(root,False)
    if not rows or missing:raise ValueError('Empty/incomplete full suite')
    for binary in receipt['binaryImages']:
        if stats.sha(root/binary['path'])!=binary['sha256']:raise ValueError('Compiled image changed')
    return receipt,rows,projects

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--root',required=True,type=Path);p.add_argument('--baseline',required=True,type=Path)
    p.add_argument('--output',required=True,type=Path);p.add_argument('--service',type=Path)
    a=p.parse_args();old,prior,oldprojects=check(a.baseline);new,rows,projects=check(a.root)
    if old['sourceCommit']!='311c220b0759be854390d9c27ddaf1a89dfbf982':raise ValueError('Expected final RC8 source')
    if stats.legacy.counts(prior)!={'total':4206,'Passed':4011,'Failed':94,'NotExecuted':101}:raise ValueError('RC8 row baseline differs')
    delta=stats.compare(prior,rows,'RC8->RC8.2')
    if not delta:raise ValueError('No paired occurrences')
    guards=[]
    for project in stats.legacy.PROJECTS:
        path=a.root/'full'/project/'guard.json'
        if not path.exists():raise ValueError('Missing 2GiB guard '+project)
        guard=json.loads(path.read_bytes())
        if guard['limitBytes']!=2**31 or guard['samples']<=0:raise ValueError('Invalid guard')
        guards.append(dict(project=project,**guard))
    counts=stats.legacy.counts(rows)
    result=dict(sourceCommit=new['sourceCommit'],rc8SourceCommit=old['sourceCommit'],rc8=stats.legacy.counts(prior),rc82=counts,
        configuration='ordinary Release six projects, no filter',projects=projects,
        transition=dict(sorted(collections.Counter(r['before']+'->'+r['after'] for r in delta).items())),
        failureCategories=dict(collections.Counter(r['category'] for r in rows if r['outcome']=='Failed')),
        missingOldOccurrences=sum(r['after']=='Absent' for r in delta),addedOccurrences=sum(r['before']=='Absent' for r in delta),
        baselineReceiptSha256=stats.sha(a.baseline/'candidate.json'),candidateReceiptSha256=stats.sha(a.root/'candidate.json'),
        guards=guards,status='FAIL' if counts['Failed'] or any(g['stopped'] for g in guards) else 'PARTIAL' if counts['NotExecuted'] else 'PASS',
        limitations=['Failure labels are initial error categories, not established product root causes.','Supplemental PASS does not replace full FAIL.','DPI contracts do not prove physical monitor switching.','Repeated row names are paired as multisets with equal outcomes first.'])
    if a.service:
        run=json.loads(a.service.with_name('run.json').read_bytes())
        if run['sourceCommit']!=new['sourceCommit'] or run['filter'] or run['project']!='PixelTart.SelectionApi.Tests':raise ValueError('Service source binding differs')
        tree=ET.parse(a.service);service=tree.findall('.//{*}UnitTestResult');counter=tree.find('.//{*}Counters')
        if counter is None or int(counter.get('total','-1'))!=len(service):raise ValueError('Service row mismatch')
        extra=collections.Counter(row.get('outcome') for row in service)
        result['serviceSeparate']=dict(source=stats.sha(a.service),counts=dict(total=len(service),Passed=extra['Passed'],Failed=extra['Failed'],NotExecuted=extra['NotExecuted']))
    a.output.mkdir(parents=True,exist_ok=False)
    stats.write_tsv(a.output/'candidate.tsv',stats.FIELDS,rows)
    stats.write_tsv(a.output/'failed.tsv',stats.FIELDS,[r for r in rows if r['outcome']=='Failed'])
    stats.write_tsv(a.output/'not-run.tsv',stats.FIELDS,[r for r in rows if r['outcome']=='NotExecuted'])
    for filename,selected in [('rc8-to-rc82.tsv',delta),('changes.tsv',[r for r in delta if r['before']!=r['after']]),
        ('old-failures.tsv',[r for r in delta if r['before']=='Failed']),('new-failures.tsv',[r for r in delta if r['after']=='Failed' and r['before']!='Failed'])]:
        stats.write_tsv(a.output/filename,list(delta[0]),selected)
    (a.output/'results.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(json.dumps({k:result[k] for k in ['sourceCommit','status','rc8','rc82','transition']},ensure_ascii=False))
if __name__=='__main__':main()

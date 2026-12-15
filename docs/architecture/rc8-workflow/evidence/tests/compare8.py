"""Reconstruct all RC7 rows from its checked-in RC6 delta, then pair duplicate rows before counting."""
import collections, csv, importlib.util, json,sys
from pathlib import Path
import xml.etree.ElementTree as ET
sys.dont_write_bytecode=True
base=Path(__file__).resolve().parents[3]
spec=importlib.util.spec_from_file_location('stats',base/'rc6/evidence/tests/summarize.py')
stats=importlib.util.module_from_spec(spec);spec.loader.exec_module(stats)
def read(path):
    with path.open('r',encoding='utf-8-sig',newline='') as f:return list(csv.DictReader(f,delimiter='\t'))
def key(r):return tuple(r[k] for k in ('project','class','method','row_name'))
def baseline():
    changed=read(base/'rc7-company/evidence/tests/9dd1d00a/home6-company7.tsv')
    need=collections.Counter((key(r),r['before']) for r in changed if r['before']!='Absent')
    master=read(base/'rc6/evidence/tests/final07/candidate.tsv');out=[]
    for r in master:
        k=(key(r),r['outcome'])
        if need[k]:need[k]-=1
        else:out.append(r)
    if +need: raise ValueError('Unmatched RC7 changes')
    out.extend(dict(r,outcome=r['after']) for r in changed if r['after']!='Absent')
    if stats.legacy.counts(out)!={'total':4171,'Passed':3979,'Failed':91,'NotExecuted':101}:raise ValueError('RC7 totals')
    return out

def main(root,out):
    old=baseline();receipt,rows,missing,projects=stats.parse(root,False)
    for b in receipt['binaryImages']:
        if stats.sha(root/b['path'])!=b['sha256']:raise ValueError('Assembly changed')
    primary=stats.legacy.counts(rows)
    service=root/'service/run.trx'; tests=ET.parse(service).findall('.//{*}UnitTestResult'); extra=dict(collections.Counter(t.attrib['outcome'] for t in tests))
    if len(tests)!=int(ET.parse(service).find('.//{*}Counters').get('total')): raise ValueError('Service row mismatch')
    pairs=stats.compare(old,rows,'company7-home8');changes=[r for r in pairs if r['before']!=r['after'] or r['after']=='Failed']
    summary=dict(source=receipt['sourceCommit'],rc7=stats.legacy.counts(old),rc8=primary,projects=projects,changes=dict(collections.Counter(r['before']+'->'+r['after'] for r in pairs)),service=extra,serviceTrxSha256=stats.sha(service),allDotnet={k:v+extra.get(k,0) for k,v in primary.items() if k!='total'}|{'total':primary['total']+len(tests)},failures=dict(collections.Counter(r['category'] for r in rows if r['outcome']=='Failed')))
    out.mkdir(exist_ok=False,parents=True)
    stats.write_tsv(out/'rc7-to-rc8.tsv',list(changes[0]),changes)
    stats.write_tsv(out/'not-run.tsv',stats.FIELDS,[r for r in rows if r['outcome']=='NotExecuted'])
    (out/'results.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    print(primary,summary['changes'],summary['allDotnet'])
    for r in changes:
        if r['before']!=r['after'] and r['after']=='Failed':print(r['class'].split('.')[-1],r['method'],r['category'])
if __name__=='__main__':main(*map(Path,sys.argv[1:]))

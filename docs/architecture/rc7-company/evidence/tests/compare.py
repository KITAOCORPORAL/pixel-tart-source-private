"""Compare all six unfiltered TRX projects with the checked-in RC6 report, retaining duplicate data rows."""
from pathlib import Path
import collections, csv, importlib.util, json, sys
sys.dont_write_bytecode=True
here=Path(__file__).resolve().parent
previous=here.parents[2]/'rc6/evidence/tests'
spec=importlib.util.spec_from_file_location('stats',previous/'summarize.py')
stats=importlib.util.module_from_spec(spec);spec.loader.exec_module(stats)

def compare(base, candidate, name, out):
    pairs=stats.compare(base,candidate,name)
    stats.write_tsv(out/(name+'.tsv'),list(pairs[0]),[e for e in pairs if e['before']=='Failed' or e['after']=='Failed' or e['before']!=e['after']])
    return dict(sorted(collections.Counter(e['before']+'->'+e['after'] for e in pairs).items()))

def load(root,sha):
    receipt,rows,missing,projects=stats.parse(root,False)
    if receipt['sourceCommit']!=sha or missing:raise ValueError('Check source binding')
    for binary in receipt['binaryImages']:
        if stats.sha(root/binary['path'])!=binary['sha256']:raise ValueError('Assembly differs from build receipt')
    return rows,dict(commit=sha,counts=stats.legacy.counts(rows),projects=projects,buildReceipt=stats.sha(root/'candidate.json'),
        failures=dict(collections.Counter(r['category'] for r in rows if r['outcome']=='Failed')))

def main(home,rc6,rc7,sha,out):
    with home.open(encoding='utf-8-sig',newline='') as f:original=list(csv.DictReader(f,delimiter='	'))
    if stats.legacy.counts(original)!={'total':4134,'Passed':3947,'Failed':96,'NotExecuted':91}:raise ValueError('RC6 baseline mismatch')
    before,b=load(rc6,'6d133e2822490decfa6683c59e8288187ea2ae15')
    after,a=load(rc7,sha)
    out.mkdir(exist_ok=False,parents=True)
    data=dict(homeRC6=stats.legacy.counts(original),homeReceipt=stats.sha(home),companyRC6=b,companyRC7=a,
        homeToCompany=compare(original,before,'home6-company6',out),homeToCandidate=compare(original,after,'home6-company7',out),
        localTransition=compare(before,after,'company6-company7',out))
    stats.write_tsv(out/'unexecuted.tsv',stats.FIELDS,[r for r in after if r['outcome']=='NotExecuted'])
    (out/'results.json').write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8',newline='\n')
    print(json.dumps({k:v if not k.startswith('company') else [v['counts'],v['failures']] for k,v in data.items()},indent=2))

if __name__=='__main__':main(previous/'final07/candidate.tsv',Path(sys.argv[1]),Path(sys.argv[2]),sys.argv[3],Path(sys.argv[4]))

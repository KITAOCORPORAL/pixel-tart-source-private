"""Read-only fifth-package statistics using the existing RC6 parser and comparison rules."""
import argparse,collections,importlib.util,json,pathlib,subprocess,sys
p=argparse.ArgumentParser();p.add_argument('--repo',required=True,type=pathlib.Path);p.add_argument('--root',required=True,type=pathlib.Path);p.add_argument('--output',required=True,type=pathlib.Path);p.add_argument('--first',required=True,type=pathlib.Path);p.add_argument('--second',required=True,type=pathlib.Path);p.add_argument('--third',required=True,type=pathlib.Path);p.add_argument('--fourth',required=True,type=pathlib.Path);p.add_argument('--expected-source',required=True);a=p.parse_args()
script=a.repo/'docs/architecture/rc6/evidence/tests/summarize.py'
spec=importlib.util.spec_from_file_location('rc6stats',script);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)
receipt,rows,missing,evidence=m.parse(a.root.resolve(),False)
if receipt['sourceCommit']!=a.expected_source:raise ValueError('Fifth candidate source mismatch')
prior=[]
for ordinal,root in [('first',a.first),('second',a.second),('third',a.third),('fourth',a.fourth)]:
 old,items,om,oe=m.parse(root.resolve(),False);delta=m.compare(items,rows,'RC6-'+ordinal+'->RC6-fifth');prior.append((ordinal,old,items,delta))
subprocess.run([sys.executable,'-B',str(script),'--root',str(a.root),'--output',str(a.output)],check=True)
s=a.output/'summary.json';summary=json.loads(s.read_text(encoding='utf-8'));summary['candidateOrdinal']='fifth';summary['priorCandidates']={}
for ordinal,old,items,delta in prior:
 summary['priorCandidates'][ordinal]={'sourceCommit':old['sourceCommit'],'counts':m.legacy.counts(items),'transition':dict(sorted(collections.Counter(r['before']+'->'+r['after'] for r in delta).items())),'missingPriorOccurrences':sum(r['after']=='Absent' for r in delta)}
 m.write_tsv(a.output/('vs-'+ordinal+'.tsv'),list(delta[0]),delta)
s.write_text(json.dumps(summary,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
print(json.dumps({'fifth':summary['rc6'],'sourceCommit':summary['sourceCommit'],'priorCandidates':summary['priorCandidates']},ensure_ascii=False))

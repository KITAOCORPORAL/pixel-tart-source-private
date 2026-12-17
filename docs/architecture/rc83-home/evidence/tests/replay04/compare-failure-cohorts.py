"""Read-only historical failure cohorts. No test/build/product execution or score replacement."""
import argparse,collections,importlib.util,json,sys
from pathlib import Path
sys.dont_write_bytecode=True
spec=importlib.util.spec_from_file_location('split04',Path(__file__).with_name('compare-split04.py'));m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)
COHORTS=('wpf-application-process-isolation','missing-authorized-input-manifest','missing-explicit-isolated-root')
def run(a):
 stats=m.load_stats(a.repo).stats;old,baseline=m.prior_report(a.baseline,stats,'rc82');third,prior=m.prior_report(a.third,stats,'split')
 reports=[('third',third,prior['sourceCommit'])]
 if a.current:
  current,result=m.prior_report(a.current,stats,'split');reports.append(('fourth',current,result['sourceCommit']))
 files={};summary=dict(scope='Historical failure cohorts only, no replacement of original suite counts; categories are evidence labels, not product root causes',baselineSourceCommit=baseline['sourceCommit'],cohorts={})
 for category in COHORTS:
  cohort=[r for r in old if r['outcome']=='Failed' and r['category']==category];identities={stats.legacy.key(r) for r in cohort};entry=dict(baselineOccurrences=len(cohort),comparisons={})
  for label,rows,source in reports:
   # Compare the complete old/new multisets first, then select old cohort identities.
   # This retains the inherited equal-outcome-first matching of repeated display names.
   delta=[r for r in stats.compare(old,rows,'baseline-cohort->'+label) if tuple(r[k] for k in ('project','class','method','row_name')) in identities and r['before']=='Failed']
   m.require(len(delta)==len(cohort),'Cohort duplicate matching differs')
   entry['comparisons'][label]=dict(sourceCommit=source,outcomes=dict(collections.Counter(r['after'] for r in delta)),remainingFailureCategories=dict(collections.Counter(r['category'] for r in delta if r['after']=='Failed')),absentOccurrences=sum(r['after']=='Absent' for r in delta),passedOccurrences=sum(r['after']=='Passed' for r in delta),rule='A changed category is not a functional PASS; supplemental passes never replace these outcomes')
   import io,csv
   text=io.StringIO(newline='');writer=csv.DictWriter(text,fieldnames=list(delta[0]),delimiter='\t',quoting=csv.QUOTE_ALL,lineterminator='\n');writer.writeheader()
   for row in delta:writer.writerow({k:m.redact(stats.public(v)) for k,v in row.items()})
   files[category+'-to-'+label+'.tsv']=text.getvalue()
  summary['cohorts'][category]=entry
 files['cohorts.json']=json.dumps(summary,ensure_ascii=False,indent=2)+'\n'
 for text in files.values():m.privacy_check(text)
 target=m.report_target(a.report_root,a.output);m.require(not target.exists(),'Fresh cohort output required');target.mkdir(parents=True)
 for name,text in files.items():
  with (target/name).open('x',encoding='utf-8',newline='') as stream:stream.write(text)
 print(json.dumps(summary,ensure_ascii=False))
if __name__=='__main__':
 p=argparse.ArgumentParser(description=__doc__);p.add_argument('--repo',type=Path,required=True);p.add_argument('--baseline',type=Path,required=True);p.add_argument('--third',type=Path,required=True);p.add_argument('--current',type=Path);p.add_argument('--report-root',type=Path,required=True);p.add_argument('--output',type=Path,required=True)
 try:run(p.parse_args())
 except Exception as e:print('COHORT_VALIDATION_REFUSED: '+type(e).__name__+': '+str(e),file=sys.stderr);sys.exit(2)

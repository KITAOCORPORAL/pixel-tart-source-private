"""Read existing RC6 TRX only. Preserve every data-row occurrence; never run tests or publish raw exception text."""
from __future__ import annotations
import argparse,collections,csv,hashlib,importlib.util,json,re,sys
from pathlib import Path
import xml.etree.ElementTree as ET
sys.dont_write_bytecode=True
REPO=Path(__file__).resolve().parents[5]
spec=importlib.util.spec_from_file_location('legacy',REPO/'docs/architecture/20261213/evidence/tests/summarize.py')
legacy=importlib.util.module_from_spec(spec);spec.loader.exec_module(legacy)
FIELDS=['run','project','class','method','row_name','outcome','category','reason','source']
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def public(value):return legacy.public(value)
def write_tsv(path,fields,rows):
 with path.open('w',encoding='utf-8',newline='') as f:
  w=csv.DictWriter(f,fieldnames=fields,delimiter='\t',quoting=csv.QUOTE_ALL,lineterminator='\n');w.writeheader()
  for r in rows:w.writerow({k:public(r.get(k,'')) for k in fields})
def baseline():
 p=REPO/'docs/architecture/rc5/evidence/tests/final05/candidate.tsv'
 with p.open(encoding='utf-8-sig',newline='') as f:rows=list(csv.DictReader(f,delimiter='\t'))
 return rows

def normalized(rows):
 for r in rows:
  r=dict(r);r['row_name']=public(r['row_name'])
  if r['class'].endswith('UXSimplificationRegressionTests') and r['method']=='ProjectStatesAndViewerUseProductLanguage' and r['outcome']=='Failed':r['category']='source-contract-assertion';r['reason']='源码字符串断言失败；不从被检查的源码内异常名称推断运行时资源故障'
  yield r

def parse(root,allow_partial):
 receipt=json.loads((root/'candidate.json').read_text(encoding='utf-8-sig'))
 if not re.fullmatch('[0-9a-f]{40}',receipt['sourceCommit']) or receipt['configuration']!='Release' or receipt['customBuildConstants']:raise ValueError('Ordinary Release source receipt required')
 rows=[];missing=[];evidence=[]
 for project in legacy.PROJECTS:
  p=root/'full'/project/'run.trx';runp=p.with_name('run.json')
  if not p.exists() or not runp.exists():missing.append(project);continue
  run=json.loads(runp.read_text(encoding='utf-8-sig'))
  if run['sourceCommit']!=receipt['sourceCommit'] or run['project']!=project or run.get('filter',''):raise ValueError('Wrong source/project or filtered full suite')
  items=list(normalized(legacy.read_run(p,root,'candidate',project)));tree=ET.parse(p);c=tree.find('.//{*}ResultSummary/{*}Counters');counts=legacy.counts(items)
  for k,v in [('total',counts['total']),('passed',counts['Passed']),('failed',counts['Failed']),('executed',counts['Passed']+counts['Failed'])]:
   if c is None or int(c.get(k,'-1'))!=v:raise ValueError('TRX counter mismatch: '+project)
  if any(int(c.get(k,'0')) for k in ['error','timeout','aborted','inProgress','pending']):raise ValueError('Incomplete TRX: '+project)
  envpath=p.with_name('environment.json')
  environment=json.loads(envpath.read_text(encoding='utf-8-sig')) if envpath.exists() else None
  if project=='RAWSelectionAssistant.WpfTests' and (not environment or environment.get('cms_root')!='absent' or not environment.get('isolated_runtime') or not environment.get('source_root_explicit') or environment.get('human_acceptance_enabled') or environment.get('selection_endpoint_configured')):raise ValueError('Unsafe/missing WPF isolation receipt')
  evidence.append({'environment':environment,'source':p.relative_to(root).as_posix(),'sha256':sha(p),'sourceCommit':run['sourceCommit'],'project':project,'exitCode':run['exitCode'],'seconds':run['seconds'],**counts});rows+=items
 if missing and not allow_partial:raise ValueError('Incomplete suite; missing '+','.join(missing))
 return receipt,rows,missing,evidence

def compare(old,new,label):
 left=legacy.grouped(old);right=legacy.grouped(new);rows=[]
 for ident in sorted(set(left)|set(right)):
  for index,(a,b) in enumerate(legacy.pair_multiset(left[ident],right[ident]),1):
   rows.append(dict(zip(['project','class','method','row_name'],ident))|{'occurrence':index,'before':a['outcome'] if a else 'Absent','after':b['outcome'] if b else 'Absent','category':b['category'] if b else 'absent','reason':b['reason'] if b else '未在本轮结果中发现','source':b['source'] if b else '', 'comparison':label})
 return rows

def main():
 a=argparse.ArgumentParser(description=__doc__);a.add_argument('--root',required=True,type=Path);a.add_argument('--output',required=True,type=Path);a.add_argument('--previous',type=Path);a.add_argument('--first',type=Path);a.add_argument('--allow-partial',action='store_true');args=a.parse_args();root=args.root.resolve()
 if args.output.exists():raise FileExistsError('New report directory required')
 receipt,rows,missing,evidence=parse(root,args.allow_partial);old=baseline();comparison=compare(old,rows,'RC5->RC6');changes=[r for r in comparison if r['before']!=r['after']]
 original=legacy.counts(old);new=legacy.counts(rows);categories={p:dict(collections.Counter(r['category'] for r in rows if r['project']==p and r['outcome']=='Failed')) for p in legacy.PROJECTS}
 summary={'sourceCommit':receipt['sourceCommit'],'rc5BaselineTsvSha256':sha(REPO/'docs/architecture/rc5/evidence/tests/final05/candidate.tsv'),'configuration':'ordinary Windows x64 Release','rc5Source':'70b59411ce74b2f0da855d9b1bb18d552c5c412f','rc5':original,'rc6':new,'complete':not missing,'missingProjects':missing,'projects':{p:legacy.counts([r for r in rows if r['project']==p]) for p in legacy.PROJECTS},'transition':dict(sorted(collections.Counter(r['before']+'->'+r['after'] for r in comparison).items())),'missingRC5Occurrences':sum(r['after']=='Absent' for r in comparison),'addedOccurrences':sum(r['before']=='Absent' for r in comparison),'failureCategoriesByProject':categories,'failureCategories':dict(collections.Counter(r['category'] for r in rows if r['outcome']=='Failed')),'skipCategories':dict(collections.Counter(r['category'] for r in rows if r['outcome']=='NotExecuted')),'evidence':evidence,'buildReceiptSha256':sha(root/'candidate.json'),'binaryImages':[{'path':x['path'].replace('\\','/'),'sha256':x['sha256']} for x in receipt.get('binaryImages',[])],'status':'PARTIAL' if missing or new['Failed'] or new['NotExecuted'] else 'PASS','limitations':['Supplemental PASS never replaces full FAIL.','Same display-name data rows are matched as multisets, pairing equal outcomes before changes.','Data-row names are normalized through same redaction used for RC5 before matching; every occurrence retained.','TRX does not itself prove source; checked candidate.json and per-project run.json bind provenance.','Failure categories are evidence labels, not claimed root-cause proof.','DPI assertions/logical render artifacts are separate from physical monitor DPI verification.']}
 args.output.mkdir(parents=True,exist_ok=False)
 write_tsv(args.output/'candidate.tsv',FIELDS,rows);write_tsv(args.output/'candidate-failures.tsv',FIELDS,[r for r in rows if r['outcome']!='Passed']);write_tsv(args.output/'failed.tsv',FIELDS,[r for r in rows if r['outcome']=='Failed']);write_tsv(args.output/'skipped.tsv',FIELDS,[r for r in rows if r['outcome']=='NotExecuted']);write_tsv(args.output/'vs-rc5.tsv',list(comparison[0]),comparison);write_tsv(args.output/'changes.tsv',list(comparison[0]),changes);write_tsv(args.output/'new-failures.tsv',list(comparison[0]),[r for r in changes if r['after']=='Failed'])
 supplemental=[];supplemental_evidence=[]
 core=root/'check-core/run.trx'
 if core.exists():
  supplemental=list(normalized(legacy.read_run(core,root,'check-core','RAWSelectionAssistant.Tests')))
  supplemental_evidence.append({'source':core.relative_to(root).as_posix(),'sha256':sha(core),'sourceCommit':receipt['sourceCommit'],'sourceBinding':'Parent execution declaration: --no-build same root build/bin/RAWSelectionAssistant.Tests/release; not independently proven by TRX alone',**legacy.counts(supplemental)})
 for path in sorted((root/'check-wpf').glob('*/run.trx')):
  run=json.loads(path.with_name('run.json').read_text(encoding='utf-8-sig'))
  if run['sourceCommit']!=receipt['sourceCommit'] or run['project']!='RAWSelectionAssistant.WpfTests':raise ValueError('Supplement source differs')
  items=list(normalized(legacy.read_run(path,root,'check-wpf/'+path.parent.name,'RAWSelectionAssistant.WpfTests')))
  supplemental+=items;supplemental_evidence.append({'source':path.relative_to(root).as_posix(),'sha256':sha(path),'sourceCommit':run['sourceCommit'],'filter':run['filter'],'exitCode':run['exitCode'],'seconds':run['seconds'],**legacy.counts(items)})
 write_tsv(args.output/'supplements.tsv',FIELDS,supplemental)
 summary['supplements']={'counts':legacy.counts(supplemental),'evidence':supplemental_evidence,'scope':'Separate results only; never replace full outcomes','fullFailedIndependentPassed':[{k:r[k] for k in ['project','class','method','row_name']} for r in rows if r['outcome']=='Failed' and any(legacy.key(r)==legacy.key(x) and x['outcome']=='Passed' for x in supplemental)]}
 if args.previous:
  prior,pr,pm,pe=parse(args.previous.resolve(),False);delta=compare(pr,rows,'RC6-second->RC6-third' if args.first else 'RC6-first->RC6-second');summary['previous']={'sourceCommit':prior['sourceCommit'],'counts':legacy.counts(pr),'transition':dict(sorted(collections.Counter(r['before']+'->'+r['after'] for r in delta).items()))};write_tsv(args.output/('vs-second.tsv' if args.first else 'vs-first.tsv'),list(delta[0]),delta)
 if args.first:
  initial,ir,im,ie=parse(args.first.resolve(),False);delta=compare(ir,rows,'RC6-first->RC6-third');summary['first']={'sourceCommit':initial['sourceCommit'],'counts':legacy.counts(ir),'transition':dict(sorted(collections.Counter(r['before']+'->'+r['after'] for r in delta).items()))};write_tsv(args.output/'vs-first.tsv',list(delta[0]),delta)
 (args.output/'summary.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2)+'\n',encoding='utf-8');print(json.dumps({k:summary[k] for k in ['sourceCommit','status','complete','rc5','rc6','projects','transition','missingRC5Occurrences']},ensure_ascii=False))
if __name__=='__main__':main()

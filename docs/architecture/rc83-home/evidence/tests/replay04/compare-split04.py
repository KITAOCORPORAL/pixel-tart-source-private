"""Read frozen candidate04 five full projects and seven WPF groups; never execute tests or merge TRX."""
from __future__ import annotations
import argparse,collections,csv,hashlib,importlib.util,json,re,sys,io,xml.etree.ElementTree as ET
from pathlib import Path
sys.dont_write_bytecode=True
GROUPS=('A','BCDEFGHIJKLMNO','PQ','R','RC','STU','VWXYZ')
WPF='RAWSelectionAssistant.WpfTests'

def require(ok,message):
 if not ok:raise ValueError(message)
def read(p):return json.loads(p.read_text(encoding='utf-8-sig'))
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def filters(g):
 if g=='R':return 'FullyQualifiedName~RAWSelectionAssistant.WpfTests.R&FullyQualifiedName!~RAWSelectionAssistant.WpfTests.Rc'
 if g=='RC':return 'FullyQualifiedName~RAWSelectionAssistant.WpfTests.Rc'
 return '|'.join('FullyQualifiedName~RAWSelectionAssistant.WpfTests.'+x for x in g)
def belongs(g,cl,method):
 f=(cl+'.'+method).lower(); prefix=(WPF+'.').lower()
 if g=='R':return prefix+'r' in f and prefix+'rc' not in f
 if g=='RC':return prefix+'rc' in f
 return any(prefix+x.lower() in f for x in g)
def counter_equal(a,b,label):require(collections.Counter(a)==collections.Counter(b),label+' multiset differs')
def discovery(p):
 lines=p.read_text(encoding='utf-8-sig').splitlines();headers=[i for i,x in enumerate(lines) if x.strip() in ('以下测试可用:','The following Tests are available:')]
 require(len(headers)==1,'Discovery header absent/ambiguous')
 tail=lines[headers[0]+1:];require(all(not x.strip() or x.startswith('    ') for x in tail),'Unexpected discovery trailer')
 names=[x[4:] for x in tail if x.strip()];require(names,'Empty discovery');return names
def guard(p,run,allow_stopped=False):
 g=read(p);require(g.get('limitBytes')==2**31 and g.get('samples',0)>0,'Original 2GiB guard absent/invalid')
 require(type(g.get('stopped')) is bool,'Missing guard verdict')
 require(g.get('seconds',0)>0 and run.get('seconds',0)>0,'Missing elapsed receipt')
 if g['stopped']:
  require(allow_stopped and run['exitCode']==86 and g.get('reason')=='owned process exceeded 2GiB','Unexpected guard stop/launcher exit')
  require(max(g.get('privatePeakBytes',0),g.get('workingSetPeakBytes',0))>2**31,'Stop without over-limit observation')
 else:
  require(g.get('exitCode')==run['exitCode'],'Guard child/launcher exit mismatch')
  require(max(g.get('privatePeakBytes',0),g.get('workingSetPeakBytes',0))<=2**31,'Completed run exceeds 2GiB')
 return {k:g.get(k) for k in ('limitBytes','samples','stopped','reason','exitCode','seconds','privatePeakBytes','workingSetPeakBytes','observedOwnedProcesses','scope')}
def isolation(folder):
 e=read(folder/'environment.json');require(e==dict(cms_root='absent',source_root_explicit=True,isolated_runtime=True,human_acceptance_enabled=False,selection_endpoint_configured=False),'Unexpected isolation receipt');return e
def trx(path,project,root,stats,expected_binary=None):
 tree=ET.parse(path);defs={};raw=[];identities=[];execs=[]
 for n in tree.findall('.//{*}UnitTest'):
  m=n.find('{*}TestMethod');require(m is not None and n.get('id') not in defs,'Invalid/duplicate definition')
  require(m.get('className','').startswith(project+'.'),'Test class project mismatch')
  if expected_binary:
   for value in (n.get('storage'),m.get('codeBase')):
    require(value and str(Path(value).resolve()).lower()==str(expected_binary.resolve()).lower(),'TRX test assembly differs from source-bound binary')
  defs[n.get('id')]=m.attrib
 for n in tree.findall('.//{*}UnitTestResult'):
  d=defs.get(n.get('testId'));require(d is not None,'Missing test identity')
  outcome=n.get('outcome');require(outcome in stats.legacy.OUTCOMES,'Invalid outcome')
  identity=(d['className'],d['name']);name=n.get('testName');require(name and n.get('executionId'),'Missing row identity')
  category,reason=stats.legacy.classify(outcome,n.findtext('.//{*}Message',''),project,'split04')
  raw.append(dict(run='candidate04-split' if project==WPF else 'candidate04-full',project=project,**{'class':d['className']},method=d['name'],row_name=name,outcome=outcome,category=category,reason=reason,source=path.relative_to(root).as_posix()))
  identities.append((n.get('testId'),*identity,name));execs.append(n.get('executionId'))
 require(raw and len(set(execs))==len(execs),'Empty results/duplicate execution identity')
 counts=stats.legacy.counts(raw);c=tree.find('.//{*}ResultSummary/{*}Counters');require(c is not None,'Missing counters')
 for k,v in [('total',counts['total']),('passed',counts['Passed']),('failed',counts['Failed']),('executed',counts['Passed']+counts['Failed'])]:require(int(c.get(k,'-1'))==v,'TRX counter mismatch: '+k)
 require(int(c.get('total','-1'))-int(c.get('executed','-1'))==counts['NotExecuted'],'Skipped-row arithmetic differs')
 require(int(c.get('notExecuted','0')) in (0,counts['NotExecuted']),'Unexpected notExecuted counter')
 require(not any(int(c.get(k,'0')) for k in ('error','timeout','aborted','inProgress','pending')),'Incomplete counters')
 return list(stats.normalized(raw)),identities,execs

def load_stats(repo):
 p=repo/'docs/architecture/rc83-home/evidence/tests/compare83.py';spec=importlib.util.spec_from_file_location('reference_compare83',p);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m

def redact(value):
 text=str(value)
 text=re.sub(r'\\\\[^\s"<>]+','<network-path>',text)
 text=re.sub(r'[^\s"<>]+@[^\s"<>]+\.[A-Za-z]{2,}','<contact>',text)
 text=re.sub(r'(?i)DESKTOP-[A-Z0-9]+','<machine>',text)
 return text

def privacy_check(text):
 require(not re.search(r'/home/|/Users/|[A-Za-z]:[\\/]|https?://|\\\\[^\s]+|(?i:bearer\s+|token[=: ]+|password[=: ]+|secret[=: ]+)\S+|DESKTOP-[A-Z0-9]+|[^\s]+@[^\s]+\.[A-Za-z]{2,}',text),'Public output privacy scan failed')

def report_target(report_root,relative):
 require(not relative.is_absolute() and relative.parts and '..' not in relative.parts and relative!=Path('.'),'Output must be a nonempty relative report target')
 base=report_root.resolve();require(not report_root.is_symlink(),'Report root must not be a link');target=(base/relative).resolve()
 require(target.is_relative_to(base) and target!=base,'Output escapes report root')
 return target

def prior_report(folder,stats,kind):
 result=read(folder/'results.json');rows=[]
 with (folder/'candidate.tsv').open(encoding='utf-8-sig',newline='') as stream:rows=list(stats.normalized(csv.DictReader(stream,delimiter='\t')))
 require(re.fullmatch('[0-9a-f]{40}',result.get('sourceCommit','')),'Prior source identity invalid')
 key={'rc82':'rc82','split':'rc83SplitCoverageCounts','full':'rc83'}[kind]
 require(stats.legacy.counts(rows)==result[key],'Prior report counts differ')
 if kind!='rc82':require(sha(folder/'candidate.tsv')==result['candidateTsvSha256'],'Prior TSV binding differs')
 if kind=='rc82':
  require(len(result.get('guards',[]))==6 and all(g.get('limitBytes')==2**31 and g.get('samples',0)>0 and not g.get('stopped') for g in result['guards']),'RC82 six-project guard scope differs')
  require(result['serviceSeparate']['counts']['total']==4,'RC82 Service4 scope differs')
 return rows,result

def run(a):
 ref=load_stats(a.repo);stats=ref.stats;root=a.root.resolve();receipt=read(root/'candidate.json')
 require(re.fullmatch('[a-f0-9]{40}',a.source) and receipt['sourceCommit']==a.source and receipt['configuration']=='Release' and receipt['customBuildConstants'] is False,'Candidate source/config differs')
 require(len(receipt['projects'])==len(stats.legacy.PROJECTS) and set(receipt['projects'])==set(stats.legacy.PROJECTS),'Six project set differs')
 images=receipt['binaryImages'];require(images,'No binary images')
 for b in images:require(sha(ref.safe_relative(root,b['path']))==b['sha256'],'Bound binary changed')
 binary={}
 for p in stats.legacy.PROJECTS:
  matches=[ref.safe_relative(root,b['path']) for b in images if Path(b['path'].replace('\\','/')).name==p+'.dll'];require(len(matches)==1,'Expected one test assembly');binary[p]=matches[0]
 if receipt.get('selectionServerSha256'):
  servers=list((root/'build/bin/PixelTart.SelectionApi.Server').rglob('PixelTart.SelectionApi.Server.exe'));require(len(servers)==1 and sha(servers[0]).lower()==receipt['selectionServerSha256'].lower(),'Selection server binding differs')
 split_script=a.split_script;script=split_script.read_text(encoding='utf-8-sig')
 for marker in ("'A','BCDEFGHIJKLMNO','PQ','R','RC','STU','VWXYZ'", "if($group -ceq 'R')", "if($group -ceq 'RC')",'FullyQualifiedName!~RAWSelectionAssistant.WpfTests.Rc'):
  require(marker in script,'Split script filter contract differs')
 require('split04' in script,'Wrong split directory contract')
 expected_guard=a.repo/'docs/architecture/rc82-home/evidence/tests/guard82.py'
 require(sha(split_script.with_name('guard82.py'))==sha(expected_guard),'Split guard differs from original')
 pending=[]
 for p in stats.legacy.PROJECTS:
  if p!=WPF:
   for n in ('run.trx','run.json','guard.json'):
    if not (root/'full'/p/n).is_file():pending.append('full/'+p+'/'+n)
  if not (root/(p+'.discovery.log')).is_file():pending.append(p+'.discovery.log')
 for n in ('run.trx','run.json','guard.json'):
  if not (a.service.parent/n).is_file():pending.append('service/'+n)
 for g in GROUPS:
  for n in ('run.trx','run.json','guard.json','environment.json'):
   if not (root/'split04'/g/n).is_file():pending.append(g+'/'+n)
 if pending:
  print(json.dumps({'status':'WAITING','missing':pending,'sourceCommit':a.source}));return 3
 a.output=report_target(a.report_root,a.output);require(not a.output.exists(),'Fresh output required')
 rows=[];projects=[];all_ids=[];all_exec=[];names=[]
 def consume(folder,p,filter_value='',g=None):
  run=read(folder/'run.json');require(run.get('sourceCommit')==a.source and run.get('project')==p and run.get('filter','')==filter_value,'Run source/project/filter differs')
  gd=guard(folder/'guard.json',run);items,ids,ex=trx(folder/'run.trx',p,root,stats,binary[p]);require(run['exitCode']==(1 if any(x['outcome']=='Failed' for x in items) else 0),'Completed exit/TRX verdict differs')
  env=isolation(folder) if p==WPF else None
  if g:
   require(all(belongs(g,x['class'],x['method']) for x in items),'Test identity outside group filter')
  else:counter_equal(discovery(root/(p+'.discovery.log')),[x.get('testName') for x in ET.parse(folder/'run.trx').findall('.//{*}UnitTestResult')],p+' discovery')
  projects.append(dict(project=p,group=g,filter=filter_value,source=(folder/'run.trx').relative_to(root).as_posix(),trxSha256=sha(folder/'run.trx'),runReceiptSha256=sha(folder/'run.json'),guardSha256=sha(folder/'guard.json'),environment=env,guard=gd,launcherExitCode=run['exitCode'],counts=stats.legacy.counts(items)))
  rows.extend(items);return items,ids,ex
 for p in stats.legacy.PROJECTS:
  if p!=WPF:consume(root/'full'/p,p)
 id_owner={};identity_owner={}
 for g in GROUPS:
  items,ids,ex=consume(root/'split04'/g,WPF,filters(g),g);names.extend(x.get('testName') for x in ET.parse(root/'split04'/g/'run.trx').findall('.//{*}UnitTestResult'))
  for tid,cl,method,name in ids:
   ident=(cl,method)
   require(tid not in id_owner or id_owner[tid]==(g,ident),'TestId collision across groups or definitions');id_owner[tid]=(g,ident)
   require(ident not in identity_owner or identity_owner[ident]==g,'Method identity overlaps groups');identity_owner[ident]=g
   all_ids.append((tid,cl,method,name))
  all_exec.extend(ex)
 require(len(all_exec)==len(set(all_exec)),'Execution identity duplicated across groups')
 discovered=discovery(root/(WPF+'.discovery.log'));counter_equal(discovered,names,'All split WPF discovery')
 # Preserve every same-name/data-row occurrence; no deduplication.
 require(not (root/'full'/WPF).exists(),'Candidate04 must not have a single-host unfiltered WPF attempt; do not mix it with split coverage')
 sr,se=ref.service(a.service,a.source);guard(a.service.with_name('guard.json'),read(a.service.with_name('run.json')));require(not se['guard']['stopped'],'Service guard stopped; incomplete evidence');require(se['counts']['total']==4,'Expected separate Service4 discovery size')
 service_run=read(a.service.with_name('run.json'));require(service_run['exitCode']==(1 if se['counts']['Failed'] else 0),'Service completed exit/TRX mismatch')
 service_tree=ET.parse(a.service);service_codebases={m.get('codeBase') for m in service_tree.findall('.//{*}TestMethod')};require(len(service_codebases)==1,'Ambiguous service binary');sb=Path(next(iter(service_codebases)));require(sb.is_file(),'Service binary absent')
 old,old_result=prior_report(a.baseline,stats,'rc82')
 third,third_result=prior_report(a.third,stats,'split')
 require(third_result.get('completeDiscoveryCoverage') is True and third_result.get('unfilteredSixProjectComplete') is False,'Third report execution scope differs')
 require(all(not p['guard']['stopped'] for p in third_result.get('projects',[])) and len(third_result.get('projects',[]))==12,'Third report group guard evidence differs')
 previous,pr=prior_report(a.first,stats,'full') if a.first else (None,None)
 rows=[dict(x,row_name=redact(stats.public(x['row_name']))) for x in rows]
 counts=stats.legacy.counts(rows);deltas={label:stats.compare(before,rows,label) for label,before in [('rc82-to-split04',old),('third-to-split04',third)]}
 if previous is not None:deltas['first-to-split04']=stats.compare(previous,rows,'first-to-split04')
 def transition(d):return dict(sorted(collections.Counter(x['before']+'->'+x['after'] for x in d).items()))
 summary={'sourceCommit':a.source,'configuration':'five original unfiltered projects plus seven independently guarded WPF groups; separate Service4','completeDiscoveryCoverage':True,'unfilteredSixProjectComplete':False,'rc82':{'sourceCommit':old_result['sourceCommit'],'counts':stats.legacy.counts(old),'candidateTsvSha256':sha(a.baseline/'candidate.tsv')},'third':{'sourceCommit':third_result['sourceCommit'],'counts':stats.legacy.counts(third),'candidateTsvSha256':sha(a.third/'candidate.tsv'),'executionScope':'five full projects plus seven independently guarded WPF groups; interrupted historical full attempt excluded'},'rc83SplitCoverageCounts':counts,'countsByProject':{p:stats.legacy.counts([x for x in rows if x['project']==p]) for p in stats.legacy.PROJECTS},'projects':projects,'wpfDiscovery':{'sha256':sha(root/(WPF+'.discovery.log')),'occurrences':len(discovered),'observedOccurrences':len(names),'testNameMultisetExact':True,'methodIdentities':len(identity_owner),'testIds':len(id_owner),'executionIdentitiesUnique':True,'identityAndFilterChecks':True},'unfilteredWpfAttempt':{'status':'NOT_ATTEMPTED_BY_DESIGN','includedInSplitCoverageCounts':False},'serviceSeparate':se,'serviceBinary':{'sha256':sha(sb),'sourceBinding':'run receipt source, TRX codeBase single existing compiled service DLL; not independently in candidate six-project binary list'},'candidateReceiptSha256':sha(root/'candidate.json'),'binaryImages':[{'path':b['path'].replace(chr(92),'/'),'sha256':b['sha256']} for b in images],'selectionServerSha256':receipt.get('selectionServerSha256'),'splitScriptSha256':sha(split_script),'originalGuardScriptSha256':sha(expected_guard),'transitions':{k:transition(v) for k,v in deltas.items()},'failureCategories':dict(collections.Counter(x['category'] for x in rows if x['outcome']=='Failed')),'failureCategoriesByProject':{p:dict(collections.Counter(x['category'] for x in rows if x['project']==p and x['outcome']=='Failed')) for p in stats.legacy.PROJECTS},'baselineTsvSha256':sha(a.baseline/'candidate.tsv'),'status':'FAIL' if counts['Failed'] or se['counts']['Failed'] else 'PARTIAL' if counts['NotExecuted'] or se['counts']['NotExecuted'] else 'PASS','limitations':['Fourth WPF is seven original filter groups only; no single-host full attempt or concatenated TRX. Historical full guard interruption stays in the third report and is excluded.','No TRX concatenation or synthetic TRX is generated; TSV retains individual group source provenance and all duplicate occurrences.','Discovery provides display names, not class identities. Names are compared before redaction as exact multisets; class/method, TestId, assembly codeBase and group filter are separately checked against source-bound run/binary receipts.','Equal-name comparison occurrences preserve multiplicity and pair equal outcomes first. No deduplication.','Result categories are evidence labels, not proven product root causes.','No raw exceptions, machine/user names, local paths, private RAW files or database contents exported. Row text passes the inherited redactor and additional contact/UNC/machine redaction before output.','DPI assertions do not prove physical display verification.']}
 public_rows=[dict(x,row_name=redact(stats.public(x['row_name']))) for x in rows]
 sr=[dict(x,row_name=redact(x['row_name'])) for x in sr]
 files={}
 def table(name,fields,items):
  buffer=io.StringIO(newline='');writer=csv.DictWriter(buffer,fieldnames=fields,delimiter='\t',quoting=csv.QUOTE_ALL,lineterminator='\n');writer.writeheader()
  for item in items:writer.writerow({key:redact(stats.public(item.get(key,''))) for key in fields})
  files[name]=buffer.getvalue()
 for n,rs in [('candidate.tsv',public_rows),('failed.tsv',[x for x in public_rows if x['outcome']=='Failed']),('not-run.tsv',[x for x in public_rows if x['outcome']=='NotExecuted']),('service.tsv',sr)]:table(n,stats.FIELDS,rs)
 for label,delta in deltas.items():
  fields=list(delta[0]);table(label+'.tsv',fields,delta);table(label+'-changes.tsv',fields,[x for x in delta if x['before']!=x['after']]);table(label+'-new-failures.tsv',fields,[x for x in delta if x['after']=='Failed' and x['before']!='Failed']);summary[label]={'missingOccurrences':sum(x['after']=='Absent' for x in delta),'addedOccurrences':sum(x['before']=='Absent' for x in delta),'newFailureOccurrences':sum(x['after']=='Failed' and x['before']!='Failed' for x in delta),'fixedFailureOccurrences':sum(x['before']=='Failed' and x['after']=='Passed' for x in delta)}
 if previous is not None:summary['first']={'sourceCommit':pr['sourceCommit'],'counts':stats.legacy.counts(previous),'candidateTsvSha256':sha(a.first/'candidate.tsv')}
 summary['candidateTsvSha256']=hashlib.sha256(files['candidate.tsv'].encode('utf-8')).hexdigest()
 summary['comparisonPolicy']='RC82, first and third report counts retain original scopes; added discovered fourth tests are counted dynamically. Independent supplement passes never replace selected original full/split outcomes.'
 summary['dependencies']=[{'path':p.relative_to(a.repo).as_posix(),'sha256':sha(p)} for p in (a.repo/'docs/architecture/rc83-home/evidence/tests/compare83.py',a.repo/'docs/architecture/rc6/evidence/tests/summarize.py',a.repo/'docs/architecture/20261213/evidence/tests/summarize.py')]
 files['results.json']=json.dumps(summary,ensure_ascii=False,indent=2)+'\n'
 for text in files.values():privacy_check(text)
 a.output.mkdir(parents=True,exist_ok=False)
 for name,text in files.items():
  with (a.output/name).open('x',encoding='utf-8',newline='') as target:target.write(text)
 print(json.dumps({'status':summary['status'],'sourceCommit':a.source,'counts':counts,'wpfDiscovery':summary['wpfDiscovery'],'unfilteredWpfStatus':'NOT_ATTEMPTED_BY_DESIGN'},ensure_ascii=False));return 0

def selftest():
 # Pure synthetic invariants only. Does not run product tests or claim acceptance.
 tests=0
 for g in GROUPS:
  require(filters(g),'filter missing');tests+=1
 require(belongs('R',WPF+'.R54Example','Run') and not belongs('R',WPF+'.Rc83Example','Run'),'R excludes Rc');tests+=1
 require(belongs('RC',WPF+'.Rc83Example','Run') and not belongs('RC',WPF+'.R54Example','Run'),'RC only Rc');tests+=1
 counter_equal(['x','x','y'],['y','x','x'],'synthetic');tests+=1
 try:counter_equal(['x','x','y'],['x','y','y'],'synthetic')
 except ValueError:tests+=1
 else:raise AssertionError('duplicate mismatch accepted')
 for c in 'ABCDEFGHIJKLMNOPQRSTUVWXYZ':
  cl=WPF+'.'+('Rc83' if c=='R' else c+'Example');require(sum(belongs(g,cl,'Run') for g in GROUPS)==1,'group overlap/gap');tests+=1
 # Standalone receipt/TRX corruption negative tests, confined to this tool directory.
 fixtures=Path(__file__).resolve().parent/'selftest-inputs';fixtures.mkdir(exist_ok=True)
 def reject(fn):
  nonlocal tests
  try:fn()
  except ValueError:tests+=1;return
  raise AssertionError('corrupted evidence accepted')
 gp=fixtures/'guard.json';good={'limitBytes':2**31,'samples':2,'stopped':False,'reason':None,'exitCode':0,'seconds':1,'privatePeakBytes':100,'workingSetPeakBytes':200}
 def put(g):gp.write_text(json.dumps(g),encoding='utf-8')
 put(good);guard(gp,{'exitCode':0,'seconds':1});tests+=1
 for replacement in ({'limitBytes':2**32},{'samples':0},{'exitCode':1},{'workingSetPeakBytes':2**31+1},{'stopped':True}):
  put(good|replacement);reject(lambda:guard(gp,{'exitCode':0,'seconds':1}))
 stop=good|{'stopped':True,'reason':'owned process exceeded 2GiB','exitCode':15,'workingSetPeakBytes':2**31+1};put(stop);guard(gp,{'exitCode':86,'seconds':1},True);tests+=1
 reject(lambda:guard(gp,{'exitCode':86,'seconds':1}));reject(lambda:guard(gp,{'exitCode':0,'seconds':1},True))
 class Legacy:
  OUTCOMES=('Passed','Failed','NotExecuted')
  @staticmethod
  def classify(*args):return ('passed','test')
  @staticmethod
  def counts(rows):
   c=collections.Counter(x['outcome'] for x in rows);return {'total':len(rows),**{x:c[x] for x in Legacy.OUTCOMES}}
 class Stats:
  legacy=Legacy
  @staticmethod
  def normalized(rows):return rows
 tp=fixtures/'sample.trx';binary=fixtures/'Fixture.dll'
 def xml(outcome='Passed',passed='1',class_name=WPF+'.Alpha',repeat=False):
  doc=ET.Element('TestRun');definitions=ET.SubElement(doc,'TestDefinitions');d=ET.SubElement(definitions,'UnitTest',id='test1',storage=str(binary));ET.SubElement(d,'TestMethod',className=class_name,name='Method',codeBase=str(binary));results=ET.SubElement(doc,'Results');ET.SubElement(results,'UnitTestResult',testId='test1',executionId='execution1',testName='SameName',outcome=outcome)
  if repeat:ET.SubElement(results,'UnitTestResult',testId='test1',executionId='execution1',testName='SameName',outcome=outcome)
  su=ET.SubElement(doc,'ResultSummary');ET.SubElement(su,'Counters',total='1',passed=passed,failed='0',notExecuted='0',executed='1');ET.ElementTree(doc).write(tp,encoding='utf-8')
 xml();trx(tp,WPF,fixtures,Stats,binary);tests+=1
 for kw in ({'outcome':'Unknown'},{'passed':'0'},{'class_name':'Other.Alpha'},{'repeat':True}):
  xml(**kw);reject(lambda:trx(tp,WPF,fixtures,Stats,binary))
 xml();reject(lambda:trx(tp,WPF,fixtures,Stats,fixtures/'Wrong.dll'))
 result={'selftest':'PASS','checks':tests,'scope':'pure synthetic filters, duplicate-name multiset, guard/exit/limit, TRX counter/outcome/class/assembly/execution identity invariants; no product tests executed'}
 (Path(__file__).resolve().parent/'selftest.json').write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8');print(json.dumps(result));return 0

def main():
 ap=argparse.ArgumentParser(description=__doc__);ap.add_argument('--selftest',action='store_true');ap.add_argument('--repo',type=Path);ap.add_argument('--root',type=Path);ap.add_argument('--source',required=False);ap.add_argument('--service',type=Path);ap.add_argument('--baseline',type=Path);ap.add_argument('--third',type=Path);ap.add_argument('--first',type=Path);ap.add_argument('--report-root',type=Path);ap.add_argument('--split-script',type=Path);ap.add_argument('--output',type=Path);a=ap.parse_args()
 if a.selftest:return selftest()
 require(all(getattr(a,k) is not None for k in ('repo','root','source','service','baseline','third','split_script','report_root','output')),'Missing required report arguments');return run(a)
if __name__=='__main__':
 try:sys.exit(main())
 except Exception as ex:print('VALIDATION_FAILED: '+type(ex).__name__+': '+str(ex),file=sys.stderr);sys.exit(2)
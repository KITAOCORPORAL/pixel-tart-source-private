"""Synthetic end-to-end report validation only; never launches a test or a product."""
import argparse,collections,contextlib,copy,hashlib,importlib.util,io,json,uuid
from pathlib import Path
import xml.etree.ElementTree as ET
p=argparse.ArgumentParser();p.add_argument('--repo',required=True,type=Path);a=p.parse_args()
here=Path(__file__).resolve().parent
spec=importlib.util.spec_from_file_location('compare04',here/'compare-split04.py');m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)
ref=m.load_stats(a.repo);stats=ref.stats
base=here/('selftest-full-'+uuid.uuid4().hex);base.mkdir();root=base/'tests';root.mkdir();reports=base/'reports';reports.mkdir();source='4'*40
checks=0
def write(path,value):path.parent.mkdir(parents=True,exist_ok=True);path.write_text(json.dumps(value),encoding='utf-8')
def require(v,why):
 if not v:raise AssertionError(why)
def make_trx(path,project,binary,names,group):
 doc=ET.Element('TestRun');defs=ET.SubElement(doc,'TestDefinitions');results=ET.SubElement(doc,'Results');rows=[]
 for index,name in enumerate(names):
  cl=project+'.'+('RcNew' if group=='RC' else group+'Example')
  tid=uuid.uuid4().hex;d=ET.SubElement(defs,'UnitTest',id=tid,storage=str(binary));ET.SubElement(d,'TestMethod',className=cl,name='Method'+str(index),codeBase=str(binary))
  outcome='Failed' if name=='new failure' else 'NotExecuted' if name=='skipped' else 'Passed'
  node=ET.SubElement(results,'UnitTestResult',testId=tid,executionId=uuid.uuid4().hex,testName=name,outcome=outcome)
  if outcome!='Passed':ET.SubElement(ET.SubElement(node,'Output'),'ErrorInfo');ET.SubElement(node.find('Output/ErrorInfo'),'Message').text='Sequence contains no matching element' if outcome=='Failed' else 'Explicit fixture required'
  rows.append(dict(run='candidate04-split' if project==m.WPF else 'candidate04-full',project=project,**{'class':cl},method='Method'+str(index),row_name=name,outcome=outcome,category='passed',reason='通过',source=path.relative_to(root).as_posix() if path.is_relative_to(root) else 'service/run.trx'))
 counts=stats.legacy.counts(rows);summary=ET.SubElement(doc,'ResultSummary');ET.SubElement(summary,'Counters',total=str(counts['total']),passed=str(counts['Passed']),failed=str(counts['Failed']),executed=str(counts['Passed']+counts['Failed']),notExecuted='0')
 path.parent.mkdir(parents=True,exist_ok=True);ET.ElementTree(doc).write(path,encoding='utf-8')
 return rows
images=[];binaries={};allrows=[];wpf_names=[]
for project in stats.legacy.PROJECTS:
 binary=root/'build/bin'/project/'release'/(project+'.dll');binary.parent.mkdir(parents=True,exist_ok=True);binary.write_bytes(project.encode());binaries[project]=binary;images.append(dict(path=binary.relative_to(root).as_posix(),sha256=m.sha(binary)))
write(root/'candidate.json',dict(sourceCommit=source,configuration='Release',customBuildConstants=False,projects=list(stats.legacy.PROJECTS),binaryImages=images))
def evidence(folder,project,flt,failed=False):
 write(folder/'run.json',dict(project=project,filter=flt,sourceCommit=source,exitCode=int(failed),seconds=1))
 write(folder/'guard.json',dict(limitBytes=2**31,samples=2,stopped=False,reason=None,exitCode=int(failed),seconds=1,privatePeakBytes=100,workingSetPeakBytes=200))
 if project==m.WPF:write(folder/'environment.json',dict(cms_root='absent',source_root_explicit=True,isolated_runtime=True,human_acceptance_enabled=False,selection_endpoint_configured=False))
for project in stats.legacy.PROJECTS:
 if project==m.WPF:continue
 names=['same','same'];allrows+=make_trx(root/'full'/project/'run.trx',project,binaries[project],names,'Example');evidence(root/'full'/project,project,'');(root/(project+'.discovery.log')).write_text('The following Tests are available:\n'+''.join('    '+x+'\n' for x in names),encoding='utf-8')
for group in m.GROUPS:
 names=['row-'+group]
 if group=='A':names+=['new failure','skipped','same','same']
 allrows+=make_trx(root/'split04'/group/'run.trx',m.WPF,binaries[m.WPF],names,group);evidence(root/'split04'/group,m.WPF,m.filters(group),'new failure' in names);wpf_names+=names
(root/(m.WPF+'.discovery.log')).write_text('The following Tests are available:\n'+''.join('    '+x+'\n' for x in wpf_names),encoding='utf-8')
service=base/'service';service_binary=service/'PixelTart.SelectionApi.Tests.dll';service.mkdir();service_binary.write_bytes(b'service');make_trx(service/'run.trx','PixelTart.SelectionApi.Tests',service_binary,['s1','s2','s3','s4'],'Example');evidence(service,'PixelTart.SelectionApi.Tests','')
runner=base/'runner/split04.ps1';runner.parent.mkdir();runner.write_text("'A','BCDEFGHIJKLMNO','PQ','R','RC','STU','VWXYZ'\nif($group -ceq 'R')\nif($group -ceq 'RC')\nFullyQualifiedName!~RAWSelectionAssistant.WpfTests.Rc\nsplit04",encoding='utf-8');runner.with_name('guard82.py').write_bytes((a.repo/'docs/architecture/rc82-home/evidence/tests/guard82.py').read_bytes())
def prior(name,kind):
 folder=base/name;folder.mkdir();rows=allrows[:-1];stats.write_tsv(folder/'candidate.tsv',stats.FIELDS,rows);counts=stats.legacy.counts(rows)
 result=dict(sourceCommit=hashlib.sha1(name.encode()).hexdigest(),serviceSeparate=dict(counts=dict(total=4,Passed=4,Failed=0,NotExecuted=0)),candidateTsvSha256=m.sha(folder/'candidate.tsv'))
 result[dict(rc82='rc82',split='rc83SplitCoverageCounts',full='rc83')[kind]]=counts
 if kind=='rc82':result['guards']=[dict(limitBytes=2**31,samples=1,stopped=False)]*6
 if kind=='split':result.update(completeDiscoveryCoverage=True,unfilteredSixProjectComplete=False,projects=[dict(guard=dict(stopped=False))]*12)
 write(folder/'results.json',result);return folder
baseline=prior('baseline','rc82');third=prior('third','split');first=prior('first','full')
def args(tag):return argparse.Namespace(repo=a.repo,root=root,source=source,service=service/'run.trx',baseline=baseline,third=third,first=first,split_script=runner,report_root=reports,output=Path(tag))
with contextlib.redirect_stdout(io.StringIO()):require(m.run(args('good'))==0,'complete report rejected')
result=m.read(reports/'good/results.json');require(result['rc83SplitCoverageCounts']['total']==len(allrows),'dynamic count wrong');require(result['status']=='FAIL','assertion failures hidden');require(result['unfilteredWpfAttempt']['status']=='NOT_ATTEMPTED_BY_DESIGN','invented full attempt');require(len(result['projects'])==12,'five+seven scope wrong');checks+=4
require(not list((reports/'good').glob('*.trx')),'synthetic TRX output generated');checks+=1
require(m.read(third/'results.json')['candidateTsvSha256']==m.sha(third/'candidate.tsv'),'prior report changed');checks+=1
counter=0
def reject(change,restore):
 global checks,counter
 counter+=1;out=args('reject-'+str(counter));change()
 try:
  with contextlib.redirect_stdout(io.StringIO()):m.run(out)
 except (ValueError,FileNotFoundError):checks+=1
 else:raise AssertionError('corruption accepted '+str(counter))
 finally:restore()
 require(not (reports/out.output).exists(),'invalid report partially published')
original=m.read(root/'split04/A/run.json')
for key,value in [('sourceCommit','5'*40),('filter','wrong'),('exitCode',0)]:
 reject(lambda k=key,v=value:write(root/'split04/A/run.json',original|{k:v}),lambda:write(root/'split04/A/run.json',original))
gp=root/'split04/A/guard.json';good=m.read(gp)
for delta in ({'limitBytes':2**32},{'stopped':True},{'workingSetPeakBytes':2**31+1},{'exitCode':0}):reject(lambda d=delta:write(gp,good|d),lambda:write(gp,good))
discovery=root/(m.WPF+'.discovery.log');original_text=discovery.read_text();reject(lambda:discovery.write_text(original_text+'    extra\n'),lambda:discovery.write_text(original_text))
full=root/'full'/m.WPF;reject(lambda:full.mkdir(),lambda:full.rmdir())
report=third/'results.json';priorgood=m.read(report);reject(lambda:write(report,priorgood|{'candidateTsvSha256':'0'*64}),lambda:write(report,priorgood))
image=binaries[m.WPF];original_bytes=image.read_bytes();reject(lambda:image.write_bytes(b'changed'),lambda:image.write_bytes(original_bytes))
# A genuine separate Service4 failure is reportable, not rejected or mixed into six-project counts.
service_trx=(service/'run.trx').read_bytes();service_run=m.read(service/'run.json');service_guard=m.read(service/'guard.json')
doc=ET.parse(service/'run.trx');row=doc.find('.//UnitTestResult');row.set('outcome','Failed');counters=doc.find('.//Counters');counters.set('passed','3');counters.set('failed','1');doc.write(service/'run.trx',encoding='utf-8');write(service/'run.json',service_run|{'exitCode':1});write(service/'guard.json',service_guard|{'exitCode':1})
with contextlib.redirect_stdout(io.StringIO()):require(m.run(args('service-failure'))==0,'completed service failure rejected')
service_report=m.read(reports/'service-failure/results.json');require(service_report['serviceSeparate']['counts']['Failed']==1 and service_report['rc83SplitCoverageCounts']==result['rc83SplitCoverageCounts'],'Service4 incorrectly mixed');checks+=2
(service/'run.trx').write_bytes(service_trx);write(service/'run.json',service_run);write(service/'guard.json',service_guard)
missing=root/'split04/RC/run.trx';stored=missing.read_bytes();missing.unlink()
with contextlib.redirect_stdout(io.StringIO()):require(m.run(args('pending'))==3,'incomplete report did not WAIT')
missing.write_bytes(stored);require(not (reports/'pending').exists(),'pending report published');checks+=1
for target in (Path('../escape'),Path('.'),base/'absolute'):
 try:m.report_target(reports,target)
 except ValueError:checks+=1
 else:raise AssertionError('unsafe report target')
for private in ('C:/private/photo.ARW','/home/private/file','https://example.invalid/invite','DESKTOP-PRIVATE','client@example.invalid',r'\\host\share\secret'):
 try:m.privacy_check(private)
 except ValueError:checks+=1
 else:raise AssertionError('private output accepted')
result=dict(selftest='PASS',checks=checks,scope='Pure synthetic complete five-full/seven-split/Service4 report and negative validation cases; no product builds or tests executed')
write(here/'integration-selftest.json',result);print(json.dumps(result))

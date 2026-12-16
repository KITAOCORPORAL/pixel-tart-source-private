from pathlib import Path
import hashlib,json,os,subprocess,sys,time,xml.etree.ElementTree as ET
import psutil
reopen_only=len(sys.argv)>4 and sys.argv[4]=="reopen"
suite,out,repo=map(Path,sys.argv[1:4]);source='53116ee796790196144caf9aaa2bf6d52457c623'
assert os.environ.get('KITAO_QA_CREATED_DESKTOP','').startswith('KitaoQA_')
manifest=json.loads((suite/'candidate.json').read_bytes());assert manifest['sourceCommit']==source and not manifest['customBuildConstants']
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
for b in manifest['binaryImages']:assert sha(suite/b['path'])==b['sha256']
out.mkdir(exist_ok=reopen_only);shared=out/'synthetic';shared.mkdir(exist_ok=reopen_only);runs=[]
assembly=suite/'build/bin/RAWSelectionAssistant.WpfTests/release/RAWSelectionAssistant.WpfTests.dll'
for name,method in [('produce','TransparentImportTransformGestureSaveExportAndMissingSource'),('reopen','IndependentProcessReopenAndExportPixelsMatch')]:
 if reopen_only and name=='produce':continue
 root=out/name;root.mkdir();env={k:v for k,v in os.environ.items() if not k.startswith(('KITAO_','PIXELTART_','PIXEL_TART_','SONY_'))}
 for n in ('temp','runtime','local'):(root/n).mkdir()
 env.update(PIXEL_TART_ISOLATED_RUNTIME='1',PIXEL_TART_ISOLATED_RUNTIME_ROOT=str(root/'runtime'),TEMP=str(root/'temp'),TMP=str(root/'temp'),LOCALAPPDATA=str(root/'local'),KITAO_TEST_RESOURCE_ROOT=str(repo),KITAO_CANVAS_PRODUCT=str(shared),KITAO_CANVAS_PRODUCT_REOPEN=str(shared))
 with (root/'test.log').open('xb') as log:
  proc=subprocess.Popen(['dotnet','vstest',str(assembly),'/TestCaseFilter:FullyQualifiedName=RAWSelectionAssistant.WpfTests.CanvasProductClosureWpfTests.'+method,'/Logger:trx;LogFileName=run.trx','/ResultsDirectory:'+str(root)],env=env,stdout=log,stderr=subprocess.STDOUT)
  parent=psutil.Process(proc.pid);peak=resident=0;guard=False;pids=set()
  while proc.poll() is None:
   try:children=parent.children(recursive=True)
   except psutil.NoSuchProcess:children=[]
   for child in children:
    try:
     if child.name().lower()!='testhost.exe':continue
     pids.add(child.pid);m=child.memory_info();peak=max(peak,m.private);resident=max(resident,m.peak_wset)
     if max(m.private,m.peak_wset)>=2**31:guard=True;child.kill()
    except psutil.NoSuchProcess:pass
   time.sleep(.025)
  code=proc.wait()
 rows=ET.parse(root/'run.trx').findall('.//{*}UnitTestResult');passed=code==0 and len(rows)==1 and rows[0].get('outcome')=='Passed' and not guard
 runs.append(dict(method=method,status='PASS' if passed else 'FAIL',exitCode=code,pids=sorted(pids),peakPrivateBytes=peak,peakWorkingSetBytes=resident,guardHit=guard,trxSha256=sha(root/'run.trx')))
 (out/'summary.json').write_text(json.dumps(dict(sourceCommit=source,testAssemblySha256=sha(assembly),scope='Unmodified Release tests, explicit synthetic data, no native dialog claim',runs=runs),indent=2))
 # Preserve a failed producer and still verify its already-saved document in a distinct process.
print(json.dumps(runs))
raise SystemExit(0 if all(r["status"]=="PASS" for r in runs) else 1)

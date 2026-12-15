"""Run the release test binaries with explicit Sony/X3F inputs on a private Windows desktop."""
from pathlib import Path
import argparse, hashlib, json, os, subprocess, sys, time
import xml.etree.ElementTree as ET
import psutil

HERE = Path(__file__).resolve().parent
LIMIT = 2**31

def require(value, message):
    if not value:
        raise ValueError(message)

def sha(file):
    with file.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()

def measure(command, root, env):
    private = resident = 0
    stopped = False
    samples = 0
    with (root / 'test.log').open('xb') as log:
        proc = subprocess.Popen(command, env=env, cwd=root, stdout=log, stderr=subprocess.STDOUT)
        parent = psutil.Process(proc.pid)
        while proc.poll() is None:
            try:
                children = parent.children(recursive=True)
            except psutil.NoSuchProcess:
                break
            for child in children:
                try:
                    if child.name().lower() not in ('testhost.exe', 'dotnet.exe'):
                        continue
                    info = child.memory_info()
                    samples += 1
                    private = max(private, info.private)
                    resident = max(resident, info.peak_wset)
                    if max(info.private, info.peak_wset) >= LIMIT:
                        stopped = True
                        child.kill()
                except psutil.NoSuchProcess:
                    pass
            time.sleep(.025)
        code = proc.wait()
    return dict(exitCode=code, guardHit=stopped, peakPrivate=private, peakWorkingSet=resident, samples=samples)

def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for key in ('suite', 'sdk', 'a550', 'pair', 'ycc', 'x3f', 'out'):
        ap.add_argument(key, type=Path)
    args = ap.parse_args()
    root=args.out.resolve()
    require(os.environ.get('KITAO_QA_CREATED_DESKTOP','').startswith('KitaoQA_'),'Use the private desktop launcher')
    src=args.suite.resolve()
    suite=json.loads((src/'candidate.json').read_bytes())
    require(suite['configuration']=='Release' and not suite['customBuildConstants'],'Expected ordinary release')
    for binary in suite['binaryImages']:
        require(sha(src/binary['path'])==binary['sha256'],'Assembly changed')
    inputs=[args.a550, args.pair/'A/FRAME.ARW',args.pair/'B/FRAME.ARW',args.ycc]
    expected=['5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd',
              '73c79fd9fbd73dff89548b611aaedc3c5a7e3412ec190c23881ea8434ff2214c',
              '142d6b48607724aea500ac64929e9df1ac7de0178065f0e09d6030155ff60eb8',
              '6f596bb234ee5de206c66594bc84205349c363fd6a89ae188ff76dab7c5e53b9']
    require([sha(f) for f in inputs]==expected,'Expected the authorized Sony fixtures')
    root.mkdir(exist_ok=False)
    cases=[('core', 'Tests', 'MetadataOnlyReturnsIndependentVisibleSize|BayerWideDecodeMatchesSeparateNativeAndIccStagesOnAuthorizedInput',6),
           ('camera','WpfTests','RawOnlyCameraPreviewUsesUprightEmbeddedFrameInGalleryAndMonitor|WatchFolderStoresReadyUprightPreviewWhenOnlyAnOriginalRawArrives',4),
           ('graph','WpfTests','Rc7LinearGraphControlsTests|Rc7LinearDetailTests',2),
           ('tools','WpfTests','FirstSkinToneGestureKeepsAllToolsAndExplicitSelectionStillNavigates|ParameterUpdatesDoNotHideTheActiveCurveOrCollapseTheAllToolsPanel|Rc7ManagedTiffTests',4)]
    result=dict(sourceCommit=suite['sourceCommit'], inputs=expected, limitBytesPerProcess=LIMIT, cases={})
    for name, kind, methods, expected_count in cases:
        d=root/name
        for folder in ('runtime','tmp','local'):
            (d/folder).mkdir(parents=True)
        env={k:v for k,v in os.environ.items() if not k.startswith(('PIXEL_TART_', 'PIXELTART_', 'KITAO_', 'SONY_'))}
        env.update(DOTNET_ROOT=str(args.sdk.parent), TEMP=str(d/'tmp'),TMP=str(d/'tmp'), LOCALAPPDATA=str(d/'local'),
                   PIXEL_TART_ISOLATED_RUNTIME='1',PIXEL_TART_ISOLATED_RUNTIME_ROOT=str(d/'runtime'),
                   KITAO_RC7_GRAPH_OUTPUT=str(d),KITAO_RC7_GRAPH_PHOTO=str(args.a550),KITAO_RC6_X3F_FIXTURES=str(args.x3f),
                   KITAO_SONY_UPRIGHT_RAW_FIXTURES=str(args.pair),KITAO_A7M4_YCC_RAW=str(args.ycc))
        project='RAWSelectionAssistant.'+kind
        assembly=src/'build/bin'/project/'release'/(project+'.dll')
        test_filter='|'.join('FullyQualifiedName~'+m for m in methods.split('|'))
        command=[args.sdk,'vstest',assembly,'/TestCaseFilter:'+test_filter,'/Logger:trx;LogFileName=run.trx',f'/ResultsDirectory:{d}']
        report=measure(command,d,env)
        trx=d/'run.trx'
        rows=ET.parse(trx).findall('.//{*}UnitTestResult') if trx.exists() else []
        report.update(testAssemblySha256=sha(assembly),expected=expected_count,counts={k:sum(r.get('outcome')==k for r in rows) for k in ('Passed','Failed','NotExecuted')},trxSha256=sha(trx) if trx.exists() else None)
        report['passed']=bool(report['samples'] and not report['guardHit'] and report['exitCode']==0 and len(rows)==expected_count==report['counts']['Passed'])
        result['cases'][name]=report
        (root/'supplement.json').write_text(json.dumps(result,indent=2)+'\n', encoding='utf-8')
    require([sha(f) for f in inputs]==expected,'Source changed')
    require(all(v['passed'] for v in result['cases'].values()),'Incomplete targeted test, review original TRX')

if __name__=='__main__':
    main()

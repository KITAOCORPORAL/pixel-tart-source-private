"""Explicit desktop-only development rerun, independent of the full suite."""
from pathlib import Path
import collections, json, os, sys
import xml.etree.ElementTree as ET
here = Path(__file__).resolve().parent
sys.path.insert(0, str(here.parents[2] / 'rc7-company/evidence/tests'))
from supplement import measure, require, sha


def run(build, dotnet, out):
    require(os.environ.get('KITAO_QA_CREATED_DESKTOP','').startswith('KitaoQA_'), 'Private desktop required')
    assembly = build / 'bin/RAWSelectionAssistant.WpfTests/release/RAWSelectionAssistant.WpfTests.dll'
    out.mkdir(exist_ok=False)
    summary = dict(testAssembly=sha(assembly), limit=2**31, runs=[])
    def launch(group, name, test_filter, **variables):
        root = out / group
        folder = root / name
        for key in ('local', 'tmp', 'runtime', 'outputs'):
            (root / key).mkdir(parents=True, exist_ok=True)
        folder.mkdir()
        env = {k:v for k,v in os.environ.items() if not k.startswith(('KITAO_', 'PIXELTART_', 'PIXEL_TART_', 'SONY_'))}
        env.update(DOTNET_ROOT=str(dotnet.parent), LOCALAPPDATA=str(root / 'local'), TEMP=str(root / 'tmp'), TMP=str(root / 'tmp'),
                   PIXEL_TART_ISOLATED_RUNTIME='1', PIXEL_TART_ISOLATED_RUNTIME_ROOT=str(root / 'runtime'), KITAO_TEST_RESOURCE_ROOT=str(here.parents[4]))
        env.update({k:str(v or root / 'outputs') for k,v in variables.items()})
        command = [dotnet, 'vstest', assembly, '/TestCaseFilter:' + test_filter, '/Logger:trx;LogFileName=run.trx', '/ResultsDirectory:' + str(folder)]
        result = measure(command, folder, env)
        trx = folder / 'run.trx'
        rows = ET.parse(trx).findall('.//{*}UnitTestResult') if trx.exists() else []
        result.update(group=group, phase=name, trxSha256=sha(trx) if trx.exists() else None,
                      results=[dict(method=r.get('testName'), outcome=r.get('outcome')) for r in rows])
        summary['runs'].append(result)
        (out / 'receipt.json').write_text(json.dumps(summary, indent=2) + '\n', 'utf-8')
        print(group, name, collections.Counter(t.get('outcome') for t in rows), flush=True)
        require(not result['guardHit'] and len(rows) > 0, 'No results or guard tripped')

    cms_reopen = 'ManagedFilmPersistentSampleReopensInIndependentTestProcess'
    external = ['NaturalDerivativeJpegAndExportTimingRetainsIndependentSamples', 'ActualManagedUserExportCommandTotalsAndEncodedToolGamutBoundaries']
    summary['notSupplied'] = external
    launch('cms', 'synthetic', 'FullyQualifiedName~.R53CmsClosureTests.' + ''.join('&FullyQualifiedName!~' + x for x in external + [cms_reopen]), KITAO_CMS_CLOSURE=None)
    sessions = list((out / 'cms/outputs').rglob('workflow.ptstudio.json'))
    require(len(sessions)==1, 'Expected one persistent session')
    launch('cms', 'reopen', 'FullyQualifiedName~' + cms_reopen, KITAO_CMS_CLOSURE=None, KITAO_CMS_REOPEN_SESSION=sessions[0])
    launch('profile','roundtrip','FullyQualifiedName~.R53DocumentColorTests.&FullyQualifiedName!~IndependentReferenceSamples|FullyQualifiedName~.Rc82CmsTests.')
    require([len(r['results']) for r in summary['runs']]==[12,1,11], 'Unexpected case counts')
    require(all(t['outcome']=='Passed' for r in summary['runs'] for t in r['results']), 'Check TRX')


if __name__=='__main__':
    run(*(Path(x).resolve() for x in sys.argv[1:]))

"""Use isolated inputs and the existing, unmodified Release tests. This run supplements the full TRX."""
from pathlib import Path
import collections
import json
import os
import sys
import xml.etree.ElementTree as ET
from PIL import Image, ImageCms

here = Path(__file__).resolve().parent
sys.path.insert(0, str(here.parents[2] / 'rc7-company/evidence/tests'))
from supplement import measure, require, sha


def run(suite, dotnet, seeds, out):
    require(os.environ.get('KITAO_QA_CREATED_DESKTOP', '').startswith('KitaoQA_'), 'Private desktop required')
    candidate = json.loads((suite / 'candidate.json').read_bytes())
    require(candidate['configuration'] == 'Release' and not candidate['customBuildConstants'], 'Release only')
    for binary in candidate['binaryImages']:
        require(sha(suite / binary['path']) == binary['sha256'], 'Unexpected assembly')
    assembly = suite / 'build/bin/RAWSelectionAssistant.WpfTests/release/RAWSelectionAssistant.WpfTests.dll'
    require(any((suite / item['path']).resolve() == assembly for item in candidate['binaryImages']), 'Unbound test assembly')
    originals = [seeds / 'seed-003.jpg', seeds / 'seed-004.jpg']
    expected = ['0af9c14af306b59a4da3a59d2d6e80f98f3b5d2e86a87ad67da9955e52479d4d',
                '0116a3e20f0c0ebeb0972c20f45d43eb177ac61843b41ab01554a9f1fd22120e']
    require([sha(p) for p in originals] == expected, 'Expected authorized RC6 derivatives')
    out.mkdir(exist_ok=False)
    files = out / 'private'
    files.mkdir()
    profile = ImageCms.ImageCmsProfile(ImageCms.createProfile('sRGB')).tobytes()
    paths, images = [], []
    for idx, (width, height, orientation) in enumerate([(6000, 4000, 1), (7008, 4672, 6), (6000, 4000, 8)]):
        path = files / f'photo-{idx}.jpg'
        exif = Image.Exif()
        exif[274] = orientation
        with Image.open(originals[idx % 2]) as photo:
            with photo.resize((width, height), Image.Resampling.LANCZOS) as expanded:
                expanded.save(path, quality=92, subsampling=0, icc_profile=profile, exif=exif)
                if idx == 0:
                    expanded.save(files / 'progressive24.jpg', quality=89, progressive=True)
                    expanded.save(files / 'photo24-420.jpg', quality=90, subsampling=2)
        images.append(dict(width=width, height=height, orientation=orientation, sourceIndex=idx % 2))
        paths.append(str(path))
    (files / 'canvas.json').write_text(json.dumps([{'path': p} for p in paths]), 'utf-8')
    (files / 'list.json').write_text(json.dumps(paths), 'utf-8')
    hashes = {p.name: sha(p) for p in files.glob('*.jpg')}
    summary = dict(sourceCommit=candidate['sourceCommit'], testAssembly=sha(assembly), limit=2**31,
                   scope='Supplement only. Resized JPEG derivatives of two authorized RC6 inputs. No physical camera or original 33 MP sensor claim.',
                   resized=images, runs=[])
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
    if len(sessions) == 1:
        launch('cms', 'reopen', 'FullyQualifiedName~' + cms_reopen, KITAO_CMS_CLOSURE=None, KITAO_CMS_REOPEN_SESSION=sessions[0])
    launch('fixed', 'pixels', 'FullyQualifiedName~.DarkroomPixelABTests.', KITAO_DARKROOM_AB=None)
    launch('v3', 'num', 'FullyQualifiedName~.V3NumericalStageTests.', KITAO_V3_NUMERIC_OUTPUT=None, KITAO_V3_NUMERIC_INPUTS=files / 'list.json')
    canvas_reopen = 'IndependentLargePhotoReopenAndExplicitUpdate'
    for stage, selection in [('photos', 'FullyQualifiedName~.CanvasPhotoPreviewTests.&FullyQualifiedName!~' + canvas_reopen), ('reopen', 'FullyQualifiedName~' + canvas_reopen)]:
        launch('canvas', stage, selection, KITAO_CANVAS_PHOTO_ROOT=None, KITAO_PLANNING_CANVAS_ROOT=out / 'canvas/planning', KITAO_CANVAS_PHOTO_INPUTS=files / 'canvas.json')
    for stage, name in [('save', 'AuthorizedNaturalInteractionSaveAndReopenFixture'), ('reopen', 'IndependentNaturalProjectReopen')]:
        launch('lighttable', stage, 'FullyQualifiedName~' + name, KITAO_HOME_R55_ROOT=None, KITAO_HOME_R55_MANIFEST=files / 'list.json')
    launch('planning', 'host', 'FullyQualifiedName~CompleteHostActualCaptureButtonAndFreeCanvasLayout', KITAO_PLANNING_CANVAS_ROOT=None)
    for i, method in enumerate(['UsedPhase1AddRemoveMultiplicityUndoRedoAndSave', 'UsedPhase2RestartSwitchCanvasAndUnfavoriteKeepsUsage', 'UsedPhase3SwitchLibraryRestoreOriginalAndExport']):
        launch('usage', str(i+1), 'FullyQualifiedName~' + method, KITAO_FAVORITES_ACCEPTANCE_ROOT=None)
    require([sha(p) for p in originals] == expected and hashes == {p.name:sha(p) for p in files.glob('*.jpg')}, 'Changed input')
    summary.update(inputsUnchanged=True, outcomes=dict(collections.Counter(t['outcome'] for r in summary['runs'] for t in r['results'])))
    (out / 'receipt.json').write_text(json.dumps(summary, indent=2) + '\n', 'utf-8')
    print(summary['outcomes'])


if __name__ == '__main__':
    run(*(Path(a).resolve() for a in sys.argv[1:]))

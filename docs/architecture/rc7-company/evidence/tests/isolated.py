"""Recheck selected RC6 failures in independent WPF hosts without changing full TRX results."""
import argparse
import json
import os
from pathlib import Path
import xml.etree.ElementTree as ET

from supplement import measure, require, sha


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ('suite', 'sdk', 'output'):
        parser.add_argument(key, type=Path)
    args = parser.parse_args()
    require(os.environ.get('KITAO_QA_CREATED_DESKTOP', '').startswith('KitaoQA_'), 'Use the private desktop launcher')
    suite, root = args.suite.resolve(), args.output.resolve()
    assembly = suite / 'build/bin/RAWSelectionAssistant.WpfTests/release/RAWSelectionAssistant.WpfTests.dll'
    receipt = json.loads((suite / 'candidate.json').read_text('utf-8-sig'))
    require(any((suite / i['path']).resolve() == assembly and i['sha256'] == sha(assembly)
                for i in receipt['binaryImages']), 'Unbound WPF assembly')
    root.mkdir(exist_ok=False)
    report = dict(sourceCommit=receipt['sourceCommit'], assemblySha256=sha(assembly), runs=[])
    excluded = ('NaturalDerivativeJpegAndExportTimingRetainsIndependentSamples',
                'ActualManagedUserExportCommandTotalsAndEncodedToolGamutBoundaries')
    groups = [
        ('cms', 'KITAO_CMS_CLOSURE', 'R53CmsClosureTests', ()),
        ('planning', 'KITAO_PLANNING_CANVAS_ROOT', 'PlanningCanvasHostedTests',
         ('CompleteHostActualCaptureButtonAndFreeCanvasLayout',)),
        ('company', 'KITAO_COMPANY_WORKFLOW_ROOT', 'CompanyCanvasWorkflowTests',
         ('CompleteAppCreateMixedCanvasSaveAndInsertFixedSnapshot', 'IndependentCompleteAppReopenEditAndManuallyUpdateSnapshot',
          'ThirdCompleteAppReopenKeepsBothSnapshotIdentitiesAndLayerStates', 'BusyLibraryReportsInlineAndPreservesCurrentCanvas',
          'LinkedBookingContinuePlanningClosesSavedOverlayAndKeepsProjectIdentity')),
        ('favorite', 'KITAO_FAVORITES_ACCEPTANCE_ROOT', 'CanvasFavoriteAppAcceptanceTests',
         ('Phase1FavoriteViaVisibleMaterialShelf', 'Phase2RestartFilterFavoriteAddAndSave',
          'Phase3ReopenProjectExportAlphaAndUnfavorite')),
        ('usage', 'KITAO_FAVORITES_ACCEPTANCE_ROOT', 'CanvasFavoriteAppAcceptanceTests',
         ('UsedPhase1AddRemoveMultiplicityUndoRedoAndSave', 'UsedPhase2RestartSwitchCanvasAndUnfavoriteKeepsUsage',
          'UsedPhase3SwitchLibraryRestoreOriginalAndExport')),
    ]
    for group, variable, cls, methods in groups:
        base = root / group
        for folder in ('tmp', 'runtime', 'local', 'outputs'):
            (base / folder).mkdir(parents=True)
        env = {k: v for k, v in os.environ.items() if not k.startswith(('KITAO_', 'PIXELTART_', 'PIXEL_TART_', 'SONY_'))}
        env.update(DOTNET_ROOT=str(args.sdk.resolve().parent), LOCALAPPDATA=str(base / 'local'),
                   PIXEL_TART_ISOLATED_RUNTIME='1', PIXEL_TART_ISOLATED_RUNTIME_ROOT=str(base / 'runtime'),
                   TEMP=str(base / 'tmp'), TMP=str(base / 'tmp'))
        env[variable] = str(base / 'outputs')
        if group == 'cms':
            methods = ('synthetic', 'ManagedFilmPersistentSampleReopensInIndependentTestProcess')
        for method in methods:
            folder = base / method
            folder.mkdir()
            if method == 'synthetic':
                test_filter = 'FullyQualifiedName~.R53CmsClosureTests.' + ''.join(
                    '&FullyQualifiedName!~' + x for x in (*excluded, methods[1]))
            else:
                test_filter = f'FullyQualifiedName=RAWSelectionAssistant.WpfTests.{cls}.{method}'
                if group == 'cms':
                    files = list((base / 'outputs').rglob('workflow.ptstudio.json'))
                    if len(files) == 1:
                        env['KITAO_CMS_REOPEN_SESSION'] = str(files[0])
            command = [args.sdk, 'vstest', assembly, '/TestCaseFilter:' + test_filter,
                       '/Logger:trx;LogFileName=run.trx', '/ResultsDirectory:' + str(folder)]
            result = measure(command, folder, env)
            trx = folder / 'run.trx'
            require(trx.exists(), 'No result for ' + method)
            rows = ET.parse(trx).findall('.//{*}UnitTestResult')
            require(rows and all(r.get('testName') not in excluded for r in rows), 'Unexpected selection')
            result.update(group=group, testClass=cls, trxSha256=sha(trx),
                          results=[dict(method=r.get('testName'), outcome=r.get('outcome')) for r in rows])
            report['runs'].append(result)
            (root / 'isolated.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
            print(group, method, result['exitCode'], len(rows), flush=True)
            require(not result['guardHit'], 'Memory guard stop')


if __name__ == '__main__':
    main()

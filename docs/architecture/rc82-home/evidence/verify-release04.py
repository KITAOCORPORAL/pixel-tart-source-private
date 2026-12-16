"""Read-only RC8.2 fourth and fifth candidate audit. Product test failures stay in the report."""
import argparse
import importlib.util
import json
from pathlib import Path
from math import isclose
from statistics import median

ROOT = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('rc82audit', ROOT / 'verify-candidate.py')
prior = importlib.util.module_from_spec(spec)
spec.loader.exec_module(prior)
prior.SOURCES['04'] = 'a654bd2dc92e1511fa240e637e28bd9072e9f884'
prior.COUNTS['04'] = 4249
prior.SOURCES['05'] = '6b5c42c532e333beef0a3a280a065aa8d8a6ef47'
prior.COUNTS['05'] = 4253
require, same, guard = prior.require, prior.same, prior.guard


class ReleaseAudit(prior.Audit):
    def check_legacy_retention(self):
        base = 'tests/legacy-budget/'
        before = self.load(base + 'baseline03')
        after = self.bound(base + 'candidate' + self.tag)
        g = self.load(base + 'guard' + self.tag)
        guard(g)
        require(before['sourceCommit'] == prior.SOURCES['03'] and before['thresholdExceeded']
                and before['visitedPhotos'] == 4 and before['steps'][3]['rawMasterStrongBytes'] == 582595584,
                'old fourth-photo reproduction')
        require(g['exitCode'] == 0 and not after['thresholdExceeded'] and after['thresholdBytes'] == 512 * 2**20
                and after['visitedPhotos'] == after['totalPaths'] == 6 and after['distinctContents'] == 2
                and all(after[k] for k in ('projectIdentityPreserved', 'sourceFilesUnchanged',
                                           'returnFirstPixelsExact', 'closed', 'noForcedGc')), 'six-path activation')
        stages = after['steps']
        require([s['phase'] for s in stages] == ['opened'] + ['next'] * 5 +
                ['return-first', 'saved', 'disposed', 'disposed-plus-500ms'], 'legacy lifecycle')
        for i, stage in enumerate(stages):
            require(stage['sourceFilesUnchanged'] and stage['linearMasterTargets'] == 0
                    and stage['rawMasterStrongBytes'] <= after['thresholdBytes'], 'retention limit or source')
            if i < 8:
                slot = i if i < 6 else 0
                require(stage['activeSlot'] == slot and stage['rawMasterTargets'] > 0
                        and same(stage['currentPixelSha256'], before['steps'][slot % 2]['currentPixelSha256']),
                        'current displayed pixels after eviction')
            else:
                require(stage['rawMasterTargets'] == stage['uniqueRawPixelBuffers'] == stage['rawMasterStrongBytes'] == 0,
                        'retired target buffers')
        self.legacy = after
        self.notes.append('Six RAW paths, two source contents. Retained masters stayed within 512 MiB, not a process memory cap.')

    def check_scene(self):
        b = f'tests/scene{self.tag}/'
        binding = self.bound(b+'binding')
        write = self.load(b+'write')
        reopen = self.load(b+'reopen')
        require(binding['screenshotVisuallyReviewed'] and binding['sourceUnchangedAfterBothProcesses']
                and binding['buildScope'].startswith(f'tests{self.tag} source-bound ordinary Release')
                and binding['binarySha256'] == self.legacy['productionAssemblies'], 'same production components')
        require(write['bindings'] == reopen['bindings'] == binding['binarySha256']
                and same(write['sourceHash'], reopen['sourceHash']) and write['pid'] != reopen['pid']
                and write['status'] == reopen['status'] == 'PASS', 'source-bound independent processes')
        require(write['ordinaryRelease'] and write['diagnosticSceneDisabled'] and write['processingVersion'] == 8
                and write['workingSpace'] == 'LinearSRgbD65' and write['exposure'] == .7 and write['brushStrokes'] == 1
                and all(write[k] for k in ('actualPixelsChanged', 'nodeLocked', 'undoRedo', 'variantRestored',
                                           'nodeAndMaskThumbnails', 'saved'))
                and all(reopen[k] for k in ('recipeExact', 'variantExact', 'previewPixelsExact', 'fullTiffBytesExact'))
                and same(write['outputSha256'], reopen['outputSha256']), 'scene formal PV8 lifecycle')
        for phase, image in [('write', write['fullOutput']), ('reopen', reopen['inspection'])]:
            g = self.load(b + phase + '-guard')
            guard(g)
            require(g['exitCode'] == 0 and image['Width'] == 4608 and image['Height'] == 3072 and image['BitDepth'] == 16
                    and image['PixelComparisonPerformed'] and image['MaximumError'] == image['MeanAbsoluteError'] == 0,
                    'scene genuine full TIFF16 output and reload pixels')
        if self.tag == '05':
            v = self.bound('tests/graph-controls05')
            graph = v['receipt']
            guard(v['guard'])
            require(v['sourceUnchanged'] and same(graph['sourceSha256'], write['sourceHash'])
                    and graph['ProcessingVersion'] == 8 and graph['groupDips'] == 38 and graph['route']['HasMix']
                    and graph['sessionReload'] and graph['stableAfterSwitch'] and graph['undoRedo'], 'actual graph controls')
            self.notes.append('WPF product controls, locked group, A550 mask, separate process and full TIFF16 verified.')
            return
        v = self.bound('tests/graph-controls04')
        diagnosis = v['diagnosis']
        require(v['status'] == 'FAIL' and len(v['attempts']) == 2 and diagnosis['shape']['sameBytes']
                and not diagnosis['shape']['sameCase'] and diagnosis['productionAssemblies'] == binding['binarySha256']
                and diagnosis['error'].startswith('System.IO.InvalidDataException:'), 'retained failure diagnosis')
        for attempt in v['attempts']:
            guard(attempt['guard'])
            require(not attempt['sessionExists'] and attempt['lockExists'] and attempt['originalUnchanged']
                    and len(attempt['screenshots']) == 2 and any(t['outcome'] == 'Failed' and
                        t['name'] == 'PhotographerCanCreateParallelLinearGraphAndRecoverItFromLockedGroup'
                        for t in attempt['tests']), 'retained failed graph save')
        self.notes.append('FAIL: A550 menu import + PV8 save failed twice. Separate direct-load mask and TIFF16 lifecycle passed.')

    def check_configuration(self):
        build = self.bound(f'workflow/release{self.tag}/build', 'source')
        cms = self.bound(f'workflow/release{self.tag}/managed-final')
        require(len(build['projectConfigurations']) == 16 and
                set(build['projectConfigurations'].values()) == {'release', 'release_win-x64'}, '16 Release projects')
        require(sum(len(r['results']) for r in cms['runs']) == 24 and
                all(t['outcome'] == 'Passed' for r in cms['runs'] for t in r['results']), 'Release CMS')
        switch = self.load('release/switch'+self.tag)
        require(switch['oldSource'] == prior.SOURCES[f'{int(self.tag)-1:02}'] and switch['newSource'] == self.source and
                switch['workspaceUnchangedBeforeSmoke'] and switch['oldReleaseRetained'], 'workbench handover')
        self.notes.append('Release configuration, 24 independent CMS checks and entry history verified.')

    def check_operators(self):
        g = f'gpu/operators{self.tag}/'
        binding = self.bound(g+'binding')
        self.components(binding['components'])
        tests = self.load(g+'result')
        summary = self.bound(g+'summary')
        guard(self.load(g+'guard'))
        ops = {'identity-roundtrip','exposure','contrast','wb','mix-Normal','mix-Multiply',
               'mix-Screen','mix-Darken','mix-Lighten'}
        spaces = {'LinearProPhotoD50V2','LinearSRgbD65','ACEScgAP1D60'}
        require(same(tests['rawHash'],binding['sourceSha256'])
                and same(tests['coreSha'],binding['components']['RAWSelectionAssistant.Core.dll'])
                and same(tests['backendSha'],binding['components']['PixelTart.MatchV4.Dx12.dll'])
                and tests['status'] == summary['status'] == 'PASS'
                and summary['paths'] == len(tests['rows']) == len(summary['rows']) == 27
                and {(t['space'],t['op']) for t in tests['rows']} == {(w,o) for w in spaces for o in ops},
                'operator matrix')
        for row, item in zip(tests['rows'],summary['rows']):
            require(row['space'] == item['space'] and row['op'] == item['operator']
                    and [r['repeat'] for r in row['times']] == [0,1,2]
                    and all(r['timing']['Backend']=='DX12-PV8' and r['timing']['Tiles']>0 for r in row['times']),
                    'operator backend and repeats')
            for k in ('raw','numeric'):
                sample = row[k]
                require(sample == item[k] and sample['nonfinite']==0 and sample['maxScaled']<=.00002
                        and sample['pixels']==(63479 if k=='raw' else 12), 'operator error metrics')
            for k in ('UploadMs','DispatchMs','ReadbackMs','TotalMs'):
                require(isclose(median(t['timing'][k] for t in row['times'][1:]),item['warmMedianMs'][k]),
                        'operator transfer timing')
        for metric in ('maxAbs','maxScaled','maxRelativeAboveEpsilon','nearZeroMaxAbs'):
            require(summary[metric]==max(row[k][metric] for row in tests['rows'] for k in ('raw','numeric')),
                    'operator worst error')

    def check_dpi(self):
        base = f'tests/dpi{self.tag}/dpi{self.tag}-'
        d = self.bound(base+'summary')
        e = self.bound(base+'175')
        review = self.bound(base+'review')
        contracts = self.bound(base+'contracts')
        require(len(d['captures']) == d['count'] == 106 and len(e['captures']) == e['count'] == 8
                and d['sourceFilesUnchanged'] and e['sourceFilesUnchanged'] and d['allProcessesExited']
                and e['physicalDisplayAcceptance'] == 'NOT_RUN' and not review['physicalDisplayTested'], 'logical DPI scope')
        require(all(r['passed'] and r['processExited'] for r in d['captures'] + e['captures']) and
                sum(r['overlaps'] > 0 for r in d['captures']) == review['remainingOverlapScreens']
                and contracts['passed'] == contracts['total'] == 91, 'DPI assertions and retained warnings')
        self.notes.append('Logical scales only. Physical display switching remains unverified.')

    def run(self):
        self.check_package()
        self.check_entry()
        self.check_legacy_retention()
        self.check_scene()
        self.check_gpu_nodes()
        self.check_operators()
        self.check_performance()
        self.check_regression()
        if self.tag == '05':
            suite = self.tsv('tests/'+self.source[:8], 'candidate')
            cases = [row for row in suite if row['class'].endswith('.Rc82StagedRawSaveTests')]
            require(len(cases) == 4 and all(t['outcome']=='Passed' for t in cases), 'four new RAW save assertions')
            require(any(t['method']=='DesktopAndRealHttpPersistNotesTwentySelectionsNotificationsAndNewConfirmation'
                        and t['outcome']=='Passed' for t in suite), 'same-suite service dependency')
            self.notes.append('Four RAW persistence cases and the SelectionApi workflow were run in the full suite.')
        self.check_workflow()
        if self.tag == '05':
            flow = self.bound('workflow/release05/project')
            links = self.bound('workflow/release05/lineage')
            require(links['status'] == 'PASS' and links['project'] == flow['studio']['project']
                    and same(links['packagedCoreSha256'], self.package['binarySha256']['RAWSelectionAssistant.Core.dll'])
                    and links['selectionVersion'] == 1 and links['distinctExports'] == flow['studio']['linksAdded'] == 40
                    and all(links[k] == flow['client']['firstSelected'] == 20 for k in
                            ('uniqueSelections', 'originalsChecked', 'matchingEditVersions', 'compressedFiles', 'orderedZipEntries'))
                    and links['historyBytesEqual'] and links['localReceiptsUnchanged']
                    and same(links['zipSha256'], flow['studio']['ZipSha256']), 'delivery receipt continuity')
            self.notes.append('20 first-selection originals, 40 exports and 20 ordered ZIP entries matched local receipts.')
            mask = self.bound('workflow/release05/complex-mask')
            guard(mask['guard'])
            single = mask['isolated']
            require(mask['fullStatus'] == 'FAIL' and same(self.core_trx, mask['fullTrxSha256'])
                    and any(row['method'] == mask['test'] and row['outcome'] == 'Failed' for row in suite)
                    and mask['isolatedTest'] == 'Passed' and mask['guard']['exitCode'] == 0
                    and single['firstFrameMs'] < 1000 and single['duringFrames'] >= 2 and single['last'] == 99
                    and single['maxConcurrency'] == 1, 'separate mask observations')
            before = self.bound('workflow/release05/build', 'source')
            after = self.bound('tests/warning05', 'productCommit')
            guard(after['guard'])
            require(before['projectConfigurations'] == after['projectConfigurations']
                    and after['warnings'] == sum(after['warningCodes'].values()) == 487
                    and before['warningCodes'] == dict(after['warningCodes'], CS8604=1)
                    and after['errors'] == after['guard']['exitCode'] == 0
                    and len({t['name'] for t in after['tests']}) == len(after['tests']) == 6
                    and all(t['outcome']=='Passed' for t in after['tests']) and after['sourceUnchanged'],
                    'separate test-only assertion rebuild')
            self.notes.append('Full complex-mask timing failure retained. Single-method and test-only rebuild results separate.')
        self.check_configuration()
        self.check_dpi()
        return dict(evidenceStatus='PASS', sourceCommit=self.source, tag=self.tag,
                    regression=self.regression, notes=self.notes)


if __name__ == '__main__':
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--source')
    p.add_argument('--tag', choices=['04', '05'], default='04')
    for key in ('package', 'archive', 'experience', 'shortcut', 'screenshot'):
        p.add_argument('--'+key, type=Path)
    print(json.dumps(ReleaseAudit(p.parse_args()).run(), ensure_ascii=False, indent=2))

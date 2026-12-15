"""Read-only consistency check for the published RC8 evidence and optional Windows ZIP.

This never reruns a product test. A consistent record still contains failed cases.
"""
import argparse
import csv
import hashlib
import json
from math import ceil, isclose
from pathlib import Path
from statistics import median
from zipfile import ZipFile


ROOT = Path(__file__).resolve().parent
SOURCE = '311c220b0759be854390d9c27ddaf1a89dfbf982'
ARCHIVE = '4767ec1f95b72b1d788ad68673d24556903facfda4809dc5c2db104e2a52782d'


def require(condition, label):
    if not condition:
        raise ValueError(label)


def load(name):
    return json.loads((ROOT / (name + '.json')).read_bytes())


def bound(name, key='sourceCommit'):
    record = load(name)
    require(record[key] == SOURCE, name + ' version')
    return record


def check_package(path):
    package = bound('release/package05')
    files = bound('release/file-check05')
    entry = bound('color/release05/entry-summary')
    require(package['sha256'] == files['archiveSha256'] == ARCHIVE, 'ZIP identity')
    require(package['extractedFiles'] == files['bothArchiveAndExtractionMatched'] == 853
            and files['sha256PerFile'] and files['extraOrMissingFiles'] == 0, 'file count')
    require(entry['binarySha256'] == package['binarySha256'] and entry['actualShortcutOpened']
            and entry['appExitCode'] == 0 and entry['priorShortcutsUnchanged']
            and entry['integrity'] and entry['foreignKeys'], 'desktop shortcut')
    if path:
        with path.open('rb') as stream:
            require(hashlib.file_digest(stream, 'sha256').hexdigest() == ARCHIVE, 'local ZIP digest')
        with ZipFile(path) as archive:
            require(len(archive.infolist()) == len(set(archive.namelist())) == 853
                    and archive.testzip() is None, 'local ZIP contents')
            binaries = {f'GuangJing-x64/{k}': v for k, v in package['binarySha256'].items()}
            binaries[package['service']] = package['serviceSha256']
            for name, digest in binaries.items():
                require(hashlib.sha256(archive.read(name)).hexdigest() == digest, 'packaged binary')
    return package


def check_project(package):
    scenario = bound('tests/project05')
    capture, client, studio = (scenario[k] for k in ('capture', 'client', 'studio'))
    database = bound('tests/database05')
    project = database['project']
    require(project and project == capture['projectId'] == client['workflowProjectId'] == studio['project']
            and capture['libraryId'] == studio['LibraryId'], 'project and library')
    require(len(set(capture['lookIds'])) == 5 and len(set(capture['shotIds'])) == 10
            and capture['count'] == capture['filed'] == 104 and capture['unassigned'] == 0
            and capture['originalSourcesUnchanged'] and capture['watchedSourcesUnchanged']
            and capture['allAssignmentsConfirmed'] and capture['reopenedInNewProcess'], 'capture')
    for key in ('capture', 'studio'):
        db = database[key]
        require(db['integrity'] == 'ok' and db['foreignKeyViolations'] == 0 and db['unchanged'], key)
    sessions = load('client/packaged-service05')
    require(len(sessions) == 3 and all(s['checkoutAtReplay'] == SOURCE and not s['productOrTestsDirty']
            and s['serverSha256'].lower() == package['serviceSha256'] for s in sessions), 'service')
    albums = [client, *(s['result'] for s in sessions)]
    require(len({a['albumId'] for a in albums}) == 4, 'fresh albums')
    for album in albums:
        require(album['workflowProjectId'] == project and album['sourceCount'] == 100
                and album['firstSelected'] == album['organizedFiles'] == 20 and album['comments'] == 3
                and album['secondSelected'] == 19 and album['confirmations'] == 2
                and album['logicalCollections'] == album['persistedNotifications'] == 1
                and all(album[k] for k in ('sourcesIntact', 'duplicateCopySafe', 'foreignOutputPreserved',
                                           'offlineRejected')), 'selection and resubmission')
    delivery = bound('delivery/independent-check05', 'source')
    require(studio['selected'] == studio['verifiedOriginals'] == delivery['originalIdsVerified'] == 20
            and studio['linksAdded'] == delivery['distinctExportIds'] == database['studio']['roles']['StudioExport'] == 40
            and studio['reopen'] and studio['distinctMainAndActive'], 'derivatives')
    for fmt in ('jpeg', 'tiff', 'compressed'):
        require(delivery[fmt]['count'] == delivery[fmt]['embeddedIcc'] == 20, fmt)
    require(delivery['tiff']['tiffBits'] == {'(16, 16, 16, 16)': 20} and delivery['verifiedUncompressedFiles'] == 20
            and delivery['zipSha256'] == studio['ZipSha256'] and delivery['draftZipMatches']
            and delivery['unsentHeader'] and not delivery['draftHasRecipients'], 'delivery')


def check_recovery_and_graph(package):
    core = package['binarySha256']['RAWSelectionAssistant.Core.dll']
    recovery = bound('recovery/release05')
    cases = recovery['cases']
    require(recovery['coreSHA256'] == core and len(cases) == 8 and {c['stage'] for c in cases} == {
        'before', 'copying', 'staged', 'verified', 'published', 'journaled', 'recorded', 'recovery-crash'}, 'exit cases')
    for case in cases:
        result = case['result']
        require(result['coreSha256'].lower() == core and result['success'] and result['safety'] == 'PASS'
                and result['visibleAfter'] == result['completedLedgerEntries'] == 3
                and len(result['checks']) == 8 and all(result['checks'].values())
                and result['retryCount'] == (2 if case['stage'] == 'recovery-crash' else 1), case['stage'])
    graph = bound('color/nodes-release05/result')
    require(graph['coreSha256'].lower() == core and graph['serialExact'] and graph['saveReloadExact']
            and graph['inputUnchanged'] and graph['tiff']['exactReload'] and graph['tiff']['BitsPerSample'] == 16
            and [s['hits'] for s in graph['stages']] == [0, 2, 4, 0, 4], 'node render')
    page = bound('color/graph-page05-final')
    require(page['releasePackageComponents'] == package['binarySha256'] and page['sourceUnchanged']
            and page['receipt']['ProcessingVersion'] == 8 and all(page['receipt'][k] for k in (
                'undoRedo', 'sessionReload', 'stableAfterSwitch', 'connectedSourceMenu')), 'node controls')


def check_quantiles(values, observed):
    p95 = sorted(values)[ceil(len(values) * 0.95) - 1]
    require(observed['n'] == len(values) and isclose(observed['p50'], median(values), abs_tol=0.0001)
            and isclose(observed['p95'], p95, abs_tol=0.0001), 'latency percentiles')


def check_performance(package):
    base = 'performance/release05/'
    data = bound(base + 'measurements')
    binding = bound(base + 'binding')
    require(binding['binarySha256'] == package['binarySha256'] and binding['packageArchiveSha256'] == ARCHIVE
            and binding['manifestSha256'] == data['manifestSha256'], 'performance version')
    require(len(data['originalArrows']) == 2, 'independent rounds')
    for index, report in enumerate(data['originalArrows'], start=1):
        trace = bound(base + f'stages-arrows-final0{index}')
        require(report == bound(base + f'report-arrows-final0{index}') and report['status'] == 'PASS'
                and trace['executableSHA256'] == binding['binarySha256']['KitaoPhotoSelector.exe']
                and trace['packageManifestSHA256'] == report['manifestSha256'] == data['manifestSha256'], 'arrow binding')
        switch = report['receipt']['switch']
        delays = []
        for n, row in enumerate(trace['rows']):
            require(row['key'] == n + 1 and len(row['observed']) == 1 and row['windowHasDrawing']
                    and row['observed'][0]['target'] == row['expected'] == 'AB'[n % 2], 'arrow target')
            delays.append(row['observed'][0]['delayMs'])
        require(len(delays) == switch['actions'] == 32 and delays == switch['inputToDrawingMs'], '32 drawings')
        check_quantiles(delays, trace['inputToCorrectDrawing'])
        gallery = bound(base + f'gallery-5000-0{index}', 'source')
        require(len(gallery['rows']) == 1 and gallery['driverSha256'] == binding['galleryDriverSha256'], 'gallery driver')
        page, = gallery['rows']
        result = page['result']
        require(result['count'] == result['distinctIds'] == 5000 and len(result['samples']) == 80
                and result['tail'] and result['returned'] and page['sourceDbUnchanged'] and page['backupIntegrity']
                and page['pendingAfterClose'] == result['pendingAtClose'] == 0, 'gallery')
    strict = load(base + 'strict-native-gestures')
    require(len(strict) == 3 and load(base + 'highlights-first-failure')['status'] == 'FAIL', 'preserve failed attempt')
    exposure = bound(base + 'report-exposure-final01')
    require(exposure == data['exposureOriginalVerifier'] and exposure['status'] == 'PASS', 'exposure replay')
    require([r['tool'] for r in data['results']] == ['exposure', 'temperature', 'highlights', 'shadows'], 'tools')
    for index, row in enumerate(data['results']):
        gestures = row['gestures']
        require(row['version'] == '2.3.0+' + SOURCE and row['observedSafetyChecks'] and row['twoGiBGuardRespected']
                and len(gestures) == (3 if index else 6) and not row['guard']['stop'] and row['guard']['ExitCode'] == 0
                and all(g['wrongTargetDraws'] == 0 and g['finalMatchesReleaseValue'] and g['firstMatchingFinalObserved']
                        and g['observedRevertsAfterFirstMatchingFinal'] == 0 for g in gestures), row['tool'])
        for key in ('firstChangeMs', 'releaseToFinalMs'):
            check_quantiles([g[key] for g in gestures], row[key])
        if index:
            native = strict[index - 1]
            require(native['tool'] == row['tool'] and native['productPid'] == row['observedProcessId']
                    and native['reopen']['passed'] and len(native['nativeGestureChecks']) == 3
                    and all(g['samePhoto'] and g['dragOk'] and g['pixelsChanged'] for g in native['nativeGestureChecks']),
                    'native gestures')


def check_regression():
    suite = 'tests/311c220b/'
    results = bound(suite + 'results', 'source')
    projects = results['projects']
    require(len(projects) == 6 and all(p['sourceCommit'] == SOURCE for p in projects), 'suite binding')
    require(results['allDotnet'] == dict(Passed=4015, Failed=94, NotExecuted=101, total=4210)
            and results['service'] == {'Passed': 4}, 'recorded outcomes')
    for key, count in results['rc8'].items():
        require(sum(p[key] for p in projects) == count, key)
        require(count + (4 if key in ('Passed', 'total') else 0) == results['allDotnet'][key], 'service totals')
    with (ROOT / suite / 'rc7-to-rc8.tsv').open(encoding='utf-8-sig', newline='') as stream:
        changed = list(csv.DictReader(stream, delimiter='\t'))
    failures = [r for r in changed if r['after'] == 'Failed']
    new = [r for r in failures if r['before'] == 'Passed']
    require(len(failures) == 94 and len(new) == 4 and all(r['category'] == 'reparse-link-creation-privilege'
            for r in new) and sum(r['before'] == 'Absent' and r['after'] == 'Passed' for r in changed) == 35,
            'retained failure rows')
    with (ROOT / suite / 'not-run.tsv').open(encoding='utf-8-sig', newline='') as stream:
        unrun = list(csv.DictReader(stream, delimiter='\t'))
    require(len(unrun) == 101 and all(r['outcome'] == 'NotExecuted' for r in unrun), 'unrun cases')
    build = bound('tests/checks05', 'source')
    require(build['errors'] == 0 and build['warnings'] == sum(build['byWarning'].values()) == 487
            and build['node']['passed'] == 5 and build['node']['failed'] == 0, 'Release and Node')
    core = bound('recovery/core-tests05')
    require(core['trxSha256'] == next(p['sha256'] for p in projects if p['project'] == 'RAWSelectionAssistant.Tests')
            and sorted(len(items) for items in core['tests'].values()) == [5, 15, 18]
            and all(r['outcome'] == 'Passed' for rows in core['tests'].values() for r in rows), 'Core subset')
    for key, expected in [('summary', 106), ('175', 8)]:
        dpi = bound('client/dpi05-' + key)
        require(dpi['count'] == len(dpi['captures']) == expected and all(row['passed'] and row['processExited']
                for row in dpi['captures']), 'logical DPI ' + key)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--archive', type=Path, help='Also verify a local Windows candidate ZIP')
    args = parser.parse_args()
    package = check_package(args.archive)
    check_project(package)
    check_recovery_and_graph(package)
    check_performance(package)
    check_regression()
    print('RC8 evidence consistent with', SOURCE, 'including 94 failures and 101 unexecuted tests.')
    print('Local candidate ZIP verified.' if args.archive else 'Local candidate ZIP not supplied.')

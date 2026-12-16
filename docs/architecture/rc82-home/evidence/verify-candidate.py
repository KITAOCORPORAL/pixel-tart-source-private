"""Read-only RC8.2 evidence audit. Evidence consistency PASS does not erase retained test FAIL.
No test execution, database write, browser, or receipt rewriting. Optional ZIP verification is streaming.
"""
import argparse
import collections
import csv
import hashlib
import json
from math import ceil, isclose
from pathlib import Path
from statistics import median
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parent
SOURCES = {'02': '53116ee796790196144caf9aaa2bf6d52457c623',
           '03': 'd5f856a8d6bebf41e4a9148be0aac1747d397f71'}
COUNTS = {'02': 4240, '03': 4243}


def require(value, label):
    if not value:
        raise ValueError(label)


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def windows_report_digest(path):
    # These hashes were captured on the original CRLF bytes. Git normally stores LF.
    raw = path.read_bytes()
    if b'\r' not in raw:
        raw = raw.replace(b'\n', b'\r\n')
    return hashlib.sha256(raw).hexdigest()


def same(a, b):
    return isinstance(a, str) and isinstance(b, str) and a.lower() == b.lower()


def quantiles(values, observed):
    require(values and observed['n'] == len(values), 'quantile sample count')
    require(isclose(observed['p50'], median(values), abs_tol=0.0001)
            and isclose(observed['p95'], sorted(values)[ceil(len(values)*.95)-1], abs_tol=0.0001),
            'quantiles differ from actual samples')


def guard(row):
    require(row.get('limitBytes', 2**31) == 2**31 and row.get('samples', 0) > 0
            and not row.get('stopped', row.get('stop', row.get('guardHit', False))), '2GiB guard')


class Audit:
    def __init__(self, args):
        self.args = args
        self.tag = args.tag
        self.source = args.source or SOURCES[self.tag]
        require(self.source == SOURCES[self.tag], 'tag/source lock differs')
        self.notes = []

    def load(self, name):
        return json.loads((ROOT / (name + '.json')).read_bytes())

    def bound(self, name, key='sourceCommit'):
        data = self.load(name)
        require(data[key] == self.source, name + ' source')
        return data

    def components(self, images):
        for name, value in images.items():
            require(same(value, self.package['files']['GuangJing-x64/'+name]['sha256']), name + ' package hash')

    def check_package(self):
        t = self.tag
        self.package = p = self.bound('release/package'+t)
        v = self.bound('release/verified'+t)
        require(p['verifiedEveryFile'] and len(p['files']) == p['extractedFiles'] == 853
                and v['bothArchiveAndExtractionMatched'] == 853 and v['sha256PerFile']
                and v['extraOrMissingFiles'] == 0 and same(p['sha256'], v['archiveSha256'])
                and p['extractedBytes'] == v['contentBytes'] == sum(f['bytes'] for f in p['files'].values()),
                'package verification receipt')
        self.components(p['binarySha256'])
        require(same(p['serviceSha256'], p['files'][p['service']]['sha256']), 'service package image')
        if self.args.package:
            local = json.loads(self.args.package.read_bytes())
            require(local == p, 'specified actual package differs from locked evidence package')
            self.package_hash = digest(self.args.package)
        else:
            self.package_hash = None
        if self.args.archive:
            require(self.args.archive.stat().st_size == p['archiveBytes']
                    and same(digest(self.args.archive), p['sha256']), 'ZIP archive hash/length')
            with ZipFile(self.args.archive) as z:
                require(len(z.infolist()) == len(set(z.namelist())) == 853
                        and set(z.namelist()) == set(p['files']), 'ZIP file set')
                for name, info in p['files'].items():
                    require(z.getinfo(name).file_size == info['bytes'], 'ZIP entry length: '+name)
                    with z.open(name) as stream:
                        require(same(hashlib.file_digest(stream, 'sha256').hexdigest(), info['sha256']),
                                'ZIP entry SHA: '+name)
            self.notes.append('All 853 ZIP entry lengths and SHA-256 values verified.')

    def check_entry(self):
        t = self.tag
        entry = self.bound('release/entry'+t)
        require(entry['status'] == 'PASS' and entry['binarySha256'] == self.package['binarySha256']
                and all(entry[k] for k in ('actualShortcutOpened', 'nonInputDesktop', 'workbenchVisible',
                       'noStartupHook', 'noRegressionMemoryStop', 'noServiceStarted', 'activeRetired',
                       'priorShortcutsUnchanged')) and entry['appExitCode'] == 0, 'actual shortcut receipt')
        capture = self.load('release/capture'+t)
        require(capture['source'] == '2.3.0+'+self.source and capture['status'] == 'PASS'
                and capture['exitCode'] == 0 and capture['visuallyReviewed'] and capture['nonInputDesktop']
                and capture['ordinarySelfContainedExe'] and capture['workbenchVisible'], 'actual screenshot source')
        if not entry['captureAvailable']:
            require(entry['captureFailure'] and entry['captureSha256'] is None, 'failed ordinary capture retained')
            self.notes.append('Ordinary no-hook shortcut capture unavailable; separate read-only-hook screenshot is distinguished.')
        if self.args.experience:
            profile = json.loads((self.args.experience/'profile.json').read_bytes())
            require(profile['sourceCommit'] == self.source and profile['sha256'] == self.package['binarySha256'],
                    'live experience profile')
        if self.args.shortcut:
            require(same(digest(self.args.shortcut), entry['shortcutSha256']), 'live .lnk SHA')
        if self.args.screenshot:
            require(same(digest(self.args.screenshot), capture['captureSha256']), 'live screenshot SHA')
        self.capture = capture

    def check_gpu_nodes(self):
        b = 'gpu/release'+self.tag+'/'
        binding = self.bound(b+'binding'); self.components(binding['components'])
        x = self.load(b+'result'); summary = self.bound(b+'summary')
        require(x['status'] == summary['status'] == 'PASS'
                and same(x['coreSha'], binding['components']['RAWSelectionAssistant.Core.dll'])
                and same(x['backendSha'], binding['components']['PixelTart.MatchV4.Dx12.dll'])
                and same(x['rawHash'], binding['sourceSha256']), 'GPU actual image/input')
        spaces = {'LinearProPhotoD50V2', 'LinearSRgbD65', 'ACEScgAP1D60'}
        blends = {'Normal', 'Multiply', 'Screen', 'Darken', 'Lighten'}
        require(len(x['rows']) == 15 and {(r['space'],r['blend']) for r in x['rows']} ==
                {(s,m) for s in spaces for m in blends}, '15 GPU graphs')
        require(all(r['error']['nonfinite'] == 0 and r['error']['maxScaled'] <= .00002
                    for r in x['rows']) and summary['maxAbs'] == max(r['error']['maxAbs'] for r in x['rows']), 'GPU float gate')
        failures = x['fallbackRows']
        require(len(failures) == 6 and {r['kind'] for r in failures} ==
                {'unavailable','allocation','dispatch','nonfinite','size','cancel'}, 'GPU fallback scenarios')
        for r in failures:
            require(r['Calls'] == 1 and (r.get('cancellationPropagated') if r['kind']=='cancel'
                    else r['cpuExact'] and r['inputUnchanged']), 'fallback must not repeat color conversion')
        require(x['preCancelled'] and x['inFlightCancelled'] and x['cancelMs'] >= 0
                and summary['cancelMs'] == x['cancelMs'], 'GPU cancellation')
        guard(self.load(b+'guard'))
        n = self.bound(b+'nodes-result'); nb = self.bound(b+'nodes-binding')
        self.components(nb['loadedPublishedComponents'])
        require(n['status'] == 'PASS' and same(n['coreSha256'], self.package['binarySha256']['RAWSelectionAssistant.Core.dll'])
                and n['inputUnchanged'] and nb['rawUnchanged'] and n['serialExact'] and n['saveReloadExact']
                and n['tiff']['exactReload'] and n['tiff']['BitsPerSample'] == 16
                and n['Width'] == n['tiff']['Width'] == 4608 and n['Height'] == n['tiff']['Height'] == 3072
                and [r['hits'] for r in n['stages']] == [0,2,4,0,4]
                and len(nb['tiffFileHashes']) == 2 and len(set(nb['tiffFileHashes'])) == 1
                and same(nb['sourceSha256'], n['inputSha256']) and all(r['exact'] for r in n['stages']), 'RAW full precision/cache')

    def check_split_reports(self, b, x):
        # The third package retained a failed temperature run and separately
        # summarized four complete runs. Do not mix the original/retry events.
        idx = self.bound(b+'inputs-checked')
        fail = self.bound(b+'temperature-first-failure')
        retry = x['temperatureOriginalFailure']
        require(retry['status'] == fail['status'] == 'FAIL' and fail['productExit'] == -1
                and retry['original'] == fail['group'] == 'tools/temperature'
                and retry['replacement'] == 'tools/temperature02' and not retry['crossGestureSplice']
                and not fail['crossGestureSplice'] and idx['failedTemperatureOriginalLogsVerified']
                and idx['sources']['temperature']['folder'] == 'tools/temperature02/drag-evidence'
                and same(windows_report_digest(ROOT/b/'measurements.json'),idx['measurementSha256']),
                'original capture failure and complete independent retry')
        require(all(idx['sources'][r['tool']]['logs'] == r['sourceLogsSha256'] for r in x['results'])
                and [len(r['gestures']) for r in x['results']] == [6,3,3,3]
                and not same(idx['sources']['temperature']['logs']['drawing.jsonl'],fail['originalFiles']['drawingSha256']),
                'four independent log sets')
        reports = {}
        for name, sha in idx['reportFiles'].items():
            record = self.bound(b+name)
            require(same(windows_report_digest(ROOT/b/(name+'.json')),sha)
                    and same(record['manifestSha256'],idx['manifestSha256'])
                    and record['status'] == 'PASS', 'original native verification reports')
            reports[name] = dict(report=record,sha256=sha)
        exposure = reports['report-exposure-final01']['report']
        receipt = exposure['receipt']
        require(receipt['rawHashesUnchanged'] and receipt['repeatedReopens']==2
                and same(receipt['drawingLogSHA256'],idx['sources']['exposure']['logs']['drawing.jsonl'])
                and same(receipt['inputLogSHA256'],idx['sources']['exposure']['logs']['input.jsonl'])
                and [(g['firstPostedMoveToChangedDrawMs'],g['releaseToFullPreviewMs']) for g in receipt['gestures']]
                == [(g['firstChangeMs'],g['releaseToFinalMs']) for g in x['results'][0]['gestures']],
                'exposure independent verifier and gesture samples')
        return dict(x, manifestSha256=idx['manifestSha256'], exposureOriginalVerifier=exposure,
                    arrows=[reports['report-arrows-final01'],reports['report-arrows-final02']])

    def check_performance(self):
        b = 'performance/release'+self.tag+'/'
        x = self.bound(b+'measurements'); binding = self.bound(b+'binding')
        if self.tag == '03':
            x = self.check_split_reports(b, x)
        require(binding['binarySha256'] == self.package['binarySha256']
                and same(binding['packageManifestSha256'], x['manifestSha256'])
                and (self.package_hash is None or same(self.package_hash, x['manifestSha256']))
                and same(binding['screenshotSha256'], self.capture['captureSha256'])
                and binding['screenshotSource'] == self.capture['source'], 'performance same package/screenshot')
        require(len(x['arrows']) == 2, 'two 32-key rounds')
        for i, record in enumerate(x['arrows'], 1):
            name = b+f'report-arrows-final0{i}'; report = self.bound(name)
            require(record['report'] == report and same(windows_report_digest(ROOT/(name+'.json')), record['sha256']), 'arrow receipt digest')
            trace = self.bound(b+f'stages-arrows-final0{i}')
            require(report['status'] == 'PASS' and all(trace[k] for k in
                    ('launchMatchesManifest','observerMatchesLaunch','traceMatchesLaunch'))
                    and same(trace['executableSHA256'], self.package['binarySha256']['KitaoPhotoSelector.exe'])
                    and same(trace['packageManifestSHA256'], x['manifestSha256'])
                    and same(trace['reportSHA256'], record['sha256']), 'arrow actual executable')
            delays=[]
            for k, row in enumerate(trace['rows'],1):
                require(row['key'] == k and len(row['observed']) == 1 and row['windowHasDrawing']
                        and row['observed'][0]['target'] == row['expected'] == 'AB'[(k-1)%2], 'correct arrow drawing')
                delays.append(row['observed'][0]['delayMs'])
            switch = report['receipt']['switch']
            require(len(delays) == switch['actions'] == switch['displayCount'] == 32
                    and delays == switch['inputToDrawingMs'] and report['receipt']['rawHashesUnchanged'], '32 actual drawings')
            quantiles(delays,trace['inputToCorrectDrawing'])
            require(trace['windowsWithCorrectFrame']==32 and not trace['emptyWindows'] and trace['wrongTargetObservations']==0,
                    'no missing or wrong arrow windows')
        require([r['tool'] for r in x['results']] == ['exposure','temperature','highlights','shadows']
                and sum(len(r['gestures']) for r in x['results']) == 15, '15 tool gestures')
        require(self.bound(b+'report-exposure-final01') == x['exposureOriginalVerifier'], 'exposure independent report')
        for row in x['results']:
            require(row['version'] == '2.3.0+'+self.source and row['observedSafetyChecks']
                    and row['twoGiBGuardRespected'] and not row['guard']['stop'] and row['guard']['ExitCode'] == 0
                    and row['absoluteSavedDifference'] == 0 and row['reopens'], 'tool safety/save/reopen')
            for gesture in row['gestures']:
                require(gesture['wrongTargetDraws']==0 and gesture['finalMatchesReleaseValue']
                        and gesture['firstMatchingFinalObserved'] and gesture['observedRevertsAfterFirstMatchingFinal']==0,
                        'tool final frame')
            for key in ('firstChangeMs','releaseToFinalMs'):
                quantiles([g[key] for g in row['gestures']],row[key])
        enhanced=self.load(b+'highlights-enhanced-analysis')
        require(enhanced['version']=='2.3.0+'+self.source and len(enhanced['gestures'])==3, 'enhanced same product')
        for g in enhanced['gestures']:
            require(g['fullHashDraws']==g['drawObjectsHeld']==g['evidenceDraws']
                    and g['fullDistinctHashes']>1 and g['publicationOrderRegression']==0
                    and g['fullHashDraws']<=g['valueEvents'], 'enhanced actual image changes')
        restored=self.load(b+'restored-neighbor-trace')
        require(len(restored)==2 and all(r['source']==self.source and any(e['stage']=='RestoredNeighborHit'
                for e in r['events']) for r in restored), 'restored neighbor evidence')

    def check_gallery(self):
        b = 'gallery/' if self.tag=='02' else 'gallery/release'+self.tag+'/'
        scope=self.bound(b+'scope')
        require([c['size'] for c in scope['cases']]==[100,1000,5000]
                and all(c['distinctByteContents']==100 and c['repeatedEntries']==c['size']-100 for c in scope['cases']),
                'mixed source repetitions recorded')
        for g in scope['guards']: guard(g)
        expected=[[100,1000,5000],[5000]]
        for i, sizes in enumerate(expected,1):
            report=self.bound(b+f'round0{i}','source'); self.components(report['bindings'])
            require(report['nonInputDesktop'] and [r['result']['count'] for r in report['rows']]==sizes, 'gallery sizes')
            for row in report['rows']:
                x=row['result']; values=[s['ms'] for s in x['samples']]
                require(x['count']==x['distinctIds'] and len(values)==80 and x['tail'] and x['returned']
                        and x['cacheMax']<=x['budget'] and x['peakRealized']<x['count']
                        and row['sourceDbUnchanged'] and row['backupIntegrity']
                        and row['pendingAfterClose']==x['pendingAtClose']==0 and row['providerAfterCloseBytes']==0,
                        'gallery identity/cache/close')
                quantiles(values,dict(n=len(values),p50=row['pageP50Ms'],p95=row['pageP95Ms']))

    def check_workflow(self):
        b='workflow/release'+self.tag+'/'
        project=self.bound(b+'project'); db=self.bound(b+'databases'); c=project['capture']; client=project['client']; studio=project['studio']
        require(c['projectId']==client['workflowProjectId']==studio['project']==db['project']
                and c['libraryId']==studio['LibraryId']==db['library'], 'same workflow identities')
        require(len(set(c['lookIds']))==5 and len(set(c['shotIds']))==10 and c['count']==c['filed']==104
                and c['unassigned']==0 and all(c[k] for k in ('originalSourcesUnchanged','watchedSourcesUnchanged',
                    'allAssignmentsConfirmed','reopenedInNewProcess','sameNamedAcrossSessions')), 'capture replay')
        # Capture/studio test builds are distinct from published images: retain scope, do not assert identical binary SHA.
        for key in ('capture','studio'):
            require(db[key]['integrity']=='ok' and db[key]['foreignKeyViolations']==0 and db[key]['unchanged'], 'read-only DB audit')
        service=self.load(b+'packaged-service')
        require(service['checkoutAtReplay']==self.source and not service['productOrTestsDirty']
                and same(service['serverSha256'],self.package['serviceSha256']), 'packaged SelectionApi')
        for album in (client,service['result']):
            require(album['workflowProjectId']==db['project'] and album['sourceCount']==album['distinctSourceHashes']==100
                    and album['firstSelected']==album['organizedFiles']==20 and album['secondSelected']==19
                    and album['comments']==3 and album['confirmations']==2
                    and album['logicalCollections']==album['persistedNotifications']==1
                    and all(album[k] for k in ('sourcesIntact','duplicateCopySafe','foreignOutputPreserved','offlineRejected')),
                    'selection confirmation/resubmission')
        decoded=self.bound(b+'decoded','source')
        require(studio['selected']==studio['verifiedOriginals']==decoded['originalIdsVerified']==20
                and studio['linksAdded']==decoded['distinctExportIds']==db['studio']['roles']['StudioExport']==40
                and studio['reopen'] and studio['distinctMainAndActive'], 'original/export lineage')
        for fmt in ('jpeg','tiff','compressed'):
            require(decoded[fmt]['count']==decoded[fmt]['embeddedIcc']==20, 'delivery '+fmt)
        require(decoded['verifiedUncompressedFiles']==20 and decoded['draftZipMatches'] and decoded['unsentHeader']
                and not decoded['draftHasRecipients'] and same(decoded['zipSha256'],studio['ZipSha256']), 'draft delivery')
        require(decoded['tiff']['tiffBits']=={'(16, 16, 16, 16)':20}, 'actual TIFF16 output')
        recovery=self.bound(b+'recovery'); self.components(recovery['components'])
        require(same(recovery['coreSHA256'],self.package['binarySha256']['RAWSelectionAssistant.Core.dll'])
                and len(recovery['cases'])==8 and {c['stage'] for c in recovery['cases']}==
                {'before','copying','staged','verified','published','journaled','recorded','recovery-crash'}, '8 recovery cases')
        for case in recovery['cases']:
            r=case['result'];require(r['safety']=='PASS' and r['success'] and all(r['checks'].values())
                and r['visibleAfter']==r['completedLedgerEntries']==3
                and r['retryCount']==(2 if case['stage']=='recovery-crash' else 1), 'file recovery evidence')
        identity=self.bound(b+'identity')
        require(len(identity['tests'])==26 and all(r['outcome']=='Passed' for r in identity['tests']), '26 identity/safety cases')
        require(len({(r['suite'],r['test']) for r in identity['tests']})==26, '26 distinct safety rows')
        require(same(identity['trxSha256'],self.core_trx), 'identity subset actual full Core TRX')
        for g in self.bound(b+'guards')['launches'].values(): guard(g)
        build=self.bound(b+'build','source')
        require(build['errors']==0 and build['warnings']==sum(build['warningCodes'].values())
                and build['node']['total']==build['node']['pass']==5 and build['node']['fail']==0, 'Release/mini-client build')

    def tsv(self, base, name):
        with (ROOT/base/(name+'.tsv')).open(encoding='utf-8-sig',newline='') as stream:
            return list(csv.DictReader(stream,delimiter='\t'))

    def check_regression(self):
        b='tests/'+self.source[:8]
        r=self.bound(b+'/results'); projects=r['projects']
        require(len(projects)==6 and len({p['project'] for p in projects})==6
                and all(p['sourceCommit']==self.source for p in projects), 'six regression projects')
        for key in ('total','Passed','Failed','NotExecuted'):
            require(sum(p[key] for p in projects)==r['rc82'][key], 'six-project totals: '+key)
        require(r['rc82']['total']==COUNTS[self.tag], 'tag expected complete regression count')
        service=r['serviceSeparate']['counts']
        require(service==dict(total=4,Passed=4,Failed=0,NotExecuted=0), 'four separate service tests')
        cases=self.tsv(b,'candidate'); counts=collections.Counter(x['outcome'] for x in cases)
        require(len(cases)==r['rc82']['total'] and all(counts[k]==r['rc82'][k] for k in ('Passed','Failed','NotExecuted')),
                'candidate rows/outcomes')
        for project in projects:
            items=[row for row in cases if row['project']==project['project']]
            outcomes=collections.Counter(row['outcome'] for row in items)
            require(len(items)==project['total'] and all(outcomes[key]==project[key]
                    for key in ('Passed','Failed','NotExecuted')), 'individual project count: '+project['project'])
        failed=self.tsv(b,'failed'); unrun=self.tsv(b,'not-run'); changes=self.tsv(b,'rc8-to-rc82')
        require(len(failed)==counts['Failed'] and all(x['outcome']=='Failed' for x in failed)
                and len(unrun)==counts['NotExecuted'] and all(x['outcome']=='NotExecuted' for x in unrun), 'retained failure/not-run rows')
        identity_key=lambda row:(row['project'],row['class'],row['method'],row['row_name'])
        require(collections.Counter(identity_key(row) for row in failed)==collections.Counter(identity_key(row) for row in cases if row['outcome']=='Failed')
                and collections.Counter(identity_key(row) for row in unrun)==collections.Counter(identity_key(row) for row in cases if row['outcome']=='NotExecuted'), 'exact failed/not-run case identities')
        require(collections.Counter(x['before']+'->'+x['after'] for x in changes)==r['transition']
                and sum(r['failureCategories'].values())==len(failed) and r['missingOldOccurrences']==0,
                'baseline transitions/categories')
        for g in r['guards']: guard(g)
        self.core_trx=next(p['sha256'] for p in projects if p['project']=='RAWSelectionAssistant.Tests')
        self.regression=dict(r['rc82']); self.regression['servicePassed']=4
        self.regression['allDotnetTotal']=r['rc82']['total']+4
        self.regression['allDotnetPassed']=r['rc82']['Passed']+4
        require((r['status']=='FAIL')==(r['rc82']['Failed']>0), 'full regression FAIL remains visible')
        self.notes.append(f"Full six-project regression retains {counts['Failed']} failures and {counts['NotExecuted']} unexecuted; service 4/4 separately.")

    def check_dense_third(self):
        x = self.bound('performance/dense03/result')
        self.components(x['binding']['binarySha256'])
        require(same(x['binding']['manifestSha256'], self.package_hash or
                     windows_report_digest(ROOT/'release/package03.json'))
                and x['binding']['steps'] == 42 and x['binding']['requestedSleepMs'] == 12,
                'dense package and requested input cadence')
        rows = x['results']
        require([r['tool'] for r in rows] == ['exposure','temperature','highlights','shadows']
                and len({r['pid'] for r in rows}) == 4, 'four separate dense groups')
        expected_counts = {
            'exposure': ([24,23,23],[23,23,22],[22,23,22],[5,6,4],[2,3,2],1),
            'temperature': ([10,14,14],[10,13,14],[10,13,14],[3,3,6],[6,3,1],1),
            'highlights': ([19,21,24],[19,21,24],[16,21,24],[2,7,10],[7,3,0],0),
            'shadows': ([22,22,25],[22,21,21],[21,21,21],[4,3,7],[3,5,3],5)}
        for row in rows:
            require(row['sourceCommit'] == self.source and not row['renderObserverErrors']
                    and row['pressure']['exitCode'] == 0 and not row['pressure']['guardTriggered']
                    and row['pressure']['twoGiBRespected']
                    and max(row['pressure']['peakPrivateBytes'],row['pressure']['peakWorkingSetBytes']) < 2**31,
                    'dense rendering observer and process pressure')
            gestures = row['gestures']; expected = expected_counts[row['tool']]
            require(len(gestures) == 3 and [g['gesture'] for g in gestures] == [1,2,3],
                    'three complete dense gestures')
            for field, counts in zip(('publishedWhileHeld','renderingHeldDrawObjects',
                                     'renderingDistinctFullHashes','contextIdleDrawObjectsWhileHeld'),expected[:4]):
                require([g[field] for g in gestures] == counts, 'dense separate observation channels '+field)
            require([g['valueReverse']['count'] for g in gestures] == expected[4]
                    and len(row['publicationsNeverObservedRenderingAnywhere']) == expected[5]
                    and row['totalPublished']-row['totalRenderingObservedWithPublication'] == expected[5],
                    'dense reversals and unobserved publications retained')
            for g in gestures:
                require(g['postedHeldMoves'] == 43 and 0 < g['heldMs'] < 2000
                        and g['postedXReverse']['count'] == 0 and g['valueReverse']['epsilon'] == 1e-7
                        and len(g['valueReversalsWithTicks']) == g['valueReverse']['count']
                        and all(g[k] == 0 for k in ('renderPublicationOrderRegressions',
                            'renderInputRevisionOrderRegressions','wrongTargetOrVariantObservations',
                            'evidenceVsPublicationMismatch','afterFirstFineObservedReversions'))
                        and g['finalFrameVerified'] and g['renderingDistinctFullHashes'] <= g['renderingHeldDrawObjects'],
                        'dense gesture identity, final frame, monotone input and nonmonotone values')
            for field in ('firstHashChangeObservedMs','firstAdditionalSameProxyHashChangeMs',
                          'releaseToFineRenderingMs','releaseToFineContextIdleMs'):
                quantiles([g[field] for g in gestures],row[field])
            reopen = row['independentReopen']
            require(reopen['pid'] != row['pid'] and all(reopen[k] for k in
                    ('passed','valueMatches','fullPixelsMatch','targetVariantMatch'))
                    and reopen['exitCode'] == 0 and not reopen['guardTriggered']
                    and max(reopen['peakPrivateBytes'],reopen['peakWorkingSetBytes']) < 2**31,
                    'four dense independent reopens')
        attempts = x['earlierAttempts']
        require([a['batch'] for a in attempts] == ['dense03','dense03b']
                and all(not a['usedInFinalStatistics'] for a in attempts), 'earlier dense attempts kept separate')
        failed = next(g for g in attempts[0]['groups'] if g['tool']=='temperature')
        require(failed['status']=='FAIL' and failed['exitCode']==-1 and not failed['guardTriggered']
                and [g['dragOk'] for g in failed['checks']]==[True,True,False],
                'initial dense temperature third-gesture failure retained')
        # When actual package data is supplied, independently reread raw logs through
        # the analysis functions in memory. No result file is rewritten, no UI runs.
        if self.args.package:
            import importlib.util
            spec = importlib.util.spec_from_file_location('dense_evidence_audit',ROOT/'performance/dense03/analyze.py')
            module = importlib.util.module_from_spec(spec); spec.loader.exec_module(module)
            local = self.args.package.parent.parent
            actual = [module.summarize(local/'dense-render03',local/'dense-reopen03',t)
                      for t in ('exposure','temperature','highlights','shadows')]
            require(actual == rows and module.attempts(local) == attempts,
                    'dense summary recomputed from actual raw input/render/publication/reopen logs')
        self.notes.append('Dense 12 gestures and four independent reopens verified; value reversals and 7 unobserved publications remain visible, not display FPS.')

    def check_scene_third(self):
        b = 'tests/scene03/'
        binding = self.bound(b+'binding'); write = self.load(b+'write'); reopen = self.load(b+'reopen')
        require(binding['screenshotVisuallyReviewed'] and binding['sourceUnchangedAfterBothProcesses']
                and binding['buildScope'].startswith('tests03 source-bound ordinary Release'),
                'scene ordinary test-build scope and source preservation')
        require(write['bindings'] == reopen['bindings'] == binding['binarySha256']
                and set(binding['binarySha256']) == {'KitaoPhotoSelector.dll','RAWSelectionAssistant.Core.dll',
                                                    'PixelTart.Modules.AssetLibrary.dll'}
                and same(write['sourceHash'],reopen['sourceHash'])
                and same(write['sourceHash'],'5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd')
                and write['pid'] != reopen['pid'] and write['status']==reopen['status']=='PASS',
                'scene two source-bound independent processes')
        require(write['ordinaryRelease'] and write['diagnosticSceneDisabled']
                and write['processingVersion']==8 and write['workingSpace']=='LinearSRgbD65'
                and isclose(write['exposure'],.7) and write['brushStrokes']==1
                and all(write[k] for k in ('actualPixelsChanged','nodeLocked','undoRedo','variantRestored',
                                          'nodeAndMaskThumbnails','saved'))
                and all(reopen[k] for k in ('recipeExact','variantExact','previewPixelsExact','fullTiffBytesExact'))
                and same(write['outputSha256'],reopen['outputSha256']), 'scene formal PV8 lifecycle')
        for image in (write['fullOutput'],reopen['inspection']):
            require(image['Width']==4608 and image['Height']==3072 and image['BitDepth']==16
                    and image['Orientation']==1 and image['Srgb'] and image['PixelComparisonPerformed']
                    and image['MaximumError']==image['MeanAbsoluteError']==image['RootMeanSquareError']==0,
                    'scene genuine full TIFF16 output and reload pixels')
        for phase in ('write','reopen'):
            g = self.load(b+phase+'-guard'); guard(g)
            require(g['exitCode']==0 and max(g['privatePeakBytes'],g['workingSetPeakBytes'])<2**31,
                    'scene process pressure')
        old = self.bound(b+'legacy-failure')
        require(old['outcome']=='Failed' and old['exception']=='NullReferenceException'
                and old['ordinaryReleaseDiagnosticGateDisabled'] and old['originalFailureRetained']
                and old['substitutePassNotApplied'],
                'legacy SceneExposure research-gate failure retained')
        regression = self.bound('tests/'+self.source[:8]+'/results')
        wpf = next(p for p in regression['projects'] if p['project']=='RAWSelectionAssistant.WpfTests')
        require(same(old['trxSha256'],wpf['sha256']) and any(
                row['method']==old['test'] and row['outcome']=='Failed'
                for row in self.tsv('tests/'+self.source[:8],'failed')), 'scene original full regression identity')
        failures = self.load(b+'setup-failures')
        require([r['run'] for r in failures]==[1,2,3] and all(r['status']=='FAIL'
                and not r['productFailureProven'] for r in failures), 'scene helper setup failures retained')
        if self.args.package:
            candidate_path = self.args.package.parent.parent/'tests03/candidate.json'
            candidate = json.loads(candidate_path.read_bytes())
            require(candidate['sourceCommit']==self.source and candidate['configuration']=='Release'
                    and not candidate['customBuildConstants']
                    and same(digest(candidate_path),binding['candidateReceiptSha256']), 'scene tests03 candidate binding')
            for name, value in binding['binarySha256'].items():
                matches = [image for image in candidate['binaryImages']
                           if 'RAWSelectionAssistant.WpfTests' in image['path']
                           and image['path'].replace('\\','/').split('/')[-1]==name]
                require(len(matches)==1 and same(matches[0]['sha256'],value), 'scene test-build component '+name)
        self.notes.append('Scene formal PV8 RAW write/reopen/TIFF16 verified in source-bound tests03 assemblies; legacy SceneExposure failure and three helper setup failures retained.')
    def check_third_package(self):
        g = 'gpu/operators03/'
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
        mask = self.load('mask/comparison/result')
        require(mask['matched']==10 and [p['sourceCommit'] for p in mask['packages']]==[SOURCES['02'],self.source],
                'mask candidates')
        for pack,tag in zip(mask['packages'],('02','03')):
            ref=self.load('release/package'+tag)
            m=pack['measurement']
            guard(pack['guard'])
            require(same(pack['sha256'],ref['sha256']) and same(m['coreSha256'],ref['binarySha256']['RAWSelectionAssistant.Core.dll'])
                    and len(m['rows'])==10 and len(m['times'])==9 and median(m['times'])==m['medianMs']
                    and m['queue']['last']==99 and m['queue']['maximum']==1,'mask measurement')
        require(all(a[k] == b[k] for a,b in zip(*(p['measurement']['rows'] for p in mask['packages']))
                    for k in ('name','w','h','alphaSha','sampleSha')),'mask exact cross-version coverage')
        measured = self.bound('workflow/release03/complex-mask')
        require(same(measured['fullTrxSha256'],self.core_trx) and measured['fullStatus']=='FAIL'
                and measured['isolatedStatus']=='Passed' and measured['isolated']['firstFrameMs']<1000
                and measured['isolated']['last']==99,'retained full failure and independent mask test')
        mixed = self.bound('gallery/release03/mixed')
        self.components(mixed['components'])
        guard(mixed['guard'])
        require(mixed['databaseIntegrityCount']==8 and mixed['inputCount']==100
                and [row['size'] for row in mixed['rows']]==[100,500,1000,5000]
                and all(row['size']==row['sourceFiles']==row['libraryImportedFiles'] and row['cancelled']
                        and row['metadataWarnings']==row['hashDedupCheck']['ImportedCount']==0 for row in mixed['rows']),
                'four database scales and no extra imports')
        paired = self.bound('gallery/layout03/paired')
        require([entry['round'] for entry in paired['rows']]==['1-old','2-new','3-new','4-old'],'ABBA order')
        for entry in paired['rows']:
            guard(entry['guard'])
            rr = entry['result']
            if entry['round'].endswith('new'):
                require(rr['source']==self.source,'third gallery source')
                self.components(rr['bindings'])
            else:
                require(rr['source']==self.load('tests/'+self.source[:8]+'/results')['rc8SourceCommit'],'RC8 gallery source')
            row,=rr['rows']
            p = row['result']
            require(row['sourceDbUnchanged'] and row['backupIntegrity'] and p['tail'] and p['returned']
                    and p['count']==p['distinctIds']==5000 and len(p['samples'])==80 and len(p['stops'])==5
                    and p['pendingAtClose']==row['pendingAfterClose']==row['providerAfterCloseBytes']==0,'ABBA traversal')
            quantiles([a['ms'] for a in p['samples']],dict(n=80,p50=row['pageP50Ms'],p95=row['pageP95Ms']))
        v = self.bound('tests/graph-controls03')
        graph = v['receipt']
        guard(v['guard'])
        require(v['sourceUnchanged'] and same(graph['sourceSha256'],binding['sourceSha256'])
                and graph['ProcessingVersion']==8 and graph['groupDips']==38 and graph['route']['HasMix']
                and graph['sessionReload'] and graph['stableAfterSwitch'] and graph['undoRedo'], 'actual graph controls')
        c = 'workflow/canvas03/'
        canvas = self.bound(c+'summary')
        image = self.bound(c+'readback')['native']
        require(canvas['nativeOutputBytesExact'] and same(image['outputSha256'],canvas['outputSha256'])
                and image['iccBytes']==3144 and image['size']==[1920,1080], 'native PNG and ICC')
        for variant in ('native','native-reopen'):
            export = self.bound(c+('native-result' if variant=='native' else variant))
            launch = self.load(c+variant+'-launch')
            stop = self.load(c+variant+'-guard')
            guard(stop)
            require(launch['Id']==stop['Id'] and stop['ExitCode']==0
                    and same(launch['sha256'],self.package['binarySha256']['KitaoPhotoSelector.exe'])
                    and export['status']=='PASS' and export['sourceUnchanged'] and export['nativeSystemSaveDialog']
                    and same(export['outputSha256'],canvas['outputSha256']), 'ordinary save and reopen')
        build = self.bound('workflow/release03/explicit-release')
        require(build['warningCodes']==self.bound('workflow/release03/build','source')['warningCodes']
                and build['errors']==0 and len(build['explicitReleaseProjects'])==16
                and all(list(row['outputConfigurations'].values())==[['release'],['release']]
                        for k,row in build['checks'].items() if k!='defaultSolution')
                and sum(len(r['results']) for r in build['cms']['runs'])==24
                and all(t['outcome']=='Passed' for r in build['cms']['runs'] for t in r['results']), 'explicit Release and CMS')
        dpi = self.bound('tests/dpi03-summary')
        extra = self.bound('tests/dpi03-175')
        require(len(dpi['captures'])==dpi['count']==106 and len(extra['captures'])==extra['count']==8
                and dpi['sourceFilesUnchanged'] and extra['sourceFilesUnchanged'] and dpi['allProcessesExited']
                and extra['physicalDisplayAcceptance']=='NOT_RUN','logical DPI scope')
        self.notes.append('Verified 81 DX12 executions, 10 mask pairs, full gallery ABBA, graph controls, PNG reopen, explicit Release, logical DPI.')

    def run(self):
        self.check_package(); self.check_entry(); self.check_gpu_nodes(); self.check_performance()
        self.check_gallery(); self.check_regression(); self.check_workflow()
        if self.tag == '03':
            self.check_third_package(); self.check_dense_third(); self.check_scene_third()
        return dict(evidenceStatus='PASS',sourceCommit=self.source,tag=self.tag,regression=self.regression,notes=self.notes)


if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--tag',choices=sorted(SOURCES),required=True)
    p.add_argument('--source',help='Optional explicit source; must equal the selected immutable tag lock')
    p.add_argument('--package',type=Path,help='Read and compare the actual local package.json, never rewrite it')
    p.add_argument('--archive',type=Path,help='Stream-check all 853 ZIP names, lengths and SHA-256 values')
    p.add_argument('--experience',type=Path,help='Optional live isolated directory for the desktop entry containing profile.json')
    p.add_argument('--shortcut',type=Path,help='Optional actual .lnk SHA check; never launches it')
    p.add_argument('--screenshot',type=Path,help='Optional actual PNG SHA check; never captures a new image')
    args=p.parse_args()
    print(json.dumps(Audit(args).run(),ensure_ascii=False,indent=2))

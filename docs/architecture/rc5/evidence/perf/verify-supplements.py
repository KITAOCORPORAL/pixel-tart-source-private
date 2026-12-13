"""Check consistency of the published extra RC5 measurements, preserving product failures."""
import hashlib
import json
from math import isclose
from pathlib import Path
from statistics import median

base = Path(__file__).resolve().parents[1]


def load(relative):
    return json.loads((base / relative).read_bytes())


def require(condition, context):
    if not condition:
        raise ValueError(context)


manifest = load('package.json')
manifest_hash = hashlib.sha256((base / 'package.json').read_bytes()).hexdigest()
core = 'RAWSelectionAssistant.Core.dll'
hashes = {
    'rc4': load('../../20261213/evidence/workbench-entry/RC4.json')['binarySha256'][core].lower(),
    'rc5': manifest['binarySha256'][core].lower(),
}
for label, filename in [('rc4', 'single-baseline'), ('rc5', 'single-candidate')]:
    trial = load(f'perf/{filename}.json')
    require(trial['coreSha256'].lower() == hashes[label], filename)
    require([row['size'] for row in trial['rows']] == [100, 500, 1000, 5000], 'sizes')
    for row in trial['rows']:
        require(row['verifiedReopens'] == 10 and row['privateEnd'] < 2**31, 'reopens or memory')
        require(row['selectionCount'] == (row['size'] if label == 'rc5' else 0), 'stored counts')
        for part in ('project', 'index', 'both'):
            data = row[part]
            times = data['samples']
            require(len(times) == 10 and data['firstMs'] == times[0], 'first sample')
            require(data['p50Ms'] == median(times[1:]) and data['p95Ms'] == max(times[1:]), 'quantiles')
        for a, b, total in zip(*(row[p]['samples'] for p in ('project', 'index', 'both')), strict=True):
            require(isclose(a + b, total), 'total time')
    print(label, 'single project 5000 P50 ms', trial['rows'][-1]['both']['p50Ms'])

copy = load('perf/copy-cost.json')
order = [(n, label) for n in range(1, 8) for label in (('rc4', 'rc5') if n % 2 else ('rc5', 'rc4'))]
require([(s['pair'], s['result']['label']) for s in copy['samples']] == order, 'paired sample order')
failed = []
for sample in copy['samples']:
    result = sample['result']
    label = result['label']
    require(result['coreSha256'].lower() == hashes[label], 'copy assembly')
    require(result['contentVerified'] and result['distinctStreams'] == result['verifiedPairs'] == 30, 'outputs')
    states = [result['atReturn'], result['afterChecks'], sample['afterProcessExit']]
    success = result['success'] and sample['exitCode'] == 0 and states == ['Completed'] * 3
    require(success == sample['passed'], 'terminal status')
    if not success:
        failed.append((sample['pair'], label))
require(copy['failed'] == len(failed), 'durable failure count')
print('Copy terminal FAIL', failed)
for label in hashes:
    print(label, 'copy P50 ms', median(s['result']['elapsedMs'] for s in copy['samples'] if s['result']['label'] == label))

interrupted = load('interruption/RESULT.json')
require(interrupted['manifestSha256'] == manifest_hash, 'interruption package')
require([c['testHelperExit'] for c in interrupted['cases']] == [73, 74], 'interruption boundaries')
for case in interrupted['cases']:
    observed = case['observed']
    require(observed['coreSha256'].lower() == hashes['rc5'] and all(observed['checks'].values()), 'safety')
    print(observed['stage'], 'recovery', observed['recoveryStatus'], 'stale bytes', observed['temporaryBytes'])

resources = load('workflow-resource.json')
require(resources['sourceCommit'] == manifest['sourceCommit'], 'resource measurement package')
require(set(resources['summary']) == {'fresh', 'middle', 'grade', 'reopen', 'history'}, 'phases')
require(sum(z['n'] for z in resources['summary'].values()) == len(resources['samples']) == 278, 'samples')
for stage, stats in resources['summary'].items():
    samples = [v for v in resources['samples'] if v['stage'] == stage]
    require(len(samples) == stats['n'], stage)
    require(stats['observedCpuDeltaSec'] == round(samples[-1]['cpuSeconds'] - samples[0]['cpuSeconds'], 3), 'CPU')
    for key, peak in [('privateBytes', 'privatePeakMiB'), ('workingSetBytes', 'workingSetPeakMiB'),
                      ('sharedBytes', 'sharedPeakMiB'), ('dedicatedBytes', 'dedicatedPeakMiB')]:
        require(round(max(v[key] for v in samples if v[key] is not None) / 2**20, 2) == stats[peak], peak)
    require(stats['maxEnginePercent'] == max(v['maxEnginePercent'] for v in samples if v['maxEnginePercent'] is not None), 'GPU')
print('Recorded evidence is internally consistent. See reported FAIL results above.')

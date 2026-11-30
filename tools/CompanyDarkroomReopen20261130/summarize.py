import argparse
import bisect
import hashlib
import json
import pathlib
import sys
from datetime import datetime


def read(path):
    return json.loads(path.read_bytes())


def journal(path):
    return [json.loads(line) for line in path.read_bytes().splitlines() if line.strip()]


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def instant(text):
    return datetime.fromisoformat(text.replace('Z', '+00:00')).timestamp()


def summarize(root):
    launch = read(root / 'LAUNCH.json')
    samples = journal(root / 'samples.jsonl')
    stages = journal(root / 'runtime/darkroom-memory.jsonl')
    exit_path = root / 'EXIT.json'
    ended = read(exit_path) if exit_path.is_file() else {}
    stop = read(root / 'STOP.json') if (root / 'STOP.json').exists() else None
    result = {'version': launch['version'], 'pid': launch['Id'], 'mode': launch['mode'],
              'exeSha256': launch.get('exeSha256'), 'productAssemblySha256': launch.get('productAssemblySha256'),
              'stop': stop, 'exit': ended, 'rounds': [], 'errors': []}
    errors = result['errors']
    if sum(s['stage'] == 'raster-export-after-row-encode' for s in stages) != 6:
        errors.append('Expected exactly six completed row encodes in this process')
    if launch['mode'] != 'exact' or not result['exeSha256'] or not result['productAssemblySha256']:
        errors.append('Exact-mode process identity is missing')
    if ended.get('Id') != launch['Id'] or ended.get('ExitCode') != 0 or ended.get('stop') is not False or stop or (root / 'WATCHDOG.json').exists():
        errors.append('Process did not exit normally within the dual guard and watchdog')
    if not samples or len(samples) != ended.get('samples') or any(max(s['privateBytes'], s['osPeakWorkingSetBytes']) > 2**31 for s in samples):
        errors.append('Missing, inconsistent or over-limit resource samples')

    actions = []
    for line in (root / 'ui.log').read_text(encoding='utf-8').splitlines():
        stamp, _, text = line.partition(' ')
        if text.startswith(('open-', 'export-', 'close-', 'save-')) or text in ('navigate', 'exit'):
            actions.append((instant(stamp), text))
    times = [stamp for stamp, _ in actions]
    grouped = {}
    for s in stages:
        idx = bisect.bisect_right(times, instant(s['atUtc'])) - 1
        phase = actions[idx][1] if idx >= 0 else 'startup'
        grouped.setdefault(phase, []).append(s)

    for cycle in range(1, 4):
        indices = (2*cycle-1, 2*cycle)
        phases = {f'{p}-{n}' for n in indices for p in ('open', 'export', 'close', 'save')}
        if cycle == 1: phases.update(('startup', 'navigate'))
        if cycle == 3: phases.add('exit')
        group = [s for s in samples if s['phase'] in phases]
        row = {'round': cycle, 'samples': len(group), 'exports': []}
        if group:
            for key, src in [('peakPrivateBytes', 'privateBytes'), ('peakSampledWorkingSetBytes', 'workingSetBytes'), ('cumulativeOsPeakWorkingSetBytes', 'osPeakWorkingSetBytes')]:
                row[key] = max(s[src] for s in group)
        else:
            errors.append(f'Round {cycle}: no samples')
        for n in indices:
            folder = root / f'out{n}'
            products = list(folder.glob('*.tif')) if folder.is_dir() else []
            oracle = root / f'oracle{n}.json'
            item = {'index': n, 'outputs': len(products), 'oracleVerified': False, 'milestones': {}}
            for p in ('open', 'export', 'close'):
                events = grouped.get(f'{p}-{n}', [])
                item['milestones'][p] = [{k: e[k] for k in ('stage', 'atUtc', 'privateBytes', 'osPeakWorkingSetBytes', 'managedBytes', 'imageBytes')} for e in events]
                names = [e['stage'] for e in events]
                required = {'open': ['session-open-empty-workspace', 'session-open-complete', 'viewport-actual-100-processed'],
                            'close': ['session-close-begin', 'session-close-images-unpublished', 'session-close-complete'],
                            'export': ['raster-export-before-row-encode', 'raster-export-row-frame-ready', 'raster-export-row-first-block-written', 'raster-export-row-pixels-written', 'raster-export-row-frame-committed', 'raster-export-after-row-encode']}[p]
                if [key for key in names if key in required] != required or any(e['stage']=='viewport-actual-100-processed' and e['imageBytes']!=321490944 for e in events):
                    errors.append(f'{p}-{n}: missing, repeated or unordered application checkpoints')
                if p=='export' and any(name.startswith('exposure-') or name in ('raster-export-before-encode','raster-export-after-encode') for name in names):
                    errors.append(f'export-{n}: full exposure bitmap or legacy full-frame encoding appeared during row export')
            oracle_exit = root / f'oracle{n}-guard' / 'EXIT.json'
            if len(products) != 1 or not oracle.is_file() or not oracle_exit.is_file():
                errors.append(f'Export {n}: expected exactly one TIFF and an independent row oracle')
            else:
                product = products[0]
                sidecar = pathlib.Path(str(product) + '.kitao-export.json')
                side = read(sidecar) if sidecar.is_file() else {}
                j = read(oracle)
                oracle_status = read(oracle_exit)
                item['outputSha256'] = digest(product)
                item['oracleReportSha256'] = digest(oracle)
                item.update({k: j[k] for k in ('width','rows','channels','differences','alphaDifferences','bits','orientation','icc','actualRgbSha256','expectedRgbSha256','rawCalls')})
                matches = (oracle_status.get('exitCode') == 0 and oracle_status.get('stop') is None and not oracle_status.get('monitorEndedWhileAppAlive',True) and
                           side.get('CompletionState') == 'Completed' and str(side.get('OutputHash')).lower() == item['outputSha256'] and
                           pathlib.Path(j['actual']).resolve() == product.resolve() and j['status']=='PASS_FULL_ROW_EXPOSURE_ORACLE' and
                           (j['width'], j['rows'], j['channels'], j['bits'], j['orientation'], j['rawCalls'])==(7752,5184,120559104,64,1,0) and
                           j['differences']==j['alphaDifferences']==j['maxDiff']==0 and j['actualRgbSha256']==j['expectedRgbSha256'] and
                           j['parameters']=={'exposure':0.1} and j['icc']==[{'bytes':3144,'sha256':'2B3AA1645779A9E634744FAF9B01E9102B0C9B88FD6DECED7934DF86B949AF7E'}])
                item['oracleVerified'] = matches
                if not matches: errors.append(f'Export {n}: product receipt, identity, ICC or pixel verification failed')
            row['exports'].append(item)
        result['rounds'].append(row)
    result['threePairPass'] = not errors
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description='Return a nonzero exit code unless all six exact-mode TIFF exports pass.')
    parser.add_argument('run', type=pathlib.Path)
    try:
        result = summarize(parser.parse_args().run)
    except (OSError, ValueError, KeyError) as exc:
        result = {'threePairPass': False, 'errors': [str(exc)]}
    print(json.dumps(result, indent=2))
    sys.exit(0 if result['threePairPass'] else 1)

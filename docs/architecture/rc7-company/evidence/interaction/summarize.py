"""Summarize private Windows drag receipts with the RC6 first-move and sampled-RGB clock."""
import argparse
import hashlib
import json
from pathlib import Path
from statistics import median


def read(path):
    return json.loads(path.read_bytes())


def rows(path):
    return [json.loads(line) for line in path.read_bytes().splitlines() if line]


def summarize(root):
    data = root / 'drag-evidence'
    audit = read(root / 'audit.json')
    drawing = rows(data / 'drawing.jsonl')
    inputs = rows(data / 'input.jsonl')
    saved = read(data / 'saved.json')
    reopened = read(root / 'reopened.json')
    launch = read(data / 'launch.json')
    assert launch['version'] == '2.3.0+' + audit['source']
    assert drawing[0]['data']['pid'] == launch['Id']
    assert audit['originalsPreserved'] and audit['driverExit'] == audit['reopenExit'] == 0
    assert reopened['passed'] and abs(reopened['actual'] - saved['finalValue']) < 1e-5
    assert abs(saved['exposure'] - saved['finalValue']) < 1e-5
    limit = 2 ** 31
    for guard in (audit['guard'], audit['reopenGuard']):
        assert guard['ExitCode'] == 0 and not guard['stop']
        assert max(guard['peakPrivateBytes'], guard['osPeakWorkingSetBytes']) < limit
    freq = drawing[0]['data']['frequency']
    def ms(ticks):
        return round(ticks * 1000 / freq, 4)
    groups = sorted({row['gesture'] for row in inputs})
    drags = [e for e in drawing if e['kind'] == 'drag-start']
    assert len(groups) == len(drags)
    gestures = []
    for i, drag in enumerate(drags):
        move = next(e['ticks'] for e in inputs if e['gesture'] == i and e['message'] == 512 and e['buttons'] == 1)
        until = drags[i+1]['ticks'] if i + 1 < len(drags) else float('inf')
        window = [e for e in drawing if drag['ticks'] < e['ticks'] < until]
        release = next((e for e in window if e['kind'] == 'mouse-up'), None)
        if release is None:
            release = next(e for e in window if e['kind'] == 'drag-end')
        up = release['ticks']
        values = [e for e in window if e['kind'] == 'value']
        images = [e for e in window if e['kind'] == 'draw' and e['ticks'] >= values[0]['ticks']]
        baseline = next(e['data']['rgb'] for e in reversed(drawing) if e['kind'] == 'draw' and e['ticks'] < drag['ticks'])
        last = next(e['data']['rgb'] for e in reversed(drawing) if e['kind'] == 'draw' and e['ticks'] < move)
        changed = [e for e in images if e['data']['rgb'] != baseline]
        held = 0
        for e in images:
            if move <= e['ticks'] < up:
                current = e['data']['rgb']
                held += int(current != last)
                last = current
        final = images[-1]
        assert final['ticks'] >= up and final['data']['value'] == release['data']['value']
        assert final['data']['height'] == 1600 and final['data']['matched']
        assert all(Path(e['data']['target']).parent.name == 'B' for e in images)
        after = [e for e in images if e['ticks'] >= up]
        first_final = next(e for e in after if e['data']['height'] == 1600 and e['data']['rgb'] == final['data']['rgb'] and e['data']['value'] == final['data']['value'])
        assert all(e['data']['rgb'] == final['data']['rgb'] and e['data']['value'] == final['data']['value'] for e in after if e['ticks'] >= first_final['ticks'])
        gestures.append(dict(releaseEvent=release["kind"], firstChangeMs=ms(changed[0]['ticks'] - move) if changed else None,
                             releaseToFinalMs=ms(final['ticks'] - up), heldChanges=held,
                             changesPerHeldSecond=round(held * freq / (up-move), 3), heldMs=ms(up-move)))
    return dict(source=audit['source'], slider=audit['slide'], gestures=gestures,
                saved=reopened['actual'], checkedCloseAndReopen=True, originalSHA256=audit['originals'],
                guardPeakMiB={k:round(max(audit['guard'][k],audit['reopenGuard'][k]) / 2**20, 2) for k in ('peakPrivateBytes','osPeakWorkingSetBytes')},
                logSHA256={n:hashlib.sha256((data / n).read_bytes()).hexdigest() for n in ('drawing.jsonl','input.jsonl','saved.json')})


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('output', type=Path)
    parser.add_argument('cases', type=Path, nargs='+')
    args = parser.parse_args()
    results = [summarize(path) for path in args.cases]
    args.output.write_text(json.dumps(results, indent=2)+'\n', encoding='utf-8')
    for row in results:
        gs = row['gestures']
        changes = [g['firstChangeMs'] for g in gs if g['firstChangeMs'] is not None]
        print(row['source'][:8], row['slider'], round(median(changes),2) if changes else None,
              round(median(g['releaseToFinalMs'] for g in gs),2), [g['heldChanges'] for g in gs], row['guardPeakMiB'])


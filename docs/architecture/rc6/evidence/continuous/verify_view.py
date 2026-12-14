"""Verify native view state and six on-screen colour samples without exporting private paths."""
from pathlib import Path
import hashlib
import json
import sys

from verify_modes import digest, load, require


def verify(case, replay, package):
    formal = load(case / 'FORMAL.json')
    launch, end = [load(replay / ('view-' + stage + '.json')) for stage in ('launch', 'exit')]
    require(formal['status'] == 'PASS' and formal['binarySha256'] == package['binarySha256'] and
            formal['sourceCommit'] == package['sourceCommit'] and launch['version'] == formal['version'], 'Package mismatch')
    require(launch['resume'] and launch['Id'] == end['Id'] and end['ExitCode'] == 0 and not end['stop'] and
            end['samples'] > 0 and 0 < end['peakPrivateBytes'] < 2**31, 'Exit or memory guard failure')
    before, after = [load(p / 'project.ptstudio.json') for p in (case, replay)]
    require(before['workflowProjectId'] == formal['workflowProjectId'] and len(before['targets']) == 2, 'Wrong project')
    old, new = [v.pop('layout') for v in (before, after)]
    tabs = [v['darkroom'].pop('tab') for v in (old, new)]
    require(before == after and old == new, 'Unexpected saved changes beyond tab selection')
    source = (case / 'watch/SHOT_B.ARW').resolve(strict=True)
    target, = [v for v in before['targets'] if v['id'] == before['activeTargetId']]
    require(Path(target['path']).resolve() == source and digest(source) == target['sourceHash'].lower() ==
            formal['sourceHashes']['B'], 'B source identity changed')
    states = load(replay / 'view-checkpoints.json')
    expected = ['before', 'original', 'released', 'changed', 'undo', 'redo', 'restored', 'actual', 'panned', 'fit']
    require(load(replay / 'view-result.json') == {'status': 'PASS', 'count': len(expected)} and
            [s['tag'] for s in states] == expected, 'Missing checkpoints')
    frames, samples = {}, {}
    for state in states:
        key = state['tag']
        probe = load(replay / ('view-' + key + '.private.json'))
        require(Path(probe['targetPath']).resolve() == source and probe['strip'] and not probe['pro'], 'Wrong visible photo')
        for k in ('mode', 'fit', 'zoom', 'x', 'y', 'matchedHash', 'originalHash', 'matchedSize', 'strip'):
            require(probe[{'x':'panX', 'y':'panY'}.get(k, k)] == state[k], 'Checkpoint mismatch ' + key)
        require(state['exposure'] == (-0.75 if key in ('changed', 'redo') else -1.5), 'Unexpected exposure')
        require(state['mode'] == ('原片' if key == 'original' else '仿色结果'), 'Unexpected compare mode')
        require(state['fit'] == (key not in ('actual', 'panned')), 'Incorrect viewport')
        require(all(len(state[k]) == 64 for k in ('matchedHash', 'originalHash')), 'Missing image hash')
        rgb = probe['rgb']
        require(len(rgb) == 6 and all(len(point) == 3 and all(0 <= c <= 255 for c in point) for point in rgb), 'Missing samples')
        samples[key] = rgb
        frames[key] = {k:state[k] for k in ('exposure', 'mode', 'fit', 'zoom', 'x', 'y', 'matchedHash', 'originalHash', 'matchedSize', 'strip')}
        frames[key]['sixPointsSha256'] = hashlib.sha256(json.dumps(rgb, separators=(',', ':')).encode()).hexdigest()
    for key in ('released', 'undo', 'restored'):
        require(frames[key] == frames['before'], 'Cannot restore edited photo')
    require(frames['redo'] == frames['changed'] and frames['changed']['matchedHash'] != frames['before']['matchedHash'] and
            samples['changed'] != samples['before'], 'Redo does not reproduce edit')
    require(all(a != b for a,b in zip(samples['original'], samples['before'], strict=True)) and
            frames['original']['originalHash'] == frames['before']['originalHash'], 'Compare pixels did not switch')
    require(frames['actual']['zoom'] == frames['panned']['zoom'] == 1 and samples['actual'] != samples['panned'] and
            all(abs(frames['panned'][k]) > 1 and frames['fit'][k] == frames['actual'][k] == 0 for k in ('x', 'y')) and
            frames['fit']['zoom'] == frames['before']['zoom'], 'Zoom/pan/reset failed')
    return dict(status='PASS', sourceCommit=package['sourceCommit'], project=before['workflowProjectId'], target=target['id'],
                projectEqualExceptTab=True, tabBeforeAfter=tabs, frames=frames, exit={k:v for k,v in end.items() if k != 'Id'},
                scope='Isolated ordinary EXE with instrumented observation. Polling, UI enumeration and hashes excluded from timing claims. Fit means geometry reset, not convergence to a specific pixel resolution.')


if __name__ == '__main__':
    case, replay, manifest, output = map(Path, sys.argv[1:])
    result = verify(case, replay, load(manifest))
    with output.open('x', encoding='utf-8', newline='\n') as f:
        json.dump(result, f, ensure_ascii=False, indent=2)
        f.write('\n')
    print('PASS', len(result['frames']), 'checkpoints, compare/undo/redo/zoom/pan/fit, unchanged project except tab')

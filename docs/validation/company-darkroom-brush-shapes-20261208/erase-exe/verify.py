"""Check real diagnostic-shell exports and the persisted polarity of the two gestures."""
import hashlib
import json
from pathlib import Path
import sys

import numpy as np
from PIL import Image


def require(value, message):
    if not value:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def sha(data):
    return hashlib.sha256(data).hexdigest()


def verify(root):
    spec = read(root / 'SHAPES.json')
    shape = next(case for case in spec['cases'] if case['name'] == 'local-erase')
    seed = read(root / 'seed.json')
    before, after = read(root / 'paint-only.json'), read(root / 'erased.json')
    require(read(root / 'undo.json') == before, 'Undo did not restore paint only')
    require(read(root / 'redo.json') == read(root / 'reopen.json') == after, 'Redo or restart changed erased recipe')
    require(before['Mask']['Strokes'] == after['Mask']['Strokes'][:1], 'Earlier paint changed')
    require(after['SourceHash'] == sha((root / 'B/FRAME.jpg').read_bytes()) == seed['sourceSha256'] == spec['sourceSha256'], 'Source identity')
    require(after['Project'] == seed['projectId'] and after['Target'] == seed['targetId'] and after['Version'] == seed['versionId'], 'Project/target/version changed')
    require(after['Exposure'] == spec['exposureEv'] and after['Opacity'] == 1 and after['CompositeVersion'] == 1, 'Unexpected exposure state')
    mask = after['Mask']
    require(mask['Version'] == 1 and not mask['Inverted'] and len(mask['Strokes']) == 2, 'Expected two V1 strokes')
    errors = []
    for observed, expected in zip(mask['Strokes'], shape['strokes']):
        require(observed['Erase'] == expected['erase'], 'Wrong stroke mode')
        require(all(observed[k.capitalize()] == v for k, v in spec['brush'].items()), 'Wrong brush parameters')
        pts = [(p['X'] * spec['width'] - .5, p['Y'] * spec['height'] - .5) for p in observed['Points']]
        require(len(pts) == len(expected['points']), 'Point count differs')
        delta = np.asarray(pts) - expected['points']
        require(np.abs(delta).max() <= 1.5, 'Gesture misplaced')
        errors.append(delta.tolist())
    raster, outputs = {}, {}
    for tag in ('zero', 'global', 'paint-only', 'erased', 'reopen'):
        img, = (root / f'control-{tag}').glob('*.jpg')
        info = read(img.with_name(img.name + '.kitao-export.json'))
        require(info['SourceHash'].lower() == after['SourceHash'] and info['EditVersionId'] == after['Version'] and info['CompletionState'] == 'Completed', 'Export identity')
        require(info['OutputHash'].lower() == sha(img.read_bytes()), 'Export file hash')
        with Image.open(img) as f:
            require(f.format == 'JPEG' and f.size == (spec['width'], spec['height']), 'Dimensions or format changed')
            pix = np.asarray(f.convert('RGB'))
        outputs[tag] = {'jpegSha256': sha(img.read_bytes()), 'decodedRgbSha256': sha(pix.tobytes()), 'recipeFingerprint': info['RecipeSnapshot']['AdjustmentFingerprint']}
        raster[tag] = pix.astype(np.int16)
    require(outputs['erased'] == outputs['reopen'] and np.array_equal(raster['reopen'], raster['erased']), 'Reopened image or recipe differs')
    require(len({x['recipeFingerprint'] for x in outputs.values()}) == 4, 'Control recipes overlap')
    # JPEG chroma subsampling and block transforms can affect adjacent pixels inside an MCU.
    # Everything farther than radius + one MCU from the eraser must keep its decoded color.
    erase = mask['Strokes'][1]
    (a, b) = erase['Points']
    ax, ay = a['X'] * spec['width'] - .5, a['Y'] * spec['height'] - .5
    dx, dy = (b['X'] - a['X']) * spec['width'], (b['Y'] - a['Y']) * spec['height']
    yy, xx = np.ogrid[:spec['height'], :spec['width']]
    t = np.clip(((xx - ax) * dx + (yy - ay) * dy) / (dx * dx + dy * dy), 0, 1)
    distance = np.hypot(xx - (ax + dx * t), yy - (ay + dy * t))
    outside = distance > min(spec['width'], spec['height']) * erase['Radius'] + 16
    diff = np.abs(raster['paint-only'] - raster['erased'])
    require(outside.any() and diff[outside].max() == 0 and diff.max() > 0, 'Erase changed outside pixels or had no effect')
    samples = []
    for p in shape['probes']:
        x, y = p['xy']
        values = {k: v[y, x] for k, v in raster.items()}
        zero, global_ev = values['zero'], values['global']
        predicted = zero + p['weight'] * (global_ev - zero)
        require(np.all(global_ev > zero + 8) and np.abs(predicted-values['erased']).max() <= 2, 'Erase probe ' + p['role'])
        samples.append({'role': p['role'], 'xy': p['xy'], 'zeroRgb': zero.tolist(), 'globalRgb': global_ev.tolist(), 'beforeEraseRgb': values['paint-only'].tolist(), 'afterEraseRgb': values['erased'].tolist()})
    guards = {tag: read(root / f'{tag}-exit.json') for tag in ('controls', 'paint', 'reopen')}
    for tag, guard in guards.items():
        require(guard['Id'] == read(root / f'{tag}-launch.json')['Id'] == read(root / f'{tag}-window.json')['appPid'] and guard['ExitCode'] == 0 and not guard['stop'] and guard['samples'] > 0 and max(guard['peakPrivateBytes'], guard['osPeakWorkingSetBytes']) < 2**31, 'Guard or exit')
    require(guards['paint']['Id'] != guards['reopen']['Id'], 'Restart did not create a new process')
    build = read(root / 'build-identity.json')
    identity = build['identity']
    for tag in guards:
        launch = read(root / f'{tag}-launch.json')
        require(identity['exeSha256'] == launch['exeHash'] and identity['appDllSha256'] == launch['dllHash'], 'File identities differ from the actual launch')
        require('完整范围诊断预览' in read(root / f'{tag}-window.json')['title'], 'Not the complete diagnostic shell')
    receipt = {'case':'local-erase', 'scope':'WholeAppDiagnosticBuild=true; Windows Release x64 full MainWindow. Isolated private Windows desktop, directed B/X and native mouse messages. Synthetic JPEG. No physical input.',
               'windowTitle':read(root / 'paint-window.json')['title'], 'buildMode':build['mode'], **identity, 'source':seed, 'afterErase':after, 'pointErrorsInSourcePixels':errors,
               'observedUndoRedoAndRestartMatch':True, 'unchangedPixelsBeyondEraserPlusOneMcu':int(outside.sum()), 'maxRgbDifferenceBeyondEraserPlusOneMcu':int(diff[outside].max()), 'exports':outputs, 'samples':samples, 'guardLimitsBytesEach':2**31, 'targetSampleMs':50, 'processes':guards}
    (root / 'ERASE_RESULTS.json').write_text(json.dumps(receipt, indent=2, ensure_ascii=False)+'\n', encoding='utf-8')


if __name__ == '__main__':
    verify(Path(sys.argv[1]))

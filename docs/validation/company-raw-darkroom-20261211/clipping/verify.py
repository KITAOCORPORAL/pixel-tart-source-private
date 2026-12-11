"""Read the actual retained camera view, two normal exports and their frozen edit records."""
import argparse
import hashlib
import json
from pathlib import Path

import numpy as np
from PIL import Image


def sha(data):
    return hashlib.sha256(data).hexdigest()


def verify(case):
    def read(name):
        return json.loads((case / name).read_bytes())

    pictures = {}
    for kind in ('normal', 'warning', 'restored', 'deactivated'):
        with Image.open(case / (kind + '.png')) as im:
            pictures[kind] = np.asarray(im.convert('RGB'))
    normal = pictures['normal']
    warning = pictures['warning']
    if not (np.array_equal(normal, pictures['restored']) and np.array_equal(normal, pictures['deactivated'])):
        raise ValueError('Released or deactivated image differs from the original drawing.')
    if normal.shape != warning.shape or np.array_equal(normal, warning):
        raise ValueError('Missing warning drawing or changed geometry.')

    # Rectangular area on the brow above the left eye, in original 960 x 720 photo coordinates.
    x0, y0, x1, y1 = 652, 233, 712, 267
    h, w, _ = normal.shape
    forehead = warning[round(h*y0/720):round(h*y1/720), round(w*x0/960):round(w*x1/960)]
    red = (forehead[:,:,0] >= 180) & (forehead[:,:,1] < 60) & (forehead[:,:,2] < 60)
    if red.sum() < 15:
        raise ValueError('Missing single-channel warning on the illuminated forehead.')

    before_doc, after_doc = [read(f'{label}-alt.json') for label in ('before','after')]
    version_id = before_doc['targets'][0]['activeEditVersionId']
    def version(doc):
        target, = doc['targets']
        return next(v for v in target['editVersions'] if v['id'] == version_id and v['isMain'])
    v = version(before_doc)
    if v != version(after_doc) or after_doc['targets'][0]['activeEditVersionId'] != version_id:
        raise ValueError('Viewing state modified the edit.')
    exposure, = [node['numericParameters']['exposure'] for node in v['stack']['nodes'] if 'exposure' in node['numericParameters']]
    if exposure != 3: raise ValueError('Unexpected exposure.')
    exports = []
    for name in ('before','after'):
        receipt = read(f'{name}-export-receipt.json')
        p, = (case / f'{name}-export').glob('*.jpg')
        with Image.open(p) as im:
            rgb = np.asarray(im.convert('RGB'))
            profile = im.info['icc_profile']
        data = {'file': sha(p.read_bytes()), 'rgb8': sha(rgb.tobytes()), 'icc': sha(profile),
                'pixels': [rgb.shape[1], rgb.shape[0]], 'fingerprint': receipt['RecipeSnapshot']['AdjustmentFingerprint']}
        if receipt['EditVersionId'] != version_id or data['file'] != receipt['OutputHash'].lower() or data['pixels'] != [960,720]:
            raise ValueError('Wrong export target, version or dimensions.')
        exports.append(data)
    if exports[0] != exports[1]: raise ValueError('Viewing state changed the exported file or recipe.')
    exits = [read(f'{phase}-exit.json') for phase in ('import','portrait')]
    if any(row['ExitCode'] != 0 or row['stop'] or max(row['peakPrivateBytes'], row['osPeakWorkingSetBytes']) > 2**31 for row in exits):
        raise ValueError('Product close / memory guard failed.')
    snaps = {s: read(next(case.glob(f'snap-texture-after-{s}-*.json')).name) for s in pictures}
    if snaps['deactivated']['windowActive'] or any(s['warning'] != (k=='warning') for k,s in snaps.items()):
        raise ValueError('Unexpected window or exposure warning state.')
    return {'version':read('portrait-launch.json')['version'],'source':sha((case/'sources/B/candlelight.jpg').read_bytes()),
            'editVersionId':version_id, 'exposureEv':exposure,'drawnSize':[w,h],
            'drawingRgbSha256':{k:sha(im.tobytes()) for k,im in pictures.items()},
            'foreheadSourceRectangle':[x0,y0,x1,y1],'foreheadScreenPixels':int(red.size),'foreheadRedWarningPixels':int(red.sum()),
            'firstAndSecondExport':exports[0],'sameEdit':True,'sameDecodedExport':True,'mainWindowInactiveOnFocusLoss':True,'exits':exits}


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('case', type=Path); parser.add_argument('output', type=Path)
    args = parser.parse_args()
    args.output.write_text(json.dumps(verify(args.case),ensure_ascii=False,indent=2)+'\n',encoding='utf-8')

"""Compare the six displayed WPF samples with the same scene points in the actual RGB16 deliverable."""
import argparse
import json
import struct
from pathlib import Path

from PIL import Image


def check(case):
    # brightness.json is written by the UI driver at the time of the slider edit.
    # Its RGB samples survive subsequent observers and process restarts.
    edit = json.loads((case / 'brightness.json').read_bytes())
    before = edit.get('beforeFrame') or json.loads((case / 'snap-texture-before.json').read_bytes())
    observed = edit['afterRgb']
    if (Path(before['targetPath']) != case / 'sources/B/FRAME.ARW' or before['mode'] != '原片'
            or before['rgb'] != edit['beforeRgb'] or observed == before['rgb'] or edit['after'] != 1.25):
        raise ValueError('The exposure check must start from the original B in the recorded viewport')
    if after := edit.get('afterFrame'):
        geometry = ('targetPath', 'viewSourceSize', 'fit', 'panX', 'panY', 'width', 'height', 'zoom')
        if (after['mode'] != '仿色结果' or after['rgb'] != observed or after['matchedSize'] != before['originalSize']
                or any(after[key] != before[key] for key in geometry)):
            raise ValueError('Edited frame uses a different target, proxy or viewport geometry')

    output, = (case / 'second').glob('*.tif')
    with Image.open(output) as image, output.open('rb') as stream:
        width, height = image.size
        tags = image.tag_v2
        if (tuple(before['viewSourceSize']) != image.size or tags.get(274, 1) != 1 or tags[258] != (16, 16, 16)
                or tags.get(284, 1) != 1 or tags.get(259, 1) != 1 or tags[262] != 2):
            raise ValueError('Unexpected TIFF geometry or pixel layout')
        endian = {b'II': '<', b'MM': '>'}[stream.read(2)]
        offsets, rows = tags[273], tags.get(278, height)
        pw, ph = before['originalSize']
        vw, vh, zoom = before['width'], before['height'], before['zoom']
        left = (vw - width * zoom) / 2 + before['panX']
        top = (vh - height * zoom) / 2 + before['panY']
        probes = []
        for (nx, ny), rgb in zip(before['normalizedProbes'], observed, strict=True):
            # WPF draws the resized bitmap in the recorded photo rect. The product's
            # RAW preview samples the centre of each proxy pixel in the full master.
            px = int((nx * vw - left) * pw / (width * zoom))
            py = int((ny * vh - top) * ph / (height * zoom))
            x, y = int((px + .5) * width / pw), int((py + .5) * height / ph)
            if not (0 <= x < width and 0 <= y < height):
                raise ValueError('A WPF sample fell outside the delivered photo')
            stream.seek(offsets[y // rows] + ((y % rows) * width + x) * 6)
            rgb16 = struct.unpack(endian + '3H', stream.read(6))
            display = [round(channel / 257) for channel in rgb16]
            if display != rgb:
                raise ValueError(f'Pixel mismatch at ({x}, {y}): {rgb} vs {display}')
            probes.append(dict(x=x, y=y, displayed=rgb, deliveredRGB16=rgb16))
    return dict(modeBefore=before['mode'], recordedExposureEV=edit['after'], outputSize=[width, height],
                beforePreviewSize=[pw, ph], orientation=1, before=before['rgb'], probes=probes)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('case', type=Path)
    parser.add_argument('result', type=Path)
    args = parser.parse_args()
    args.result.write_text(json.dumps(check(args.case.resolve(strict=True)), ensure_ascii=False, indent=2) + '\n', encoding='utf-8')

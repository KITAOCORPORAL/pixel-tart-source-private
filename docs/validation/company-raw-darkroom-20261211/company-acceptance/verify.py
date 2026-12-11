"""Verify one isolated ordinary Windows run without writing any image derivatives."""
import argparse
import hashlib
import io
import json
from pathlib import Path
import sqlite3

import numpy as np
from PIL import Image, ImageCms
import rawpy
import tifffile

SOURCE = '6f596bb234ee5de206c66594bc84205349c363fd6a89ae188ff76dab7c5e53b9'
LIMIT = 2 * 1024**3


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def identity(case, product, phase):
    launch = read(case / f'{phase}-launch.json')
    exit_info = read(case / f'{phase}-exit.json')
    mapped = read(case / f'{phase}-mapped.json')
    require(mapped['pid'] == launch['Id'] == exit_info['Id'], 'mixed PIDs')
    require(exit_info['ExitCode'] == 0 and not exit_info['stop'], 'abnormal exit')
    samples = [json.loads(row) for row in (case / f'{phase}-samples.jsonl').read_text().splitlines()]
    require(len(samples) == exit_info['samples'] and len(samples) > 1, 'incomplete guard log')
    for key, peak_key in [('privateBytes', 'peakPrivateBytes'), ('osPeakWorkingSetBytes', 'osPeakWorkingSetBytes')]:
        require(max(row[key] for row in samples) == exit_info[peak_key] <= LIMIT, peak_key)
    files = {}
    for item in mapped['images']:
        path = Path(item['path']).resolve(strict=True)
        require(path.parent == product and digest(path) == item['sha256'], 'module identity')
        files[path.name] = item['sha256']
    require(len(files) == 5 and 'KitaoSonyYcc0222.dll' in files, 'native decoder missing')
    return dict(**exit_info, productVersion=launch['version'], mappedFiles=files,
                maxSampleGapMs=max(b['elapsedMs']-a['elapsedMs'] for a, b in zip(samples, samples[1:])))


def project(case, source):
    initial = read(case / 'base-work.json')
    graded = read(case / 'graded-work.json')
    reopened = read(case / 'project.ptstudio.json')
    project_id = initial['workflowProjectId']
    require(graded['workflowProjectId'] == reopened['workflowProjectId'] == project_id, 'project identity')
    target, = initial['targets']
    changed, = graded['targets']
    final, = reopened['targets']
    for item in (target, changed, final):
        require(item['id'] == target['id'] and item['sourceHash'] == SOURCE and
                Path(item['path']).resolve(strict=True) == source, 'source identity')
    original_id = target['activeEditVersionId']
    graded_id = changed['activeEditVersionId']
    require(graded_id != original_id and final['activeEditVersionId'] == graded_id, 'active variant')
    require(not (target.get('stack') or {}).get('nodes'), 'baseline stack')
    for item in (changed, final):
        main, = [v for v in item['editVersions'] if v['isMain']]
        require(main['id'] == graded_id and main['originVersionId'] == original_id and
                main['sourceHash'] == SOURCE and main['stack'] == item['stack'], 'main version lineage')
        node, = main['stack']['nodes']
        require(node['enabled'] and node['type'] == 7 and node['opacity'] == 1 and not node['localMask']
                and node['numericParameters'] == {'exposure': 1}, 'unexpected exposure recipe')
    db_path = case / 'runtime/Data/pixel-tart.db'
    with sqlite3.connect(db_path.as_uri() + '?mode=ro', uri=True) as db:
        require(db.execute('select count(*) from Projects where Id=?', (project_id,)).fetchone() == (1,), 'missing project')
        indexed_source, = db.execute('select Path from ProjectSources where ProjectId=?', (project_id,)).fetchone()
        require(Path(indexed_source) == source.parent, 'wrong project source')
    require(read(case / 'exposure-ui.json') == {'before': 0, 'after': 1}, 'visible exposure readback')
    return dict(projectId=project_id, targetId=target['id'], baseVersionId=original_id, gradedVersionId=graded_id)


def exposure_plus_one(codes):
    s = (codes.astype(np.float32) / np.float32(65535)).astype(np.float64)
    linear = np.where(s <= .04045, s/12.92, ((s+.055)/1.055)**2.4)
    y = .2126*linear[..., 0] + .7152*linear[..., 1] + .0722*linear[..., 2]
    rgb = linear * (2/(1+y))[..., None]
    rgb /= np.maximum(1, rgb.max(axis=2, keepdims=True))
    encoded = np.where(rgb <= .0031308, 12.92*rgb, 1.055*rgb**(1/2.4)-.055)
    return np.rint(encoded.astype(np.float32)*65535).astype(np.int32)


def delivery(case, ids, tag):
    manifest_path, = (case/tag).glob('*.kitao-export.json')
    manifest = read(manifest_path)
    image = manifest_path.with_name(manifest_path.name.removesuffix('.kitao-export.json'))
    recipe = manifest['RecipeSnapshot']
    depth = 8 if tag == 'jpeg' else 16
    version = ids['baseVersionId' if tag == 'ungraded' else 'gradedVersionId']
    require(manifest['SourceHash'] == SOURCE and manifest['EditVersionId'] == version and
            manifest['CompletionState'] == 'Completed' and manifest['ExportId'] == manifest['ManagedTaskId'] and
            Path(manifest['OutputPath']) == image and manifest['OutputHash'].lower() == digest(image), 'output provenance')
    require(recipe['BitDepth'] == depth and recipe['SizeMode'] == 'Original' and recipe['Format'] == image.suffix and
            (recipe['Width'], recipe['Height']) == (3080, 4624) and recipe['ColorProfile'] == 'sRGB', 'output recipe')
    with Image.open(image) as reader:
        profile = reader.info['icc_profile']
        profile_name = ImageCms.getProfileDescription(ImageCms.ImageCmsProfile(io.BytesIO(profile))).strip()
        orientation = reader.getexif().get(274)
        require(reader.size == (3080, 4624) and reader.mode == 'RGB' and orientation in (None, 1) and
                'srgb' in profile_name.lower(), 'output ICC, orientation or dimensions')
        if tag == 'jpeg':
            require(reader.format == 'JPEG' and reader.bits == 8 and recipe['Quality'] == 95, 'JPEG precision/quality')
    if tag != 'jpeg':
        with tifffile.TiffFile(image) as tif:
            page, = tif.pages
            require(page.bitspersample == 16 and page.samplesperpixel == 3 and page.photometric == 2, 'TIFF precision')
    return image, dict(task=manifest['ManagedTaskId'], variant=version, adjustment=recipe['AdjustmentFingerprint'],
                       fileSha256=manifest['OutputHash'].lower(), width=3080, height=4624, bitsPerChannel=depth,
                       orientationTag=orientation, icc=profile_name, iccBytes=len(profile), iccSha256=hashlib.sha256(profile).hexdigest())


def pixels(source, images):
    with tifffile.TiffFile(source) as tif:
        first = tif.pages[0]
        require(first.tags[272].value == 'ILCE-7M4' and first.tags[274].value == 8, 'camera identity / orientation')
        sensor, = first.pages
        require(sensor.shape == (3584, 5120, 3) and sensor.bitspersample == 15, 'sensor SubIFD')
    with rawpy.imread(str(source)) as raw:
        sizes = raw.sizes
        decoded = raw.postprocess(use_camera_wb=True, output_bps=16, user_flip=0, output_color=rawpy.ColorSpace.sRGB,
                                  gamma=(2.4, 12.92))
    require(decoded.shape == (3080, 4624, 3) and decoded.dtype == np.uint16, 'LibRaw decoded size/depth')
    upright = np.rot90(decoded, k=1)
    base, graded = [tifffile.memmap(path, mode='r') for path in images[:2]]
    with Image.open(images[2]) as photo:
        jpeg = np.asarray(photo.convert('RGB'))
    require(base.shape == graded.shape == jpeg.shape == upright.shape, 'decoded sizes')
    hashes = [hashlib.sha256() for _ in images]
    exposure_max = 0
    changed, baseline_mae, graded_mae, max_jpeg = 0, 0, 0, 0
    for top in range(0, upright.shape[0], 64):
        rows = slice(top, top+64)
        a, b, j = base[rows], graded[rows], jpeg[rows]
        require(np.array_equal(a, upright[rows]), 'untouched TIFF differs from full upright LibRaw reference')
        for h, block in zip(hashes, (a, b, j)):
            h.update(np.ascontiguousarray(block).tobytes())
        exposure_max = max(exposure_max, int(np.max(np.abs(b.astype(np.int32) - exposure_plus_one(a)))))
        changed += int(np.any(a != b, axis=2).sum())
        j = j.astype(np.int16)
        delta = np.abs(np.rint(b/257).astype(np.int16)-j)
        max_jpeg = max(max_jpeg, int(delta.max()))
        graded_mae += int(delta.sum())
        baseline_mae += int(np.abs(np.rint(a/257).astype(np.int16)-j).sum())
    graded_mae /= jpeg.size
    baseline_mae /= jpeg.size
    require(exposure_max <= 2 and changed > 0 and graded_mae <= 3 and graded_mae < baseline_mae / 3,
            f'pixel comparisons outside tolerance: {exposure_max}, {changed}, {graded_mae}, {baseline_mae}')
    return dict(rawpy=rawpy.__version__, libraw=list(rawpy.libraw_version), camera='Sony ILCE-7M4', sourceExifOrientation=8,
                sensorSubIfd=[5120,3584], decodedBeforeRotation=[4624,3080], availableInsetCrop=[sizes.crop_width, sizes.crop_height],
                nativeSourceRasterSha256=hashlib.sha256(memoryview(decoded).cast('B')).hexdigest(),
                nativeOutputPixelSha256={k:h.hexdigest() for k,h in zip(('ungraded','tiff','jpeg'),hashes)},
                spatialSamples=jpeg.shape[0]*jpeg.shape[1], untouchedMismatchPixels=0,
                exposureChangedPixels=changed, plusOneFormulaMaxAbsCode16=exposure_max,
                jpegVsGradedMeanAbsCode8=graded_mae, jpegVsGradedMaxAbsCode8=max_jpeg, jpegVsBaseMeanAbsCode8=baseline_mae)


def main():
    parser = argparse.ArgumentParser(__doc__)
    parser.add_argument('case', type=Path)
    parser.add_argument('product', type=Path)
    args = parser.parse_args()
    case, product = args.case.resolve(strict=True), args.product.resolve(strict=True)
    source, = (case/'sources').glob('*.ARW')
    require(digest(source) == SOURCE, 'incorrect source hash')
    sessions = {phase: identity(case, product, phase) for phase in ('fresh', 'reopen')}
    require(sessions['fresh']['Id'] != sessions['reopen']['Id'] and
            sessions['fresh']['mappedFiles'] == sessions['reopen']['mappedFiles'], 'cold reopen/build identity')
    ids = project(case, source)
    tags = ('ungraded', 'tiff', 'jpeg')
    results = [delivery(case, ids, tag) for tag in tags]
    outputs = {tag:result[1] for tag,result in zip(tags, results)}
    require(len({x['iccSha256'] for x in outputs.values()}) == 1 and len({x['task'] for x in outputs.values()}) == 3,
            'ICC/task identity mismatch')
    require(outputs['ungraded']['adjustment'] != outputs['jpeg']['adjustment'] == outputs['tiff']['adjustment'], 'recipe lineage')
    report = dict(status='PASS', case=case.name, package=product.name, sourceSha256=SOURCE, sourceBytes=source.stat().st_size,
                  project=ids, sessions=sessions, exports=outputs, decoded=pixels(source,[r[0] for r in results]))
    (case/'VERIFIED.json').write_text(json.dumps(report,indent=2)+'\n', encoding='utf-8')
    print(json.dumps(report['decoded'], indent=2))


if __name__ == '__main__':
    main()

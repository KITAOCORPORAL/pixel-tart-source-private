"""Check a completed Sony replay, including the actual customer JPEG. Emit aggregate data only."""
import argparse
import hashlib
import json
from pathlib import Path

import numpy as np
from PIL import Image
import tifffile


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def require(ok, message):
    if not ok:
        raise ValueError(message)


def fields(data, keys):
    return {key: data[key] for key in keys.split()}


def single(folder, pattern):
    path, = folder.glob(pattern)
    return path


def guard(data):
    row = fields(data, 'ExitCode stop samples peakPrivateBytes osPeakWorkingSetBytes')
    require(row['ExitCode'] == 0 and not row['stop'] and row['samples'] > 0, 'Abnormal exit')
    require(0 < max(row['peakPrivateBytes'], row['osPeakWorkingSetBytes']) < 2**31, 'Memory budget')
    return row


def errors(jpeg, tiff):
    rgb = tifffile.imread(tiff)
    require(rgb.dtype == np.uint16 and rgb.shape == jpeg.shape, 'Invalid reference raster')
    total = peak = 0
    for top in range(0, rgb.shape[0], 128):
        rows = slice(top, top + 128)
        reference = (rgb[rows].astype(np.int32) + 128) // 257
        delta = np.abs(reference - jpeg[rows])
        total += int(delta.sum(dtype=np.int64))
        peak = max(peak, int(delta.max()))
    return dict(meanAbsoluteCode8=total / jpeg.size, maximumCode8=peak, channels=jpeg.size)


def customer_jpeg(case, delivery):
    case_dir = case / 'jpeg-confirmed'
    path = single(case_dir, '*.jpg')
    receipt = read(single(case_dir, '*.jpg.kitao-export.json'))
    require(receipt == read(case / 'jpeg-confirmed-receipt.json') == read(single(case_dir, '.kitao-export-tasks/*/task.json')),
            'Sidecar, task and UI replay differ')
    first = read(single(case / 'first', '*.tif.kitao-export.json'))
    require(receipt['CompletionState'] == 'Completed' and receipt['Recipe'] == 'Jpeg' and sha(path) == receipt['OutputHash'].lower(),
            'JPEG receipt does not match the output')
    for key in ('SourceHash', 'EditVersionId', 'StudioTargetId', 'ProcessingVersion'):
        require(receipt[key] == first[key], 'Customer TIFF/JPEG differ on ' + key)
    snapshot = receipt['RecipeSnapshot']
    for key in ('RawDefinition', 'RawInput', 'AdjustmentFingerprint', 'ColorProfile', 'OutputWidth', 'OutputHeight'):
        require(snapshot[key] == first['RecipeSnapshot'][key], 'Different frozen ' + key)
    b = delivery['photos']['B']
    require(receipt['EditVersionId'] == delivery['approvedVersionId'] == b['publishedVersionId'] and
            receipt['EditVersionId'] != delivery['currentMainVersionId'] and receipt['StudioTargetId'] == b['targetId'] and
            receipt['SourceHash'].lower() == b['sourceSHA256'].lower() and
            read(case / 'project.ptstudio.json')['confirmedCustomerTargetIds'] == [b['targetId']], 'Wrong confirmation')
    require(receipt['ProcessingVersion'] == snapshot['RawDefinition']['LocalEdits']['Stack']['ProcessingVersion'] == 8 and
            snapshot['BitDepth'] == 8 and snapshot['Quality'] == 95, 'Unexpected recipe')
    with Image.open(path) as im:
        orientation = im.getexif().get(274)
        require(im.format == 'JPEG' and im.mode == 'RGB' and im.size == (4688, 7028) and orientation in (None, 1), 'Wrong JPEG geometry')
        icc = hashlib.sha256(im.info['icc_profile']).hexdigest()
        require(icc == delivery['outputs']['first']['pixels']['iccSHA256'], 'JPEG and TIFF ICC differ')
        pixels = np.asarray(im)
    bright = errors(pixels, single(case / 'first', '*.tif'))
    dark = errors(pixels, single(case / 'reopen-main', '*.tif'))
    require(bright['meanAbsoluteCode8'] < dark['meanAbsoluteCode8'], 'Wrong appearance')
    return dict(fileSha256=sha(path), iccSha256=icc, size=[4688, 7028], exifOrientationTag=orientation,
                bits=8, quality=95, taskAndRecipeVerified=True, vsApproved=bright, vsCurrentMain=dark)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ('release', 'bayer', 'ycc', 'backfill', 'prior_bayer', 'prior_ycc', 'output'):
        parser.add_argument(key, type=Path)
    a = parser.parse_args()
    manifest = read(a.release / 'package.json')
    version = '2.3.0+' + manifest['sourceCommit']
    d = read(a.bayer / 'DELIVERY-WITH-MANUAL.json')
    y = read(a.ycc / 'VERIFIED.json')
    old = read(a.prior_bayer / 'DELIVERY.json')
    old_y = read(a.prior_ycc / 'VERIFIED.json')
    require(d['workingSpace'] == 'LinearProPhotoD50V2' and d['processingVersion'] == 8 and
            d['manualSelectionControlsVerified'] and (d['approvedEV'], d['mainEV']) == (1.25, -1.5), 'Unexpected case')
    guards = {}
    for phase in ('fresh', 'grade', 'reopen', 'manual-tail', 'customer-jpeg'):
        launch = read(a.bayer / (phase + '-launch.json'))
        end = read(a.bayer / (phase + '-exit.json'))
        require(launch['version'] == version and launch['Id'] == end['Id'], 'Wrong process')
        guards[phase] = guard(end)
    photos = {}
    for role, expected in [('A', False), ('B', True)]:
        photo = d['photos'][role]
        require(photo['selected'] is expected and photo['sourceSHA256'] == sha(a.bayer / 'sources' / role / 'FRAME.ARW'), 'Wrong photo')
        photos[role] = fields(photo, 'sourceSHA256 rating selected prepared')
        photos[role]['browser'] = fields(photo['browser'], 'size sceneCorrelationA sceneCorrelationB maeToA maeToB')
    outputs = {}
    for key in ('approved-control', 'first', 'second', 'manual-customer', 'current-main', 'reopen-main', 'a-control'):
        output = d['outputs'][key]
        require(sha(single(a.bayer / key, '*.tif')) == output['outputSHA256'].lower(), 'TIFF changed: ' + key)
        outputs[key] = fields(output, 'pixels outputSHA256')
        if key in old['outputs']:
            require(output['pixels'] == old['outputs'][key]['pixels'], 'Different pixels vs previous release: ' + key)
    require(all(outputs[k] == outputs['approved-control'] for k in ('first', 'second', 'manual-customer')) and
            outputs['current-main'] == outputs['reopen-main'] != outputs['first'], 'Incorrect customer or current output')
    data = fields(d, 'selectionVersion confirmedRevision realPhone manualSelectionControlsVerified browser approvedEV mainEV brightDarkDisplayDifference processingVersion workingSpace')
    data.update(photos=photos, tiff=outputs, customerJpeg=customer_jpeg(a.bayer, d), guards=guards,
                entry=fields(read(a.bayer / 'raw-entry.json'), 'scanToFrameMs editToFrameMs firstTargetStarsEnabled'),
                previousGradeGuard=guard(read(a.prior_bayer / 'grade-exit.json')),
                previousVersion=read(a.prior_bayer / 'grade-launch.json')['version'],
                sameNativeTiffAndIccAsPrevious=sorted(old['outputs']))
    require(y['status'] == 'PASS' and y['decoded']['spatialSamples'] == 3080 * 4624 and
            y['decoded']['untouchedMismatchPixels'] == y['decoded']['plusOneFormulaMaxAbsCode16'] == 0, 'YCC reference mismatch')
    ycc = fields(y, 'status sourceSha256 sourceBytes decoded')
    ycc['guards'] = {}
    for key in ('fresh', 'reopen'):
        proc = y['sessions'][key]
        require(proc['productVersion'] == version, 'Wrong YCC version')
        for name in ('KitaoPhotoSelector.exe', 'KitaoPhotoSelector.dll', 'RAWSelectionAssistant.Core.dll', 'KitaoSonyYcc0222.dll', 'raw_r.dll'):
            require(proc['mappedFiles'][name].lower() == manifest['files']['GuangJing-x64/' + name]['sha256'], 'Wrong ' + name)
        ycc['guards'][key] = guard(proc)
    ycc['mappedFileSha256'] = y['sessions']['fresh']['mappedFiles']
    ycc['exports'] = {}
    for key in ('ungraded', 'tiff', 'jpeg'):
        out = y['exports'][key]
        require(sha(single(a.ycc / key, '*.jpg' if key == 'jpeg' else '*.tif')) == out['fileSha256'].lower() ==
                old_y['exports'][key]['fileSha256'].lower(), 'YCC bytes changed')
        ycc['exports'][key] = fields(out, 'fileSha256 width height bitsPerChannel orientationTag iccSha256')
    ycc['previousVersion'] = old_y['sessions']['fresh']['productVersion']
    lib = read(a.backfill)
    require(lib['coreSha256'].lower() == manifest['binarySha256']['RAWSelectionAssistant.Core.dll'] and
            lib['rows'] == lib['missingBefore'] == lib['Updated'] == 2500 and
            lib['Skipped'] == lib['Failed'] == lib['missingAfter'] == 0 and not lib['warnings'], 'Backfill incomplete')
    report = dict(sourceCommit=manifest['sourceCommit'], binarySha256=manifest['binarySha256'],
                  serviceSha256=manifest['serviceSha256'], bayer=data, ycc=ycc, library=lib)
    with a.output.open('x', encoding='utf-8', newline='\n') as stream:
        json.dump(report, stream, indent=2, allow_nan=False)
        stream.write('\n')
    print(json.dumps(data['customerJpeg']))


if __name__ == '__main__':
    main()

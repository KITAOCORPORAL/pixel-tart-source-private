"""Register the actual WPF and browser drawings to the decoded final files, including all four edges."""
import argparse
import io
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageCms, ImageDraw, ImageFilter, ImageFont, ImageOps

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'company-sony-raw-delivery-20261209' / 'delivery'))
from pixels import digest, native, one, output_image, require


def read(path):
    return json.loads(path.read_bytes())


def rgb(path, limit=1200):
    with Image.open(path) as source:
        profile = source.info.get('icc_profile')
        image = ImageOps.exif_transpose(source).convert('RGB')
        image.thumbnail((limit, limit), Image.Resampling.LANCZOS)
    if profile:
        image = ImageCms.profileToProfile(image, ImageCms.ImageCmsProfile(io.BytesIO(profile)),
                                          ImageCms.createProfile('sRGB'), outputMode='RGB')
    return image


def extent(path, rect):
    x, y, w, h = rect
    require(w > 0 and h > 0, 'Empty drawn photo in '+str(path))
    with Image.open(path) as image:
        require(x >= -1.01 and y >= -1.01 and x+w <= image.width+1.01 and y+h <= image.height+1.01,
                'Photo rectangle exceeds its captured element: '+str(path))
        return image.convert('RGB').transform((round(w), round(h)), Image.Transform.EXTENT, (x, y, x+w, y+h),
                                               resample=Image.Resampling.BICUBIC)


def wpf(root, observation, stage):
    geometry = observation['composition'][stage]
    whole, visible = geometry['fullPhotoDip'], geometry['visiblePhotoDip']
    # A half-DIP threshold accommodates boundary rounding while rejecting a real WPF clip.
    require(max(abs(x-y) for x, y in zip(whole, visible, strict=True)) <= .51,
            'The WPF viewport clips the rendered photo: '+stage)
    x, y, w, h = visible
    left, top = geometry['rasterOriginDip']
    return extent(root / geometry['file'], (x-left, y-top, w, h))


def browser(root, label):
    data = read(root / f'{label}-browser-geometry.json')
    require(data['locked'] and data['selected'] == (label == 'B'), 'Unexpected browser card lock/selection')
    require(data['fit'] == 'contain' and data['position'] == '50% 50%' and
            all(item == '0px' for item in data['padding'] + data['border']), 'Unexpected CSS image layout')
    width, height = data['imageBox'][2:]
    nw, nh = data['natural']
    ratio = min(width / nw, height / nh)
    w, h = nw*ratio, nh*ratio
    rect = ((width-w)/2, (height-h)/2, w, h)
    return extent(root / f'{label}-browser-element.png', rect), {**data, 'visiblePhotoInElementCssPx': rect}


def luma(im, size):
    # The 32x48 WPF portrait thumbnail and the independent area resampler have different
    # subpixel kernels. Register features at a common one-pixel optical scale. RGB error
    # below still uses the unsmoothed pixels.
    low_pass = im.convert('L').resize(size, Image.Resampling.BOX).filter(ImageFilter.GaussianBlur(1))
    return np.asarray(low_pass, dtype=np.float64)


def correlation(a, b):
    a = a - np.mean(a)
    b = b - np.mean(b)
    norm = np.linalg.norm(a) * np.linalg.norm(b)
    return float(np.sum(a*b)/norm) if norm > 1e-8 else 0.


def reference_patches(reference):
    h, w = reference.shape
    # Patches actually touch the named edge. Select the most textured patch along that edge
    # in the delivered reference only, before matching any of the observed surfaces.
    pw, ph = max(6, round(w*.28)), max(6, round(h*.21))
    patches = {}
    for edge in ('top', 'bottom', 'left', 'right'):
        horizontal = edge in ('top', 'bottom')
        patch_w, patch_h = (pw, ph) if horizontal else (max(6, round(w*.21)), max(6, round(h*.28)))
        positions = []
        for offset in np.linspace(.05, .95, 14):
            x = round((w-patch_w)*offset) if horizontal else (0 if edge == 'left' else w-patch_w)
            y = (0 if edge == 'top' else h-patch_h) if horizontal else round((h-patch_h)*offset)
            window = reference[y:y+patch_h, x:x+patch_w]
            detail = np.mean(np.abs(np.diff(window, axis=0))) + np.mean(np.abs(np.diff(window, axis=1)))
            positions.append((float(detail), x, y, patch_w, patch_h))
        patches[edge] = max(positions)
    return patches


def register_edges(expected, seen):
    h, w = expected.shape
    result = {}
    for edge, (detail, x, y, pw, ph) in reference_patches(expected).items():
        patch = expected[y:y+ph, x:x+pw]
        template = patch - np.mean(patch)
        norm = np.sum(template*template)
        search_x, search_y = min(5, max(3, round(w*.08))), min(5, max(3, round(h*.08)))
        candidates = []
        for py in range(max(0, y-search_y), min(h-ph, y+search_y)+1):
            for px in range(max(0, x-search_x), min(w-pw, x+search_x)+1):
                tile = seen[py:py+ph, px:px+pw]
                denom = np.sqrt(norm*np.sum((tile-np.mean(tile))**2))
                score = float(np.sum(template*tile)/denom) if denom > 1e-8 else 0.
                candidates.append((score, -((x-px)**2+(y-py)**2), px-x, py-y))
        best, _, dx, dy = max(candidates)
        zero = correlation(patch, seen[y:y+ph, x:x+pw])
        result[edge] = dict(referenceRectPx=[x,y,pw,ph], detail=round(detail,3),
                            samePosition=round(zero,5), best=round(best,5), bestOffsetPx=[dx,dy])
    return result


TRANSFORMS = {'identity': None, 'leftRight': Image.Transpose.FLIP_LEFT_RIGHT, 'topBottom': Image.Transpose.FLIP_TOP_BOTTOM,
              'rotate90': Image.Transpose.ROTATE_90, 'rotate180': Image.Transpose.ROTATE_180,
              'rotate270': Image.Transpose.ROTATE_270, 'transpose': Image.Transpose.TRANSPOSE, 'transverse': Image.Transpose.TRANSVERSE}


def comparison(reference, observation, *, independent=False):
    # Analyse no finer than the lower-resolution image. Keep the much smaller real
    # filmstrip raster at its native scale, not at an artificially enlarged resolution.
    raw_scale = min(1., observation.width/reference.width, observation.height/reference.height)
    def common_size(max_edge):
        scale = min(raw_scale, max_edge / max(reference.size))
        return tuple(max(1, round(length*scale)) for length in reference.size)
    size = common_size(640)
    orientation_size = common_size(160)
    orientation_ref = luma(reference, orientation_size)
    scores = {key: round(correlation(orientation_ref, luma(observation if transform is None else observation.transpose(transform), orientation_size)), 5)
              for key, transform in TRANSFORMS.items()}
    edges = register_edges(luma(reference,size), luma(observation,size))
    observed_rgb = np.asarray(observation.resize(size,Image.Resampling.BOX),dtype=float)
    expected_rgb = np.asarray(reference.resize(size,Image.Resampling.BOX),dtype=float)
    error = np.abs(observed_rgb-expected_rgb)
    # Accept one registration pixel of resampling tolerance. The expected RAW and
    # every observed product surface are sized from the measured active raster.
    pix_tolerance = 1
    score_floor = .70 if independent else .87
    aspect_error = abs(observation.width*reference.height/reference.width-observation.height)
    aspect_tolerance = max(2.1, observation.height*.003)
    alternative = max(value for name, value in scores.items() if name != 'identity')
    checks = dict(orientation=scores['identity'] > score_floor and scores['identity'] > alternative + .05,
                  aspect=aspect_error <= aspect_tolerance,
                  fourEdges=all(p['samePosition'] > score_floor and max(abs(x) for x in p['bestOffsetPx']) <= pix_tolerance for p in edges.values()))
    return dict(referenceSize=reference.size, observedSize=observation.size, registrationSize=size,
                orientationSize=orientation_size, allOrientations=scores,
                aspectHeightErrorPx=round(aspect_error,4), aspectHeightTolerancePx=round(aspect_tolerance,4),
                edgeOffsetTolerancePx=pix_tolerance, edges=edges, rgb8MeanAbsoluteError=round(float(error.mean()),4),
                rgb8AbsErrorP95=round(float(np.percentile(error,95)),2), checks=checks,
                passed=all(checks.values()))


def delivery_file(path, source_hash, version, kind, confirmed_target=None):
    info = native(path)
    receipt = read(Path(str(path)+'.kitao-export.json'))
    file_hash = digest(path)
    require(receipt['SourceHash'].lower() == source_hash and receipt['EditVersionId'] == version and
            receipt['OutputHash'].lower() == file_hash and receipt['CompletionState'] == 'Completed', 'Incorrect source or edit '+str(path))
    if confirmed_target is not None:
        require(receipt['StudioTargetId'] == confirmed_target, 'Incorrect confirmed export target '+str(path))
    recipe = receipt['RecipeSnapshot']
    require(info['orientation'] == 1 and info['format'] == kind and
            info['size'] == [recipe['Width'], recipe['Height']] and recipe['SizeMode'] == 'Original' and
            recipe['BitDepth'] == info['bitDepth'] == (16 if kind == 'TIFF' else 8), 'Unexpected output geometry or precision '+str(path))
    require(info['iccSHA256'] != 'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855', 'Missing output ICC '+str(path))
    return dict(path=str(path), sourceHash=source_hash, version=version, fileSHA256=file_hash,
                targetId=receipt.get('StudioTargetId'), recipeColorProfile=recipe['ColorProfile'],
                adjustmentFingerprint=recipe['AdjustmentFingerprint'], **info)


def compare_baseline_encoder(report, tiff, jpeg):
    # Independent projects assign new edit IDs. Match both the original ARW and all
    # bytes of the encoder's rendered TIFF input, including its dimensions and ICC.
    baseline = one((image for image in report['images']
                    if image['raw'].lower() == tiff['sourceHash'] and image['input'].lower() == tiff['fileSHA256']),
                   'matching RAW and rendered TIFF in the baseline JPEG replay')
    expected = baseline['output']
    checks = dict(fileBytes=expected['jpeg'] == jpeg['fileSHA256'], fullDecodedRGB=expected['rgb'] == jpeg['nativeRGB'],
                  icc=expected['icc'] == jpeg['iccSHA256'], orientation=expected['orientation'] == jpeg['orientation'],
                  dimensions=expected['size'] == jpeg['size'])
    return dict(rawSHA256=baseline['raw'], encodedInputTiffSHA256=baseline['input'],
                baselineVersion=baseline['version'], baselineOutput=expected, checks=checks, passed=all(checks.values()))


def raw_reference(case, record):
    label = record['role']
    data = record['libRawVisibleAndReference']
    require(digest(case/'sources'/label/'FRAME.ARW') == data['sha256'], 'Different RAW input '+label)
    path = case/'reference'/f'{label}-reference1024.png'
    require(digest(path) == data['reference1024']['fileSha256'], 'Different independent development '+label)
    ref = rgb(path)
    require(list(ref.size) == data['reference1024']['geometry'], 'Unexpected reference size '+label)
    sizes = data['rawpySizes']
    width, height = sizes['width'], sizes['height']
    # LibRaw's orientation bit 2 exchanges axes; rawpy rendered this upright reference using that value.
    upright = [height, width] if sizes['flip'] & 4 else [width, height]
    return ref, dict(rawSHA256=data['sha256'], referenceSHA256=data['reference1024']['fileSha256'],
                     sourceModel=record['localFileTags']['IFD0:Model'], exifOrientation=record['localFileTags']['IFD0:Orientation'],
                     sensorRaster=[sizes['raw_width'], sizes['raw_height']], active=[width, height],
                     cameraDefaultCropOrigin=record['defaultCropOriginExifTag'],
                     cameraDefaultCropSize=record['defaultCropSizeExifTag'],
                     librawDefaultCrop=[sizes['crop_width'], sizes['crop_height']],
                     librawFlip=sizes['flip'], uprightActive=upright)


def font(size):
    for file in ('C:/Windows/Fonts/msyh.ttc', 'C:/Windows/Fonts/Deng.ttf', '/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc'):
        if Path(file).is_file(): return ImageFont.truetype(file, size)
    return ImageFont.load_default(size=size)


def sheet(rows, path):
    width, col, gap, left = 1200, 360, 24, 34
    credits = [(label, credit) for label, _, _, _, credit in rows if credit]
    image = Image.new('RGB',(width, 1040 + 26*len(credits)),'#fafafa')
    d = ImageDraw.Draw(image)
    d.text((left,16),'Sony RAW 构图核对', font=font(32), fill='#202022')
    for row,(label,title,photos,full_size,_) in enumerate(rows):
        y = 81 + row*483
        d.text((left,y),f'{label}   {title}',font=font(21),fill='#212327')
        for i,(name,photo) in enumerate(zip(('暗室','客户页','成片'),photos,strict=True)):
            x = left+i*(col+gap)
            d.text((x,y+40), name,font=font(19),fill='#38393d')
            frame = (x,y+78,x+col,y+404)
            d.rectangle(frame, fill='#e9e9ea')
            scaled = ImageOps.contain(photo,(col,326),Image.Resampling.LANCZOS)
            image.paste(scaled,(x+(col-scaled.width)//2, y+78+(326-scaled.height)//2))
            caption = (f'{photo.width} × {photo.height} · 窗口画面' if i == 0 else
                       f'{photo.width} × {photo.height} · Chrome 卡片画面' if i == 1 else
                       f'{full_size[0]} × {full_size[1]} · TIFF16')
            d.text((x,y+415),caption,font=font(15),fill='#45464a')
    for line, (label, credit) in enumerate(credits):
        # Keep the attribution legible without letting long license text alter photo cells.
        d.text((left, 1020+26*line), label+'  '+credit, font=font(13), fill='#45464a')
    image.save(path)


def viewport(case, snapshot, label, expected_geometry):
    require(Path(snapshot['targetPath']) == case/'sources'/label/'FRAME.ARW' and snapshot['composition']['label'] == label,
            'Wrong WPF target '+label)
    require(snapshot['fit'] and snapshot['panX'] == snapshot['panY'] == 0 and snapshot['viewSourceSize'] == expected_geometry,
            'WPF viewport differs from upright active sensor window '+label)
    captures = case/'composition'
    composition = snapshot['composition']
    if composition.get('filmstrip') is not None:
        require(composition['thumbnailStretch'] == 'Uniform', 'Filmstrip thumbnail stretch changed')
    return (wpf(captures, snapshot, 'darkroom'),
            wpf(captures, snapshot, 'filmstrip') if composition.get('filmstrip') else None,
            rgb(captures/composition['thumbnailSource']) if composition.get('thumbnailSource') else None)


def surface_comparison(reference, observed, snapshot):
    if observed is not None:
        return comparison(reference, observed)
    return dict(passed=False, checks={'actualVisibleFilmstrip': False},
                reason=snapshot['composition'].get('filmstripCapture', 'The visible photo was not captured.'))


def verify(case, out, sources, *, wpf_only=False, jpeg=None, jpeg_a=None, titles=None, jpeg_baseline=None):
    captures = case/'composition'
    source_info = read(sources)
    encoder = read(jpeg_baseline) if jpeg_baseline else None
    delivery = read(case/('initial-work.json' if wpf_only else 'before-send.json'))
    if not wpf_only:
        ws = read(case/'runtime/OnlineSelection/workspace.json')
        locked = one(ws['FinalResults'], 'locked result')
        require(locked['IsLocked'], 'Customer result has not been locked')
        selected_ids = [item['ImageId'] for item in locked['Items'] if item['Selected']]
        customer = read(case/'browser.json')
        require(selected_ids == customer['selectedImageIds'] == [customer['BImageId']], 'Customer did not confirm only B')
    rows, findings = [], {}
    for label in ('A','B'):
        record = one((r for r in source_info['samples'] if r['role'] == label), 'RAW metadata '+label)
        reference, geometry = raw_reference(case, record)
        t = one((item for item in delivery['targets'] if Path(item['path']) == case/'sources'/label/'FRAME.ARW'), label)
        sha = geometry['rawSHA256']
        require(sha == t['sourceHash'].lower(), 'Wrong project source '+label)
        original = read(one(case.glob('snap-composition-'+label+'-*.json'), 'first WPF frame '+label))
        require(original['mode'] == '原片', 'Reference checkpoint already edited '+label)
        neutral, neutral_strip, neutral_proxy = viewport(case, original, label, geometry['uprightActive'])
        checks = {'rawToNeutralDarkroom': comparison(reference, neutral, independent=True),
                  'neutralDarkroomToFilmstrip': surface_comparison(neutral, neutral_strip, original),
                  'neutralDarkroomToThumbnail': surface_comparison(neutral, neutral_proxy, original)}
        credit = record.get('attribution')
        finding = dict(targetId=t['id'], raw=geometry, landmarks=record['visual'], attribution=credit,
                       originalViewport=original['composition'], comparisons=checks)
        findings[label] = finding
        if wpf_only:
            continue

        version = t['activeEditVersionId']
        snapshot = read(case/'brightness.json')['afterFrame'] if label == 'B' else original
        if label == 'B':
            require(snapshot['mode'] in ('仿色结果','仿色'), 'B must show edited results')
        window, strip, thumbnail = viewport(case,snapshot,label,geometry['uprightActive'])
        tiff = output_image(case/('second' if label == 'B' else 'a-control'))
        confirmed_target = t['id'] if label == 'B' else None
        output = delivery_file(tiff,sha,version,'TIFF',confirmed_target)
        require(output['size'] == geometry['uprightActive'], 'TIFF differs from upright active sensor window '+label)
        actual = rgb(tiff)
        client, layout = browser(captures,label)
        require(layout['imageId'] == customer[label+'ImageId'], 'Browser capture refers to another photo '+label)
        online = one((a for a in ws['Assets'] if a['Id'] == layout['imageId']), 'published photo '+label)
        prepared_receipt = read(Path(online['LocalSourcePath']+'.kitao-export.json'))
        require(prepared_receipt['StudioTargetId'] == t['id'] and prepared_receipt['SourceHash'].lower() == sha and
                prepared_receipt['EditVersionId'] == version, 'Photo in album differs from RAW/edit '+label)
        response_path = captures/f'{label}-browser-response.jpg'
        shown = one((image for image in customer['images'] if image['imageId'] == layout['imageId']), 'browser response '+label)
        require(digest(response_path) == shown['encodedSHA256'], 'Captured browser response changed '+label)
        checks.update(darkroom=comparison(actual, window), filmstrip=surface_comparison(actual, strip, snapshot),
                      filmstripProxy=surface_comparison(actual, thumbnail, snapshot),
                      browserCss=comparison(actual, client), browserJpeg=comparison(actual, rgb(response_path)))
        jpeg_path = jpeg if label == 'B' else jpeg_a
        jpeg_output = delivery_file(jpeg_path,sha,version,'JPEG',confirmed_target)
        require(jpeg_output['size'] == output['size'] and jpeg_output['iccSHA256'] == output['iccSHA256'],
                'Final JPEG/TIFF geometry or ICC differs '+label)
        if label == 'B':
            require(jpeg_output['adjustmentFingerprint'] == output['adjustmentFingerprint'], 'Different frozen JPEG/TIFF recipe')
        checks['finalJpeg'] = comparison(actual, rgb(jpeg_path))
        if encoder:
            checks['jpegAgainstBaselineEncoder'] = compare_baseline_encoder(encoder, output, jpeg_output)
        title = (titles or {}).get(label) or geometry['sourceModel']
        rows.append((label,title,[window, client, actual], output['size'], credit))
        finding.update(file=output, jpeg=jpeg_output, finalViewport=snapshot['composition'], customerGeometry=layout,
                       customerImageId=online['Id'], customerConfirmed=label=='B')
    out.mkdir(parents=True,exist_ok=True)
    if not wpf_only:
        sheet(rows,out/'COMPOSITION.png')
    failures = [label+' '+stage+' '+','.join(k for k,v in values['checks'].items() if not v)
                for label, record in findings.items() for stage, values in record['comparisons'].items() if not values['passed']]
    result = dict(case=case.name, scope='originalWpf' if wpf_only else 'endToEnd', projectId=delivery['workflowProjectId'],
                  photos=findings, failures=failures, passed=not failures)
    (out/('WPF_GEOMETRY.json' if wpf_only else 'COMPOSITION.json')).write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
    if failures:
        raise ValueError('\n'.join(failures))


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('case',type=Path);parser.add_argument('output',type=Path)
    parser.add_argument('--sources',type=Path,default=Path(__file__).with_name('SOURCES.json'))
    parser.add_argument('--wpf-only',action='store_true',help='Only verify the original filmstrip and darkroom against the independent RAW')
    parser.add_argument('--jpeg',type=Path,help='Ordinary B confirmation JPEG with its receipt')
    parser.add_argument('--jpeg-a',type=Path);parser.add_argument('--title-a');parser.add_argument('--title-b')
    parser.add_argument('--jpeg-baseline',type=Path,help='Optional paired encoder replay using the same RAWs and rendered TIFFs')
    args=parser.parse_args()
    if not args.wpf_only and not (args.jpeg and args.jpeg_a):
        parser.error('end-to-end comparisons require --jpeg and --jpeg-a')
    verify(args.case.resolve(strict=True),args.output,args.sources,wpf_only=args.wpf_only,jpeg=args.jpeg,jpeg_a=args.jpeg_a,
           jpeg_baseline=args.jpeg_baseline,titles={'A':args.title_a,'B':args.title_b})

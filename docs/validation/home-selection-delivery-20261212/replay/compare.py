"""Compare alternating ordinary Windows replays on the same pair of source RAWs."""
import argparse
import hashlib
import json
from pathlib import Path
from statistics import median


def require(ok, message):
    if not ok:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_bytes())


def sha(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()


def timing(case):
    raw = read(case / 'selection-events.json')
    mapped = read(case / 'mapped.json')
    launch = read(case / 'grade-launch.json')
    guard = read(case / 'grade-exit.json')
    require(raw['pid'] == mapped['pid'] == launch['Id'] == guard['Id'] and launch['version'] == mapped['version']
            and guard['ExitCode'] == 0 and not guard['stop'] and guard['samples'] > 0 and
            0 < max(guard['peakPrivateBytes'], guard['osPeakWorkingSetBytes']) <= 2 * 1024**3,
            'Unexpected build, process or guard stop in ' + case.name)
    customer_path, = [f for f in (case / 'browser.json', case / 'customer-inspection.json') if f.is_file()]
    client = read(customer_path)
    require(client['transport'] == 'public-http' and client['browser'] is None, 'Expected HTTP observation')
    ticks = {event['key']: event['tick'] for event in raw['events']}
    require(len(ticks) == len(raw['events']) and raw['clock'] > 0, 'Duplicate / invalid WPF clock')
    origin = ticks['click']
    ms = {key: (value - origin) * 1000 / raw['clock'] for key, value in ticks.items()}
    # Windows Stopwatch and Python perf_counter_ns use the system QPC clock.
    # Keep offsets as integers until the final division to avoid cancellation.
    ns = {key: client['timing'][key]['perfCounterNs'] for key in ('requestStarted', 'firstJpegCompleted', 'firstJpegDecoded')}
    ms.update({key: (v * raw['clock'] - origin * 1_000_000_000) / (raw['clock'] * 1_000_000) for key, v in ns.items()})
    expected = ('click', 'disabled', 'feedback', 'render1', 'render2', 'albumCreated', 'firstProxy',
                'previewsReady', 'uploadEnabled', 'uploadClick', 'cloudReady', 'publishEnabled', 'publishClick',
                'linkReady', 'requestStarted', 'firstJpegCompleted', 'firstJpegDecoded')
    require(set(expected) <= ms.keys(), 'Missing events: ' + ', '.join(sorted(set(expected) - ms.keys())))
    require(all(ms[a] <= ms[b] for a, b in zip(expected, expected[1:])), 'Out-of-order measurement')
    require(abs(ms['firstJpegDecoded'] - ms['requestStarted'] - client['timing']['firstJpegDecodedMs']) < .001,
            'Customer timing does not agree with the shared clock')
    wait = dict(beforeUpload=ms['uploadClick'] - ms['uploadEnabled'],
                beforePublish=ms['publishClick'] - ms['publishEnabled'],
                beforeCustomerRequest=ms['requestStarted'] - ms['linkReady'])
    stages = dict(feedback=ms['feedback'], firstFullRender=ms['render1'], allFullRenders=ms['render2'],
                  previewsReady=ms['previewsReady'], uploadEnabled=ms['uploadEnabled'],
                  uploading=ms['publishEnabled'] - ms['uploadClick'], publishing=ms['linkReady'] - ms['publishClick'],
                  requestToFirstJpeg=ms['firstJpegCompleted'] - ms['requestStarted'],
                  requestToFirstDecode=ms['firstJpegDecoded'] - ms['requestStarted'],
                  wallToFirstDecode=ms['firstJpegDecoded'], **wait, totalActionGaps=sum(wait.values()),
                  netToFirstDecode=ms['firstJpegDecoded'] - sum(wait.values()))
    state = read(case / 'before-send.json')
    targets = {t['id']: t for t in state['targets']}
    order = [Path(t['path']).parent.name for t in state['targets']]
    require(len(targets) == 2 and sorted(order) == ['A', 'B'] and all(t['selected'] for t in targets.values()),
            'Expected the two same-name RAWs selected')
    workspace = read(case / 'runtime/OnlineSelection/workspace.json')
    project, = workspace['Projects']
    require(project['Id'] == client['albumId'] and project['WorkflowProjectId'] == state['workflowProjectId'],
            'Unrelated customer workspace')
    assets = {asset['Id']: asset for asset in workspace['Assets']}
    content = {}
    for preview in client['images']:
        role = preview['label']
        asset = assets[preview['imageId']]
        prepared = Path(asset['LocalSourcePath'])
        receipt = read(Path(str(prepared) + '.kitao-export.json'))
        # The server creates a distinct 1600 px preview from the uploaded local JPEG.
        served = (case / 'service-state/Objects' / project['Id'].replace('-', '') /
                  preview['imageId'].replace('-', '') / 'preview.jpg')
        target = targets[receipt['StudioTargetId']]
        src = Path(target['path'])
        require(src.parent == case / 'sources' / role and src.stem == 'FRAME' and
                sha(src) == receipt['SourceHash'].lower() == target['sourceHash'].lower() and
                receipt['EditVersionId'] == target['activeEditVersionId'] and receipt['CompletionState'] == 'Completed' and
                sha(prepared) == receipt['OutputHash'].lower() and sha(served) == preview['encodedSHA256'],
                'Original, version, prepared TIFF or HTTP JPEG mismatch')
        content[role] = dict(rawSHA256=target['sourceHash'].lower(), preparedSHA256=receipt['OutputHash'].lower(),
                             proxySHA256=sha(Path(asset['ProxyJpegPath'])),
                             jpegSHA256=preview['encodedSHA256'], decodedRGB=preview['decodedRGB'])
    control, = (case / 'approved-control').glob('*.tif')
    require(len(assets) == len(client['images']) == len(content) == 2 and sha(control) == content['B']['preparedSHA256'],
            'Independent bright B did not match the served rendition')
    return dict(case=case.name, started=launch['creationUtc'], projectId=state['workflowProjectId'], albumId=project['Id'],
                renderOrder=order, firstHttpImage=client['images'][0]['label'], mapped=mapped, guard=guard,
                qpcFrequency=raw['clock'], ticks=ticks, clientQpcNs=ns, metricsMs=stages, content=content)


def compare(cases):
    require(len(cases) >= 2 and len(cases) % 2 == 0, 'Supply alternating old/new pairs')
    rows = [timing(c.resolve(strict=True)) for c in cases]
    for key in ('projectId', 'albumId'):
        require(len({row[key] for row in rows}) == len(rows), 'Reused ' + key)
    require(all(a['started'] < b['started'] for a, b in zip(rows, rows[1:])), 'Expected chronological order')
    for key in ('content', 'renderOrder', 'firstHttpImage', 'qpcFrequency'):
        require(all(row[key] == rows[0][key] for row in rows), 'Mismatched inputs / pixels / order: ' + key)
    core = [row['mapped']['images']['RAWSelectionAssistant.Core.dll'] for row in rows]
    require(core[0] != core[1] and all(x == core[i % 2] for i, x in enumerate(core)), 'Expected alternating Core builds')
    content = rows[0]['content']
    for row in rows:
        del row['content']
    summary = {}
    for key in rows[0]['metricsMs']:
        values = [row['metricsMs'][key] for row in rows]
        old, new = median(values[::2]), median(values[1::2])
        summary[key] = dict(before=round(old, 3), after=round(new, 3), saved=round(old-new, 3))
    for row in rows:
        row['metricsMs'] = {key: round(value, 3) for key, value in row['metricsMs'].items()}
    return dict(unit='ms', browserPaintMs=None, humanWaitMs=None,
                scope='Private Windows UI automation and HTTP loopback. Action gaps excluded from netToFirstDecode.',
                medianMs=summary, content=content, runs=rows)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('cases', type=Path, nargs='+')
    parser.add_argument('--single', action='store_true', help='Verify one case without calculating a speedup')
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    if args.single and len(args.cases) != 1:
        parser.error('--single requires one case')
    result = timing(args.cases[0].resolve(strict=True)) if args.single else compare(args.cases)
    args.output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print(json.dumps(result['metricsMs' if args.single else 'medianMs'], indent=2))

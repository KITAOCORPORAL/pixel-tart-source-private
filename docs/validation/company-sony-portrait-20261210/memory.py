"""Summarize the guarded ordinary Windows RAW replay without reopening the product."""

import argparse
import json
import sys
from datetime import datetime, timedelta, timezone
from pathlib import Path

DELIVERY_SCRIPTS = Path(__file__).resolve().parents[1] / 'company-sony-raw-delivery-20261209/delivery'
sys.path.insert(0, str(DELIVERY_SCRIPTS))
from pixels import digest, native, output_image

LIMIT = 2 ** 31
TIFF_EXPORTS = ('approved-control', 'current-main', 'first', 'reopen-main', 'second', 'a-control', 'manual-customer')
JPEG_EXPORTS = ('jpeg-confirmed', 'jpeg-a')
EXPORTS = TIFF_EXPORTS + JPEG_EXPORTS


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def rows(path):
    if path.exists():
        return [json.loads(line) for line in path.read_text(encoding='utf-8-sig').splitlines() if line]
    return []


def time(value):
    return datetime.fromisoformat(value).astimezone(timezone.utc)


def action_times(case):
    result = {}
    log = case / 'ui.log'
    if not log.is_file():
        return result
    lines = [line.split(' ', 1) for line in log.read_text(encoding='utf-8-sig').splitlines() if ' ' in line]

    def first(marker, *, exact=False):
        return next((time(stamp) for stamp, message in lines if (message == marker if exact else message.startswith(marker))), None)

    start = first('visible command: PhotoSendOnlineSelection')
    prepared = first('invoke 上传 / 重试代理')
    if start and prepared:
        result['sendPreparation'] = timed_action(start, prepared)
    raw_entry = case / 'raw-entry.json'
    if raw_entry.exists():
        frame = read(raw_entry)
        result['darkroomFirstFrame'] = timed_action(time(frame['editInvokedUtc']), time(frame['observerFrameUtc']))
    for slot in EXPORTS:
        picked = first('verified path accepted: ' + slot, exact=True)
        receipt = case / f'{slot}-receipt.json'
        if picked and receipt.exists():
            output = read(receipt)
            committed = time(output['CompletedAt'])
            result[slot] = timed_action(picked, committed) | dict(receipt=receipt.name, output=Path(output['OutputPath']).name)
        elif picked:
            result[slot] = dict(fromUtc=picked.isoformat(), completed=False)
    return result


def timed_action(start, end):
    return dict(fromUtc=start.isoformat(), toUtc=end.isoformat(), elapsedMs=milliseconds(end - start))


def action_memory(case, actions, launches):
    # Guard elapsed starts just after launch, independently of the observer's wall clock.
    # Reuse the same approximate UTC conversion as the stage receipts.
    timeline = []
    for label, (launch, _) in launches.items():
        created = time(launch['creationUtc'])
        guard = rows(case / f'{label}-samples.jsonl')
        observed = rows(case / f"memory-process-{launch['Id']}.jsonl")
        timeline.append((label, launch['Id'], created, guard, observed))
    for action in actions.values():
        start = time(action['fromUtc'])
        end = time(action['toUtc']) if 'toUtc' in action else None
        for label, pid, created, guard, observed in timeline:
            if not guard or not created <= start <= created + timedelta(milliseconds=guard[-1]['elapsedMs']):
                continue
            action.update(process=label, pid=pid)
            if end:
                guards = [item for item in guard if start <= created + timedelta(milliseconds=item['elapsedMs']) <= end]
                probes = [item for item in observed if start <= time(item['utc']) <= end]
                action.update(sampledPrivatePeakBytes=max((item['privateBytes'] for item in guards), default=None),
                              observedWorkingSetPeakBytes=max((item['workingSetBytes'] for item in probes), default=None),
                              guardSamples=len(guards), observerSamples=len(probes))
            break
    return actions


def exits(case):
    result = {}
    for path in sorted(case.glob('*-launch.json')):
        phase = path.name.removesuffix('-launch.json')
        exit_path = case / f'{phase}-exit.json'
        if exit_path.exists():
            result[phase] = (read(path), read(exit_path))
    return result


def summarize_process(case, label, launch, exit):
    pid = launch['Id']
    if pid != exit['Id']:
        raise ValueError(f'{label} launch and exit process disagree')
    guard = rows(case / f'{label}-samples.jsonl')
    process = rows(case / f'memory-process-{pid}.jsonl')
    holders = rows(case / f'memory-images-{pid}.jsonl')
    created = time(launch['creationUtc'])
    phase_rows = {}
    previous_os_peak = 0
    for sample in guard:
        phase = phase_rows.setdefault(sample['phase'], [])
        if sample['osPeakWorkingSetBytes'] > previous_os_peak:
            sample['newOsWorkingSetHighWater'] = sample['osPeakWorkingSetBytes']
            previous_os_peak = sample['osPeakWorkingSetBytes']
        phase.append(sample)

    def at(sample):
        return created + timedelta(milliseconds=sample['elapsedMs'])

    def receipt(group, start, end):
        high = max(group, key=lambda x: x['privateBytes'])
        high_time = at(high)
        recent = [item for item in holders if time(item['utc']) <= high_time]
        description = recent[-1] if recent else None
        nearby = min(process, key=lambda item: abs(time(item['utc']) - high_time)) if process else None
        working = [item['workingSetBytes'] for item in process if start <= time(item['utc']) <= end]
        raised = [item['newOsWorkingSetHighWater'] for item in group if 'newOsWorkingSetHighWater' in item]
        return dict(
            startUtc=start.isoformat(), endUtc=end.isoformat(), elapsedMs=round((end - start).total_seconds() * 1000, 1),
            guardSamples=len(group), privatePeakBytes=high['privateBytes'], privatePeakUtc=high_time.isoformat(),
            maxSampledWorkingSetBytes=max(working, default=None), newOsWorkingSetHighWaterBytes=max(raised, default=None),
            nearestInProcessSample=nearby, lastImageStateBeforePrivatePeak=description)

    phases = {}
    for description, samples in phase_rows.items():
        phases[description] = receipt(samples, at(samples[0]), at(samples[-1]))
    return dict(pid=pid, version=launch['version'], resume=launch['resume'], exit=exit, phases=phases)


def summarize_case(case):
    processes = {label: summarize_process(case, label, launch, exit) for label, (launch, exit) in exits(case).items()}
    first_frame = case / 'raw-entry.json'
    first_frame = read(first_frame) if first_frame.exists() else {}
    files = {slot: output_image(case / slot) for slot in TIFF_EXPORTS if (case / slot).is_dir()}
    return dict(directory=str(case), processRuns=processes,
                firstPreviewMs={k: first_frame[k] for k in ('scanToFrameMs', 'editToFrameMs') if k in first_frame},
                actionTimes=action_times(case),
                originals={name: digest(case / 'sources' / name / 'FRAME.ARW') for name in 'AB'},
                tiff={slot: dict(path=str(path), fileSha256=digest(path), **native(path)) for slot, path in files.items()})


def binary_identity(directory):
    return {name: digest(directory / name) for name in ('KitaoPhotoSelector.exe', 'KitaoPhotoSelector.dll', 'RAWSelectionAssistant.Core.dll')}


def summarize_profile(case):
    process_runs = {}
    launches = exits(case)
    for label, (launch, exit) in launches.items():
        summary = summarize_process(case, label, launch, exit)
        process_runs[label] = compact_process(case, label, launch, summary)
    if not process_runs:
        raise ValueError(f'No completed process records in {case}')
    first_frame = case / 'raw-entry.json'
    first_frame = read(first_frame) if first_frame.exists() else {}
    raw_snapshot = case / 'snap-first-preview.json'
    frame = read(raw_snapshot) if raw_snapshot.exists() else None
    preview = None if frame is None else dict(
        path=frame.get('targetPath'), displayGeometry=frame.get('originalSize'), sourceGeometry=frame.get('viewSourceSize'),
        fileLastModifiedUtc=datetime.fromtimestamp(raw_snapshot.stat().st_mtime, timezone.utc).isoformat())
    jpeg_intermediates = []
    for folder in JPEG_EXPORTS:
        for path in sorted((case / folder).glob('*.rendered.tif')):
            side = path.with_name(path.name.removesuffix('.rendered.tif'))
            jpeg_intermediates.append(dict(path=path.relative_to(case).as_posix(), bytes=path.stat().st_size,
                                           sha256=digest(path), companionStageBytes=side.stat().st_size if side.is_file() else None))
    return dict(directory=str(case), processRuns=process_runs, actionTimes=action_memory(case, action_times(case), launches),
                originals={name: digest(case / 'sources' / name / 'FRAME.ARW') for name in 'AB'},
                firstPreviewMs={k: first_frame[k] for k in ('scanToFrameMs', 'editToFrameMs') if k in first_frame},
                firstRecordedDrawing=preview, jpegIntermediates=jpeg_intermediates)


def compact_process(case, label, launch, summary):
    exit = summary['exit']
    phases = summary['phases']
    if not phases:
        raise ValueError(f'Missing guard samples in {case} {label}')
    private_phase = max(phases, key=lambda p: phases[p]['privatePeakBytes'])
    workset_phase = max(phases, key=lambda p: phases[p]['newOsWorkingSetHighWaterBytes'] or 0)
    if phases[private_phase]['privatePeakBytes'] != exit['peakPrivateBytes'] or phases[workset_phase]['newOsWorkingSetHighWaterBytes'] != exit['osPeakWorkingSetBytes']:
        raise ValueError(f'Guard samples and exit high-water marks disagree in {case} {label}')
    stop_file = case / f'{label}-STOP.json'
    stop = read(stop_file) if stop_file.exists() else None
    if bool(stop) != exit['stop']:
        raise ValueError(f'Guard stop and exit record disagree in {case} {label}')

    for stage in phases.values():
        peak_time = time(stage['privatePeakUtc'])
        nearby = stage.pop('nearestInProcessSample')
        earlier = stage.pop('lastImageStateBeforePrivatePeak')
        if nearby:
            stage['inProcessAtPrivatePeak'] = dict(
                utc=time(nearby['utc']).isoformat(), offsetFromGuardPeakMs=milliseconds(time(nearby['utc']) - peak_time),
                **{k: nearby[k] for k in ('privateBytes', 'workingSetBytes', 'managedEstimatedLiveBytes', 'managedCommittedAtLastGc',
                                          'managedHeapAtLastGc', 'managedFragmentedAtLastGc', 'totalAllocatedBytes', 'gen2')})
        if earlier:
            state = earlier['state']
            ids = {}
            for item in state['buffers']:
                key = item['Id']
                if key not in ids:
                    ids[key] = {k: item[k] for k in ('Id', 'Width', 'Height', 'Orientation', 'PixelBytes', 'Layout')}
                    ids[key]['owners'] = []
                ids[key]['owners'].append(item['Owner'])
            stage['lastChangedImageState'] = dict(
                utc=time(earlier['utc']).isoformat(), ageAtGuardPeakMs=milliseconds(peak_time - time(earlier['utc'])),
                activePath=state['activePath'], page=state['page'], rawMasters=state['rawMasters'],
                buffers=list(ids.values()))

    exit_fields = dict(exitCode=exit['ExitCode'], guardStop=exit['stop'], sampledPrivatePeakBytes=exit['peakPrivateBytes'],
                       osPeakWorkingSetBytes=exit['osPeakWorkingSetBytes'], sampledPrivatePeakPhase=private_phase,
                       osPeakWorkingSetPhase=workset_phase, sampledPrivateHeadroomBytes=LIMIT - exit['peakPrivateBytes'],
                       workingSetHeadroomBytes=LIMIT - exit['osPeakWorkingSetBytes'])
    if stop:
        exit_fields['stopSample'] = stop
        exit_fields['stopReasons'] = [key for key in ('privateBytes', 'osPeakWorkingSetBytes') if stop[key] > LIMIT] or ['duration']
    return dict(pid=summary['pid'], version=summary['version'], resume=summary['resume'],
                launchUtc=time(launch['creationUtc']).isoformat(), exit=exit_fields, phases=phases)


def milliseconds(delta):
    return round(delta.total_seconds() * 1000, 3)


def profile_evidence(cases):
    return dict(guardBytes=LIMIT, processScope='ordinary desktop EXE only', cases=cases,
                phaseClock='Phase durations run from the first to the last guard sample assigned that phase. Guard UTC estimates use process creation plus the guard timer elapsed milliseconds.',
                actionClock='Action peaks use the guard private samples and the observer working set samples within the fromUtc-toUtc interval. Guard UTC is approximate. No sample from outside the action is substituted.',
                workingSet='The guard uses the Windows lifetime high-water mark. It can only place the first observation of each new high-water mark in a phase. The observer separately samples current working set.',
                managedEstimate='The in-process sampler is independent of the guard. Its offset is signed. GC.GetTotalMemory(false) can include objects awaiting collection. Committed bytes describe the most recent GC.',
                imageScope='The observer records weakly identified target/editor holders on changes. Age is measured from the last recorded change. A repeated backing object is listed once with all owners. Transient native codec buffers, WPF intermediary allocations, render scratch, and objects awaiting GC are outside this inventory.')


def concise_profile(cases):
    evidence = profile_evidence(cases)
    evidence['stageColumns'] = ['action', 'firstGuardMs', 'lastGuardMs', 'sampledPrivatePeakBytes',
                                'observedWorkingSetPeakBytes', 'newWindowsWorkingSetHighWaterBytes']
    evidence['stageOffsets'] = 'Times are rounded guard sample boundaries relative to the process launch UTC.'
    for case in cases.values():
        for process in case['processRuns'].values():
            phases = process.pop('phases')
            peak_name = process['exit']['sampledPrivatePeakPhase']
            peak = phases[peak_name]
            launch = time(process['launchUtc'])
            process['privatePeakUtc'] = peak['privatePeakUtc']
            if 'inProcessAtPrivatePeak' in peak:
                process['inProcessAtPrivatePeak'] = peak['inProcessAtPrivatePeak']
            if 'lastChangedImageState' in peak:
                process['lastChangedImageState'] = peak['lastChangedImageState']
            process['stages'] = [
                [name, round(milliseconds(time(phase['startUtc']) - launch)), round(milliseconds(time(phase['endUtc']) - launch)),
                 phase['privatePeakBytes'], phase['maxSampledWorkingSetBytes'], phase['newOsWorkingSetHighWaterBytes']]
                for name, phase in phases.items()]
    final = cases.get('a7m4-final')
    if final:
        order = ('fresh', 'grade', 'reopen', 'manual-tail', 'customer-jpeg', 'control-jpeg')
        if final['processRuns'].keys() != set(order):
            raise ValueError('The final desktop run is missing a required complete process')
        runs = [final['processRuns'][label] for label in order]
        if any(run['exit']['exitCode'] != 0 or run['exit']['guardStop'] for run in runs):
            raise ValueError('The final desktop run has a guard stop or abnormal exit')
        if len({run['pid'] for run in runs}) != len(order) or len({run['version'] for run in runs}) != 1:
            raise ValueError('The final desktop run requires six independent processes from one package')
        starts = [time(run['launchUtc']) for run in runs]
        if starts != sorted(starts) or [run['resume'] for run in runs] != [False, True, True, True, True, True]:
            raise ValueError('The final desktop run does not have the expected cold and reopen ordering')
        if any(slot not in final['actionTimes'] or 'receipt' not in final['actionTimes'][slot] for slot in EXPORTS):
            raise ValueError('The final desktop run is missing an export receipt')
        if final['originals'] != cases.get('a7m4-baseline', final)['originals']:
            raise ValueError('The final desktop run does not use the A7M4 reference files')
    return evidence


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--reference', type=Path)
    parser.add_argument('--baseline', type=Path)
    parser.add_argument('--after', type=Path)
    parser.add_argument('--baseline-package', type=Path)
    parser.add_argument('--after-package', type=Path)
    parser.add_argument('--case', action='append', nargs=2, metavar=('LABEL', 'DIRECTORY'), type=str,
                        help='Summarize a completed or stopped desktop replay. May be repeated.')
    parser.add_argument('--compact', action='store_true', help='Use one short row per stage and retain image inventory at each process peak.')
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    if args.case:
        if any((args.reference, args.baseline, args.after, args.baseline_package, args.after_package)):
            parser.error('--case and the horizontal parity arguments take separate runs')
        cases = {label: summarize_profile(Path(directory)) for label, directory in args.case}
        if len(cases) != len(args.case):
            parser.error('case labels must be unique')
        evidence = concise_profile(cases) if args.compact else profile_evidence(cases)
        args.output.write_text(json.dumps(evidence, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
        return

    if not all((args.reference, args.baseline, args.after, args.baseline_package, args.after_package)):
        parser.error('horizontal parity requires --reference, --baseline, --after and both package directories')
    if args.compact:
        parser.error('--compact applies to --case reports')
    cases = {label: summarize_case(getattr(args, label)) for label in ('reference', 'baseline', 'after')}
    for label, case in cases.items():
        if len(case['tiff']) != len(TIFF_EXPORTS) or case['originals'] != cases['reference']['originals']:
            raise ValueError(f'{label} is missing the complete seven-output replay on the two reference files')
        guards = [item['exit'] for item in case['processRuns'].values()]
        if any(exit['ExitCode'] != 0 or exit['stop'] or max(exit['peakPrivateBytes'], exit['osPeakWorkingSetBytes']) > LIMIT for exit in guards):
            raise ValueError(f'{label} has an incomplete process or a guard stop')
        for slot in TIFF_EXPORTS:
            expected = cases['reference']['tiff'][slot]
            actual = case['tiff'][slot]
            if any(actual[key] != expected[key] for key in ('fileSha256', 'nativeRGB', 'iccSHA256', 'orientation', 'size', 'format', 'bitDepth')):
                raise ValueError(f'{label} differs from fixed reference pixels, geometry, ICC or TIFF bytes in {slot}')
    for label in ('baseline', 'after'):
        cases[label]['packageBinaries'] = binary_identity(getattr(args, f'{label}_package'))
    evidence = dict(guardBytes=LIMIT, processScope='ordinary desktop EXE only', allSevenNativeTiffsEqual=True,
                    managedEstimate='GC.GetTotalMemory(false) includes allocations awaiting a collection. Committed bytes are from the most recent GC.',
                    phaseClock='Phase durations use actual guard sample boundaries. They include automation, window scheduling and dialog interaction.',
                    workingSet='The observer reports sampling-time working set. The guard reports the OS lifetime high-water mark.',
                    imageScope='Weakly identified editor and target holders. Transient native buffers and objects awaiting GC are outside this inventory.',
                    cases=cases)
    args.output.write_text(json.dumps(evidence, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')


if __name__ == '__main__':
    main()

"""Validate the RC3 in-window RAW presses, repeated saves and final WPF drawings offline."""
from pathlib import Path
from statistics import median
from hashlib import sha256
import argparse
import json
import math


def require(condition, detail):
    if not condition:
        raise ValueError(detail)


def read(file):
    return json.loads(file.read_bytes())


def rows(file):
    return [json.loads(row) for row in file.read_text(encoding='utf-8-sig').splitlines()]


def digest(file):
    return sha256(file.read_bytes()).hexdigest()


def stats(values):
    return dict(n=len(values), median=round(median(values), 3),
                p95=round(sorted(values)[math.ceil(len(values)*.95)-1], 3),
                maximum=round(max(values), 3))


def summarize(directory, stages, measurement):
    resources = read(directory.with_suffix('.resources.json'))
    expected = [measurement['content'][role]['rawSHA256'] for role in 'AB']
    require([digest(directory / 'sources' / role / 'FRAME.ARW') for role in 'AB'] == expected, 'Original changed')
    ids, runs = set(), {}
    for stage in stages:
        launch, finish, guard = [read(directory / f'{stage}-{tag}.json') for tag in ('launch', 'finish', 'exit')]
        require(launch['version'] == measurement['mapped']['version'] and
                launch['sha256'] == measurement['mapped']['images']['KitaoPhotoSelector.exe'], 'Unexpected RC3 image')
        require(guard['Id'] == launch['Id'] and launch['Id'] not in ids, 'Wrong process')
        ids.add(launch['Id'])
        require(guard['ExitCode'] == 0 and not guard['stop'] and guard['samples'] > 0 and
                max(guard['peakPrivateBytes'], guard['osPeakWorkingSetBytes']) < 2**31, 'Guard or exit')
        require(resources[stage]['samples'] > 0 and finish['originalHashes'] == expected, 'Sampling or original mismatch')
        runs[stage] = dict(exitCode=guard['ExitCode'], guardStop=guard['stop'], guardSamples=guard['samples'],
                           privatePeakMiB=round(guard['peakPrivateBytes']/2**20, 2),
                           osWorkingPeakMiB=round(guard['osPeakWorkingSetBytes']/2**20, 2),
                           totalMs=finish['totalMs'], closeWithControlLookupMs=finish['closeIncludingControlLookupMs'],
                           launchSHA256=digest(directory/f'{stage}-launch.json'), resources=resources[stage])
    filt = read(directory/'filter.json')
    require(filt == dict(visible=True, onlyFive='B', count=1, cleared=2), 'Rating filter')
    for role, value in [('A', 4), ('B', 5)]:
        doc = read(directory/f'stars-{role}.json')
        item, = (item for item in doc['targets'] if Path(item['path']).parent.name == role)
        require(item['sessionRating'] == value and doc['activeTargetId'] == item['id'], 'Rating not saved')
    events = rows(directory/'drawing.jsonl')
    require(events[0]['kind'] == 'observer' and all(e['kind'] != 'error' for e in events), 'Observer error')
    require(events[0]['data']['pid'] == read(directory/f'{stages[-1] if len(stages)==2 else "exposure"}-launch.json')['Id'], 'Observer process')
    frequency = events[0]['data']['frequency']
    def ms(delta):
        return round(delta*1000/frequency, 4)
    result = dict(case=directory.name, processes=runs, systemGpu=resources['systemGpu'], ratingFilter=filt,
                  rawHashesUnchanged=True, drawingLogSHA256=digest(directory/'drawing.jsonl'))
    stage = stages[1]
    switch = read(directory/f'{stage}.json')
    require(switch['switches'] == 32 and switch['sameLastFrame'] and len(switch['lookupAndInvokeMs']) == 32, 'Last frame mismatch')
    result['switch'] = dict(stage=stage, actions=32, postedMs=switch['postedMs'], sameLastFrame=True,
                            controlActionMs=stats(switch['lookupAndInvokeMs']))
    if stage != 'switch':
        frames = [e for e in events if e['kind']=='draw' and e['ticks']>=switch['firstTick']]
        targets = ''.join(Path(e['data']['target']).parent.name for e in frames)
        result['switch']['observedTargets'] = targets
        if stage == 'clicks':
            hits = [e for e in events if e['kind']=='native-button' and e['data']['hit']=='Image']
            require(len(hits)==64 and not frames, 'Unexpected mouse probe history')
            result['switch'].update(status='UNVERIFIED', nativeMessages=len(hits),
                                    reason='The test posted mouse messages, but no alternating photo drawings were observed.')
            return result
        require(targets=='AB'*16, 'Missing, unexpected or late drawing')
        by_role = {}
        for role, e in zip(targets, frames):
            frame = e['data']
            require([frame['width'],frame['height']] == [1600,1075 if role=='A' else 1067], 'Wrong preview size')
            require(len(frame['rgb'])==15 and by_role.setdefault(role, frame['rgb']) == frame['rgb'], 'Unexpected preview samples')
        require(by_role['A']!=by_role['B'], 'No image distinction')
        result['switch'].update(status='PASS', distinctProbes=True, displayCount=len(frames))
        if stage == 'arrows':
            ticks=switch['ticks']
            require(len(ticks)==32 and ticks[0]==switch['firstTick'] and ticks[-1]==switch['lastTick'], 'Missing input')
            times=[ms(e['ticks']-t) for e,t in zip(frames,ticks)]
            require(min(times)>0 and all(frames[i]['ticks']<ticks[i+1] for i in range(31)), 'Ambiguous frame attribution')
            result['switch'].update(inputToDrawingMs=times, latencyMs=stats(times),
                                    spacingMs=stats([ms(b-a) for a,b in zip(ticks,ticks[1:])]))
        return result
    inputs=rows(directory/'input.jsonl')
    starts=[e['ticks'] for e in events if e['kind']=='drag-start']
    require(len(starts)==6 and len(inputs)==108, 'Missing slider events')
    gestures=[]
    for i,start in enumerate(starts):
        end=starts[i+1] if i<5 else math.inf
        group=[e for e in events if start<e['ticks']<end]
        release,=[e for e in group if e['kind']=='mouse-up']
        stop,=[e for e in group if e['kind']=='drag-end']
        require(not stop['data']['Canceled'], 'Canceled thumb drag')
        changes=[e for e in group if e['kind']=='value' and e['ticks']<release['ticks']]
        require(len(changes)>=3, 'Incomplete thumb drag')
        previous=[e for e in events if e['kind']=='draw' and e['ticks']<start][-1]
        draws=[e for e in group if e['kind']=='draw' and e['ticks']>=changes[0]['ticks']]
        changed=[e for e in draws if e['data']['rgb']!=previous['data']['rgb']]
        final=draws[-1]
        require(changed and all(Path(e['data']['target']).parent.name=='B' for e in draws), 'Wrong photo or no changed frame')
        require(final['ticks']>release['ticks'] and final['data']['width']==1600 and final['data']['height']==1067 and
                final['data']['value']==release['data']['value'], 'Wrong refined frame or exposure')
        firstMove=next(e for e in inputs if e['gesture']==i and e['message']==512 and e['buttons']==1)
        gestures.append(dict(gesture=i+1, valuesBeforeRelease=len(changes), changedBeforeRelease=sum(e['ticks']<release['ticks'] for e in changed),
                             firstPostedMoveToChangedDrawMs=ms(changed[0]['ticks']-firstMove['ticks']),
                             releaseToFullPreviewMs=ms(final['ticks']-release['ticks']), finalEv=final['data']['value']))
    saved=read(directory/'saved.json')
    require(saved['exposure']==saved['finalValue']==gestures[-1]['finalEv'], 'Final saved exposure changed')
    reopened=[read(directory/f'verify{i}-checked.json') for i in (1,2)]
    require(reopened[0]==reopened[1] and reopened[0]['EV_A']==0 and reopened[0]['EV_B']==saved['finalValue'] and
            reopened[0]['active']=='B' and reopened[0]['version']==saved['variantId'], 'Reopen mismatch')
    result.update(gestures=gestures, inputLogSHA256=digest(directory/'input.jsonl'),
                  releaseToFullPreviewMs=stats([g['releaseToFullPreviewMs'] for g in gestures]),
                  firstPostedMoveToChangedDrawMs=stats([g['firstPostedMoveToChangedDrawMs'] for g in gestures]),
                  repeatedReopens=2, checkedState=reopened[0])
    return result


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('artifacts',type=Path)
    args=parser.parse_args()
    proof=read(Path(__file__).resolve().parents[1]/'rc3-MEASUREMENT.json')
    cases={2:['fresh','switch','exposure','verify1','verify2'],3:['fresh','burst'],4:['fresh','clicks'],5:['fresh','keys'],6:['fresh','arrows']}
    result={str(k):summarize(args.artifacts/f'stress-rc3-0{k}',stages,proof) for k,stages in cases.items()}
    print(json.dumps(dict(version=proof['mapped']['version'], clock='QPC, retained WPF drawings', cases=result),indent=2))

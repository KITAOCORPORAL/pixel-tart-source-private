"""Stop only identified processes of a private COPY and exercise real bind conflicts and restart."""
import argparse
import hashlib
import json
from pathlib import Path
import socket
import sqlite3
from contextlib import closing
import time

import psutil
import launch_demo as launch


def require(value, text):
    if not value:
        raise RuntimeError(text)


def blob(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def persisted(profile, cfg):
    base = Path(profile['selectionRoot'])
    sched = Path(profile['scheduleRoot'])
    dbpath = (sched / 'Data/pixel-tart.db').resolve(strict=True)
    with closing(sqlite3.connect(dbpath.as_uri()+'?mode=ro',uri=True)) as db:
        digest = hashlib.sha256()
        counts = {}
        for table in ('ShootBookings', 'BookingMutationReceipts', 'ScheduleDevices'):
            rows = db.execute('SELECT * FROM '+table+' ORDER BY rowid').fetchall()
            counts[table] = len(rows)
            for row in rows:
                digest.update(repr(row).encode('utf-8'))
    return (blob(base / 'Data/selection-v1.json'), blob(base / 'service-instance.id'), blob(sched / 'schedule-owner.key'),
            blob(Path(cfg['scheduleInviteFile'])), digest.hexdigest(), counts)


def check(config, profile_file, original_config):
    cfg, invites, specs, source = launch.plan(config, profile_file)
    profile = launch.load(profile_file)
    # A misplaced --config must never allow a stop on the original operator services.
    require(config.parent != original_config.parent, 'requires an isolated copy')
    require(all(Path(profile[k]).resolve().is_relative_to(config.parent) for k in ('selectionRoot','scheduleRoot','selectionSettings')), 'copy must own both stores')
    original = launch.phone.config_from(original_config)
    require(not ({cfg[k] for k in ('selectionPort','schedulePort','listenPort')} &
                 {original[k] for k in ('selectionPort','schedulePort','listenPort')}), 'copy ports overlap original services')
    previous = {k:launch.ensure(k,specs[k],source) for k in launch.NAMES}
    before = persisted(profile,cfg)
    histories = []
    for component in launch.NAMES:
        cmd, env, port = specs[component]
        receipt = previous[component]
        process = launch.listener(port)
        require(process and process.pid == receipt['pid'] and process.create_time() == receipt['created'] and launch.owned(process,component,cmd,env), 'stop ownership mismatch')
        process.terminate(); process.wait(timeout=10)
        with socket.socket() as held:
            held.setsockopt(socket.SOL_SOCKET, socket.SO_EXCLUSIVEADDRUSE, 1)
            held.bind((launch.phone.LOOPBACK,port));held.listen(1)
            states,_ = launch.restore(config,profile_file)
            checks = states['components']
            require(checks[component]['state']=='failed' and '其他实例' in checks[component]['reason'], 'foreign listener not rejected')
            for k in launch.NAMES:
                if k != component:
                    require(checks[k]['state']=='reused' and checks[k]['pid']==previous[k]['pid'] and checks[k]['created']==previous[k]['created'], 'unrelated component changed')
            require(launch.listener(port).pid == psutil.Process().pid, 'foreign port was modified')
        restored,_ = launch.restore(config,profile_file); result=restored['components']; current=result[component]
        require(current['state']=='started' and (current['pid'],current['created']) != (receipt['pid'],receipt['created']), 'component did not restart')
        for k in launch.NAMES:
            if k != component: require(result[k]['state']=='reused' and result[k]['pid']==previous[k]['pid'], 'unrelated component restarted')
        histories.append({'component':component,'occupiedPortErrorVisible':True,'foreignProcessUntouched':True,'unrelatedProcessesReused':True,
                          'restartProducedNewIdentity':True,'oldPid':receipt['pid'],'newPid':current['pid']})
        previous=result
    after = persisted(profile,cfg)
    require(before==after,'copy data, key, or invitation changed across restart')
    invite=invites['schedule'];status,body=launch.get(cfg['listenPort'],'/v1/schedule/bookings/'+invite['id'],invite['token'])
    require(status==200 and json.loads(body)['revision']==2,'valid copied appointment did not reopen')
    original_invite=launch.phone.read_link(original['scheduleInviteFile'],'schedule')
    old_status,body=launch.get(cfg['schedulePort'],'/v1/schedule/session',original_invite['token'])
    require(old_status==401 and json.loads(body)['code']=='DeviceExpired','expired credential changed state')
    return {'cases':histories, 'preservedSelectionDataAndInstance':True,'preservedInvitationAndDeviceRecords':True,
            'preservedBookingAndMutationRecords':True,'rowCounts':after[-1], 'copiedBookingRevision':2, 'originalDeviceInCopy':'401 DeviceExpired'}


if __name__ == '__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('config',type=Path);parser.add_argument('profile',type=Path);parser.add_argument('original_config',type=Path);parser.add_argument('output',type=Path)
    args=parser.parse_args();result=check(args.config.resolve(strict=True),args.profile.resolve(strict=True),args.original_config.resolve(strict=True))
    args.output.write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')

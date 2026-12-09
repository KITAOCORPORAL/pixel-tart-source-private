"""Issue a new device grant after explicit owner action. The booking and previous links stay intact."""
import hashlib
import http.client
import json
import os
from pathlib import Path
import subprocess
from urllib.parse import parse_qsl, urlsplit
import uuid

import trusted_phone as phone


HOURS = 48
DEVICE_NAME = '公司手机档期复核'


def private_directory(path):
    # Check both existing permissions and inheritable entries for newly created grants.
    script = r'''
$ErrorActionPreference='Stop'
$owner=[Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$found=$false
foreach($r in [IO.Directory]::GetAccessControl($env:KITAO_PRIVATE_ACL_CHECK).Access){
    if($r.AccessControlType -ne 'Allow'){continue}
    $sid=$r.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value
    if($sid -notin @($owner,'S-1-5-18')){exit 2}
    if($sid -eq $owner -and ([int]$r.InheritanceFlags -band 1) -and ([int]$r.InheritanceFlags -band 2)){$found=$true}
}
if(!$found){exit 3}
'''
    executable = Path(os.environ['SystemRoot']) / 'System32/WindowsPowerShell/v1.0/powershell.exe'
    tested = subprocess.run([str(executable), '-NoProfile', '-NonInteractive', '-Command', script],
                            env={**os.environ, 'KITAO_PRIVATE_ACL_CHECK': str(path)}, timeout=12,
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
    if tested.returncode:
        raise RuntimeError('私有目录权限不符合要求，新邀请未写入。')


def atomic_text(path, data):
    tmp = path.with_name('.' + uuid.uuid4().hex + '.tmp')
    with tmp.open('x', encoding='utf-8') as out:
        out.write(data); out.flush(); os.fsync(out.fileno())
    os.replace(tmp, path)


def write_json(path, data):
    atomic_text(path, json.dumps(data, ensure_ascii=False))


def read_json(path):
    return json.loads(path.read_bytes())


def current(config_path, original):
    pointer = config_path.parent / 'current-schedule-invite.json'
    if not pointer.exists():
        return original, config_path.parent / 'verified-links/schedule.txt'
    invite = phone.current_schedule_invite(config_path, original)
    operation = str(uuid.UUID(read_json(pointer)['operation']))
    return invite, config_path.parent / ('schedule-invite-' + operation + '.txt')


def check_booking(port, invite):
    path = '/v1/schedule/bookings/' + invite['id']
    code, raw = phone.http_get(http.client.HTTPConnection(phone.LOOPBACK, port, timeout=4), path, invite['token'])
    value = json.loads(raw)
    if code == 200 and value.get('id', '').lower() == invite['id']:
        return 'ready'
    if code == 401 and value.get('code') == 'DeviceExpired':
        return 'expired'
    raise RuntimeError('无法核对当前预约或设备授权，未签发。')


def issue(port, owner_path, operation, expected_origin):
    key = owner_path.read_text(encoding='utf-8-sig').strip()
    connection = http.client.HTTPConnection(phone.LOOPBACK, port, timeout=8)
    try:
        connection.request('POST', '/v1/schedule/devices', json.dumps({'name': DEVICE_NAME, 'validHours': HOURS}),
                           {'Content-Type': 'application/json', 'X-Owner-Key': key, 'Idempotency-Key': operation})
        response = connection.getresponse()
        raw = response.read(8193)
        if response.status != 200 or len(raw) > 8192:
            raise RuntimeError('设备签发未获服务确认，请重试同一操作。')
        body = json.loads(raw)
    finally:
        connection.close()
    uri = urlsplit(body['url']); fields = parse_qsl(uri.fragment, strict_parsing=True)
    if (uuid.UUID(body['device']['id']) != uuid.UUID(operation) or uri.scheme + '://' + uri.netloc != expected_origin
            or uri.path != '/calendar' or uri.query or len(fields) != 1 or fields[0][0] != 'token'
            or not phone.re.fullmatch(phone.TOKEN, fields[0][1])):
        raise RuntimeError('设备签发回执与本次请求不符。')
    return fields[0][1]


def activate(config_path, profile_path):
    # Only the launcher's button calls this function. The caller holds the same launch lock
    # that serializes startup. Checking the owning listener precedes reading the owner key.
    import launch_demo as launch
    with launch.launch_lock(config_path):
        cfg, original, specs, _ = launch.plan(config_path, profile_path)
        profile = launch.load(profile_path)
        for kind in ('bridge', 'schedule'):
            spec = specs[kind]
            proc = launch.listener(cfg['listenPort' if kind == 'bridge' else 'schedulePort'])
            if not spec or not proc or not launch.owned(proc, kind, spec[0], spec[1]):
                raise RuntimeError('本机服务身份不符，请重新打开入口后重试。')
        origin = phone.trusted_origin(cfg, True)
        old = original['schedule']; active, _ = current(config_path, old)
        state = check_booking(cfg['schedulePort'], active)
        if state == 'ready':
            return  # Repeat click after a successful switch has no product mutation.
        private_directory(config_path.parent)
        original_url = Path(cfg['scheduleInviteFile']).read_text(encoding='utf-8-sig').strip()
        auth_origin = urlsplit(original_url)
        parent = hashlib.sha256(active['token'].encode('ascii')).hexdigest()
        journal = config_path.parent / 'schedule-issuance.json'
        txn = read_json(journal) if journal.exists() else {}
        if txn.get('prior') != parent or txn.get('booking') != old['id'] or txn.get('state') == 'expired':
            txn = {'operation': str(uuid.uuid4()), 'booking': old['id'], 'prior': parent}
            write_json(journal, txn)
        operation = str(uuid.UUID(txn['operation']))
        token = issue(cfg['schedulePort'], Path(profile['scheduleRoot'])/'schedule-owner.key', operation,
                      auth_origin.scheme + '://' + auth_origin.netloc)
        link = origin + '/calendar#token=' + token + '&booking=' + old['id']
        output = config_path.parent / ('schedule-invite-' + operation + '.txt')
        if not output.exists():
            atomic_text(output, link + '\n')
        elif output.read_text(encoding='utf-8').strip() != link:
            raise RuntimeError('已保存的新邀请与服务回执不符。')
        fresh = phone.read_link(output, 'schedule')
        if fresh['token'] == active['token']:
            raise RuntimeError('签发服务未返回新的设备授权。')
        if check_booking(cfg['schedulePort'], fresh) == 'expired':
            txn['state'] = 'expired'
            write_json(journal, txn)
            raise RuntimeError('上次待完成的新邀请已过期。请再次点击以签发新邀请。')
        if fresh['id'] != old['id']:
            raise RuntimeError('新设备未能读取原预约，未切换展示。')
        write_json(config_path.parent / 'current-schedule-invite.json', {'operation': operation, 'booking': old['id']})

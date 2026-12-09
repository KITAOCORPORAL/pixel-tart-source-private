"""Restore the three private demo listeners, then display only usable invitation links."""
import argparse
import ctypes
from ctypes import wintypes
from contextlib import contextmanager
import hashlib
import http.client
import json
import os
from pathlib import Path
import subprocess
import sys
import time
import threading
import queue
from urllib.parse import urlsplit

import psutil
import trusted_phone as phone
import issue_schedule

NAMES = ('selection', 'schedule', 'bridge')
LABELS = {'selection': '客户选片', 'schedule': '手机档期', 'bridge': '只读网关'}
EXPIRED = '原授权已过期，请在电脑端重新授权。'


def same(a, b):
    return os.path.normcase(os.path.abspath(a)) == os.path.normcase(os.path.abspath(b))


def load(path):
    return json.loads(Path(path).read_bytes())


@contextmanager
def launch_lock(config):
    import msvcrt
    with (config.parent / 'mobile-launch.lock').open('a+b') as handle:
        if handle.tell() == 0:
            handle.write(b'0'); handle.flush()
        end = time.monotonic() + 35
        while True:
            handle.seek(0)
            try:
                msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
                break
            except OSError:
                if time.monotonic() >= end:
                    raise RuntimeError('另一次启动尚未结束，请稍后重试。') from None
                time.sleep(.15)
        try:
            yield
        finally:
            handle.seek(0); msvcrt.locking(handle.fileno(), msvcrt.LK_UNLCK, 1)


def plan(config_path, profile_path):
    cfg = phone.config_from(config_path)
    if cfg['interactive']:
        raise ValueError('此入口要求只读网关。')
    profile = load(profile_path)
    original = {}
    for kind in ('selection', 'schedule'):
        try:
            original[kind] = phone.read_link(cfg[kind + 'InviteFile'], kind)
        except (OSError, ValueError, phone.HandoffError):
            original[kind] = None
    selection_root, schedule_root = (Path(profile[k + 'Root']).resolve() for k in ('selection', 'schedule'))
    owner_file = schedule_root / 'schedule-owner.key'
    specs = {}
    for kind in ('selection', 'schedule'):
        try:
            app = Path(profile[kind + 'Exe']).resolve(strict=True)
            with app.with_suffix('.dll').open('rb') as binary:
                if hashlib.file_digest(binary, 'sha256').hexdigest() != profile[kind + 'DllSha256']:
                    raise ValueError('程序与原构建不符。')
            env = {k: v for k, v in os.environ.items() if not k.upper().startswith(('PIXELTART_SELECTION_', 'SCHEDULE__'))}
            env['DOTNET_ROOT'] = profile['dotnetRoot']
            cmd = [str(app)]
            if kind == 'selection':
                required = (selection_root / 'Data/selection-v1.json', selection_root / 'service-instance.id')
                settings = load(profile['selectionSettings'])
                env.update(PIXELTART_SELECTION_LOCALDEV_ROOT=str(selection_root), PIXELTART_SELECTION_OWNER_KEY=settings['ownerKey'],
                           PIXELTART_SELECTION_LOCALDEV_PORT=str(cfg['selectionPort']), PIXELTART_SELECTION_PUBLIC_BASE_URL=settings['origin'])
            else:
                required = (schedule_root / 'Data/pixel-tart.db', owner_file)
                origin = urlsplit(Path(cfg['scheduleInviteFile']).read_text(encoding='utf-8-sig').strip())
                cmd += ['--Schedule:Root=' + str(schedule_root), '--Schedule:OwnerKeyFile=' + str(owner_file),
                        '--Schedule:Port=' + str(cfg['schedulePort']), '--Schedule:PublicBaseUrl=' + origin.scheme + '://' + origin.netloc,
                        '--contentRoot=' + str(app.parent)]
            if not all(p.is_file() for p in required):
                raise ValueError('原数据或签发材料缺失。')
            specs[kind] = (cmd, env, cfg[kind + 'Port'])
        except (OSError, ValueError, KeyError):
            specs[kind] = None
    bridge = Path(__file__).with_name('trusted_phone.py')
    specs['bridge'] = ([profile['python'], '-B', str(bridge), 'bridge', '--config', str(config_path)], os.environ.copy(), cfg['listenPort']) if bridge.is_file() else None
    return cfg, original, specs, selection_root


def listener(port):
    matches = [c for c in psutil.net_connections(kind='tcp') if c.status == psutil.CONN_LISTEN and c.laddr.port == port]
    if not matches:
        return None
    if len(matches) != 1 or matches[0].laddr.ip != phone.LOOPBACK or not matches[0].pid:
        raise RuntimeError('端口被其他监听占用。')
    return psutil.Process(matches[0].pid)


def owned(proc, kind, cmd, env):
    if not same(proc.exe(), cmd[0]):
        return False
    if kind == 'selection':
        penv = proc.environ()
        return same(penv.get('PIXELTART_SELECTION_LOCALDEV_ROOT',''), env['PIXELTART_SELECTION_LOCALDEV_ROOT']) and penv.get('PIXELTART_SELECTION_LOCALDEV_PORT') == env['PIXELTART_SELECTION_LOCALDEV_PORT']
    return [os.path.normcase(a) for a in proc.cmdline()[1:]] == [os.path.normcase(a) for a in cmd[1:]]


def get(port, path, token=None):
    return phone.http_get(http.client.HTTPConnection(phone.LOOPBACK, port, timeout=4), path, token)


def ensure(kind, spec, selection_root):
    if spec is None:
        raise RuntimeError('原数据、签发材料或程序校验失败。')
    cmd, env, port = spec
    proc = listener(port)
    child = None
    if proc is None:
        child = subprocess.Popen(cmd, cwd=Path(cmd[0]).parent, env=env, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                                 stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW | subprocess.CREATE_NEW_PROCESS_GROUP)
    end = time.monotonic() + 18
    while True:
        if child is not None and child.poll() is not None:
            raise RuntimeError('进程启动后已退出。')
        proc = listener(port)
        if proc is not None:
            if not owned(proc, kind, cmd, env) or child is not None and proc.pid != child.pid:
                raise RuntimeError('端口由其他实例占用，未复用。')
            status, body = get(port, '/health/ready')
            if kind == 'bridge':
                if status != 404: raise RuntimeError('网关身份检查失败。')
            else:
                data = json.loads(body)
                expected = 'LocalDevHttpV1' if kind == 'selection' else 'MobileScheduleV1'
                if status != 200 or data.get('ready') is not True or data.get('mode') != expected:
                    raise RuntimeError('产品就绪检查失败。')
                if kind == 'selection' and data.get('instanceId') != (selection_root/'service-instance.id').read_text(encoding='utf-8-sig').strip():
                    raise RuntimeError('选片服务数据身份不匹配。')
            return {'state': 'started' if child else 'reused', 'pid': proc.pid, 'created': proc.create_time()}
        if time.monotonic() >= end: raise RuntimeError('等待本机监听超时。')
        time.sleep(.18)


def check_pages(cfg, original, components, config_path):
    states = {}
    links = {}
    try:
        origin = phone.trusted_origin(cfg, True)
    except (OSError, ValueError, phone.HandoffError, subprocess.SubprocessError):
        origin = None
    for kind in ('selection', 'schedule'):
        if components[kind]['state'] == 'failed' or components['bridge']['state'] == 'failed':
            states[kind] = '相关服务未就绪，请查看下方状态后重试。'; continue
        if origin is None:
            states[kind] = '专用 HTTPS 路由未就绪。'; continue
        invite = original[kind]
        if invite is None:
            states[kind] = '原邀请缺失或格式无效。'
            continue
        try:
            path = config_path.parent / 'verified-links' / (kind + '.txt')
            if kind == 'schedule':
                invite, path = issue_schedule.current(config_path, invite)
            url = path.read_text(encoding='utf-8-sig').strip()
            if url != origin + invite['suffix']:
                states[kind] = '原邀请文件与专用入口不一致。'
                continue
            def fetch(path, token=None):
                return phone.http_get(phone.TailnetHTTPSConnection(urlsplit(origin), cfg['nodeIp']), path, token)
            if fetch(invite['page'])[0] != 200:
                states[kind] = 'HTTPS 页面无法读取。'; continue
            api = '/v1/client/selection/' + invite['id'] if kind == 'selection' else '/v1/schedule/bookings/' + invite['id']
            status, body = fetch(api, invite['token']); response = json.loads(body)
            if status == 401 and response.get('code') == 'DeviceExpired':
                states[kind] = EXPIRED
            elif status != 200:
                states[kind] = '原邀请的业务授权未通过。'
            elif (kind == 'schedule' and response.get('id', '').lower() == invite['id'] or
                  kind == 'selection' and response.get('project', {}).get('publicId') == invite['id'] and response.get('isLocked') is True):
                states[kind] = 'ready'
                links[kind] = url
            else:
                states[kind] = '响应身份与邀请不符。'
        except (OSError, AttributeError, ValueError, phone.HandoffError, http.client.HTTPException):
            states[kind] = '专用 HTTPS 或业务读取失败。'
    return states, links


def restore(config_path, profile_path):
    with launch_lock(config_path):
        cfg, original, specs, selection_root = plan(config_path, profile_path)
        components = {}
        for kind in NAMES:
            try: components[kind] = ensure(kind, specs[kind], selection_root)
            except (OSError, ValueError, RuntimeError, psutil.Error, http.client.HTTPException) as exc:
                # Unexpected system messages can include private names or addresses.
                components[kind] = {'state':'failed','reason':str(exc) if isinstance(exc,RuntimeError) else '服务检查失败。'}
        pages, links = check_pages(cfg, original, components, config_path)
        return {'components': components, 'pages': pages}, links


def atomic(path, data):
    temp = path.with_name(path.name + '.' + str(os.getpid()) + '.tmp')
    temp.write_text(json.dumps(data, ensure_ascii=False), encoding='utf-8')
    temp.replace(path)


def existing_window(path):
    try:
        saved = load(path)
        process = psutil.Process(saved['pid'])
        user32 = ctypes.windll.user32
        owner = wintypes.DWORD()
        user32.GetWindowThreadProcessId(wintypes.HWND(saved['hwnd']), ctypes.byref(owner))
        if owner.value == saved['pid'] and process.create_time() == saved['created'] and same(process.exe(), psutil.Process().exe()):
            user32.ShowWindowAsync(wintypes.HWND(saved['hwnd']), 9)
            user32.SetForegroundWindow(wintypes.HWND(saved['hwnd']))
            return True
    except (OSError, ValueError, KeyError, psutil.Error):
        pass
    return False


def present(config_path, profile_path, result, links):
    import tkinter as tk
    from tkinter import ttk
    import qrcode
    from PIL import ImageTk
    status_path = config_path.parent / 'launcher-last-check.json'
    window_file = config_path.parent / 'launcher-window.json'
    with launch_lock(config_path):
        # A new check always supersedes a prior QR. Reuse a window only for identical states.
        try: previous = load(status_path)
        except (OSError, ValueError): previous = {}
        signature = {k: hashlib.sha256(v.encode()).hexdigest() for k,v in links.items()}
        state = {'presentationVersion': 5, 'pages': result['pages'], 'components': {k: r.get('reason','online') for k,r in result['components'].items()}, 'linkDigests': signature}
        if previous.get('display') == state and existing_window(window_file):
            atomic(status_path, dict(**result, display=state, reusedWindow=True, inviteButtonVisible=previous.get('inviteButtonVisible', False), launchPid=os.getpid()))
            return
        view = tk.Tk(); view.withdraw(); view.title('公司内部 · iPhone 演示入口')
        area = ttk.Frame(view, padding=16); area.pack()
        ttk.Label(area, text='iPhone 连上公司获准的 Tailscale 网络，用相机扫码打开 Safari。').grid(row=0,columnspan=2,sticky='w')
        images = []
        invite_button = None
        for col, kind in enumerate(('selection','schedule')):
            box = ttk.LabelFrame(area, text=LABELS[kind], padding=8); box.grid(row=1,column=col,sticky='nsew',padx=4,pady=8)
            if kind in links:
                url = links[kind]
                qr = qrcode.QRCode(box_size=4,border=4); qr.add_data(url); qr.make(fit=True)
                images.append(ImageTk.PhotoImage(qr.make_image().convert('RGB'),master=view))
                ttk.Label(box,image=images[-1]).pack(); ttk.Label(box,text='此邀请可只读访问').pack()
                field=ttk.Entry(box,width=38); field.insert(0,url); field.state(['readonly']); field.pack()
            else:
                ttk.Label(box,text=result['pages'][kind],wraplength=210).pack(pady=12)
                if kind == 'schedule' and result['pages'][kind] == EXPIRED:
                    ttk.Label(box, text='为同一预约新建设备授权，有效 48 小时。旧二维码继续保留。', wraplength=230).pack(pady=4)
                    feedback = ttk.Label(box, text='', wraplength=225)
                    button = ttk.Button(box, text='为此预约签发新邀请')
                    def consent():
                        button.state(['disabled']); feedback.config(text='正在向本机档期服务申请…')
                        completed = queue.Queue()
                        def run():
                            try:
                                issue_schedule.activate(config_path, profile_path)
                                latest, fresh_links = restore(config_path, profile_path)
                                if latest['pages']['schedule'] != 'ready':
                                    raise RuntimeError('新邀请已保存，专用入口尚未就绪；请检查服务后重试。')
                                completed.put((latest, fresh_links, None))
                            except Exception as error:
                                reason = str(error) if isinstance(error, RuntimeError) else '服务未确认，请重试同一操作。'
                                completed.put((None, None, reason))
                        def finish():
                            try: latest, fresh_links, error = completed.get_nowait()
                            except queue.Empty:
                                view.after(150, finish); return
                            if error:
                                button.state(['!disabled']); feedback.config(text=error); return
                            view.destroy()
                            present(config_path, profile_path, latest, fresh_links)
                        threading.Thread(target=run, daemon=True).start()
                        view.after(150, finish)
                    button.config(command=consent); button.pack(pady=5); feedback.pack()
                    invite_button = button

        summary='　'.join(LABELS[k]+'：'+ (r['reason'] if r['state']=='failed' else '在线') for k,r in result['components'].items())
        ttk.Label(area,text=summary,wraplength=530).grid(row=2,columnspan=2,sticky='w')
        ttk.Button(area,text='关闭',command=view.destroy).grid(row=3,columnspan=2,sticky='e')
        view.bind('<Escape>',lambda e:view.destroy()); view.deiconify(); view.update()
        proc = psutil.Process(); hwnd = int(view.wm_frame(), 0)
        atomic(window_file, {'pid': proc.pid, 'created': proc.create_time(), 'hwnd': hwnd})
        atomic(status_path, dict(**result, display=state, reusedWindow=False, inviteButtonVisible=bool(invite_button and invite_button.winfo_viewable()), launchPid=os.getpid()))
    def retire_if_replaced():
        try: active = load(window_file).get('pid') == proc.pid
        except (OSError, ValueError): active = False
        if active: view.after(500, retire_if_replaced)
        else: view.destroy()
    view.after(500, retire_if_replaced)
    view.mainloop()


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--config', required=True, type=Path)
    parser.add_argument('--profile', required=True, type=Path)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    try:
        cfg_path = args.config.resolve(strict=True)
        result, links = restore(cfg_path, args.profile.resolve(strict=True))
        if args.check:
            print(json.dumps(result, ensure_ascii=True))
            if (any(item.get('state') == 'failed' for item in result['components'].values())
                    or result['pages']['selection'] != 'ready' or result['pages']['schedule'] not in ('ready', EXPIRED)):
                sys.exit(2)
        else: present(cfg_path, args.profile.resolve(strict=True), result, links)
    except (OSError, ValueError, KeyError, psutil.Error, RuntimeError, phone.HandoffError):
        if not args.check: ctypes.windll.user32.MessageBoxW(None, '无法读取原启动配置或完成服务检查。', '手机演示入口', 0x10)
        else: print('Cannot validate start configuration.', file=sys.stderr)
        sys.exit(1)

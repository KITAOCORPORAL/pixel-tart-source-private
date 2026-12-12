"""Open the ordinary, source-bound candidate and its existing local selection project."""
import argparse
import ctypes
from ctypes import wintypes
from datetime import datetime, timezone
import hashlib
import http.client
import json
import msvcrt
import os
from pathlib import Path
import subprocess
import sys
import time
import uuid
from contextlib import contextmanager

import psutil


LIMIT = 2 * 1024**3
PRODUCT = 'KitaoPhotoSelector.exe'
SERVER = 'PixelTart.SelectionApi.Server.exe'


class LaunchError(Exception):
    pass


def now():
    return datetime.now(timezone.utc).isoformat(timespec='milliseconds')


def read(path):
    return json.loads(path.read_bytes())


def write(path, value):
    temporary = path.with_suffix('.' + uuid.uuid4().hex + '.tmp')
    try:
        temporary.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
        temporary.replace(path)
    finally:
        temporary.unlink(missing_ok=True)


@contextmanager
def launch_lock(entry):
    with (entry / 'launch.lock').open('a+b') as handle:
        if handle.tell() == 0:
            handle.write(b'0')
            handle.flush()
        deadline = time.monotonic() + 25
        while True:
            handle.seek(0)
            try:
                msvcrt.locking(handle.fileno(), msvcrt.LK_NBLCK, 1)
                break
            except OSError:
                if time.monotonic() >= deadline:
                    raise LaunchError('另一次正在打开这个候选，请稍后重试。') from None
                time.sleep(.1)
        try:
            yield
        finally:
            handle.seek(0)
            msvcrt.locking(handle.fileno(), msvcrt.LK_UNLCK, 1)


def package_directory(root, profile, field, default):
    relative = Path(profile.get(field, default))
    if relative.anchor or '..' in relative.parts:
        raise LaunchError('发布目录必须位于此候选运行目录内。')
    directory = (root / relative).resolve(strict=True)
    if directory == root or not directory.is_relative_to(root) or not directory.is_dir():
        raise LaunchError('发布目录必须位于此候选运行目录内。')
    return directory


def verified_files(directory, hashes, names):
    for name in names:
        with (directory / name).open('rb') as binary:
            if hashlib.file_digest(binary, 'sha256').hexdigest() != hashes[name]:
                raise LaunchError(f'候选构建校验失败：{name}')


def owner_key(case):
    """The flow writes the key with ProtectedData.Protect(CurrentUser, no entropy)."""
    class Blob(ctypes.Structure):
        _fields_ = [('size', wintypes.DWORD), ('data', ctypes.c_void_p)]

    encrypted = (case / 'private/service-owner.dpapi').read_bytes()
    buffer = ctypes.create_string_buffer(encrypted)
    source = Blob(len(encrypted), ctypes.cast(buffer, ctypes.c_void_p))
    plain = Blob()
    unprotect = ctypes.windll.crypt32.CryptUnprotectData
    unprotect.argtypes = [ctypes.POINTER(Blob), ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p,
                          ctypes.c_void_p, wintypes.DWORD, ctypes.POINTER(Blob)]
    if not unprotect(ctypes.byref(source), None, None, None, None, 1, ctypes.byref(plain)):
        raise LaunchError('请用准备该候选的 Windows 账户打开本机选片项目。')
    try:
        return ctypes.string_at(plain.data, plain.size).decode('utf-8')
    finally:
        ctypes.memset(plain.data, 0, plain.size)
        ctypes.windll.kernel32.LocalFree(ctypes.c_void_p(plain.data))


def same_process(pid, created, executable):
    try:
        proc = psutil.Process(pid)
        return abs(proc.create_time() - created) < .02 and Path(proc.exe()) == executable
    except (psutil.NoSuchProcess, psutil.AccessDenied):
        return False


def ready(port, instance):
    connection = http.client.HTTPConnection('127.0.0.1', port, timeout=1)
    try:
        connection.request('GET', '/health/ready')
        response = connection.getresponse()
        data = json.loads(response.read(4096))
        return (response.status == 200 and data.get('mode') == 'LocalDevHttpV1'
                and data.get('ready') is True and data.get('instanceId') == instance)
    except (OSError, ValueError, http.client.HTTPException):
        return False
    finally:
        connection.close()


def restore_window(pid):
    """Only windows on the calling thread's desktop can be enumerated here."""
    user32 = ctypes.windll.user32
    callback = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)

    @callback
    def visit(hwnd, unused):
        owner = wintypes.DWORD()
        user32.GetWindowThreadProcessId(wintypes.HWND(hwnd), ctypes.byref(owner))
        if owner.value == pid and user32.IsWindowVisible(wintypes.HWND(hwnd)):
            if user32.IsIconic(wintypes.HWND(hwnd)):
                user32.ShowWindowAsync(wintypes.HWND(hwnd), 9)
            user32.SetForegroundWindow(wintypes.HWND(hwnd))
            return False
        return True

    user32.EnumWindows(visit, 0)


def guard(app, process):
    peak_private = peak_working = samples = 0
    stopped = False
    started = previous = time.monotonic()
    max_gap = 0.0
    while app.poll() is None:
        try:
            usage = process.memory_info()
        except psutil.NoSuchProcess:
            break
        moment = time.monotonic()
        max_gap = max(max_gap, moment - previous)
        previous = moment
        samples += 1
        peak_private = max(peak_private, usage.private)
        peak_working = max(peak_working, usage.peak_wset)
        if max(peak_private, peak_working) >= LIMIT:
            stopped = True
            app.kill()  # This is the Popen handle of this exact child.
            break
        try:
            app.wait(timeout=.05)
        except subprocess.TimeoutExpired:
            pass
    return {'appExitCode': app.wait(), 'stop': stopped, 'samples': samples, 'peakPrivateBytes': peak_private,
            'osPeakWorkingSetBytes': peak_working, 'maxGapMs': round(max_gap * 1000),
            'elapsedMs': round((time.monotonic() - started) * 1000)}


def stop_owned(child):
    if child is not None and child.poll() is None:
        child.terminate()
        child.wait(timeout=10)


def open_candidate(profile_path):
    entry = profile_path.parent
    root = entry.parent
    profile = read(profile_path)
    case = (root / profile['case']).resolve(strict=True)
    if not case.is_relative_to(root):
        raise LaunchError('候选项目路径不在此运行目录内。')
    product = package_directory(root, profile, 'productDir', 'ordinary-published') / PRODUCT
    server = package_directory(root, profile, 'serviceDir', 'selection-service') / SERVER
    verified_files(product.parent, profile['productSha256'], (PRODUCT, 'KitaoPhotoSelector.dll', 'RAWSelectionAssistant.Core.dll'))
    verified_files(server.parent, profile['serviceSha256'], (SERVER, 'PixelTart.SelectionApi.Server.dll'))
    if profile.get('manualMixedRaw'):
        for directory, field in ((product.parent, 'productDependencySha256'), (server.parent, 'serviceContentSha256')):
            hashes = profile[field]
            verified_files(directory, hashes, hashes)
    work = case / 'project.ptstudio.json'
    if read(work)['workflowProjectId'] != profile['projectId']:
        raise LaunchError('保存的工作文件与这个项目不匹配。')
    state = case / 'service-state'
    service_config = read(case / 'private/service-profile.json')
    port, instance = service_config['port'], service_config['instanceId']
    if (service_config['schemaVersion'] != 1 or not 1024 <= port <= 65535
            or (state / 'service-instance.id').read_text(encoding='utf-8-sig').strip() != instance
            or instance != profile['instanceId'] or not (state / 'Data/selection-v1.json').is_file()):
        raise LaunchError('保存的选片相册与本机服务身份不匹配。')

    active_file = entry / 'active.json'
    app = service = None
    run = None
    summary = {}
    try:
        with launch_lock(entry):
            if active_file.exists():
                previous = read(active_file)
                if same_process(previous['appPid'], previous['appCreated'], product):
                    if not (same_process(previous['servicePid'], previous['serviceCreated'], server) and ready(port, instance)):
                        raise LaunchError('候选窗口已经打开，但其选片服务离线。请保存后关闭该窗口并重开。')
                    restore_window(previous['appPid'])
                    write(entry / 'last-reuse.json', {**previous, 'reusedAtUtc': now()})
                    return
                if same_process(previous['servicePid'], previous['serviceCreated'], server):
                    # The prior guard may still be shutting down after its app exited.
                    old_service = psutil.Process(previous['servicePid'])
                    if Path(old_service.environ().get('PIXELTART_SELECTION_LOCALDEV_ROOT', '')) != state:
                        raise LaunchError('上次候选服务的运行目录与本项目不符。')
                    old_service.terminate()
                    old_service.wait(timeout=8)
                active_file.unlink(missing_ok=True)

            if any(row.status == psutil.CONN_LISTEN and row.laddr.port == port for row in psutil.net_connections(kind='tcp')):
                raise LaunchError('本项目的选片端口已被占用，请关闭占用后重试。')
            run = entry / 'runs' / uuid.uuid4().hex
            run.mkdir(parents=True, exist_ok=False)
            endpoint = f'http://127.0.0.1:{port}'
            environment = {k: v for k, v in os.environ.items()
                           if not k.upper().startswith(('PIXELTART_', 'PIXEL_TART_', 'KITAO_', 'DOTNET_STARTUP_HOOKS'))}
            environment.update(PIXELTART_SELECTION_OWNER_KEY=owner_key(case), PIXELTART_SELECTION_ENDPOINT=endpoint + '/')
            service_env = dict(environment, PIXELTART_SELECTION_LOCALDEV_ROOT=str(state),
                               PIXELTART_SELECTION_LOCALDEV_PORT=str(port), PIXELTART_SELECTION_PUBLIC_BASE_URL=endpoint)
            service_env = {k: v for k, v in service_env.items()
                           if not k.upper().startswith(('ASPNETCORE_', 'KESTREL_', 'DOTNET_URLS'))
                           and k.upper() != 'URLS'}
            service = subprocess.Popen([str(server)], cwd=server.parent, env=service_env, stdin=subprocess.DEVNULL,
                                       stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
            service_created = psutil.Process(service.pid).create_time()
            deadline = time.monotonic() + 16
            while not ready(port, instance):
                if service.poll() is not None or time.monotonic() >= deadline:
                    raise LaunchError('候选选片服务未能打开原相册。')
                time.sleep(.12)
            listeners = [r for r in psutil.net_connections(kind='tcp') if r.status == psutil.CONN_LISTEN
                         and (r.laddr.port == port or r.pid == service.pid)]
            if len(listeners) != 1 or listeners[0].pid != service.pid or listeners[0].laddr != ('127.0.0.1', port):
                raise LaunchError('候选选片端口与已启动的进程不匹配。')
            environment.update(PIXEL_TART_ISOLATED_RUNTIME='1', PIXEL_TART_ISOLATED_RUNTIME_ROOT=str(case / 'runtime'),
                               LOCALAPPDATA=str(case / 'runtime-local'), TEMP=str(case / 'runtime-temp'), TMP=str(case / 'runtime-temp'))
            app = subprocess.Popen([str(product), '--workflow-project=' + profile['projectId'], '--studio-resume=' + str(work)],
                                   cwd=product.parent, env=environment)
            app_process = psutil.Process(app.pid)
            active = {'run': run.name, 'appPid': app.pid, 'appCreated': app_process.create_time(),
                      'servicePid': service.pid, 'serviceCreated': service_created}
            write(run / 'launch.json', {**active, 'startedUtc': now(), 'projectId': profile['projectId'],
                  'productVersion': profile['productVersion'], 'productSha256': profile['productSha256'],
                  'serviceSha256': profile['serviceSha256'], 'limitBytes': LIMIT, 'targetSamplingMs': 50})
            write(active_file, active)
        summary = guard(app, app_process)
    finally:
        if run is not None:
            # Keep ownership tied to the exact child handles, including startup failure.
            # If monitoring fails after startup, preserve the photographer's open document.
            if app is not None and app.poll() is None:
                app.wait()
            with launch_lock(entry):
                stop_owned(service)
                if active_file.exists() and read(active_file).get('run') == run.name:
                    active_file.unlink()
                write(run / 'exit.json', {**summary, 'endedUtc': now(), 'serviceExitCode': service.returncode if service else None})
    if summary.get('stop'):
        raise LaunchError('本次光镜进程已触及 2 GiB 守卫。')
    if summary.get('appExitCode'):
        raise LaunchError('光镜异常退出，请检查 entry/runs 中的退出回执。')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--profile', type=Path, required=True)
    try:
        open_candidate(parser.parse_args().profile.resolve(strict=True))
    except Exception as error:
        message = str(error) if isinstance(error, LaunchError) else '无法打开候选，请检查本机运行目录、当前账户与选片服务状态。'
        ctypes.windll.user32.MessageBoxW(None, message, '打开光镜完整候选', 0x10)
        sys.exit(1)

"""Launch the complete frozen app on the separately prepared, local customer-review project."""
import ctypes
from datetime import datetime
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import time
import uuid

import psutil


LIMIT = 2 * 1024**3
EXPECTED = {
    'KitaoPhotoSelector.exe': '095d5886801a3ec94f9841141f897a5b21bc40f3b1918a51a7f83081b8db7ada',
    'KitaoPhotoSelector.dll': 'b3b98f72200ae12a0668bce7fd344baa2577a72415cbea6ed991691f4b43dab1',
    'RAWSelectionAssistant.Core.dll': '47548f177b45544286f1a174c1ecbfe69c52e20dfea0fda6054642e11f3fa32b',
}


def start(base):
    demo = base / 'customer-review'
    app = base / 'Guangjing-248c7443' / 'KitaoPhotoSelector.exe'
    for name, expected in EXPECTED.items():
        with (app.parent / name).open('rb') as binary:
            if hashlib.file_digest(binary, 'sha256').hexdigest() != expected:
                raise RuntimeError(f'程序文件校验失败：{name}')
    work = (demo / 'project.ptstudio.json').resolve(strict=True)
    document = json.loads(work.read_bytes())
    workflow = str(uuid.UUID(document['workflowProjectId']))
    if {Path(t['path']) for t in document['targets']} != {demo / scene / 'FRAME.jpg' for scene in 'AB'}:
        raise ValueError('演示项目的原片路径与独立项目不符。')
    env = {k: v for k, v in os.environ.items() if not k.startswith(('PIXELTART_', 'PIXEL_TART_', 'KITAO_'))}
    env.update(PIXEL_TART_ISOLATED_RUNTIME='1', PIXEL_TART_ISOLATED_RUNTIME_ROOT=str(demo / 'runtime'),
               LOCALAPPDATA=str(demo / 'runtime-local'), TEMP=str(demo / 'runtime-temp'), TMP=str(demo / 'runtime-temp'))
    logs = base / 'review-guard' / (datetime.now().strftime('%Y%m%d-%H%M%S-') + uuid.uuid4().hex[:8])
    logs.mkdir(parents=True)
    command = [str(app), '--workflow-project=' + workflow, '--studio-resume=' + str(work)]
    samples = peak_private = peak_ws = 0
    stopped = False
    with (logs / 'samples.jsonl').open('w', encoding='utf-8') as journal:
        p = subprocess.Popen(command, cwd=app.parent, env=env)
        try:
            target = psutil.Process(p.pid)
            (logs / 'launch.json').write_text(json.dumps(dict(pid=p.pid, command=command, isolatedRoot=env['PIXEL_TART_ISOLATED_RUNTIME_ROOT'],
                limitBytes=LIMIT, targetSamplingMs=50, sha256=EXPECTED), indent=2), encoding='utf-8')
            begin = time.monotonic()
            while p.poll() is None:
                try:
                    memory = target.memory_info()
                except psutil.NoSuchProcess:
                    # psutil may observe process exit just before Windows signals the handle.
                    p.wait(timeout=2)
                    break
                peak_private = max(peak_private, memory.private)
                peak_ws = max(peak_ws, memory.peak_wset)
                samples += 1
                row = [round((time.monotonic() - begin) * 1000), memory.private, memory.peak_wset]
                journal.write(json.dumps(row) + '\n')
                if samples % 20 == 0:
                    journal.flush()
                if max(peak_private, peak_ws) > LIMIT:
                    stopped = True
                    p.kill()
                    break
                time.sleep(.05)
        finally:
            if p.poll() is None:
                p.kill()
            code = p.wait()
            (logs / 'exit.json').write_text(json.dumps(dict(pid=p.pid, samples=samples, peakPrivateBytes=peak_private,
                osPeakWorkingSetBytes=peak_ws, stopped=stopped, exitCode=code), indent=2), encoding='utf-8')
    if stopped:
        raise RuntimeError('演示进程已触及 2 GiB 内存守卫并停止。')
    if code:
        raise RuntimeError(f'演示程序退出码 {code}。')


if __name__ == '__main__':
    try:
        start(Path(__file__).resolve().parent)
    except Exception as error:
        ctypes.windll.user32.MessageBoxW(None, str(error), '客户交付复验', 0x10)
        sys.exit(1)

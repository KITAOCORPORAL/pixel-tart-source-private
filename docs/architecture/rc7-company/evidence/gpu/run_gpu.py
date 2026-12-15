"""Run RC6's released-component probe, guard each child and sample its own video memory."""
import argparse
import ctypes as C
from ctypes import wintypes as W
import hashlib
import json
import os
from pathlib import Path
import subprocess
import time

import psutil


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def save(path, data):
    path.write_text(json.dumps(data, indent=2, allow_nan=False) + '\n', encoding='utf-8')


class Value(C.Structure):
    _fields_ = [('status', W.DWORD), ('value', C.c_longlong)]


class Item(C.Structure):
    _fields_ = [('name', W.LPWSTR), ('value', Value)]


class VideoMemory:
    """Sum Windows per-process GPU memory instances for this child across adapters."""
    def __init__(self):
        self.api = C.WinDLL('pdh')
        self.handle = W.HANDLE()
        if self.api.PdhOpenQueryW(None, 0, C.byref(self.handle)):
            raise OSError('PdhOpenQueryW failed')
        self.counters = {}
        for name in ('Dedicated Usage', 'Shared Usage'):
            handle = W.HANDLE()
            code = self.api.PdhAddEnglishCounterW(self.handle, r'\GPU Process Memory(*)' + '\\' + name, 0, C.byref(handle))
            if code:
                raise OSError(f'PdhAddEnglishCounterW failed for {name}: {code:x}')
            self.counters[name] = handle

    def sample(self, pid):
        self.api.PdhCollectQueryData(self.handle)
        result = {}
        for name, handle in self.counters.items():
            size, count = W.DWORD(), W.DWORD()
            self.api.PdhGetFormattedCounterArrayW(handle, 0x400, C.byref(size), C.byref(count), None)
            if not size.value:
                continue
            data = C.create_string_buffer(size.value)
            if self.api.PdhGetFormattedCounterArrayW(handle, 0x400, C.byref(size), C.byref(count), data):
                continue
            items = C.cast(data, C.POINTER(Item))
            rows = [items[i].value.value for i in range(count.value) if items[i].value.status in (0, 1) and items[i].name.startswith(f'pid_{pid}_')]
            if rows:
                result[name] = sum(rows)
        return result

    def close(self):
        self.api.PdhCloseQuery(self.handle)


def run_guarded(command, mode, root, env):
    with (root / f'{mode}.log').open('w', encoding='utf-8') as log:
        counter = VideoMemory()
        samples, video = [], []
        start = time.monotonic()
        with subprocess.Popen(command, cwd=root, env=env, stdout=log, stderr=subprocess.STDOUT) as child:
            process = psutil.Process(child.pid)
            stop = None
            try:
                while child.poll() is None:
                    try:
                        mem = process.memory_info()
                    except psutil.NoSuchProcess:
                        break
                    t = time.monotonic() - start
                    samples.append((t, mem.private, mem.peak_wset))
                    if max(mem.private, mem.peak_wset) >= 2**31:
                        stop = 'privateBytes' if mem.private >= 2**31 else 'peakWorkingSet'
                        child.kill()
                        break
                    if not video or t - video[-1][0] >= .2:
                        video.append((t, counter.sample(child.pid)))
                    time.sleep(.02)
            finally:
                counter.close()
            code = child.wait()
        v = [row for _, row in video if row]
        summary = dict(mode=mode, pid=child.pid, exitCode=code, stop=stop, limitBytes=2**31,
                       samples=len(samples), wallSeconds=time.monotonic()-start,
                       peakPrivate=max(x[1] for x in samples), peakWorkingSet=max(x[2] for x in samples),
                       maxSampleGapMs=1000*max((b[0]-a[0] for a,b in zip(samples,samples[1:])),default=0),
                       matchedPidVideoSamples=len(v),
                       sampledDedicatedPeak=max((x['Dedicated Usage'] for x in v if 'Dedicated Usage' in x), default=None),
                       sampledSharedPeak=max((x['Shared Usage'] for x in v if 'Shared Usage' in x), default=None))
        save(root / f'{mode}-guard.json', summary)
        save(root / f'{mode}-video.json', video)
        if code or stop or not v:
            raise RuntimeError(summary)
        return summary


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ('release', 'source', 'reference', 'output', 'sdk'):
        parser.add_argument(arg, type=Path)
    a = parser.parse_args()
    root = a.output.resolve()
    root.mkdir(parents=True, exist_ok=False)
    product = a.release.resolve() / 'unpacked' / 'GuangJing-x64'
    manifest = json.loads((a.release / 'package.json').read_text(encoding='utf-8-sig'))
    probe = Path(__file__).resolve().parents[3] / 'rc6' / 'evidence' / 'gpu-release' / 'PackageGpu.csproj'
    env = dict(os.environ, DOTNET_ROOT=str(a.sdk.resolve().parent), PIXEL_TART_ISOLATED_RUNTIME='1',
               PIXEL_TART_ISOLATED_RUNTIME_ROOT=str(root / 'runtime'), TEMP=str(root / 'tmp'), TMP=str(root / 'tmp'))
    (root / 'tmp').mkdir()
    (root / 'runtime').mkdir()
    cmd = [a.sdk, 'build', probe, '-c', 'Release', f'-p:ProductDir={product}', '--artifacts-path',root/'build','-o',root/'bin','-p:NuGetAudit=false','--nologo']
    with (root/'build.log').open('w') as log:
        subprocess.run(cmd, check=True, stdout=log, stderr=subprocess.STDOUT, env=env)
    components = {}
    for name in ('KitaoPhotoSelector.dll','RAWSelectionAssistant.Core.dll','PixelTart.MatchV4.Dx12.dll','ComputeSharp.Core.dll','ComputeSharp.dll','raw_r.dll','Sdcb.LibRaw.dll'):
        value = digest(root/'bin'/name)
        if value != manifest['files']['GuangJing-x64/'+name]['sha256'] or value != digest(product/name):
            raise ValueError(f'Component differs from published product: {name}')
        components[name]=value
    sources = [digest(a.source),digest(a.reference)]
    save(root/'binding.json', dict(sourceCommit=manifest['sourceCommit'],binarySha256=components,sources=sources))
    for mode in ('preview','full'):
        command = [root/'bin'/'PackageGpu.exe',a.source.resolve(),a.reference.resolve(),root/(mode+'.json')]
        if mode=='full':
            command.append('stream')
        run_guarded(command,mode,root,env)
    stages_project = Path(__file__).with_name('Stages.csproj')
    stages_exe = root/'stages-bin'/'Stages.exe'
    cmd = [a.sdk,'build',stages_project,'-c','Release',f'-p:ProductDir={product}',
           '--artifacts-path',root/'stages-build','-o',stages_exe.parent,'-p:NuGetAudit=false','--nologo']
    with (root/'stages-build.log').open('w') as log:
        subprocess.run(cmd,check=True,stdout=log,stderr=subprocess.STDOUT,env=env)
    for name, sha in components.items():
        if digest(stages_exe.parent/name) != sha:
            raise ValueError(f'Stage probe has a different component: {name}')
    run_guarded([stages_exe,a.source.resolve(),a.reference.resolve(),root/'stages.json'],'stages',root,env)
    full = json.loads((root/'full.json').read_text(encoding='utf-8-sig'))['fullRows'][0]
    stages = json.loads((root/'stages.json').read_text(encoding='utf-8-sig'))
    if (stages['hash'],stages['TransformHash']) != (full['gpuHash'],full['TransformHash']):
        raise ValueError('Stage probe did not render the same full image')
    if sources != [digest(a.source),digest(a.reference)]:
        raise ValueError('Input changed during measurement')


if __name__ == '__main__':
    main()

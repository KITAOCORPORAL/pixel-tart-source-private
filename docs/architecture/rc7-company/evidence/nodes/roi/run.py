"""Render two same-coordinate crops through the shipped Core after the WPF graph test."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import time

from PIL import Image
import psutil


def require(ok, message):
    if not ok:
        raise ValueError(message)


def sha(file):
    with file.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()


def read(file):
    return json.loads(file.read_text('utf-8-sig'))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ('release', 'graph', 'sdk'):
        parser.add_argument(key, type=Path)
    args = parser.parse_args()
    root = args.graph.resolve()
    product = args.release.resolve() / 'unpacked' / 'GuangJing-x64'
    manifest = read(args.release / 'package.json')
    probe = Path(__file__).with_name('Details.csproj')
    build = root / 'roi-build'
    case = root / 'candidate.ptstudio.json'
    target, = read(case)['targets']
    source = Path(target['path'])
    receipt = read(root / 'receipt.json')
    require(receipt['sessionReload'] and receipt['stableAfterSwitch'] and receipt['ProcessingVersion'] == 8,
            'Expected the persisted PV8 graph')
    before = (sha(case), sha(source))
    require(before[1] == receipt['sourceSha256'].lower(), 'Source changed before render')
    require(not (root / 'details.json').exists() and not list(root.glob('detail-*-100pct.png')), 'Existing crops')
    build.mkdir()
    temp = root / 'roi-tmp'
    temp.mkdir()
    env = dict(os.environ, DOTNET_ROOT=str(args.sdk.resolve().parent), TEMP=str(temp), TMP=str(temp),
               PIXEL_TART_ISOLATED_RUNTIME='1', PIXEL_TART_ISOLATED_RUNTIME_ROOT=str(temp / 'runtime'))
    with (root / 'roi-build.log').open('wb') as log:
        subprocess.run([args.sdk, 'build', probe, '-c', 'Release', f'-p:ProductDir={product}',
                        '--artifacts-path', root / 'roi-artifacts', '-o', build, '-p:NuGetAudit=false'],
                       check=True, stdout=log, stderr=subprocess.STDOUT, env=env)
    components = {}
    for name in ('RAWSelectionAssistant.Core.dll', 'KitaoSonyYcc0222.dll', 'lcms2.dll', 'MetadataExtractor.dll',
                 'Microsoft.Data.Sqlite.dll', 'Microsoft.Windows.SDK.NET.dll', 'raw_r.dll', 'Sdcb.LibRaw.dll',
                 'WinRT.Runtime.dll', 'XmpCore.dll', 'jpeg8.dll', 'zlib1.dll'):
        digest = manifest['files']['GuangJing-x64/' + name]['sha256']
        if not (build / name).exists():
            shutil.copyfile(product / name, build / name)
        require(digest == sha(build / name) == sha(product / name), 'Unbound component ' + name)
        components[name] = digest
    limit = 2 * 1024**3
    private = working = samples = 0
    stopped = False
    with (root / 'roi-process.log').open('wb') as log:
        with subprocess.Popen([build / 'Details.exe', root], cwd=build, env=env, stdout=log,
                              stderr=subprocess.STDOUT, creationflags=subprocess.CREATE_NO_WINDOW) as child:
            proc = psutil.Process(child.pid)
            while child.poll() is None:
                try:
                    mem = proc.memory_info()
                except psutil.NoSuchProcess:
                    break
                samples += 1
                private = max(private, mem.private)
                working = max(working, mem.rss, mem.peak_wset)
                if max(private, working) >= limit:
                    stopped = True
                    child.kill()
                    break
                time.sleep(.02)
            code = child.wait()
    guard = dict(sourceCommit=manifest['sourceCommit'], components=components, privatePeak=private,
                 workingSetPeak=working, limitBytes=limit, samples=samples, guardHit=stopped, exitCode=code)
    (root / 'roi-guard.json').write_text(json.dumps(guard, indent=2) + '\n', encoding='utf-8')
    require(samples and code == 0 and not stopped, 'Region probe failed')
    require(before == (sha(case), sha(source)), 'Input changed during measurement')
    data = read(root / 'details.json')
    require(len(data['rows']) == 2 and data['rows'][0]['pixelSha256'] != data['rows'][1]['pixelSha256'], 'No effect')
    for row in data['rows']:
        with Image.open(root / (row['name'] + '.png')) as img:
            require(img.mode == 'RGB' and img.size == (512, 512), 'Wrong crop format')
            require(hashlib.sha256(img.tobytes()).hexdigest() == row['pixelSha256'].lower(), 'PNG differs')
    print(json.dumps(data))


if __name__ == '__main__':
    main()

"""Run the existing native-thumb replay on an isolated copy of a real two-photo project."""
import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

parser = argparse.ArgumentParser()
for key in ('package', 'seed', 'work', 'driver', 'observer'):
    parser.add_argument(key, type=Path)
parser.add_argument('slider')
parser.add_argument('--gestures', type=int, default=3)
parser.add_argument('--seed-project', default='stars-B.json')
parser.add_argument('--verify-gestures', action='store_true', help='Require native thumb events and compare settled RGB previews')
a = parser.parse_args()
read = lambda file: json.loads(file.read_bytes())
def digest(file):
    with file.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()
manifest = read(a.package / 'package.json')
product = a.package / 'unpacked' / 'GuangJing-x64'
exe = product / 'KitaoPhotoSelector.exe'
for name in (exe.name, 'KitaoPhotoSelector.dll', 'RAWSelectionAssistant.Core.dll'):
    assert digest(product / name) == manifest['files']['GuangJing-x64/' + name]['sha256']
a.work.mkdir(parents=True, exist_ok=False)
for name in ('runtime', 'runtime-local'):
    shutil.copytree(a.seed / name, a.work / name)
(a.work / 'runtime-temp').mkdir()
shutil.copyfile(a.seed / a.seed_project, a.work / 'project.ptstudio.json')
project = read(a.work / 'project.ptstudio.json')
originals = {Path(target['path']): digest(Path(target['path'])) for target in project['targets']}
assert len(originals) == 2
launcher = Path(__file__).resolve().parents[3] / '20261213' / 'evidence' / 'workbench' / 'desktop.py'
cmd = [sys.executable, '-B', str(launcher), '--', str(a.driver.resolve()), str(a.work.resolve()), str(exe.resolve()), str(a.observer.resolve()), str(a.gestures)]
env = dict(os.environ, GUANGJING_INTERACTION_SLIDER=a.slider)
env.pop('GUANGJING_INTERACTION_VERIFY', None)
env.pop('GUANGJING_INTERACTION_STRICT', None)
if a.verify_gestures:
    env['GUANGJING_INTERACTION_STRICT'] = '1'
with (a.work / 'driver.log').open('w', encoding='utf-8') as log:
    code = subprocess.run(cmd, env=env, stdout=log, stderr=subprocess.STDOUT).returncode
launch = read(a.work / 'launch.json')
assert launch['version'] == '2.3.0+' + manifest['sourceCommit']
audit = {'source': manifest['sourceCommit'], 'originals': list(originals.values()), 'slide': a.slider, 'driverExit': code, 'guard': read(a.work / 'exposure-exit.json')}
if code == 0:
    snapshots = a.work / 'drag-evidence'
    snapshots.mkdir()
    names = ['drawing.jsonl', 'input.jsonl', 'saved.json', 'exposure-exit.json', 'launch.json', 'project.ptstudio.json']
    if a.verify_gestures:
        names.append('gesture-checks.json')
        checks = read(a.work / 'gesture-checks.json')
        assert len(checks) == a.gestures and all(check['dragOk'] for check in checks)
    for name in names:
        shutil.copyfile(a.work / name, snapshots / name)
    for name in ('thumb.json', 'frame-request.txt', 'settled-frame.json'):
        (a.work / name).unlink(missing_ok=True)
    env['GUANGJING_INTERACTION_VERIFY'] = '1'
    with (a.work / 'reopen.log').open('w', encoding='utf-8') as log:
        code = subprocess.run(cmd, env=env, stdout=log, stderr=subprocess.STDOUT).returncode
    audit.update(reopenExit=code, reopenGuard=read(a.work / 'exposure-exit.json'))
audit['originalsPreserved'] = all(digest(file) == initial for file, initial in originals.items())
(a.work / 'audit.json').write_text(json.dumps(audit, indent=2), encoding='utf-8')
print(json.dumps(audit))
raise SystemExit(code or int(not audit['originalsPreserved']))

"""Run the published WPF asset page on fresh SQLite backups of mixed-test libraries."""
import hashlib
import json
import os
from pathlib import Path
import sqlite3
import statistics
import subprocess
import sys

here = Path(__file__).resolve().parent
architecture = here.parents[2]
repo = architecture.parents[1]
manifest_file = here.parent / 'package.json'


def digest(file):
    with file.open('rb') as data:
        return hashlib.file_digest(data, 'sha256').hexdigest()


def check(value, context):
    if not value:
        raise ValueError(context)


def run(n, output, source, fixtures, program, driver):
    work = output / str(n)
    work.mkdir(parents=True, exist_ok=False)
    db = source / str(n) / 'library.db'
    copy = work / 'library.db'
    photos = (fixtures / str(n) / 'photos').resolve(strict=True)
    original_hash = digest(db)
    conn = sqlite3.connect(db.as_uri() + '?mode=ro', uri=True)
    try:
        rows = list(conn.execute('select SourcePath, ManagedCopyPath from AssetItems'))
        check(len(rows) == n and len({p for p, _ in rows}) == n, 'Unexpected row count')
        for p, managed in rows:
            path = Path(p).resolve(strict=True)
            check(not managed and path.is_file() and path.is_relative_to(photos), 'Non-fixture path')
        target = sqlite3.connect(copy)
        try:
            conn.backup(target)
        finally:
            target.close()
    finally:
        conn.close()
    (work / 'qa-copy').touch(exist_ok=False)
    env = dict(os.environ, PIXEL_TART_ISOLATED_RUNTIME='1', PIXEL_TART_ISOLATED_RUNTIME_ROOT=str(work / 'runtime'))
    for key in ('LOCALAPPDATA', 'TEMP', 'TMP', 'APPDATA'):
        (work / key).mkdir()
        env[key] = str(work / key)
    cmd = [sys.executable, '-B', str(architecture / '20261213/evidence/workbench/desktop.py'),
           '--', str(driver), str(work), str(program), str(repo / 'src/RAWSelectionAssistant/App.xaml'), str(n)]
    status = subprocess.run(cmd, env=env, check=False).returncode
    check(digest(db) == original_hash, 'Source DB changed')
    check(status == 0, f'Study exited {status}. Inspect only local diagnostics.')
    result = json.loads((work / 'measure.json').read_text(encoding='utf-8-sig'))
    page = result['result']
    check(page['count'] == page['distinctIds'] == n, 'Wrong page count')
    check(page['tail'] and page['returned'] and 0 < page['peakRealized'] < n, 'Virtualization or traversal')
    check(page['pendingAtClose'] == result['pendingAfterClose'] == 0, 'Pending requests after close')
    check(0 <= page['cacheMax'] <= page['budget'] and result['privatePeak'] < 2**31, 'Memory budget')
    check(len(page['samples']) == 80 and len(page['stops']) == 5, 'Incomplete scroll')
    check(all(abs(s['actual'] - s['target']) < 1 and 0 <= s['first'] <= s['last'] < n and s['realized'] > 0
              for s in page['samples']), 'Unexpected offset or index')
    elapsed = [s['ms'] for s in page['samples']]
    result.update(sourceDbUnchanged=True, sourcePathsChecked=n, pageP50Ms=statistics.median(elapsed),
                  pageP95Ms=sorted(elapsed)[75], p95Method='nearest rank',
                  captureSha256=digest(work / 'page.png'))
    connection = sqlite3.connect(copy.as_uri() + '?mode=ro', uri=True)
    try:
        check(connection.execute('pragma integrity_check').fetchall() == [('ok',)] and
              not connection.execute('pragma foreign_key_check').fetchall(), 'Backup DB integrity')
    finally:
        connection.close()
    result['backupIntegrity'] = True
    print(n, result['pageP50Ms'], result['pageP95Ms'], page['peakRealized'], page['failureEvents'], flush=True)
    return result


if __name__ == '__main__':
    if sys.argv[1:2] == ['--manifest']:
        manifest_file = Path(sys.argv[2]).resolve(strict=True)
        del sys.argv[1:3]
    manifest = json.loads(manifest_file.read_text(encoding='utf-8-sig'))
    if len(sys.argv) < 7:
        raise SystemExit('output, mixed run, fixture, published desktop, built GalleryStudy.exe, one or more row counts')
    out, mixed, fixture, program, driver = [Path(p).resolve() for p in sys.argv[1:6]]
    sizes = [int(x) for x in sys.argv[6:]]
    check(set(sizes) <= {100, 500, 1000, 5000} and len(sizes) == len(set(sizes)), 'Unexpected sizes')
    check((fixture / 'fixture.json').is_file() and (mixed / 'RESULT.json').is_file(), 'Expected mixed study input')
    bindings = {}
    for name in ('KitaoPhotoSelector.dll', 'PixelTart.Modules.AssetLibrary.dll', 'RAWSelectionAssistant.Core.dll',
                 'PixelTart.Kernel.dll', 'e_sqlite3.dll', 'Microsoft.Data.Sqlite.dll'):
        expected = manifest['files']['GuangJing-x64/' + name]['sha256']
        check(expected == digest(program / name) == digest(driver.parent / name), 'Release mismatch ' + name)
        bindings[name] = expected
    out.mkdir(parents=True, exist_ok=False)
    records = [run(n, out, mixed, fixture, program, driver) for n in sizes]
    data = dict(source=manifest['sourceCommit'], bindings=bindings, driverSha256=digest(driver.with_suffix('.dll')),
                nonInputDesktop=True, measurement='SetVerticalOffset to ApplicationIdle incl. UpdateLayout', rows=records)
    (out / 'results.json').write_text(json.dumps(data, indent=2, allow_nan=False) + '\n', encoding='utf-8')

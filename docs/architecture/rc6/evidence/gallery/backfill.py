import hashlib
from pathlib import Path
import sqlite3
import sys

source, fixture, target = [Path(arg).resolve(strict=True) for arg in sys.argv[1:4]]
if not (source / 'RESULT.json').is_file() or not (fixture / 'fixture.json').is_file():
    raise ValueError('Only use the mixed test fixture and its disposable library output')
for n in (100, 500, 1000, 5000):
    photos = (fixture / str(n) / 'photos').resolve(strict=True)
    db = source / str(n) / 'library.db'
    original = hashlib.sha256(db.read_bytes()).digest()
    conn = sqlite3.connect(db.as_uri() + '?mode=ro', uri=True)
    try:
        rows = list(conn.execute('select SourcePath, ManagedCopyPath from AssetItems'))
        if len(rows) != n or any(m or not Path(p).resolve(strict=True).is_relative_to(photos) for p, m in rows):
            raise ValueError('Unexpected fixture')
        (target / str(n)).mkdir()
        dest = sqlite3.connect(target / str(n) / 'library.db')
        try:
            conn.backup(dest)
        finally:
            dest.close()
    finally:
        conn.close()
    if hashlib.sha256(db.read_bytes()).digest() != original:
        raise ValueError('Source database changed')
(target / 'qa-backups').touch(exist_ok=False)

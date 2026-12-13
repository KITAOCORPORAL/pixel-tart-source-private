"""Check the durable task state after the measurement process has exited."""
from pathlib import Path
import sqlite3
import sys

path = (Path(sys.argv[1]) / "copy.db").resolve(strict=True)
with sqlite3.connect(path.as_uri() + "?mode=ro", uri=True) as db:
    states = db.execute("SELECT State FROM Tasks").fetchall()
    if len(states) != 1 or db.execute("PRAGMA integrity_check").fetchall() != [("ok",)]:
        raise ValueError("Invalid measurement database")
    print(states[0][0])

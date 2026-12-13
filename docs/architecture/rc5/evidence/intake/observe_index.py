"""Read-only monitor of an explicit synthetic DB, no process termination or product writes."""
import argparse,json,sqlite3,time
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--case',required=True,type=Path);a=p.parse_args();root=a.case.resolve();deadline=time.monotonic()+180
while time.monotonic()<deadline:
    db=root/'runtime/Data/pixel-tart.db'
    if db.is_file():
        try:
            with sqlite3.connect(db.as_uri()+'?mode=ro',uri=True,timeout=.1)as con:
                rows=con.execute("select State,DisplayName,CurrentStep from Tasks where DisplayName='扫描照片文件' and State='Running'").fetchall()
            if rows:
                destination=root/'scan-running.json'
                with destination.open('x',encoding='utf-8')as output:json.dump({'observedRunningScan':True,'states':rows,'utcUnixSeconds':time.time()},output)
                raise SystemExit(0)
        except(sqlite3.Error,FileNotFoundError):pass
    time.sleep(.025)
raise SystemExit(1)

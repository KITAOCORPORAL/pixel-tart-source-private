import argparse,json,sqlite3,time
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--case',required=True,type=Path);a=p.parse_args();root=a.case.resolve();deadline=time.monotonic()+180
while time.monotonic()<deadline:
 db=root/'runtime/Data/pixel-tart.db'
 if db.is_file():
  try:
   with sqlite3.connect(db.as_uri()+'?mode=ro',uri=True,timeout=.1)as con:
    tasks=con.execute("select State,DisplayName from Tasks where DisplayName='复制已匹配文件' and State='Running'").fetchall();items=con.execute("select State from OperationItems where State='Running'").fetchall()
   if tasks and items:
    with(root/'copy-running.json').open('x')as f:json.dump({'realCopyTaskRunning':True,'operationItemsRunning':len(items),'utcUnixSeconds':time.time()},f)
    raise SystemExit(0)
  except(sqlite3.Error,FileNotFoundError):pass
 time.sleep(.005)
raise SystemExit(1)

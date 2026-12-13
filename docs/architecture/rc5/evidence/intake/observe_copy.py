import argparse,json,sqlite3,time
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--case',required=True,type=Path);p.add_argument('--min-completed',type=int,default=0);a=p.parse_args();root=a.case.resolve();deadline=time.monotonic()+180
while time.monotonic()<deadline:
 db=root/'runtime/Data/pixel-tart.db'
 if db.is_file():
  try:
   with sqlite3.connect(db.as_uri()+'?mode=ro',uri=True,timeout=.1)as con:
    tasks=con.execute("select State,DisplayName from Tasks where DisplayName='复制已匹配文件' and State='Running'").fetchall();items=con.execute("select DestinationPath,ExpectedSourceSize from OperationItems where State='Running'").fetchall()
    done=con.execute("select o.DestinationPath,o.ExpectedSourceSize from OperationItems o join Tasks t on t.Id=o.TaskId where o.State='Completed' and t.DisplayName='复制已匹配文件'").fetchall()
    completed=sum(Path(path).resolve().is_relative_to((root/'output').resolve())and Path(path).is_file()and Path(path).stat().st_size==size for path,size in done)
   if tasks and items and completed>=a.min_completed:
    partial=[]
    for path,size in items:
     target=Path(path).resolve();output=(root/'output').resolve()
     if not target.is_relative_to(output):raise ValueError('Operation destination escaped the isolated output root')
     candidates=[target]+list(target.parent.glob('.gj-*.tmp'))
     growing=[candidate for candidate in candidates if candidate.is_file()and candidate.resolve().parent==target.parent and 0<candidate.stat().st_size<size]
     if len(growing)==1:partial.append((growing[0].stat().st_size,size,growing[0].suffix=='.tmp'))
    if partial:
     with(root/'copy-running.json').open('x')as f:json.dump({'realCopyTaskRunning':True,'minimumCompletedBeforeClose':a.min_completed,'completedItemsBeforeClose':completed,'operationItemsRunning':len(items),'partialBytes':partial[0][0],'expectedBytes':partial[0][1],'observedOwnedTemporary':partial[0][2],'isolatedOutputChecked':True,'uniqueGrowingOwnedCandidate':True,'utcUnixSeconds':time.time()},f)
     while time.monotonic()<deadline and not(root/'copy-close.json').exists():time.sleep(.01)
     if not(root/'copy-close.json').exists():raise SystemExit(1)
     with sqlite3.connect(db.as_uri()+'?mode=ro',uri=True)as final:
      final.row_factory=sqlite3.Row
      tasks=[dict(r)for r in final.execute("select Id,State,LastErrorCode,LastErrorMessage from Tasks where DisplayName='复制已匹配文件'")]
      steps=[dict(r)for r in final.execute("select TaskId,Sequence,Name,Checkpoint from TaskSteps where Name='归片复制清单'")]
      operationItems=[dict(r)for r in final.execute('select * from OperationItems')]
     with(root/'copy-before-task.private.json').open('x',encoding='utf-8')as output:json.dump({'tasks':tasks,'steps':steps,'items':operationItems},output)
     raise SystemExit(0)
  except(sqlite3.Error,FileNotFoundError):pass
 time.sleep(.005)
raise SystemExit(1)

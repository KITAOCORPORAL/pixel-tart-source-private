"""Read-only timestamped process-tree trace around the unchanged 2GiB guard command."""
import argparse,datetime,json,subprocess,sys,time
from pathlib import Path
import psutil
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--trace',required=True,type=Path);p.add_argument('command',nargs=argparse.REMAINDER);a=p.parse_args()
command=a.command[1:] if a.command[:1]==['--'] else a.command
if not command or a.trace.exists():raise ValueError('Fresh trace and command required')
process=subprocess.Popen(command);owner=psutil.Process(process.pid);created=owner.create_time();known={owner.pid:created};start=time.monotonic()
with a.trace.open('x',encoding='utf-8',buffering=1) as output:
 while True:
  try:
   if owner.create_time()==created:
    for child in owner.children(recursive=True):
     try:known[child.pid]=child.create_time()
     except psutil.NoSuchProcess:pass
  except psutil.NoSuchProcess:pass
  rows=[]
  for pid,identity in list(known.items()):
   try:
    child=psutil.Process(pid)
    if child.create_time()!=identity:continue
    memory=child.memory_info();rows.append(dict(pid=pid,createdEpoch=identity,type=child.name(),privateBytes=getattr(memory,'private',memory.vms),workingSetBytes=memory.rss))
   except (psutil.NoSuchProcess,psutil.AccessDenied):pass
  output.write(json.dumps(dict(utc=datetime.datetime.now(datetime.timezone.utc).isoformat(),elapsedMs=(time.monotonic()-start)*1000,processes=rows))+'\n')
  if process.poll() is not None:break
  time.sleep(.05)
sys.exit(process.wait())

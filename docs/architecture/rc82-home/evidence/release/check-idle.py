"""Read-only fail-closed check before changing this exact isolated entry. Never kill a process."""
import argparse,json,os
from pathlib import Path
import psutil
p=argparse.ArgumentParser(description=__doc__);p.add_argument('entry',type=Path);p.add_argument('old_product',type=Path);p.add_argument('new_product',type=Path);a=p.parse_args()
entry=a.entry.resolve(strict=True)
if (entry/'active.json').exists():raise RuntimeError('Entry has active ownership receipt; preserve it')
products={os.path.normcase(str(x.resolve(strict=True)/'KitaoPhotoSelector.exe')) for x in (a.old_product,a.new_product)}
launcher=os.path.normcase(str(entry/'launch_workbench.py'))
for proc in psutil.process_iter(['pid','exe','cmdline']):
 try:
  exe=proc.info['exe'];args=proc.info['cmdline'] or []
  if exe and os.path.normcase(str(Path(exe).resolve())) in products:raise RuntimeError('Candidate process still running; no switch attempted')
  if any(os.path.normcase(str(Path(arg).resolve()))==launcher for arg in args if 'launch_workbench.py' in arg):raise RuntimeError('Owned launcher still running; no switch attempted')
 except (psutil.NoSuchProcess,psutil.AccessDenied):pass
print('PASS: no active receipt, exact candidate executable or owned entry launcher')

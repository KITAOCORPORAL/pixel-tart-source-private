"""Observe only this newly launched command and its proven descendants; 2GiB per process.
An exceeded bound stops only the owned test process tree and leaves incomplete results visible.
No system process-name search and no unowned process termination.
"""
import argparse,json,os,subprocess,sys,time
from pathlib import Path
import psutil
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--receipt',required=True,type=Path);p.add_argument('command',nargs=argparse.REMAINDER);a=p.parse_args()
command=a.command[1:] if a.command[:1]==['--'] else a.command
if not command or a.receipt.exists():raise ValueError('New receipt and command required')
limit=2**31;started=time.monotonic();process=subprocess.Popen(command);owner=psutil.Process(process.pid);identity=owner.create_time()
owned={process.pid:identity};peaks={};samples=0;stopped=False;reason=None
try:
    while True:
        try:
            if owner.is_running() and owner.create_time()==identity:
                for child in owner.children(recursive=True):
                    try:owned[child.pid]=child.create_time()
                    except psutil.NoSuchProcess:pass
        except psutil.NoSuchProcess:
            # The exact Popen-owned root may exit between identity and children().
            # Keep sampling every already registered descendant below. Never turn
            # an exception while the root is alive into a successful test result.
            if process.poll() is None:raise
        for pid,created in list(owned.items()):
            try:
                child=psutil.Process(pid)
                if child.create_time()!=created:continue
                memory=child.memory_info();private=getattr(memory,'private',memory.vms);rss=memory.rss
                entry=peaks.setdefault(pid,dict(privatePeakBytes=0,workingSetPeakBytes=0))
                entry['privatePeakBytes']=max(entry['privatePeakBytes'],private);entry['workingSetPeakBytes']=max(entry['workingSetPeakBytes'],rss);samples+=1
                if max(private,rss)>limit:stopped=True;reason='owned process exceeded 2GiB'
            except (psutil.NoSuchProcess,psutil.AccessDenied):pass
        if stopped:
            for pid,created in reversed(list(owned.items())):
                try:
                    child=psutil.Process(pid)
                    if child.create_time()==created:child.kill()
                except (psutil.NoSuchProcess,psutil.AccessDenied):pass
            break
        if process.poll() is not None:break
        time.sleep(.05)
    code=process.wait()
finally:
    result=dict(limitBytes=limit,samples=samples,stopped=stopped,reason=reason,exitCode=process.poll(),seconds=time.monotonic()-started,
        privatePeakBytes=max((v['privatePeakBytes'] for v in peaks.values()),default=0),workingSetPeakBytes=max((v['workingSetPeakBytes'] for v in peaks.values()),default=0),
        observedOwnedProcesses=len(peaks),scope='per-process owned descendant samples; not aggregate RAM or physical GPU memory')
    a.receipt.write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')
sys.exit(86 if stopped else code)

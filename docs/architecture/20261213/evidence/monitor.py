import datetime, json, statistics, subprocess, sys, time
from pathlib import Path
import psutil

case, image = [Path(p).resolve() for p in sys.argv[1:3]]
report = case.with_suffix('.resources.json')
if report.exists(): raise FileExistsError(report)
# The driver can stop a failed run without orphaning our own nvidia-smi child.
stop = case.with_suffix('.resources.stop')
if stop.exists(): raise FileExistsError(stop)
results = {}
start = time.monotonic()
gpu = []
with report.with_suffix('.gpu.csv').open('x') as stream:
    poller = subprocess.Popen(['nvidia-smi','--query-gpu=timestamp,utilization.gpu,memory.used','--format=csv,noheader,nounits','-l','1'],stdout=stream,creationflags=subprocess.CREATE_NO_WINDOW)
    try:
        for phase in sys.argv[3:]:
            info=case/(phase+'-launch.json')
            while not info.exists():
                if stop.exists(): raise SystemExit(2)
                if time.monotonic()-start > 1200: raise TimeoutError(phase)
                time.sleep(.075)
            ident=json.loads(info.read_bytes())
            proc=psutil.Process(ident['Id'])
            if Path(proc.exe())!=image or abs(proc.create_time()-datetime.datetime.fromisoformat(ident['creationUtc']).timestamp())>.025: raise ValueError('Process mismatch')
            samples=[]
            try:
                while proc.is_running() and time.monotonic()-start<1200:
                    if stop.exists(): raise SystemExit(2)
                    with proc.oneshot():
                        mem, cpu, io=proc.memory_info(), proc.cpu_times(), proc.io_counters()
                        samples.append([round(time.time()-proc.create_time(),3),mem.private,mem.rss,round(cpu.system+cpu.user,4),io.read_bytes,io.write_bytes])
                    time.sleep(.15)
            except psutil.NoSuchProcess: pass
            if not samples: raise RuntimeError('No samples')
            results[phase]=dict(samples=len(samples),lastSec=samples[-1][0],privateMiBMedian=round(statistics.median(x[1] for x in samples)/2**20,2),privateMiBPeak=round(max(x[1] for x in samples)/2**20,2),workingMiBPeak=round(max(x[2] for x in samples)/2**20,2),cpuSeconds=samples[-1][3],readMiB=round(samples[-1][4]/2**20,2),writeMiB=round(samples[-1][5]/2**20,2))
            if phase=='fresh':
                results[phase]['firstUiInventoryMs']=round(((case/'initial-ui.json').stat().st_mtime-proc.create_time())*1000,1)
            report.write_text(json.dumps(results,indent=2))
            report.with_suffix('.'+phase+'.json').write_text(json.dumps(samples))
    finally:
        if poller.poll() is None: poller.terminate()
        poller.wait(timeout=10)
for line in report.with_suffix('.gpu.csv').read_text().splitlines():
    if len(line.split(','))==3: gpu.append([int(x) for x in line.split(',')[1:]])
if gpu: results['systemGpu']=dict(samples=len(gpu),percentMedian=statistics.median(v[0] for v in gpu),percentMax=max(v[0] for v in gpu),vramMiBMax=max(v[1] for v in gpu))
report.write_text(json.dumps(results,indent=2))

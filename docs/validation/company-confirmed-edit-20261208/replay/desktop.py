import argparse, ctypes as c, os, subprocess, sys, uuid
from ctypes import wintypes as w

p=argparse.ArgumentParser(description='Launch an isolated native Windows driver without switching the input desktop.')
p.add_argument('--cwd'); p.add_argument('args',nargs=argparse.REMAINDER); opts=p.parse_args()
args=opts.args[1:] if opts.args[:1]==['--'] else opts.args
if not args or not os.path.isfile(args[0]): p.error('absolute executable path required')
u=c.WinDLL('user32',use_last_error=True); k=c.WinDLL('kernel32',use_last_error=True)
class STARTUP(c.Structure):
    _fields_=[('cb',w.DWORD),('reserved',w.LPWSTR),('desktop',w.LPWSTR),('title',w.LPWSTR)]+[(s,w.DWORD) for s in ('x','y','cx','cy','xchars','ychars','fill','flags')]+[('show',w.WORD),('reservedSize',w.WORD),('reservedPtr',w.LPVOID),('stdin',w.HANDLE),('stdout',w.HANDLE),('stderr',w.HANDLE)]
class PROC(c.Structure):
    _fields_=[('process',w.HANDLE),('thread',w.HANDLE),('pid',w.DWORD),('tid',w.DWORD)]
def bind(lib,name,ret,*args):
    fn=getattr(lib,name);fn.argtypes=args;fn.restype=ret;return fn
create=bind(u,'CreateDesktopW',w.HANDLE,w.LPCWSTR,w.LPCWSTR,w.LPVOID,w.DWORD,w.DWORD,w.LPVOID)
closeDesk=bind(u,'CloseDesktop',w.BOOL,w.HANDLE)
launch=bind(k,'CreateProcessW',w.BOOL,w.LPCWSTR,w.LPWSTR,w.LPVOID,w.LPVOID,w.BOOL,w.DWORD,w.LPVOID,w.LPCWSTR,c.POINTER(STARTUP),c.POINTER(PROC))
wait=bind(k,'WaitForSingleObject',w.DWORD,w.HANDLE,w.DWORD)
getExit=bind(k,'GetExitCodeProcess',w.BOOL,w.HANDLE,c.POINTER(w.DWORD)); close=bind(k,'CloseHandle',w.BOOL,w.HANDLE)
name='KitaoQA_'+uuid.uuid4().hex; desktop=create(name,None,None,0,0x01ff,None)
if not desktop: raise c.WinError(c.get_last_error())
try:
    os.environ['KITAO_QA_CREATED_DESKTOP']=name
    startup=STARTUP();startup.cb=c.sizeof(startup);startup.desktop='winsta0\\'+name; info=PROC()
    if not launch(args[0],c.create_unicode_buffer(subprocess.list2cmdline(args)),None,None,False,0x08000000,None,opts.cwd or os.path.dirname(args[0]),c.byref(startup),c.byref(info)): raise c.WinError(c.get_last_error())
    close(info.thread)
    try:
        print('desktop='+name+' driverPid='+str(info.pid),flush=True)
        if wait(info.process,0xffffffff)!=0: raise c.WinError(c.get_last_error())
        code=w.DWORD();getExit(info.process,c.byref(code));sys.exit(code.value)
    finally: close(info.process)
finally: closeDesk(desktop)

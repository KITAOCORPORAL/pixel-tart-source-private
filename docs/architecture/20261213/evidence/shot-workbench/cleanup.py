"""Join only a specifically named owned QA desktop to request normal synthetic-case close."""
import argparse,ctypes as c,subprocess,os,sys
from ctypes import wintypes as w
p=argparse.ArgumentParser();p.add_argument('--desktop',required=True);p.add_argument('--driver',required=True);p.add_argument('--case',required=True);p.add_argument('--product',required=True);p.add_argument('--resume',action='store_true');a=p.parse_args()
if not a.desktop.startswith('KitaoQA_'):p.error('QA desktop required')
u=c.WinDLL('user32',use_last_error=True);k=c.WinDLL('kernel32',use_last_error=True)
u.OpenDesktopW.argtypes=[w.LPCWSTR,w.DWORD,w.BOOL,w.DWORD];u.OpenDesktopW.restype=w.HANDLE
u.CloseDesktop.argtypes=[w.HANDLE];h=u.OpenDesktopW(a.desktop,0,False,0x01ff)
if not h:raise c.WinError(c.get_last_error())
class START(c.Structure):
 _fields_=[('cb',w.DWORD),('reserved',w.LPWSTR),('desktop',w.LPWSTR),('title',w.LPWSTR)]+[(s,w.DWORD) for s in ('x','y','cx','cy','xchars','ychars','fill','flags')]+[('show',w.WORD),('reservedSize',w.WORD),('reservedPtr',w.LPVOID),('stdin',w.HANDLE),('stdout',w.HANDLE),('stderr',w.HANDLE)]
class PROC(c.Structure):_fields_=[('process',w.HANDLE),('thread',w.HANDLE),('pid',w.DWORD),('tid',w.DWORD)]
k.CreateProcessW.argtypes=[w.LPCWSTR,w.LPWSTR,w.LPVOID,w.LPVOID,w.BOOL,w.DWORD,w.LPVOID,w.LPCWSTR,c.POINTER(START),c.POINTER(PROC)];k.CreateProcessW.restype=w.BOOL
k.WaitForSingleObject.argtypes=[w.HANDLE,w.DWORD];k.GetExitCodeProcess.argtypes=[w.HANDLE,c.POINTER(w.DWORD)];k.CloseHandle.argtypes=[w.HANDLE]
try:
 os.environ['KITAO_QA_CREATED_DESKTOP']=a.desktop;s=START();s.cb=c.sizeof(s);s.desktop='winsta0\\'+a.desktop;r=PROC();args=[a.driver,a.case,a.product,'resume' if a.resume else 'cleanup']
 if not k.CreateProcessW(a.driver,c.create_unicode_buffer(subprocess.list2cmdline(args)),None,None,False,0x08000000,None,os.path.dirname(a.driver),c.byref(s),c.byref(r)):raise c.WinError(c.get_last_error())
 k.CloseHandle(r.thread)
 try:
  if k.WaitForSingleObject(r.process,60000)!=0:raise TimeoutError('Owned close tool retained; no force')
  code=w.DWORD();k.GetExitCodeProcess(r.process,c.byref(code));sys.exit(code.value)
 finally:k.CloseHandle(r.process)
finally:u.CloseDesktop(h)

"""Check the existing LCMS float intent 1 input path against independent encoded RGB maths."""
import ctypes as c
from pathlib import Path
import hashlib, json, sys, time
import numpy as np
import colour
import rawpy
raw,library,output=map(Path,sys.argv[1:])
check=json.loads(Path(__file__).with_name('results.json').read_text())
for p,key in [(raw,'raw'),(library,'lcms')]:
    with p.open('rb') as f: assert hashlib.file_digest(f,'sha256').hexdigest()==check[key]
t0=time.perf_counter()
with rawpy.imread(str(raw)) as r:
    x=r.postprocess(use_camera_wb=True, no_auto_bright=True, output_color=rawpy.ColorSpace.sRGB,
                    output_bps=16,gamma=(1,1),user_flip=0)[::33,::41].reshape(-1,3).astype('d')/65535
x=np.vstack([x,np.eye(3),[.18,.18,.18],[.5,.5,.5],[1,1,1],[0,0,0]])
lib=c.CDLL(str(library.resolve()))
ptr=c.c_void_p
uint=c.c_uint
class xyY(c.Structure): _fields_=[('x',c.c_double),('y',c.c_double),('Y',c.c_double)]
def fun(name,ret,*args):
    f=getattr(lib,name);f.restype=ret;f.argtypes=args;return f
new=fun('cmsCreateRGBProfile',ptr,ptr,ptr,ptr)
curve=fun('cmsBuildParametricToneCurve',ptr,ptr,c.c_int,ptr)
create=fun('cmsCreateTransform',ptr,ptr,uint,ptr,uint,uint,uint)
apply=fun('cmsDoTransform',None,ptr,ptr,ptr,uint)
close=fun('cmsCloseProfile',c.c_int,ptr)
free=fun('cmsFreeToneCurve',None,ptr)
delete=fun('cmsDeleteTransform',None,ptr)
trc=curve(None,4,(c.c_double*7)(2.4,1/1.055,.055/1.055,1/12.92,.04045,0,0))
def profile(space):
    white=xyY(*space.whitepoint,1);prims=(xyY*3)(*(xyY(*xy,1) for xy in space.primaries))
    return new(c.byref(white),c.byref(prims),(ptr*3)(trc,trc,trc))
report={}
srgb=colour.RGB_COLOURSPACES['sRGB'].copy();srgb.use_derived_transformation_matrices()
for label in ['sRGB','Display P3']:
    s=colour.RGB_COLOURSPACES[label].copy();s.use_derived_transformation_matrices()
    u=profile(s);v=profile(srgb);fmt=(1<<22)|(4<<16)|(3<<3)|4
    t=create(u,fmt,v,fmt,1,0x140);assert u and v and t
    data=np.ascontiguousarray(np.rint(s.cctf_encoding(x)*65535)/65535,dtype='f');out=np.empty_like(data)
    apply(t,data.ctypes.data,out.ctypes.data,len(x))
    native=np.clip(np.rint(out.astype('d')*65535),0,65535)
    expected=srgb.cctf_encoding(s.cctf_decoding(data.astype('d'))@colour.matrix_RGB_to_RGB(s,srgb,'Bradford').T)
    diff=np.abs(native-np.clip(np.rint(expected*65535),0,65535))
    report[label]=dict(count=len(x),max16=float(diff.max()),mean16=float(diff.mean()))
    assert diff.max()<=2,report
    delete(t);close(u);close(v)
free(trc)
report['elapsedSeconds']=round(time.perf_counter()-t0,3)
print(report);output.write_text(json.dumps(report,indent=2)+chr(10),encoding='utf-8')

"""Independent, offline RC7 contract. No camera pixels, absolute paths or profiles in JSON."""
import ctypes as ct
import hashlib
import json
from pathlib import Path
import sys
import time
import numpy as np
import colour
import cv2
import OpenImageIO as oi
import PyOpenColorIO as oc
import rawpy

raw_file, cms, result = map(Path, sys.argv[1:])
start = time.perf_counter()
def digest(p):
    with p.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()
assert digest(raw_file) == '73c79fd9fbd73dff89548b611aaedc3c5a7e3412ec190c23881ea8434ff2214c'
assert digest(cms) == '87bf94f27f345384420383f247178f825c0101928fedd3a4887ff60e9d4a76eb'
assert (oc.__version__, oi.VERSION_STRING, cv2.__version__, colour.__version__) == ('2.4.2','3.0.6.1','4.10.0','0.4.6')
lib = ct.CDLL(str(cms.resolve()))
triplet = ct.c_double * 3
lib.cmsAdaptToIlluminant.argtypes = [ct.POINTER(triplet)] * 4
assert lib.cmsGetEncodedCMMversion() == 2120
out = dict(raw=digest(raw_file), lcms=digest(cms), rawpy=rawpy.__version__, libraw=rawpy.libraw_version,
           numpy=np.__version__, python=sys.version.split()[0], errors={}, matrix={}, binaries={})
for m in (cv2, oi, oc, colour, rawpy):
    p = Path(m.__file__)
    files = sorted(p.parent.rglob('*.pyd')) if p.name == '__init__.py' else [p]
    for binary in files or [p]: out['binaries'][m.__name__+'/'+binary.name] = digest(binary)
with rawpy.imread(str(raw_file)) as raw:
    rgb = raw.postprocess(use_camera_wb=True, no_auto_bright=True, output_color=rawpy.ColorSpace.ProPhoto,
                          output_bps=16, gamma=(1,1), user_flip=0, half_size=False)
    assert rgb.dtype == np.uint16
    out['shape']=list(rgb.shape)
    samples = rgb[::33,::41].reshape(-1,3).astype('f')/65535
    del rgb
fixture = [[k,k,k] for k in (-.2,0,.01,.18,.5,1,1.3,4)] + np.eye(3).tolist()+[[1.5,-.4,.21],[.83,.41,.13]]
a = np.concatenate((np.array(fixture, 'f'),samples)).reshape(1,-1,3)
out['count'] = a.shape[1]
def check(key, x, y, limit=2e-6):
    d = np.abs(np.asarray(x,dtype='d')-y)
    out['errors'][key] = dict(maxAbs=float(d.max()),meanAbs=float(d.mean()),limit=limit)
    assert np.isfinite(d).all() and d.max() <= limit,(key,d.max(),limit)
def ocio(t, data):
    dst = data.copy()
    oc.Config.CreateRaw().getProcessor(t).getDefaultCPUProcessor().applyRGB(dst)
    return dst
A = oi.ImageBufAlgo
def image(x): return oi.ImageBuf(np.ascontiguousarray(x,dtype='f'))
def read(x):
    assert not x.has_error, x.geterror()
    return x.get_pixels(oi.FLOAT)
b = np.roll(a,5,axis=1).copy()
ones = np.ones_like(a)
x,y,one = map(image,(a,b,ones))
for ev in (-1.75,0.0,1.25):
    tr = oc.ExposureContrastTransform(style=oc.EXPOSURE_CONTRAST_LINEAR,exposure=ev,contrast=1,gamma=1)
    check('EV '+str(ev),ocio(tr,a),read(A.mul(x,(2**ev,)*3)))
for key, u, v in [('normal',b,y),('darken',cv2.min(a,b),A.min(x,y)),('lighten',cv2.max(a,b),A.max(x,y)),
                  ('multiply',cv2.multiply(a,b),A.mul(x,y)),('screen',1-cv2.multiply(1-a,1-b),A.sub(one,A.mul(A.sub(one,x),A.sub(one,y))))]:
    check(key, u, read(v))
    check(key+' opacity',cv2.addWeighted(a,.63,u,.37,0),read(A.mad(A.sub(v,x),(.37,)*3,x)))
valid = np.ascontiguousarray(a[:,(a.min(2)[0]>=0)&(np.ptp(a,axis=2)[0]>.01)])
h = cv2.cvtColor(valid,cv2.COLOR_RGB2HSV)[:,:,0]
h2 = colour.RGB_to_HSV(valid)[:,:,0]*360
check('hue degrees',((h-h2+180)%360)-180,0,.001)

def space(name):
    s = colour.RGB_COLOURSPACES[name].copy()
    s.use_derived_transformation_matrices()
    return s
pp,sr,ap = map(space, ('ProPhoto RGB','sRGB','ACEScg'))
for s in (pp,sr,ap):
    tag=s.name
    white = colour.xy_to_XYZ(s.whitepoint)
    for name,w in [('D50',pp.whitepoint),('D65',sr.whitepoint),('D60',ap.whitepoint),('relative',s.whitepoint+[-.005,.002])]:
        target=colour.xy_to_XYZ(w)
        cat=colour.adaptation.matrix_chromatic_adaptation_VonKries(white,target,'Bradford')
        native=[]
        for col in np.eye(3):
            v=triplet()
            assert lib.cmsAdaptToIlluminant(ct.byref(v),ct.byref(triplet(*white)),ct.byref(triplet(*target)),ct.byref(triplet(*col)))
            native.append(list(v))
        check(tag+' CAT '+name,cat,np.array(native).T,1e-10)
        check(tag+' white '+name,cat@white,target,1e-10)
    mat=colour.matrix_RGB_to_RGB(pp,s,'Bradford')
    row=s.matrix_RGB_to_XYZ[1]
    out['matrix'][tag]=dict(fromROMM=mat.tolist(),toROMM=np.linalg.inv(mat).tolist(),Y=row.tolist(),XYZ=s.matrix_RGB_to_XYZ.tolist(),xy=s.whitepoint.tolist())
    work=cv2.transform(a,mat.astype('f'))
    check(tag+' roundtrip',cv2.transform(work,np.linalg.inv(mat).astype('f')),a)
    for sat in (0.,.77,1.43):
        check(tag+' saturation '+str(sat),ocio(oc.MatrixTransform.Sat(sat,row.tolist()),work),cv2.transform(work,(np.eye(3)*sat+(1-sat)*row).astype('f')))
    # Compare two float evaluators of the specified gain against an independent double expression.
    lum = (work.astype('d')@row).ravel()
    pos = np.maximum(1e-12,lum)
    stops = np.log2(pos/.18)
    ev = .25*.6*stops/np.hypot(1,stops)+.8*(.75/(1+(pos/.18)**2)-.7/(1+(.75/pos)**2))+.4*(.45/(1+(pos/.04)**2)-.8/(1+(1/pos)**2))
    ref = work*2**np.where(lum>0,ev,0).reshape(1,-1,1)
    r = cv2.transform(work,row.astype('f')[None,:]); t=np.maximum(r,1e-12)
    st = cv2.log(t/.18)/np.log(2.)
    exponent = .15*st/cv2.sqrt(1+st*st)+.6/(1+(t/.18)**2)-.56*t*t/(t*t+.75**2)+.18/(1+(t/.04)**2)-.32*t*t/(t*t+1)
    gain = np.repeat(cv2.exp((np.where(r>0,exponent,0)*np.log(2)).astype('f'))[:,:,None],3,axis=2)
    check(tag+' tone', read(A.mul(image(work),image(gain))),ref,4e-6)
tr=oc.BuiltinTransform(style='UTILITY - ACES-AP1_to_LINEAR-REC709_BFD',direction=oc.TRANSFORM_DIR_INVERSE)
check('OCIO linear709 to AP1',ocio(tr,a),a@colour.matrix_RGB_to_RGB(sr,ap,'Bradford').T)
class Counters(ct.Structure):
    _fields_=[('size',ct.c_ulong),('faults',ct.c_ulong)]+[(s,ct.c_size_t) for s in 'peak working a b c d private peakPrivate'.split()]
mem=Counters();mem.size=ct.sizeof(mem)
assert ct.windll.psapi.GetProcessMemoryInfo(ct.c_void_p(-1),ct.byref(mem),mem.size)
out.update(elapsedSeconds=round(time.perf_counter()-start,3),peakWorking=mem.peak,peakCommit=mem.peakPrivate)
result.write_text(json.dumps(out,indent=2)+'\n',encoding='utf-8')
print(out['count'],len(out['errors']),out['elapsedSeconds'],out['peakWorking'])

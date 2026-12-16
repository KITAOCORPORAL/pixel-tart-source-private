"""Compare isolated float arrays. Persist aggregate metrics only, never raw samples."""
import hashlib,json,sys,time
from pathlib import Path
import numpy as np
import scipy, scipy.version
from scipy.interpolate import CubicHermiteSpline,PchipInterpolator,_cubic
import psutil

root,target=map(Path,sys.argv[1:])
assert scipy.version.git_revision=='e4e854eaa8f18d807cd3496028e257e36caa93cc'
stats=json.loads((root/'run.json').read_bytes())
def sha(file):return hashlib.sha256(Path(file).read_bytes()).hexdigest()
def read(key):return np.fromfile(root/(key+'.f32'),'<f4').reshape(-1,3)
source=read('input')
assert stats['pixels']==len(source)==17339 and np.isfinite(source).all()
stats.update(scipy=scipy.__version__,numpy=np.__version__,interpolatorHash=sha(_cubic.__file__),inputHash=sha(root/'input.f32'),comparison={})
start=time.perf_counter()
x=np.array(stats['xk'])
curves=[]
for ys in stats['yk']:
    y=np.array(ys)
    tangent=PchipInterpolator(x,y).derivative()(x)
    tangent[[0,-1]]=(np.diff(y)/np.diff(x))[[0,-1]]
    curves.append(CubicHermiteSpline(x,y,tangent,extrapolate=False))

def apply(v,c):
    v=np.asarray(v,dtype=np.float64)
    z=np.clip(v,0,4)
    return 4*curves[c](np.sqrt(z*.25))**2+(v-z)

def develop(rgb,lum):
    v=apply(rgb,0)
    out=np.column_stack([apply(v[:,i],i+1) for i in range(3)]).astype('f')
    y=out@np.array(lum,'f')
    return out+(apply(y,4).astype('f')-y)[:,None]

def check(key,expected,tol):
    actual=read(key)
    assert np.isfinite(actual).all() and actual.shape==expected.shape
    diff=np.abs(expected.astype(float)-actual)
    row=dict(maxAbsolute=diff.max(),maxScaled=(diff/np.maximum(np.abs(expected),1)).max(),mean=diff.mean(),p95=np.percentile(diff,95),worst=int(diff.argmax()),nonfinite=0,threshold=tol)
    stats['comparison'][key]=row
    print(key,row)

ref=develop(source,stats['luma'])
stats['scipyMs']=(time.perf_counter()-start)*1000
check('math',ref,3e-6)
check('editor',ref,3e-6)
# Primaries in xy, solved at each illuminant. Reference CAT uses an independently inverted Bradford matrix.
spaces={'LinearProPhotoD50V2':[(.3457,.3585),(.7347,.2653),(.1596,.8404),(.0366,.0001)],
        'LinearSRgbD65':[(.3127,.329),(.64,.33),(.30,.60),(.15,.06)],
        'ACEScgAP1D60':[(.32168,.33767),(.713,.293),(.165,.830),(.128,.044)]}
def wxyz(x,y):return np.array([x/y,1,(1-x-y)/y])
def solve(a):
    w=wxyz(*a[0]);p=np.column_stack([wxyz(*c) for c in a[1:]])
    return p*np.linalg.solve(p,w),w
romm,d50=solve(spaces['LinearProPhotoD50V2'])
b=np.array([[.8951,.2664,-.1614],[-.7502,1.7135,.0367],[.0389,-.0685,1.0296]])
for row in stats['runs']:
    key=row['space']; prim,white=solve(spaces[key])
    cat=np.linalg.inv(b)@np.diag((b@white)/(b@d50))@b
    entry=np.linalg.inv(prim)@cat@romm
    result=develop(source@entry.T.astype('f'),prim[1])@np.linalg.inv(entry).T.astype('f')
    check(key,result,1.0e-5)
stats['pythonPeak']=psutil.Process().memory_info().peak_wset
stats['allWithinTolerance']=all(v['maxAbsolute']<=v['threshold'] for v in stats['comparison'].values())
target.write_text(json.dumps(stats,indent=2)+'\n',encoding='utf-8',newline='\n')
assert stats['allWithinTolerance']

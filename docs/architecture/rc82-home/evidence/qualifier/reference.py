"""Independent Colour HSV + SciPy cubic Hermite ramps. Samples remain local, report contains only hashes/errors."""
import argparse,json,hashlib,sys
from pathlib import Path
import numpy as np
import colour,scipy
from scipy.interpolate import BPoly
p=argparse.ArgumentParser();p.add_argument('root',type=Path);p.add_argument('output',type=Path);a=p.parse_args()
assert colour.__version__=='0.4.6' and scipy.__version__=='1.18.1'
m=json.loads((a.root/'manifest.json').read_text());rgb=np.fromfile(a.root/'samples.bin',dtype='<f4').reshape(-1,3).astype('d')
hsv=colour.RGB_to_HSV(rgb);h=hsv[:,0]*360;s=np.where(rgb.max(1)>0,np.clip(hsv[:,1],0,1),0)
# Hermite endpoint values and zero slopes construct the feather independently.
curve=BPoly.from_derivatives([0.,1.],[[0.,0.],[1.,0.]])
def smooth(x):return curve(np.clip(x,0,1))
def ramp(outside,width):return np.where(outside<=0,1,smooth(1-outside/width))
v=m['values'];distance=np.abs((h-v['keyHue']+180)%360-180)
hw=smooth((s-.01)/.04)*ramp(distance-v['keyRadius'],v['keySoft'])
y=rgb@np.array(m['luma']);yw=ramp(np.maximum(v['keyLow']-y,y-v['keyHigh']),v['keyFeather'])
sw=ramp(np.maximum(v['keySLow']-s,s-v['keySHigh']),v['keySSoft']);expected=hw*yw*sw
rows=[]
for invert,name in [(False,'normal.bin'),(True,'inverse.bin')]:
 actual=np.fromfile(a.root/name,dtype='<f4');ref=1-expected if invert else expected;error=np.abs(actual-ref);assert error.max()<2e-5 and np.isfinite(actual).all();rows.append(dict(invert=invert,maxAbs=float(error.max()),meanAbs=float(error.mean()),worst=int(error.argmax()),nonfinite=int((~np.isfinite(actual)).sum())))
def digest(p):return hashlib.sha256(p.read_bytes()).hexdigest()
files={}
for module in (colour,scipy):
 for rel in (('models/rgb/cylindrical.py','algebra/interpolation.py') if module is colour else ('interpolate/_interpolate.py','interpolate/_cubic.py')):
  f=Path(module.__file__).parent/rel
  if f.is_file():files[module.__name__+'/'+rel]=digest(f)
a.output.write_text(json.dumps(dict(status='PASS',rawSha256=m['rawSha256'],count=len(rgb),colour=colour.__version__,scipy=scipy.__version__,python=sys.version.split()[0],sources=files,configuration=v,luma=m['luma'],rows=rows,scope='Actual authorized RAW RGB stimuli plus negative, neutral, hue-wrap and superwhite; Colour HSV + SciPy BPoly independent weights, not camera calibration'),indent=2)+'\n')
print('QUALIFIER_REFERENCE_PASS',len(rgb),rows)

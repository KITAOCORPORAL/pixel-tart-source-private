import sys,json,time,hashlib
from pathlib import Path
import numpy as np
import scipy,scipy.version
from scipy.ndimage import uniform_filter
assert scipy.version.git_revision=='e4e854eaa8f18d807cd3496028e257e36caa93cc'
root=Path(sys.argv[1]);report=json.loads((root/'run.json').read_bytes())
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def tolab(rgb):
 c=rgb.astype(float);lin=np.where(c<=.04045,c/12.92,((c+.055)/1.055)**2.4)
 lms=lin@np.array([[.4122214708,.5363325363,.0514459929],[.2119034982,.6806995451,.1073969566],[.0883024619,.2817188376,.6299787005]]).T
 return np.cbrt(lms)@np.array([[.2104542553,.7936177850,-.0040720468],[1.9779984951,-2.4285922052,.4505937099],[.0259040371,.7827717662,-.8086757660]]).T
def linear(lab):
 lms=lab@np.array([[1,.3963377774,.2158037573],[1,-.1055613458,-.0638541728],[1,-.0894841775,-1.2914855480]]).T
 return lms**3@np.array([[4.0767416621,-3.3077115913,.2309699292],[-1.2684380046,2.6097574011,-.3413193965],[-.0041960863,-.7034186147,1.7076147010]]).T
def gamut(lab):
 v=linear(lab);mask=np.any((v<0)|(v>1),axis=-1);lo=np.zeros(mask.sum());hi=np.ones(mask.sum());p=lab[mask].copy()
 for _ in range(22):
  mid=(lo+hi)/2;q=p.copy();q[:,1:]*=mid[:,None];z=linear(q);ok=np.all((z>=0)&(z<=1),axis=-1);lo=np.where(ok,mid,lo);hi=np.where(ok,hi,mid)
 p[:,1:]*=lo[:,None];v[mask]=linear(p)
 return np.clip(np.where(v<=.0031308,12.92*v,1.055*np.maximum(v,0)**(1/2.4)-.055),0,1).astype('f4')
def smooth(a,b,v):
 t=np.clip((v-a)/(b-a),0,1);return t*t*(3-2*t)
def run(rgb,r,eps,sr=4):
 lab=tolab(rgb);l=lab[:,:,0];normal=uniform_filter(np.ones_like(l),size=2*r+1,mode='constant',cval=0)
 def mean(x):return uniform_filter(x,size=2*r+1,mode='constant',cval=0)/normal
 def guided(p):
  mi=mean(l);mp=mean(p);a=(mean(l*p)-mi*mp)/(np.maximum(0,mean(l*l)-mi*mi)+eps);b=mp-a*mi;return mean(a)*l+mean(b)
 base=guided(l);sn=uniform_filter(np.ones_like(l),size=2*sr+1,mode='constant',cval=0)
 def sm(x):return uniform_filter(x,size=2*sr+1,mode='constant',cval=0)/sn
 a=sm(sm(lab[:,:,1]));b=sm(sm(lab[:,:,2]));h=np.degrees(np.arctan2(b,a));c=np.hypot(a,b);dist=np.abs((h-45+180)%360-180)
 weight=(1-smooth(35,55,dist))*smooth(.015,.05,c)*smooth(.08,.3,base)*(1-smooth(.9,1,base))
 correction=sm(sm(weight*(.65-base)))
 return lab,base,weight,correction
result={'status':'PASS','scope':'Skin V2.1, exact neutral strip required, guided-regression candidate independent SciPy and MathNet FFT implementations, including clipped-window boundaries, perceptual conversions and final gamut-mapped float output; not actual darktable/RT execution','scipy':scipy.__version__,'scipyCommit':scipy.version.git_revision,'numpy':np.__version__,'rawSha256':report['rawSha256'],'rows':[]}
for row in report['rows']:
 name=row['name'];shape=(row['h'],row['w']);rgb=np.fromfile(root/(name+'-input.f32'),dtype='f4').reshape(*shape,3);start=time.perf_counter();lab,base,weight,corr=run(rgb,row['radius'],row['epsilon'],row.get('smoothRadius',4));errors={}
 for key,data in [('base',base),('correction',corr)]:
  reference=np.fromfile(root/(name+'-'+key+'.f32'),dtype='f4').reshape(shape);err=np.abs(reference-data);assert err.max()<2e-6,(name,key,err.max());errors[key]=float(err.max())
 rows=[]
 for amount in (0,30,50,70):
  dx=np.abs((np.degrees(np.arctan2(lab[:,:,2],lab[:,:,1]))-45+180)%360-180)
  chroma=np.hypot(lab[:,:,1],lab[:,:,2])
  gate=smooth(.0005,.008,chroma)*(1-smooth(35,55,dx)*smooth(.10,.15,chroma))*smooth(0,.1,weight)
  newlab=lab.copy();newlab[:,:,0]+=amount/100*corr*gate;out=gamut(newlab);out=np.where(((gate==0)|(amount==0))[:,:,None],rgb,out).astype('f4');math=np.fromfile(root/(name+'-math-'+str(amount)+'.f32'),dtype='f4').reshape(*shape,3);error=np.abs(out-math);assert error.max()<3e-6,(name,amount,error.max());assert np.isfinite(out).all();assert amount!=0 or np.array_equal(out,rgb)
  if name=='synthetic':assert np.array_equal(out[:,448:],rgb[:,448:]) and np.array_equal(math[:,448:],rgb[:,448:])
  out.tofile(root/(name+'-scipy-'+str(amount)+'.f32'));after=tolab(out)[:,:,0];bands=[]
  for z,(lo,hi) in enumerate(((0,.3),(.3,.55),(.55,.8),(.8,.9),(.9,1.01))):
   mask=(lab[:,:,0]>=lo)&(lab[:,:,0]<hi)
   if name=='synthetic':mask=np.indices(shape)[0]*5//shape[0]==z;mask[:,440:]=False
   dx=mask[:,1:]&mask[:,:-1];din=np.diff(lab[:,:,0],axis=1)[dx];dout=np.diff(after,axis=1)[dx];ratio=float(np.sqrt(np.mean(dout*dout)/np.mean(din*din))) if len(din) else None
   bands.append({'zone':z,'count':int(mask.sum()),'meanLBefore':float(lab[:,:,0][mask].mean()) if mask.any() else None,'meanLAfter':float(after[mask].mean()) if mask.any() else None,'textureRmsRatio':ratio})
  rows.append({'amount':amount,'maxAbs':float(error.max()),'outputSha256':sha(root/(name+'-scipy-'+str(amount)+'.f32')),'bands':bands})
 result['rows'].append({'name':name,'width':row['w'],'height':row['h'],'inputSha256':sha(root/(name+'-input.f32')),'stageErrors':errors,'outputs':rows,'scipyMs':(time.perf_counter()-start)*1000,'mathNetMs':row['ms']})
(root/'comparison.json').write_text(json.dumps(result,indent=2),encoding='utf-8');print(json.dumps(result,indent=2))

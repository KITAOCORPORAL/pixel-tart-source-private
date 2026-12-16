from pathlib import Path
import hashlib,json,sys
from PIL import Image
backend,native,out=map(Path,sys.argv[1:]);result={}
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
files={name:backend/'synthetic'/name for name in ['canvas-transparent.png','ui-command.png','independent-export.png']}
with Image.open(files['canvas-transparent.png']) as image:
 a=image.convert('RGBA');raw=a.tobytes();expected=(backend/'synthetic/PIXEL_HASH.txt').read_text().strip();assert hashlib.sha256(a.tobytes("raw","BGRA")).hexdigest().upper()==expected
 result['backend']=dict(size=list(image.size),iccBytes=len(image.info.get('icc_profile',b'')),sourceAndViewBytesEqual=files['canvas-transparent.png'].read_bytes()==files['ui-command.png'].read_bytes(),reopenPixelsExact=Image.open(files['independent-export.png']).convert('RGBA').tobytes()==raw,pngSha256={n:sha(p) for n,p in files.items()},scope='Readback only. Producer overall FAIL remains, missing-source assertion not bypassed.')
with Image.open(native/'native-transparent.png') as image:
 rgba=image.convert('RGBA');alpha=rgba.getchannel('A');hist=alpha.histogram();assert hist[0]>0 and sum(hist[1:])>0
 result['native']=dict(size=list(image.size),iccBytes=len(image.info.get('icc_profile',b'')),transparentPixels=hist[0],nonTransparentPixels=sum(hist[1:]),outputSha256=sha(native/'native-transparent.png'))
result['sourceCommit']='53116ee796790196144caf9aaa2bf6d52457c623'
out.write_text(json.dumps(result,indent=2)+'\n')

from pathlib import Path
import hashlib,json,struct,sys

if sys.flags.optimize:
    raise RuntimeError('Run without -O: structural checks must remain enabled')

def layout(f):
    assert f.read(4)==b'II*\x00'; f.seek(struct.unpack('<I',f.read(4))[0]); tags={}
    for _ in range(struct.unpack('<H',f.read(2))[0]):
        tag,typ,n,offset=struct.unpack('<HHII',f.read(12)); tags[tag]=typ,n,offset
    def raw(t):
        typ,n,off=tags[t]; size={1:1,3:2,4:4,7:1}[typ]*n
        if size<=4:return struct.pack('<I',off)[:size]
        f.seek(off); return f.read(size)
    def values(t,default=None):
        if t not in tags:return default
        typ,n,_=tags[t];return list(struct.unpack('<'+{1:'B',3:'H',4:'I'}[typ]*n,raw(t)))
    w,h=values(256)[0],values(257)[0];bits=values(258);ori=values(274,[1])[0];icc=raw(34675)
    assert (w,h,bits,ori,values(259),values(262),values(277),values(284,[1]))==(args.width,args.height,[16]*3,1,[1],[2],[3],[1])
    info=dict(width=w,height=h,bits=bits,orientation=ori,iccBytes=len(icc),iccSha256=hashlib.sha256(icc).hexdigest()); assert info['iccBytes']==args.icc_bytes and info['iccSha256']==args.icc_sha256.lower()
    def readrows():
        for off,count in zip(values(273),values(279),strict=True):
            assert count%(w*6)==0;f.seek(off)
            for _ in range(count//(w*6)):
                data=f.read(w*6);assert len(data)==w*6;yield data
    return info,readrows()

def compare(oracle,output):
    sha=hashlib.sha256();diff=maximum=rows=0
    with oracle.open('rb') as a,output.open('rb') as b:
        meta,expected=layout(a);actualmeta,actual=layout(b); assert meta==actualmeta
        for x,y in zip(expected,actual,strict=True):
            rows+=1;sha.update(y)
            if x!=y:
                for left,right in zip(memoryview(x).cast('H'),memoryview(y).cast('H'),strict=True):
                    if left!=right:diff+=1;maximum=max(maximum,abs(left-right))
    assert rows==args.height
    return dict(**meta,rows=rows,rgbSampleCount=args.width*rows*3,rgbDifferences=diff,maximumDelta=maximum,pixelHash=sha.hexdigest())

if __name__=='__main__':
    import argparse
    p=argparse.ArgumentParser();p.add_argument('--run',type=Path,required=True);p.add_argument('--oracle',type=Path,required=True);p.add_argument('--oracle-sha256',required=True);p.add_argument('--icc-sha256',required=True);p.add_argument('--icc-bytes',type=int,required=True);p.add_argument('--width',type=int,required=True);p.add_argument('--height',type=int,required=True);p.add_argument('--output',type=Path,required=True);args=p.parse_args()
    with args.oracle.open('rb') as f:
        if hashlib.file_digest(f,'sha256').hexdigest()!=args.oracle_sha256.lower():raise ValueError('Independent oracle file hash mismatch')
    rows=[]
    for partDir in sorted(args.run.glob('round-*-part-*-export')):
        files=list(partDir.glob('*.tif')); sidecars=list(partDir.glob('*.tif.kitao-export.json'))
        if len(files)!=1 or len(sidecars)!=1:continue
        sc=json.loads(sidecars[0].read_bytes());
        with files[0].open('rb') as f:
            if hashlib.file_digest(f,'sha256').hexdigest()!=sc['OutputHash'].lower():raise ValueError('Export sidecar mismatch')
        rows.append(dict(export=partDir.name,**compare(args.oracle,files[0])))
    with args.output.open('x',encoding='utf-8') as f:json.dump(rows,f,indent=2)
    expected={f'round-{r}-part-{p}-export' for r in range(1,4) for p in (1,2)}
    print(json.dumps(rows));sys.exit(1 if {r['export'] for r in rows}!=expected or any(x['rgbDifferences'] for x in rows) else 0)

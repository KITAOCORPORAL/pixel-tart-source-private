"""Exercise the evaluated Little CMS binary and compare the actual Core probe with independent references."""
import argparse
import ctypes as ct
import hashlib
import json
from pathlib import Path
from urllib.request import urlopen

import numpy as np

DATA_URL = 'https://hajim.rochester.edu/ece/sites/gsharma/ciede2000/dataNprograms/ciede2000testdata.txt'
DATA_SHA = '44aebb39107128328add54fbef5ac8ee89909e50508f448a1580adea2058a4b8'
LCMS_SHA = '87bf94f27f345384420383f247178f825c0101928fedd3a4887ff60e9d4a76eb'
# Published CIE 1931 2-degree white chromaticities; ACES uses its own adopted white.
WHITES = {'LinearSRgb': (.3127, .3290), 'ProPhotoRgb': (.3457, .3585), 'AcesCg': (.32168, .33767)}
PRIMARIES = {'LinearSRgb': [(.64,.33),(.30,.60),(.15,.06)],
             'ProPhotoRgb': [(.7347,.2653),(.1596,.8404),(.0366,.0001)],
             'AcesCg': [(.713,.293),(.165,.830),(.128,.044)]}


def require(ok, message):
    if not ok:
        raise ValueError(message)


class Triplet(ct.Structure):
    _fields_ = [('x', ct.c_double), ('y', ct.c_double), ('z', ct.c_double)]


def bind(lib, name, result, *arguments):
    method = getattr(lib, name)
    method.restype, method.argtypes = result, arguments
    return method


def xyz(xy):
    x, y = xy
    return np.array([x/y, 1, (1-x-y)/y])


def matrix(space):
    directions = np.column_stack([xyz(p) for p in PRIMARIES[space]])
    return directions @ np.diag(np.linalg.solve(directions, xyz(WHITES[space])))


def difference(observed, expected):
    return float(np.max(np.abs(np.asarray(observed)-expected)))


def delta_check(lib, fixture):
    if not fixture.exists():
        data = urlopen(DATA_URL, timeout=30).read()
        require(hashlib.sha256(data).hexdigest() == DATA_SHA, 'Unexpected reference download')
        fixture.write_bytes(data)
    data = fixture.read_bytes()
    require(hashlib.sha256(data).hexdigest() == DATA_SHA, 'Reference file hash mismatch')
    fn = bind(lib, 'cmsCIE2000DeltaE', ct.c_double, ct.POINTER(Triplet), ct.POINTER(Triplet), *([ct.c_double]*3))
    pairs = []
    for line in data.splitlines():
        if not line.strip():
            continue
        numbers = list(map(float, line.split()))
        require(len(numbers) == 7, 'Malformed Lab pair')
        a, b = Triplet(*numbers[:3]), Triplet(*numbers[3:6]); expected = numbers[6]
        fwd = fn(ct.byref(a),ct.byref(b),1,1,1); rev = fn(ct.byref(b),ct.byref(a),1,1,1)
        require(np.isfinite([fwd,rev]).all(), 'Nonfinite colour difference')
        pairs.append(dict(pair=len(pairs)+1,reference=expected,forward=fwd,reverse=rev,
                          absoluteError=max(abs(fwd-expected),abs(rev-expected)),swapDifference=abs(fwd-rev)))
    require(len(pairs)==34, 'Incomplete Sharma-Wu-Dalal dataset')
    worst=max(pairs,key=lambda v:v['absoluteError'])
    require(worst['absoluteError'] <= .0001 and max(p['swapDifference'] for p in pairs) < 1e-12, 'CIEDE2000 tolerance')
    neutral = {}
    for level in (0,1,18,50,100):
        a=Triplet(level,0,0); value=fn(ct.byref(a),ct.byref(a),1,1,1)
        require(value==0 and np.isfinite(value),'Identical neutral failed'); neutral[level]=value
    return dict(dataSha256=DATA_SHA,numberOfPairs=len(pairs),pairs=pairs,worst=worst,identicalNeutral=neutral)


def compare(lib, probe):
    ptr=ct.POINTER(Triplet); adapt=bind(lib,'cmsAdaptToIlluminant',ct.c_int,ptr,ptr,ptr,ptr)
    def reference(src,dst,v):
        a,b,v,out=Triplet(*xyz(WHITES[src])),Triplet(*xyz(WHITES[dst])),Triplet(*v),Triplet()
        require(adapt(ct.byref(out),ct.byref(a),ct.byref(b),ct.byref(v)),'Reference CAT failed')
        return np.array([out.x,out.y,out.z])
    matrices={(p['source'],p['destination']):np.array(p['matrix']) for p in probe['adaptation'] if 'matrix' in p}
    require(set(matrices)=={(s,d) for s in WHITES for d in WHITES},'Missing Bradford route')
    report=[]
    for (s,d),cat in matrices.items():
        independent=np.column_stack([reference(s,d,col) for col in np.eye(3)])
        target=xyz(WHITES[d]); white=xyz(WHITES[s]); actual=cat@white
        reverse=matrices[d,s]@target
        item=dict(source=s,destination=d,sourceWhiteXYZ=white.tolist(),expectedWhiteXYZ=target.tolist(),
                  observedWhiteXYZ=actual.tolist(),whiteError=difference(actual,target),reverseFromIndependentTarget=reverse.tolist(),
                  reverseWhiteError=difference(reverse,white),matrixError=difference(cat,independent),roundTripError=difference(matrices[d,s]@actual,white))
        require(max(item[k] for k in ('whiteError','reverseWhiteError','matrixError','roundTripError')) < 2e-6,'Bradford mismatch')
        report.append(item)
    routes=[]
    for p in probe['conversions']:
        s,d=p['source'],p['destination']; x=np.array(p['rgb']); expected=np.linalg.solve(matrix(d),reference(s,d,matrix(s)@x)); out=np.array(p['output'])
        routes.append(dict(source=s,destination=d,input=x.tolist(),expected=expected.tolist(),observed=p['output'],
                           absoluteError=difference(out,expected),roundTripError=difference(p['roundTrip'],x)))
    require(len(routes)==63 and max(r['absoluteError'] for r in routes)<.001 and max(r['roundTripError'] for r in routes)<3e-6,'RGB comparison failed')
    patch=[]
    for row in probe['adaptation']:
        if 'patchRgb' not in row:continue
        s,d=row['source'],row['destination']; fy=(50+16)/116; src_xyz=xyz(WHITES[s])*np.array([fy+32/500,fy,fy+27/200])**3
        expected=np.linalg.solve(matrix(d),reference(s,d,src_xyz)); patch.append(dict(source=s,destination=d,observed=row['patchRgb'],expected=expected.tolist(),absoluteError=difference(row['patchRgb'],expected)))
    require(len(patch)==9 and max(p['absoluteError'] for p in patch)<.001,'Chart RGB reference mismatch')
    return dict(whiteChecks=report,rgbCases=len(routes),worstRGB=max(routes,key=lambda v:v['absoluteError']),
                worstRoundTrip=max(routes,key=lambda v:v['roundTripError']),
                perRoute=[max([r for r in routes if (r['source'],r['destination'])==(s,d)],key=lambda r:r['absoluteError']) for s,d in matrices],chartCases=patch)


if __name__=='__main__':
    ap=argparse.ArgumentParser(description=__doc__)
    for key in ('lcms','fixture','probe','output'):ap.add_argument(key,type=Path)
    args=ap.parse_args();require(hashlib.file_digest(args.lcms.open('rb'),'sha256').hexdigest()==LCMS_SHA,'Expected packaged Little CMS binary')
    lib=ct.CDLL(str(args.lcms.resolve()));require(bind(lib,'cmsGetEncodedCMMversion',ct.c_uint)()==2120,'Expected Little CMS 2.12')
    result=dict(nativeSha256=LCMS_SHA,deltaE00=delta_check(lib,args.fixture),**compare(lib,json.loads(args.probe.read_bytes())))
    args.output.write_text(json.dumps(result,indent=2,allow_nan=False)+'\n',encoding='utf8')

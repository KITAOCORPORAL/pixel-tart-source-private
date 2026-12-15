"""Read public CIEDE2000 table; compare local Colour and already-bundled LCMS. No rendered image changes."""
import argparse,ctypes,hashlib,json,platform
from pathlib import Path
import numpy as np
import colour
p=argparse.ArgumentParser(description=__doc__)
p.add_argument("table",type=Path);p.add_argument("lcms",type=Path);p.add_argument("output",type=Path);a=p.parse_args()
if a.output.exists():raise ValueError("Preserve previous output")
def digest(f):return hashlib.sha256(f.read_bytes()).hexdigest()
assert colour.__version__=="0.4.6"
assert digest(a.table)=="44aebb39107128328add54fbef5ac8ee89909e50508f448a1580adea2058a4b8"
assert digest(a.lcms)=="87bf94f27f345384420383f247178f825c0101928fedd3a4887ff60e9d4a76eb"
rows=np.loadtxt(a.table);assert rows.shape==(34,7)
lib=ctypes.CDLL(str(a.lcms.resolve()));T=ctypes.c_double*3
lib.cmsCIE2000DeltaE.argtypes=[ctypes.POINTER(T),ctypes.POINTER(T),ctypes.c_double,ctypes.c_double,ctypes.c_double];lib.cmsCIE2000DeltaE.restype=ctypes.c_double
cms=np.array([lib.cmsCIE2000DeltaE(ctypes.byref(T(*r[:3])),ctypes.byref(T(*r[3:6])),1,1,1) for r in rows])
cs=colour.delta_E(rows[:,:3],rows[:,3:6],method="CIE 2000")
assert abs(cms-rows[:,6]).max()<.00005 and abs(cs-rows[:,6]).max()<.00005 and abs(cs-cms).max()<1e-10
out=dict(scope="CIELAB numerical diagnostics only; same reference conditions, not image processing, C1 or camera calibration",rows=34,colourVersion=colour.__version__,python=platform.python_version(),lcmsSha256=digest(a.lcms),tableSha256=digest(a.table),maxLcmsPublished=float(abs(cms-rows[:,6]).max()),maxColourPublished=float(abs(cs-rows[:,6]).max()),maxLcmsColour=float(abs(cs-cms).max()),values=[dict(first=r[:3].tolist(),second=r[3:6].tolist(),published=r[6],lcms=c,colour=s) for r,c,s in zip(rows,cms,cs)])
a.output.write_text(json.dumps(out,indent=2)+"\n",encoding="utf-8")

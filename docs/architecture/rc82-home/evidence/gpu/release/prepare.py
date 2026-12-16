"""Bind existing probe to packaged assemblies, adding forced fallback and no algorithm replacements."""
from pathlib import Path
import sys
root=Path(sys.argv[1]);source=(Path(__file__).parent/'../Program.cs').read_text(encoding='utf-8-sig')
needle='var result=new{status="PASS",rawHash,'
assert source.count(needle)==1
extra='''
var measuredCancellationMs=cancelClock.Elapsed.TotalMilliseconds;
var fallbackRows=new List<object>();
using(var basis=DocumentWorkingRendererV2.ProxyMaster(master,800,default))
{
 var recipe=definition with{LocalEdits=new(Stack(LinearGraphV8.Ap1,StudioLayerBlend.Normal))};
 using var cpu=DocumentWorkingRendererV2.Preview(master with{Image=basis},recipe,800,default);
 string original=Hash(basis.Rgb32.Span);
 foreach(string kind in new[]{"unavailable","allocation","dispatch","nonfinite","size"})
 {
  var forced=new ForcedBackend(kind);using(var registration=LinearGraphCompute.Register(forced))
  {
   using var recovered=DocumentWorkingRendererV2.Preview(master with{Image=basis},recipe,800,default);
   Need(Hash(cpu.Rgb32.Span)==Hash(recovered.Rgb32.Span),"Fallback repeated/missing conversion");
   Need(Hash(basis.Rgb32.Span)==original,"Fallback changed document input");
   Need(forced.Calls==1,"Forced backend not reached");
   fallbackRows.Add(new{kind,forced.Calls,cpuExact=true,inputUnchanged=true,hash=Hash(recovered.Rgb32.Span)});
  }
 }
 var stopped=new ForcedBackend("cancel");bool propagated=false;
 using(var registration=LinearGraphCompute.Register(stopped))
 {try{using var no=DocumentWorkingRendererV2.Preview(master with{Image=basis},recipe,800,default);}catch(OperationCanceledException){propagated=true;}}
 Need(propagated&&stopped.Calls==1,"Cancellation was swallowed into CPU");
 fallbackRows.Add(new{kind="cancel",stopped.Calls,cancellationPropagated=propagated});
}
'''
source=source.replace('cancelMs=cancelClock.Elapsed.TotalMilliseconds','cancelMs=measuredCancellationMs')
source=source.replace(needle,extra+'\nvar result=new{status="PASS",fallbackRows,rawHash,')
source+='''
sealed class ForcedBackend(string kind):ILinearGraphComputeBackend
{
 public int Calls;
 public float[] Execute(LinearGraphComputePlan plan,ReadOnlyMemory<float> input,CancellationToken token,out LinearGraphComputeTiming timing)
 {
  Calls++;timing=new("forced-test",0,0,0,0,0,0);
  if(kind=="cancel")throw new OperationCanceledException(token);
  if(kind=="allocation")throw new OutOfMemoryException("Simulated allocation failure");
  if(kind=="unavailable")throw new NotSupportedException("Simulated unavailable device");
  if(kind=="dispatch")throw new InvalidOperationException("Simulated dispatch failure");
  if(kind=="size")return new float[3];
  var output=new float[input.Length];output[0]=float.NaN;return output;
 }
}
'''
(root/'Program.cs').write_text(source,encoding='utf-8')

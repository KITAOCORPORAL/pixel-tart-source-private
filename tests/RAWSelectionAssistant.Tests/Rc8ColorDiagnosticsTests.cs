using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
namespace RAWSelectionAssistant.Tests;
[TestClass]
public sealed class Rc8ColorDiagnosticsTests
{
    // Sharma, Wu and Dalal published supplementary CIEDE2000 table.
    // Equal reference conditions; this mathematical validation is not camera/C1 calibration.
    private static readonly double[][] Pairs =
    [
        [50,2.6772,-79.7751,50,0,-82.7485,2.0425],
        [50,3.1571,-77.2803,50,0,-82.7485,2.8615],
        [50,2.8361,-74.02,50,0,-82.7485,3.4412],
        [50,-1.3802,-84.2814,50,0,-82.7485,1],
        [50,-1.1848,-84.8006,50,0,-82.7485,1],
        [50,-0.9009,-85.5211,50,0,-82.7485,1],
        [50,0,0,50,-1,2,2.3669],
        [50,-1,2,50,0,0,2.3669],
        [50,2.49,-0.001,50,-2.49,0.0009,7.1792],
        [50,2.49,-0.001,50,-2.49,0.001,7.1792],
        [50,2.49,-0.001,50,-2.49,0.0011,7.2195],
        [50,2.49,-0.001,50,-2.49,0.0012,7.2195],
        [50,-0.001,2.49,50,0.0009,-2.49,4.8045],
        [50,-0.001,2.49,50,0.001,-2.49,4.8045],
        [50,-0.001,2.49,50,0.0011,-2.49,4.7461],
        [50,2.5,0,50,0,-2.5,4.3065],
        [50,2.5,0,73,25,-18,27.1492],
        [50,2.5,0,61,-5,29,22.8977],
        [50,2.5,0,56,-27,-3,31.903],
        [50,2.5,0,58,24,15,19.4535],
        [50,2.5,0,50,3.1736,0.5854,1],
        [50,2.5,0,50,3.2972,0,1],
        [50,2.5,0,50,1.8634,0.5757,1],
        [50,2.5,0,50,3.2592,0.335,1],
        [60.2574,-34.0099,36.2677,60.4626,-34.1751,39.4387,1.2644],
        [63.0109,-31.0961,-5.8663,62.8187,-29.7946,-4.0864,1.263],
        [61.2901,3.7196,-5.3901,61.4292,2.248,-4.962,1.8731],
        [35.0831,-44.1164,3.7933,35.0232,-40.0716,1.5901,1.8645],
        [22.7233,20.0904,-46.694,23.0331,14.973,-42.5619,2.0373],
        [36.4612,47.858,18.3852,36.2715,50.5065,21.2231,1.4146],
        [90.8027,-2.0831,1.441,91.1528,-1.6435,0.0447,1.4441],
        [90.9257,-0.5406,-0.9208,88.6381,-0.8985,-0.7239,1.5381],
        [6.7747,-0.2908,-2.4247,5.8714,-0.0985,-2.2286,0.6377],
        [2.0776,0.0795,-1.135,0.9033,-0.0636,-0.5514,0.9082],
    ];
    [TestMethod]
    public void BundledCiede2000MatchesAll34PublishedPairsInBothDirections()
    {
        using var cms = new LcmsRgbEngine();
        Assert.AreEqual(34, Pairs.Length);
        foreach (var p in Pairs)
        {
            var a = new ColorVector3(p[0],p[1],p[2]); var b = new ColorVector3(p[3],p[4],p[5]);
            Assert.AreEqual(p[6], cms.Ciede2000(a,b), .00005, string.Join(",",p));
            Assert.AreEqual(p[6], cms.Ciede2000(b,a), .00005, "Reverse: "+string.Join(",",p));
            Assert.AreEqual(0, cms.Ciede2000(a,a), 1e-12);
        }
        Assert.ThrowsExactly<ArgumentException>(() => cms.Ciede2000(new(double.NaN,0,0),new(0,0,0)));
        Assert.ThrowsExactly<ArgumentException>(() => cms.Ciede2000(new(0,0,0),new(0,double.PositiveInfinity,0)));
        cms.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(()=>cms.Ciede2000(new(50,0,0),new(51,0,0)));
    }
    [TestMethod]
    public void UnsupportedIdentityCannotBypassTheWorkingDomainContract()
    {
        var rgb = new ColorVector3(-.2,.18,1.3);
        Assert.ThrowsExactly<NotSupportedException>(()=>LinearRgbColorScience.Convert(rgb,WorkingColorSpace.SRgb,WorkingColorSpace.SRgb));
        Assert.ThrowsExactly<NotSupportedException>(()=>LinearRgbColorScience.Convert(rgb,(WorkingColorSpace)999,(WorkingColorSpace)999));
        foreach (var space in LinearRgbColorScience.SupportedSpaces)
            Assert.AreEqual(rgb, LinearRgbColorScience.Convert(rgb,space.Id,space.Id));
    }
    [TestMethod]
    public void KnownWhitePointsMapInTheDeclaredDirectionAndRoundTripAgainstLcms()
    {
        using var cms=new LcmsRgbEngine();
        var whites=new[]{(.3457,.3585),(.32168,.33767),(.3127,.3290)};
        static ColorVector3 Xyz((double X,double Y) w)=>new(w.X/w.Y,1,(1-w.X-w.Y)/w.Y);
        foreach (var from in whites) foreach (var to in whites)
        {
            var matrix=LinearRgbColorScience.ChromaticAdaptation(from.Item1,from.Item2,to.Item1,to.Item2);
            var mapped=matrix.Transform(Xyz(from)); var target=Xyz(to);
            Assert.AreEqual(target.X,mapped.X,3e-7);Assert.AreEqual(target.Y,mapped.Y,3e-7);Assert.AreEqual(target.Z,mapped.Z,3e-7);
            foreach(var input in new[]{new ColorVector3(.1,.2,.3),new ColorVector3(-.1,1.3,.5),Xyz(from)})
            {
                var actual=matrix.Transform(input);var reference=cms.AdaptWhite(input,Xyz(from),Xyz(to));
                Assert.AreEqual(reference.X,actual.X,3e-7);Assert.AreEqual(reference.Y,actual.Y,3e-7);Assert.AreEqual(reference.Z,actual.Z,3e-7);
                var reversed=LinearRgbColorScience.ChromaticAdaptation(to.Item1,to.Item2,from.Item1,from.Item2).Transform(actual);
                Assert.AreEqual(input.X,reversed.X,7e-7);Assert.AreEqual(input.Y,reversed.Y,7e-7);Assert.AreEqual(input.Z,reversed.Z,7e-7);
            }
        }
    }
}

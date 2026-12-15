using System.Buffers.Binary;
using RAWSelectionAssistant.Core.Services.RawToJpeg;

namespace RAWSelectionAssistant.Tests;

[TestClass]
public sealed class X3fLibraryDimensionTests
{
    [TestMethod]
    [DataRow("RAW_POLAROID_X530.X3F", 1419, 1059)]
    [DataRow("RAW_SIGMA_DP1.X3F", 2651, 1767)]
    [DataRow("RAW_SIGMA_DP1S.X3F", 2651, 1767)]
    [DataRow("RAW_SIGMA_SD10.X3F", 2266, 1510)]
    [DataRow("RAW_SIGMA_SD9_SRGB.X3F", 2266, 1510)]
    public void MetadataOnlyReturnsIndependentVisibleSize(string name, int width, int height)
    {
        var root = Environment.GetEnvironmentVariable("KITAO_RC6_X3F_FIXTURES");
        if (root is null) Assert.Inconclusive("Supply the five original RC6 X3F corpus seeds.");
        Assert.AreEqual((width, height), RawFileInspection.TryGetVisibleSize(Path.Combine(root, name)));
    }

    [TestMethod]
    public void InvalidDirectoryPointerCannotSupplyDimensionsFromAHeaderAlone()
    {
        byte[] truncated = new byte[64];
        "FOVb"u8.CopyTo(truncated);
        BinaryPrimitives.WriteUInt32LittleEndian(truncated.AsSpan(4), 0x00020002);
        BinaryPrimitives.WriteUInt32LittleEndian(truncated.AsSpan(28), 2640);
        BinaryPrimitives.WriteUInt32LittleEndian(truncated.AsSpan(32), 1760);
        BinaryPrimitives.WriteUInt32LittleEndian(truncated.AsSpan(60), uint.MaxValue);
        string name = Path.Combine(Path.GetTempPath(), $"kitao-{Guid.NewGuid():N}.x3f");
        try
        {
            File.WriteAllBytes(name, truncated);
            Assert.IsNull(RawFileInspection.TryGetVisibleSize(name));
        }
        finally { File.Delete(name); }
    }
}

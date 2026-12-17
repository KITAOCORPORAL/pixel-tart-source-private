using System.IO;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PixelTart.Modules.AssetLibrary;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class AtomicPreviewCachePublicationTests
{
    private const string Key = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
    private static readonly byte[] Pixels = Enumerable.Range(0, 256 * 256).SelectMany(index => new byte[] { (byte)(index % 127), 35, 75, 255 }).ToArray();

    [TestMethod]
    public async Task LockedCanvasCacheFallsBackToCorrectSourceAndRemainsUsableOffline()
    {
        var root = NewRoot();
        var cache = Path.Combine(root, "previews");
        var source = Path.Combine(root, "source.png");
        var bytes = ImageBytes();
        await File.WriteAllBytesAsync(source, bytes);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var request = new AssetPreviewRequest(source, AssetPreviewPurpose.Canvas, AssetPreviewQuality.High,
            256, AssetThumbnailState.Available, Guid.NewGuid(), hash, CacheDirectory: cache);
        var first = await new WpfAssetThumbnailProvider(cache).GetAsync(request);
        AssertPixels(first);
        var final = Directory.GetFiles(cache, "*.png").Single();
        var originalCache = await File.ReadAllBytesAsync(final);
        using (var writer = new FileStream(final, FileMode.Open, FileAccess.Write, FileShare.Read))
        {
            // Old URI loading throws FileWebRequest's wrapped WebException here.
            var fallback = await new WpfAssetThumbnailProvider(cache).GetAsync(request);
            AssertPixels(fallback);
        }
        CollectionAssert.AreEqual(originalCache, await File.ReadAllBytesAsync(final), "Do not overwrite a locked winner.");
        Assert.AreEqual(hash, Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(source))));
        var offline = await new WpfAssetThumbnailProvider(cache).GetAsync(request with
        {
            SourcePath = Path.Combine(root, "offline", "source.png"), KnownState = AssetThumbnailState.Offline
        });
        AssertPixels(offline);
    }

    [TestMethod]
    public async Task FinalNameIsInvisibleUntilEncodingCompletesAndOfflinePixelsAreComplete()
    {
        var root = NewRoot();
        var bytes = ImageBytes();
        using var release = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var writer = Task.Run(() => AtomicPreviewCachePublication.Publish(root, Key, Guid.NewGuid(), output =>
        {
            output.Write(bytes, 0, 8);
            output.Flush();
            started.TrySetResult();
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Test writer not released.");
            output.Write(bytes, 8, bytes.Length - 8);
        }));
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.IsFalse(File.Exists(Path.Combine(root, Key + ".png")), "Half-encoded PNG must never be published.");
            Assert.IsEmpty(Directory.GetFiles(root, "*.png"));
            Assert.HasCount(1, Directory.GetFiles(root, "*.tmp"));
        }
        finally { release.Set(); await writer.WaitAsync(TimeSpan.FromSeconds(10)); }
        CollectionAssert.AreEqual(bytes, await File.ReadAllBytesAsync(Path.Combine(root, Key + ".png")));
        Assert.IsEmpty(Directory.GetFiles(root, "*.tmp"));
        AssertEncodedPixels(Path.Combine(root, Key + ".png"));
    }

    [TestMethod]
    public async Task ConcurrentPublicationPreservesFirstCompleteWinnerAndForeignTemporary()
    {
        var root = NewRoot();
        var first = ImageBytes();
        var second = ImageBytes(alternate: true);
        var foreign = Path.Combine(root, Key + ".foreign.tmp");
        await File.WriteAllTextAsync(foreign, "foreign-owner");
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slower = Task.Run(() => Assert.Throws<IOException>(() =>
            AtomicPreviewCachePublication.Publish(root, Key, Guid.NewGuid(), stream =>
            {
                entered.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
                stream.Write(second);
            })));
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            AtomicPreviewCachePublication.Publish(root, Key, Guid.NewGuid(), stream => stream.Write(first));
        }
        finally { release.Set(); await slower.WaitAsync(TimeSpan.FromSeconds(10)); }
        CollectionAssert.AreEqual(first, await File.ReadAllBytesAsync(Path.Combine(root, Key + ".png")));
        Assert.AreEqual("foreign-owner", await File.ReadAllTextAsync(foreign));
        CollectionAssert.AreEqual(new[] { foreign }, Directory.GetFiles(root, "*.tmp"));
    }

    [TestMethod]
    public void CreateNewCollisionDoesNotInvokeWriterOrDeleteConflictingTemporary()
    {
        var root = NewRoot();
        var id = Guid.NewGuid();
        var temporary = Path.Combine(root, Key + "." + id.ToString("N") + ".tmp");
        var bytes = new byte[] { 11, 22, 33 };
        File.WriteAllBytes(temporary, bytes);
        var invoked = false;
        Assert.Throws<IOException>(() => AtomicPreviewCachePublication.Publish(root, Key, id, _ => invoked = true));
        Assert.IsFalse(invoked);
        CollectionAssert.AreEqual(bytes, File.ReadAllBytes(temporary));
        Assert.IsFalse(File.Exists(Path.Combine(root, Key + ".png")));
    }

    [TestMethod]
    public void FailedEncoderCleansOnlyCreatedTemporaryAndPublishesNothing()
    {
        var root = NewRoot();
        var foreign = Path.Combine(root, "foreign.tmp");
        File.WriteAllText(foreign, "keep");
        Assert.Throws<InvalidDataException>(() => AtomicPreviewCachePublication.Publish(root, Key, Guid.NewGuid(), stream =>
        {
            stream.Write(new byte[] { 1, 2, 3 });
            throw new InvalidDataException("Controlled encoder failure.");
        }));
        Assert.IsFalse(File.Exists(Path.Combine(root, Key + ".png")));
        CollectionAssert.AreEqual(new[] { foreign }, Directory.GetFiles(root, "*.tmp"));
        Assert.AreEqual("keep", File.ReadAllText(foreign));
    }

    [TestMethod]
    public async Task ThirtyTwoColdCanvasRequestsAcrossProvidersPersistCorrectOfflinePreview()
    {
        var root = NewRoot();
        var cache = Path.Combine(root, "previews");
        var source = Path.Combine(root, "source.png");
        var sourceBytes = ImageBytes();
        await File.WriteAllBytesAsync(source, sourceBytes);
        var sourceHash = Convert.ToHexString(SHA256.HashData(sourceBytes));
        var request = new AssetPreviewRequest(source, AssetPreviewPurpose.Canvas, AssetPreviewQuality.High,
            256, AssetThumbnailState.Available, Guid.NewGuid(), sourceHash, CacheDirectory: cache);
        var providers = Enumerable.Range(0, 8).Select(_ => new WpfAssetThumbnailProvider(cache)).ToArray();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = Enumerable.Range(0, 32).Select(async index =>
        {
            await start.Task;
            return await providers[index % providers.Length].GetAsync(request);
        }).ToArray();
        start.SetResult();
        var results = await Task.WhenAll(requests).WaitAsync(TimeSpan.FromSeconds(20));
        foreach (var result in results) AssertPixels(result);
        Assert.HasCount(1, Directory.GetFiles(cache));
        Assert.HasCount(1, Directory.GetFiles(cache, "*.png"));
        Assert.IsEmpty(Directory.GetFiles(cache, "*.tmp"));
        AssertEncodedPixels(Directory.GetFiles(cache, "*.png").Single());
        Assert.AreEqual(sourceHash, Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(source))));
        var offline = await new WpfAssetThumbnailProvider(cache).GetAsync(request with
        {
            SourcePath = Path.Combine(root, "offline", "source.png"), KnownState = AssetThumbnailState.Offline
        });
        AssertPixels(offline);
    }

    [TestMethod]
    public void LongUnicodeParentPublishesOnlyTheExpectedName()
    {
        var root = Path.Combine(NewRoot(), new string('相', 85), new string('片', 88), "缓存");
        var expected = Path.Combine(root, Key + ".png");
        Assert.IsGreaterThan(260, expected.Length);
        var data = ImageBytes();
        AtomicPreviewCachePublication.Publish(root, Key, Guid.NewGuid(), output => output.Write(data));
        CollectionAssert.AreEqual(new[] { expected }, Directory.GetFiles(root));
        CollectionAssert.AreEqual(data, File.ReadAllBytes(expected));
        AssertEncodedPixels(expected);
    }

    [TestMethod]
    public void PublicationRejectsUnsafeKeysBeforeCreatingFiles()
    {
        var root = NewRoot();
        Assert.Throws<ArgumentException>(() => AtomicPreviewCachePublication.Publish(root, "../escape", Guid.NewGuid(), _ => { }));
        Assert.Throws<ArgumentException>(() => AtomicPreviewCachePublication.Publish(root, Key, Guid.Empty, _ => { }));
        Assert.IsEmpty(Directory.GetFiles(root));
    }

    private static string NewRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "PixelTart-atomic-preview", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        // Keep isolated failure evidence; no recursive teardown or user-file cleanup.
        return root;
    }

    private static byte[] ImageBytes(bool alternate = false)
    {
        var pixels = Pixels.ToArray();
        if (alternate) pixels[0] = 220;
        var bitmap = BitmapSource.Create(256, 256, 96, 96, PixelFormats.Bgra32, null, pixels, 256 * 4);
        bitmap.Freeze();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    private static void AssertPixels(AssetPreviewResult result)
    {
        Assert.IsTrue(result.IsAvailable, result.PlaceholderMessage);
        Assert.IsNotNull(result.Bitmap);
        Assert.IsTrue(result.Bitmap.IsFrozen);
        AssertBitmap(result.Bitmap);
    }

    private static void AssertEncodedPixels(string path)
    {
        using var input = File.OpenRead(path);
        var bitmap = BitmapFrame.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        AssertBitmap(bitmap);
    }

    private static void AssertBitmap(BitmapSource bitmap)
    {
        Assert.AreEqual(256, bitmap.PixelWidth);
        Assert.AreEqual(256, bitmap.PixelHeight);
        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[Pixels.Length];
        converted.CopyPixels(pixels, 256 * 4, 0);
        CollectionAssert.AreEqual(Pixels, pixels);
    }
}

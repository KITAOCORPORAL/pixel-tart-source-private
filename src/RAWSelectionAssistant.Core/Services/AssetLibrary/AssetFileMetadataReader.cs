using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.RawToJpeg;

namespace RAWSelectionAssistant.Core.Services.AssetLibrary;

// Existing JPEG/EXIF metadata provides capture information. RAW dimensions come from the
// same decoder's visible-image header that defines our normal, uncropped starting raster.
internal sealed class AssetFileMetadataReader : IJpegMetadataService
{
    private readonly JpegMetadataService _metadata = new();

    public JpegQualityInfo Read(string path)
    {
        var result = _metadata.Read(path);
        if (!RawFileInspection.SupportsExtension(path)) return result;
        if (RawFileInspection.TryGetVisibleSize(path) is { } visible)
        {
            result.PixelWidth = visible.Width;
            result.PixelHeight = visible.Height;
        }
        else
        {
            // TIFF and EXIF values from RAW can refer to the embedded JPEG, including its
            // tiny thumbnail. An unsupported raw header must never turn that into an image size.
            result.PixelWidth = result.PixelHeight = null;
        }
        return result;
    }
}

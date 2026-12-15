// A versioned, file-type-specific C ABI. No LibRaw struct crosses into .NET.
// This adapter is distributed with its source under CDDL 1.0; see LICENSE.CDDL.txt.
#include "libraw/libraw.h"
#include <cstdint>
#include <cstring>
#include <memory>
#include <new>

static_assert(LIBRAW_VERSION == LIBRAW_MAKE_VERSION(0, 22, 2));
static_assert(sizeof(void*) == 8 && sizeof(time_t) == 8);
using Cancelled = int (__cdecl *)(void*, LibRaw_progress, int, int);

struct SourceInfo { int rawWidth; int rawHeight; int64_t timestamp; };
struct Bitmap { void* owner; const unsigned char* pixels; int width; int height; int bits; int bytes; };
static_assert(sizeof(SourceInfo) == 16 && sizeof(Bitmap) == 32);

#define EXPORT extern "C" __declspec(dllexport)
EXPORT int sony_ycc_open(const wchar_t* path, LibRaw** handle, SourceInfo* info) noexcept
{
    *handle = nullptr;
    try {
        auto raw = std::make_unique<LibRaw>();
        int result = raw->open_file(path);
        if (result != LIBRAW_SUCCESS) return result;
        const auto& image = raw->imgdata;
        libraw_decoder_info_t decoder{};
        if (raw->get_decoder_info(&decoder) != LIBRAW_SUCCESS || !decoder.decoder_name ||
            std::strcmp(decoder.decoder_name, "sony_ycbcr_load_raw()") != 0 ||
            _stricmp(image.idata.make, "Sony") || _stricmp(image.idata.model, "ILCE-7M4") ||
            image.makernotes.sony.SonyRawFileType != 4 || image.idata.filters != 0 ||
            image.idata.colors != 3 || !(image.color.as_shot_wb_applied & LIBRAW_ASWB_SONY))
            return LIBRAW_FILE_UNSUPPORTED;
        const auto& size = image.sizes;
        if (!size.width || !size.height || !size.raw_width || !size.raw_height ||
            uint64_t(size.raw_width) * size.raw_height * 28 > (uint64_t(1) << 30))
            return LIBRAW_TOO_BIG;
        *info = {size.raw_width, size.raw_height, static_cast<int64_t>(image.other.timestamp)};
        *handle = raw.release();
        return LIBRAW_SUCCESS;
    } catch (const std::bad_alloc&) { return LIBRAW_UNSUFFICIENT_MEMORY; }
      catch (...) { return LIBRAW_UNSPECIFIED_ERROR; }
}

// Header-only visible image size (before applying EXIF rotation). Keep the original open ABI.
EXPORT void sony_ycc_visible_size(const LibRaw* raw, int* width, int* height) noexcept
{
    *width = raw->imgdata.sizes.width;
    *height = raw->imgdata.sizes.height;
}

// Only the embedded camera JPEG is read. The caller frees the returned owner with sony_ycc_free_image.
EXPORT int sony_ycc_thumbnail(LibRaw* raw, Bitmap* output) noexcept
{
    *output = {};
    try {
        raw->imgdata.rawparams.max_raw_memory_mb = 64;
        int result = raw->unpack_thumb();
        if (result != LIBRAW_SUCCESS) return result;
        const auto& thumb = raw->imgdata.thumbnail;
        if (thumb.tformat != LIBRAW_THUMBNAIL_JPEG || !thumb.tlength || thumb.tlength > (32u << 20))
            return LIBRAW_UNSUPPORTED_THUMBNAIL;
        std::unique_ptr<libraw_processed_image_t, decltype(&LibRaw::dcraw_clear_mem)>
            image(raw->dcraw_make_mem_thumb(&result), &LibRaw::dcraw_clear_mem);
        if (result != LIBRAW_SUCCESS) return result;
        if (!image || image->type != LIBRAW_IMAGE_JPEG || !image->data_size || image->data_size > (32u << 20))
            return LIBRAW_DATA_ERROR;
        *output = {image.get(), image->data, 0, 0, 8, static_cast<int>(image->data_size)};
        image.release();
        return LIBRAW_SUCCESS;
    } catch (const std::bad_alloc&) { return LIBRAW_UNSUFFICIENT_MEMORY; }
      catch (...) { return LIBRAW_UNSPECIFIED_ERROR; }
}

EXPORT void sony_ycc_close(LibRaw* raw) noexcept { delete raw; }
EXPORT void sony_ycc_free_image(void* image) noexcept {
    LibRaw::dcraw_clear_mem(static_cast<libraw_processed_image_t*>(image));
}

EXPORT int sony_ycc_develop(LibRaw* raw, int bits, int autoRotate, int cameraWb,
                            Cancelled cancelled, int* stage, Bitmap* output) noexcept
{
    *output = {};
    try {
        if (bits != 8 && bits != 16) return LIBRAW_NOT_IMPLEMENTED;
        raw->set_progress_handler(cancelled, nullptr);
        auto& params = raw->imgdata.params;
        params.half_size = 0;
        params.user_flip = autoRotate ? -1 : 0;
        params.use_camera_wb = cameraWb;
        params.use_auto_wb = !cameraWb;
        params.use_camera_matrix = 1;
        params.output_color = 1; // sRGB primaries
        params.gamm[0] = 1.0 / 2.4;
        params.gamm[1] = 12.92;
        params.output_bps = bits;
        params.no_auto_bright = 0;
        raw->imgdata.rawparams.max_raw_memory_mb = 1024;
        *stage = 1;
        int result = raw->unpack();
        if (result != LIBRAW_SUCCESS) return result;
        if (cancelled(nullptr, LIBRAW_PROGRESS_LOAD_RAW, 0, 0)) return LIBRAW_CANCELLED_BY_CALLBACK;
        *stage = 2;
        result = raw->dcraw_process();
        if (result != LIBRAW_SUCCESS) return result;
        if (cancelled(nullptr, LIBRAW_PROGRESS_CONVERT_RGB, 0, 0)) return LIBRAW_CANCELLED_BY_CALLBACK;
        *stage = 3;
        std::unique_ptr<libraw_processed_image_t, decltype(&LibRaw::dcraw_clear_mem)>
            image(raw->dcraw_make_mem_image(&result), &LibRaw::dcraw_clear_mem);
        if (result != LIBRAW_SUCCESS) return result;
        if (!image || image->type != LIBRAW_IMAGE_BITMAP || image->colors != 3 ||
            image->bits != bits || image->width == 0 || image->height == 0 ||
            uint64_t(image->width) * image->height * 3 * (bits / 8) != image->data_size ||
            image->data_size > INT32_MAX) return LIBRAW_DATA_ERROR;
        *output = {image.get(), image->data, image->width, image->height, bits, static_cast<int>(image->data_size)};
        image.release();
        return LIBRAW_SUCCESS;
    } catch (const std::bad_alloc&) { return LIBRAW_UNSUFFICIENT_MEMORY; }
      catch (...) { return LIBRAW_UNSPECIFIED_ERROR; }
}
EXPORT int x3f_visible_size(const wchar_t* path, int* width, int* height) noexcept
{
    *width = *height = 0;
    try {
        auto raw = std::make_unique<LibRaw>();
        int result = raw->open_file(path);
        if (result != LIBRAW_SUCCESS) return result;
        if (!raw->imgdata.idata.is_foveon) return LIBRAW_FILE_UNSUPPORTED;
        *width = raw->imgdata.sizes.width;
        *height = raw->imgdata.sizes.height;
        return *width > 0 && *height > 0 ? LIBRAW_SUCCESS : LIBRAW_DATA_ERROR;
    } catch (const std::bad_alloc&) { return LIBRAW_UNSUFFICIENT_MEMORY; }
      catch (...) { return LIBRAW_UNSPECIFIED_ERROR; }
}

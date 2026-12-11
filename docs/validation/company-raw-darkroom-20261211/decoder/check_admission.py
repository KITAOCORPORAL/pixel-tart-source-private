"""Read only the three local inputs. A receipt row is keyed by the SHA of the actual input."""
import argparse
import ctypes as c
import hashlib
import json
import os
from pathlib import Path


COMPANY = "6f596bb234ee5de206c66594bc84205349c363fd6a89ae188ff76dab7c5e53b9"
BAYER_A = "73c79fd9fbd73dff89548b611aaedc3c5a7e3412ec190c23881ea8434ff2214c"
BAYER_B = "142d6b48607724aea500ac64929e9df1ac7de0178065f0e09d6030155ff60eb8"
EXPECTED = {COMPANY: ("company-YCC", -2, 0), BAYER_A: ("A-landscape-Bayer", 0, -2), BAYER_B: ("B-portrait-Bayer", 0, -2)}
EXPECTED_RGB48 = "fd0ba3b8304c09374c0229abfde41c3a047e2205ec61cfa994d23546aa2b254f"
PROGRESS = c.CFUNCTYPE(c.c_int, c.c_void_p, c.c_int, c.c_int, c.c_int)


class SourceInfo(c.Structure):
    _fields_ = [("width", c.c_int), ("height", c.c_int), ("timestamp", c.c_int64)]


class Bitmap(c.Structure):
    _fields_ = [("owner", c.c_void_p), ("data", c.c_void_p), ("width", c.c_int), ("height", c.c_int), ("bits", c.c_int), ("count", c.c_int)]


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def check(value, message):
    if not value:
        raise ValueError(message)


def loaded_path(library):
    name = c.create_unicode_buffer(32768)
    get_name = c.windll.kernel32.GetModuleFileNameW
    get_name.argtypes = [c.c_void_p, c.c_wchar_p, c.c_uint]
    check(0 < get_name(library._handle, name, len(name)) < len(name), "Cannot identify loaded DLL")
    return Path(name.value).resolve(strict=True)


def bind(old, side):
    handle = c.c_void_p
    old.libraw_init.argtypes = [c.c_uint]
    old.libraw_init.restype = handle
    old.libraw_open_wfile.argtypes = [handle, c.c_wchar_p]
    old.libraw_unpack.argtypes = [handle]
    old.libraw_dcraw_process.argtypes = [handle]
    old.libraw_close.argtypes = [handle]
    old.libraw_close.restype = None
    old.libraw_version.restype = c.c_char_p
    side.sony_ycc_open.argtypes = [c.c_wchar_p, c.POINTER(handle), c.POINTER(SourceInfo)]
    side.sony_ycc_develop.argtypes = [handle, c.c_int, c.c_int, c.c_int, PROGRESS, c.POINTER(c.c_int), c.POINTER(Bitmap)]
    side.sony_ycc_close.argtypes = [handle]
    side.sony_ycc_close.restype = None
    side.sony_ycc_free_image.argtypes = [handle]
    side.sony_ycc_free_image.restype = None


def inspect_file(old, side, path):
    sha = digest(path)
    role, expected_primary, expected_side = EXPECTED[sha]
    handle = old.libraw_init(0)
    check(handle, "Cannot initialize old LibRaw")
    try:
        primary = old.libraw_open_wfile(handle, str(path))
        unpack = old.libraw_unpack(handle) if primary == 0 else None
        process = old.libraw_dcraw_process(handle) if unpack == 0 else None
    finally:
        old.libraw_close(handle)
    context = c.c_void_p()
    info = SourceInfo()
    side_open = side.sony_ycc_open(str(path), c.byref(context), c.byref(info))
    row = dict(role=role, inputSha256=sha, open=primary, unpack=unpack, dcrawProcess=process,
               dedicatedSidecarOpen=side_open, dedicatedSidecarDevelop=None, releasedContext=False, releasedImage=False)
    if side_open == 0:
        bitmap = Bitmap()
        try:
            stage = c.c_int()
            never_cancel = PROGRESS(lambda *_: 0)
            result = side.sony_ycc_develop(context, 16, 0, 1, never_cancel, c.byref(stage), c.byref(bitmap))
            row.update(dedicatedSidecarDevelop=result, lastStage=stage.value)
            check(result == 0 and bitmap.owner and bitmap.data, "Sidecar development failed")
            samples = (c.c_char * bitmap.count).from_address(bitmap.data)
            row.update(rawRaster=[info.width, info.height], width=bitmap.width, height=bitmap.height, bits=bitmap.bits,
                       bytes=bitmap.count, rgb48Sha256=hashlib.sha256(samples).hexdigest())
        finally:
            side.sony_ycc_close(context)
            row['releasedContext'] = True
            if bitmap.owner:
                side.sony_ycc_free_image(bitmap.owner)
                row['releasedImage'] = True
    else:
        check(not context, "Failed open returned an owner")
    check((primary, side_open) == (expected_primary, expected_side), f"Admission mismatch {role}: {(primary, side_open)}")
    if sha == COMPANY:
        check((row['width'], row['height'], row['bits'], row['bytes'], row['rgb48Sha256']) ==
              (4624, 3080, 16, 85451520, EXPECTED_RGB48), "Company RGB48 identity mismatch")
    else:
        check(unpack == process == 0, f"Frozen Bayer failed in the old library: {role}")
    return sha, row


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ('baseline_dll', 'sidecar', 'company', 'bayer_root', 'output'):
        parser.add_argument(arg, type=Path)
    a = parser.parse_args()
    baseline = a.baseline_dll.resolve(strict=True)
    adapter = a.sidecar.resolve(strict=True)
    with os.add_dll_directory(str(baseline.parent)):
        old, side = c.CDLL(str(baseline)), c.CDLL(str(adapter))
        check(loaded_path(old) == baseline and loaded_path(side) == adapter, "Unexpected library path")
        bind(old, side)
        rows = dict(inspect_file(old, side, p.resolve(strict=True)) for p in
                    [a.bayer_root/'B'/'FRAME.ARW', a.company, a.bayer_root/'A'/'FRAME.ARW'])
        check(rows.keys() == EXPECTED.keys(), "A source SHA is missing or duplicated")
        data = dict(baselineDll=str(baseline), baselineDllSha256=digest(baseline), baselineVersion=old.libraw_version().decode(),
                    sidecarDll=str(adapter), sidecarDllSha256=digest(adapter), samples=[rows[key] for key in EXPECTED])
    a.output.write_text(json.dumps(data, indent=2)+'\n', encoding='utf-8')


if __name__ == '__main__':
    main()

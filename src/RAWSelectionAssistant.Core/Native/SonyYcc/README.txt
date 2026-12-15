Kitao A7 IV Sony YCbCr decoder, Windows x64, version 1

KitaoSonyYcc0222.dll includes LibRaw 0.22.2 (LibRaw LLC, 2008-2025), linked from the unmodified source at https://github.com/LibRaw/LibRaw/tree/b93f6e45c194f5df9b02a43b1af9a54b4f41f33f. This binary and SonyYcc.cpp are distributed under CDDL 1.0. The complete corresponding source accompanies the binary in this directory. The old Sdcb/LibRaw 0.21.1 dependency is distributed separately and has its own notices.

LibRaw-0.22.2-source.zip is the exact upstream archive, including third-party source and notices. SHA-256 b2af6f35822c6e6ae62d9b5a7e26995de0550c37c558dddb4081ec0dafc0fbca. The CDDL terms and upstream copyright notices are included here. File-specific notices and licenses remain in that archive. See THIRD-PARTY.txt for the component credits. The Win32 binary uses the statically linked MSVC runtime, imports only KERNEL32 and WS2_32, and does not include RawSpeed, DNG SDK, GPL demosaic packs, JPEG/ICC plug-ins or OpenMP.

A normal .NET build or publish copies the checked-in x64 binary and these files, including its source, without fetching or compiling third-party code. To rebuild it from this directory, start an x64 Native Tools prompt for Visual Studio 2022 and run rebuild.cmd with a new absolute build directory as its only argument. The binary in this release was built with MSVC 14.44.35207, Windows SDK 10.0.26100.0 and deterministic compiler/linker flags. No local camera files are used by the build.

The x3f_visible_size export enables the upstream USE_X3FTOOLS option (BSD-style notices in THIRD-PARTY.txt). Asset indexing calls this header-only operation for X3F on x64 Windows. It verifies the Foveon identity through LibRaw. Full rendering, color processing and camera JPEG extraction do not use this export.

The optional sony_ycc_visible_size and sony_ycc_thumbnail exports read the pre-rotation visible dimensions and the camera-provided compressed JPEG respectively. These operations do not unpack the sensor raster or alter the existing decode ABI. The JPEG caller releases the returned allocation with sony_ycc_free_image.

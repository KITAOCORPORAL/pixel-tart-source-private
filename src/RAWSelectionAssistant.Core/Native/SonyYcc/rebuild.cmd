@echo off
setlocal
rem Run in an x64 Visual Studio Native Tools prompt with the Windows SDK.
rem A new, empty build directory is created. The shipped library is never overwritten.
if "%~1"=="" (echo Usage: rebuild.cmd NEW_BUILD_DIRECTORY & exit /b 2)
if exist "%~f1" (echo Build directory already exists. & exit /b 2)
where cl.exe >nul || exit /b 2
where nmake.exe >nul || exit /b 2
where tar.exe >nul || exit /b 2
mkdir "%~f1" || exit /b 1
tar.exe -xf "%~dp0LibRaw-0.22.2-source.zip" -C "%~f1" || exit /b 1
pushd "%~f1\LibRaw-b93f6e45c194f5df9b02a43b1af9a54b4f41f33f" || exit /b 1
copy /y "%~dp0SonyYcc.cpp" SonyYcc.cpp >nul || exit /b 1
nmake /nologo /f Makefile.msvc "COPT=/EHsc /O2 /MT /I. /DWIN32 /DUSE_X3FTOOLS /W0 /nologo /Brepro" lib\libraw_static.lib || exit /b 1
cl /nologo /std:c++17 /EHsc /O2 /MT /W4 /Brepro /DLIBRAW_NODLL /I. /LD SonyYcc.cpp lib\libraw_static.lib ws2_32.lib /link /Brepro /INCREMENTAL:NO /OUT:KitaoSonyYcc0222.dll || exit /b 1
copy /y KitaoSonyYcc0222.dll "%~f1\KitaoSonyYcc0222.dll" >nul || exit /b 1
popd
endlocal

@echo off
setlocal EnableExtensions

rem  build.bat                 install the mount source into your Steam copy of s&box
rem  build.bat "D:\path\sbox"  same, with the s&box folder given
rem  build.bat test            run the data file reader tests (needs the .NET 10 SDK or newer)
rem  build.bat compile         compile against an s&box engine source checkout (FACEPUNCH_ENGINE)

set "ROOT=%~dp0"
set "SRC=%ROOT%va11halla"

if /i "%~1"=="test" goto :test
if /i "%~1"=="compile" goto :compile

set "SBOX=%~1"
if not defined SBOX set "SBOX=%SBOX_DIR%"
if not defined SBOX call :findsbox
if not defined SBOX goto :notfound
if not exist "%SBOX%\" goto :notfound

set "DEST=%SBOX%\mounts\va11halla"
echo Installing to "%DEST%"

rem Clear old source so removed files don't linger. A compiled shader already there is kept.
if exist "%DEST%\Code\" rmdir /s /q "%DEST%\Code"
xcopy "%SRC%" "%DEST%\" /e /i /y /q >nul
if errorlevel 1 goto :copyfailed

if exist "%DEST%\Assets\shaders\va11halla_cutout.shader_c" goto :done
echo.
echo NOTE: the cutout shader is not compiled yet, so props may look pink or invisible.
echo Open va11halla\.sbproj in the s&box editor once, then run build.bat again.

:done
echo Done. Restart s^&box.
exit /b 0

:test
dotnet run --project "%ROOT%tests\Tests.csproj"
exit /b %errorlevel%

:compile
if not defined FACEPUNCH_ENGINE goto :noengine
pushd "%FACEPUNCH_ENGINE%\..\"
if errorlevel 1 goto :noengine
dotnet run --project .\engine\Tools\SboxBuild\SboxBuild.csproj -- build-mount --project "%SRC%\.sbproj"
set "RESULT=%errorlevel%"
popd
exit /b %RESULT%

:findsbox
set "STEAM="
for /f "tokens=2,*" %%A in ('reg query "HKCU\Software\Valve\Steam" /v SteamPath 2^>nul') do set "STEAM=%%B"
if not defined STEAM set "STEAM=%ProgramFiles(x86)%\Steam"
set "STEAM=%STEAM:/=\%"
if exist "%STEAM%\steamapps\common\sbox\" set "SBOX=%STEAM%\steamapps\common\sbox"
if defined SBOX exit /b 0
if not exist "%STEAM%\steamapps\libraryfolders.vdf" exit /b 0
rem Other Steam libraries are listed as:  "path"  "D:\\SteamLibrary"
for /f usebackq^ tokens^=2^,4^ delims^=^" %%A in ("%STEAM%\steamapps\libraryfolders.vdf") do (
	if /i "%%A"=="path" if exist "%%B\steamapps\common\sbox\" set "SBOX=%%B\steamapps\common\sbox"
)
exit /b 0

:notfound
echo Could not find s^&box. Run:  build.bat "X:\SteamLibrary\steamapps\common\sbox"
exit /b 1

:copyfailed
echo Copy failed. Close s^&box and check you can write to the folder.
exit /b 1

:noengine
echo Set FACEPUNCH_ENGINE to the "game" folder of a built sbox-public checkout.
exit /b 1

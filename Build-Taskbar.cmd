@echo off
setlocal
cd /d "%~dp0"
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
set "VSROOT="
rem Reuse an already initialized x64 Developer Command Prompt.
if /I "%VSCMD_ARG_TGT_ARCH%"=="x64" (
  where cl.exe >nul 2>nul
  if not errorlevel 1 goto toolchain_ready
)
rem Include Visual Studio Preview and verify actual compiler files, not only component metadata.
if exist "%VSWHERE%" (
  for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -prerelease -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do call :find_vs "%%i"
  if not defined VSROOT for /f "usebackq delims=" %%i in (`"%VSWHERE%" -all -prerelease -products * -property installationPath`) do call :find_vs "%%i"
)
rem Recover when the installer has incomplete metadata for an otherwise usable local installation.
if not defined VSROOT for /d %%v in ("%ProgramFiles%\Microsoft Visual Studio\*") do (
  for /d %%i in ("%%~fv\*") do call :find_vs "%%~fi"
)
if not defined VSROOT for /d %%v in ("%ProgramFiles(x86)%\Microsoft Visual Studio\*") do (
  for /d %%i in ("%%~fv\*") do call :find_vs "%%~fi"
)
if not defined VSROOT (
  echo No installed MSVC x64 compiler was found.
  echo Open Visual Studio Installer - Modify - Desktop development with C++.
  echo Alternatively, use the Windows build artifact under the repository's Actions tab.
  if /I not "%~1"=="--ci" pause
  exit /b 1
)
echo Using Visual Studio: %VSROOT%
call "%VSROOT%\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64
if errorlevel 1 exit /b 1
:toolchain_ready
cd /d "%~dp0"
where cl.exe >nul 2>nul
if errorlevel 1 (
  echo The Visual Studio environment did not start the C++ compiler.
  if /I not "%~1"=="--ci" pause
  exit /b 1
)
if not exist "%WindowsSdkDir%Include\%WindowsSDKVersion%cppwinrt\winrt\Windows.UI.Xaml.h" (
  echo The Windows SDK C++/WinRT headers are missing.
  if /I not "%~1"=="--ci" pause
  exit /b 1
)
if not exist "native\build" mkdir "native\build"
pushd "native\build"
cl /nologo /std:c++17 /EHsc /O2 /MT /DUNICODE /D_UNICODE /I"%WindowsSdkDir%Include\%WindowsSDKVersion%cppwinrt" /LD ..\TaskbarTap.cpp /Fe:..\..\TaskbarTap.dll /link windowsapp.lib ole32.lib runtimeobject.lib
if errorlevel 1 goto failed
cl /nologo /std:c++17 /EHsc /O2 /MT /DUNICODE /D_UNICODE ..\TaskbarControl.cpp /Fe:..\..\TaskbarControl.exe /link user32.lib ole32.lib
if errorlevel 1 goto failed
popd
echo Built native TaskbarControl.exe and TaskbarTap.dll.
echo Enable manually from the Island menu, or run TaskbarControl.exe enable.
if /I not "%~1"=="--ci" pause
exit /b 0
:failed
popd
echo Build failed. If the DLL is already loaded in Explorer, restore the style and restart Explorer before rebuilding.
if /I not "%~1"=="--ci" pause
exit /b 1

:find_vs
if defined VSROOT exit /b 0
if not exist "%~1\Common7\Tools\VsDevCmd.bat" exit /b 0
for /d %%t in ("%~1\VC\Tools\MSVC\*") do (
  if exist "%%~ft\bin\Hostx64\x64\cl.exe" set "VSROOT=%~1"
)
exit /b 0

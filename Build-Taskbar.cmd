@echo off
setlocal
cd /d "%~dp0"
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" (
  echo Visual Studio Installer was not found. Install the Desktop development with C++ workload.
  if /I not "%~1"=="--ci" pause
  exit /b 1
)
set "VSROOT="
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSROOT=%%i"
if not defined VSROOT (
  echo No Visual Studio C++ x64 toolchain found.
  if /I not "%~1"=="--ci" pause
  exit /b 1
)
call "%VSROOT%\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64
if errorlevel 1 exit /b 1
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

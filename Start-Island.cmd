@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Microsoft .NET Framework compiler was not found.
  pause
  exit /b 1
)
"%CSC%" /nologo /utf8output /codepage:65001 /target:winexe /optimize+ /out:VioletIsland.exe /win32icon:Island.ico /resource:Island.ico,Island.ico /resource:TaskbarStyle.yaml,TaskbarStyle.yaml /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll Island.cs
if errorlevel 1 (
  echo Build failed. Close the previous Island instance before starting a new build.
  pause
  exit /b 1
)
start "" "%~dp0VioletIsland.exe"

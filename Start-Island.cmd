@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if not exist "%CSC%" (
  echo Microsoft .NET Framework compiler was not found.
  pause
  exit /b 1
)
if not exist dist mkdir dist
echo internal static class BuildInfo { internal const long RunNumber = 0L; internal const string Commit = ""; } > dist\BuildInfo.cs
"%CSC%" /nologo /utf8output /codepage:65001 /platform:x64 /main:Program /target:winexe /optimize+ /out:upyay.exe /win32icon:Island.ico /resource:Island.ico,Island.ico /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll" /r:"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" QuickPanels.cs Translator.cs Island.cs Settings.cs Animation.cs PillUI.cs DockModules.cs NativeTaskbarStyle.cs UpdateFeed.cs dist\BuildInfo.cs GlassEffect.cs VioletOS\VioletOS.cs
if errorlevel 1 (
  echo Build failed. Close the previous Island instance before starting a new build.
  pause
  exit /b 1
)
start "" "%~dp0upyay.exe"

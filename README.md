# upyay

A lightweight Windows 11 x64 customization application using native C# / WinForms.
One executable, with no external runtime downloads, telemetry or administrator permissions.

## Download

Open [GitHub Actions](https://github.com/0wertyx/upyay/actions), select a successful **upyay Windows build**, and download the **upyay-windows-x64** artifact. Extract the archive and run `upyay.exe`.

## Features

- The top island reveals when the pointer reaches its configured top-screen position. Click to expand CPU/RAM meters and multimedia controls.
- Right-click the panel or tray icon to open its menu.
- Choose **Workspace** to open VioletOS shortcuts, search, system controls and the window tiler. Closing the workspace leaves upyay running in the tray.
- Choose **Taskbar & appearance** to toggle automatic hiding of the real Windows taskbar and open Windows personalization settings for its alignment, icons, color and transparency.
- In the same dialog, customize the upyay top panel's position, opacity, corner radius, background, border and automatic hiding. Save applies these settings and stores them in `%LOCALAPPDATA%\upyay\appearance.txt`.
- **Reset panel** restores panel defaults after Save & apply. Windows taskbar changes stay under Windows control and can be reverted via the same toggle or Settings.
- Exit via the tray menu.

## Build locally

Run `Start-Island.cmd` to compile the entire application with the Windows x64 .NET Framework compiler.
The GitHub workflow builds the same executable and runs the existing tiling geometry self-test.

The historical experimental native module is not loaded, compiled, or shipped by the unified app. It is not required for supported customization. Windows taskbar color, transparency and alignment use the native Settings pages; upyay does not override the system taskbar's XAML styling. Visual and performance testing on the target Windows build remains necessary.

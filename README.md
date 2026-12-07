# Island

A compact monochrome desktop island for Windows. Native C# / WinForms; no Electron, web runtime, telemetry, or administrator permissions.

- Slides completely above the primary screen when idle; move the pointer to the top-center edge to reveal it.
- Click to smoothly expand CPU and memory meters plus volume, mute, previous/next track and play/pause controls. Standard Windows multimedia keys work with compatible players.
- Right-click for the custom monochrome menu, with options to disable auto-hide, toggle always-on-top, and exit.
- The outline crescent is also the executable and system tray icon.
- Automatic hiding in fullscreen apps is best-effort. Left-click the tray icon to reveal the island manually.

## Experimental native taskbar (Windows 11 x64)

The autonomous taskbar engine uses Microsoft's XAML Diagnostics API with a dedicated, fixed-COM-class module loaded only into the current user's verified Windows Explorer shell. It requires no Windhawk, overlay dock, Explorer binary changes, registry persistence, or elevated launch. This is an experimental debugging API, not a documented Windows taskbar theming contract. The specific 26H2 build 26300.10075 has not been tested here.

- Install the **Desktop development with C++** Visual Studio workload and a Windows SDK containing C++/WinRT headers, if not already installed.
- Run `Build-Taskbar.cmd` once. It produces `TaskbarTap.dll` and `TaskbarControl.exe`.
- Save your work. Run `TaskbarControl.exe enable` from PowerShell (with `.` prefix for a local executable), or use **Enable native taskbar** in the Island menu. Nothing is applied on startup.
- The first style changes the actual taskbar's background, border, rounded corners, app-button corners, and running indicator where supported. It keeps Start, system tray, pinned applications, thumbnails, and window grouping.
- Use `TaskbarControl.exe status` to inspect connection and apply state.
- Use `TaskbarControl.exe disable` (or **Restore native taskbar**) to restore saved properties. The diagnostic session itself can remain resident until Explorer exits; the style is not persistent across Explorer restarts. If restoration cannot be confirmed, manually restart Explorer from Task Manager after saving your work. Do not repeat a failed connection in a loop. Close or disable other XAML diagnostic tools first.

No arbitrary process target, remote code download, generic DLL path argument, or privilege change is supported. Only the real Explorer taskbar is a target. The first connection and compatibility with the target Windows build need to be verified on Windows.

Microsoft API: [InitializeXamlDiagnosticsEx](https://learn.microsoft.com/windows/win32/api/xamlom/nf-xamlom-initializexamldiagnosticsex).

## GitHub Actions build

The standalone Island GUI is compiled by the **Windows Island build** workflow on pushes to main. Open the repository's Actions tab, choose the workflow and a successful run, then download the `upyay-island-windows-x64` artifact. Extract it and start `VioletIsland.exe` directly; no Visual Studio compiler is needed on the target machine. The experimental Explorer module is not part of this artifact.

## Run

Download or clone the repo, then open `Start-Island.cmd` to compile and run using Windows' built-in .NET Framework compiler. Close the previous Island instance before rebuilding. No admin permissions are needed.

The prototype targets Windows 10/11 on the primary display. Actual memory usage and behavior need verification on the target PC.

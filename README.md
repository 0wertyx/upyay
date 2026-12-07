# Island

A compact monochrome desktop island for Windows. Native C# / WinForms; no Electron, web runtime, telemetry, or administrator permissions.

- Slides completely above the primary screen when idle; move the pointer to the top-center edge to reveal it.
- Click to smoothly expand CPU and memory meters plus volume, mute, previous/next track and play/pause controls. Standard Windows multimedia keys work with compatible players.
- Right-click for the custom monochrome menu, with options to disable auto-hide, toggle always-on-top, and exit.
- The outline crescent is also the executable and system tray icon.
- Automatic hiding in fullscreen apps is best-effort. Left-click the tray icon to reveal the island manually.

## Run

Download or clone the repo, then open `Start-Island.cmd` to compile and run using Windows' built-in .NET Framework compiler. Close the previous Island instance before rebuilding. No admin permissions are needed.

The prototype targets Windows 10/11 on the primary display. Actual memory usage and behavior need verification on the target PC.

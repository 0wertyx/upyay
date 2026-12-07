# Island

A small monochrome desktop island for Windows. Built with native WinForms and C#; no Electron, web runtime, telemetry, or administrator permissions.

- Clock, date, memory usage and battery status.
- Click to expand CPU and memory meters.
- Right-click or use the notification-area menu to hide, toggle always-on-top or exit.
- Best-effort automatic hiding in fullscreen apps.

## Run

Extract the project and double-click `Start-Island.cmd`. It uses the Windows .NET Framework compiler to build the executable on first run. To rebuild after editing, exit Island and delete the generated `VioletIsland.exe`.

The prototype targets Windows 10/11 and the primary monitor. Actual memory usage and Windows runtime behavior must be verified on the target PC.

# VioletOS · Preview 0.1

A standalone x64 Windows workspace prototype, not an operating system or Explorer replacement.
The installed Windows shell, services, kernel, drivers and security settings are unchanged.

## Start
Run the unified upyay.exe, right-click the top panel or tray icon, and select Workspace.

- Home / Focus / Play / System: four shortcut layouts, not independent Windows virtual desktops.
- Ctrl+1..4: change shortcut workspace.
- Ctrl+K: search the built-in shortcuts.
- Alt+S: open the system controls page (native Windows settings links).
- Alt+T: select one to four open application windows and tile them in the current monitor's working area; the preview minimizes afterward.
- Hover over the top island for an animated expansion with RAM and CPU status.
- Exit or Esc (from Home with island closed): close the preview normally.
- All metrics are live, sampled every second. Actual memory usage must be measured on Windows.

The system links open Windows settings. They do not disable services, remove packages, or modify the registry.
No Explorer injection, shell replacement, Windows image modification or separate taskbar overlay.
Tiling can rearrange selected application windows but some apps may reject a requested size or position.

# Island

A compact monochrome desktop island for Windows. Native C# / WinForms; no Electron, web runtime, telemetry, or administrator permissions.

- Slides completely above the primary screen when idle; move the pointer to the top-center edge to reveal it.
- Click to smoothly expand CPU and memory meters plus volume, mute, previous/next track and play/pause controls. Standard Windows multimedia keys work with compatible players.
- Right-click for the custom monochrome menu, with options to disable auto-hide, toggle always-on-top, and exit.
- The outline crescent is also the executable and system tray icon.
- Automatic hiding in fullscreen apps is best-effort. Left-click the tray icon to reveal the island manually.

## Native Windows 11 taskbar — Obsidian

Island includes an original monochrome theme for the actual Windows taskbar, not a separate imitation. The theme is declarative XAML styling, interpreted by the existing [Windows 11 Taskbar Styler](https://windhawk.net/mods/windows-11-taskbar-styler) mod for Windhawk. Island itself does not inject code, change Explorer binaries, install Windhawk, or alter system taskbar settings.

1. Install or open Windhawk and install **Windows 11 Taskbar Styler**.
2. Back up the mod's existing settings if you already use a theme.
3. Right-click Island and select **Copy taskbar theme**, or copy the entire content of `TaskbarStyle.yaml`.
4. Open the mod's **Settings > Textual mode**, replace the existing theme text, and save.
5. Disable the Taskbar Styler mod to return to the original Windows appearance. If you previously enabled automatic taskbar hiding, turn that off in Windows settings to keep the native bar visible.

The theme preserves native pinned apps, window grouping, thumbnails, the Start button, system tray, notifications and taskbar menus. The previous standalone dock has been removed. Taskbar selectors can differ between Windows builds; test the result and disable the theme if there is a layout issue.

Selector and format documentation: [Windows 11 taskbar styling guide](https://github.com/ramensoftware/windows-11-taskbar-styling-guide).

## Run

Download or clone the repo, then open `Start-Island.cmd` to compile and run using Windows' built-in .NET Framework compiler. Close the previous Island instance before rebuilding. No admin permissions are needed.

The prototype targets Windows 10/11 on the primary display. Actual memory usage and behavior need verification on the target PC.

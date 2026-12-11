# upyay

A lightweight Windows 11 x64 customization application using native C# / WinForms.
One executable, with no external runtime downloads or telemetry. The app normally runs at standard privileges. An optional UAC helper can request administrator privileges only to change native taskbar auto-hide.

## Download

Open [GitHub Actions](https://github.com/0wertyx/upyay/actions), select a successful **upyay Windows build**, and download the **upyay-windows-x64** artifact. Extract the archive and run `upyay.exe`.

## Features

- The top island reveals when the pointer reaches its configured top-screen position. Click to expand CPU/RAM meters and multimedia controls.
- Left-click the tray icon or the crescent on the top panel for the custom **Control center**. Right-click for the rounded pill menu.
- Choose **Workspace** to open VioletOS shortcuts, search, system controls and the window tiler. Closing the workspace leaves upyay running in the tray.
- Control center contains **Layout & icons** and **Color & glass** for the custom upyay dock itself. Set the dock edge, alignment, app icon size, indicators and floating appearance without opening Windows Settings. The optional native taskbar auto-hide toggle is separate; an explicit UAC button is available if the normal setting is rejected.
- In the same dialog, customize the upyay top panel's position, opacity, corner radius, background, border and automatic hiding. Save applies these settings and stores them in `%LOCALAPPDATA%\upyay\appearance.txt`.
- **Reset panel** restores panel defaults after Save & apply. Windows taskbar changes stay under Windows control and can be reverted via the same toggle or Settings.
- Exit via the tray menu.

## Floating modules

Open Control center → Floating modules → Modules: ON. Seven optional movable pills appear along the selected display edge: Start, running apps, volume, network status, battery, time and translator. Drag any pill by holding the left mouse button. On release it smoothly slides into a top or bottom row, with automatic spacing from the island and other pills. The distance-aware motion lasts 280–680 ms and all active dock animations share one refresh-aware scheduler. The dock settings offer top/bottom and left/center/right arrangement relative to full monitor bounds, independent of the Windows work area. If the native taskbar is visible, the two bars can occupy the same edge; choose the opposite edge or auto-hide the native bar. Drop it near the visible top island to merge it into the single extended silhouette. Drag an attached pill back out to detach it. Right-click a module to change its width, background, border, opacity, and corner radius, reset or detach it. Attached modules share the island theme for a seamless silhouette. Layout, enabled state, icon settings and separate dock theme persist in the local upyay modules.txt configuration. Application icons are cached high-resolution bitmaps when available; the system pictograms use Windows vector glyph outlines. The app list shows up to six running application groups and an overflow menu; it is not the Windows pinned-app list. The network indicator reports available network connectivity, not an internet reachability test. Native Windows taskbar and tray remain available; use the existing Windows taskbar auto-hide toggle independently.

## Online translator

Open the translator pill, tray menu → Translator, or press Ctrl+Alt+T after copying text to paste it into the editor. The translator uses the online MyMemory API only; no Ollama or local model is required. Type or paste text, choose source/target languages and click Translate. Live typing is a separate opt-in mode. Auto source language is a best-effort local guess; select the source explicitly when accuracy matters.

Enable **Live Select** to translate mouse-dragged selections (or double-clicked words) in foreground applications. A small visible ON/Stop badge remains on screen while the editor is hidden. A non-activating popup displays the result above the selection, or below when there is no space. It reads only selected text exposed by Windows UI Automation, never the full document, and excludes password controls. It does not simulate Ctrl+C, inspect the clipboard in the background or save translation history. The feature starts OFF each launch; Stop cancels further requests. Selected text is transmitted to MyMemory when explicitly enabled, so avoid private or sensitive text.

Browser and application compatibility depends on whether a text selection is exposed through accessibility. For unsupported controls, use Ctrl+C then Ctrl+Alt+T and Translate. Long selections are limited to 8000 characters; selection geometry must match the gesture and ranges with interactive controls are rejected. Long popup results can be scrolled; the service's 500-byte per-request limit is handled by splitting the text. Latency and availability depend on internet speed, the provider and its usage limits. Actual selection capture in Discord and Firefox should be verified on the target PC.

### Live Typer

Focus an editable field in another application and press Ctrl+Alt+Y (or open Live Typer from the tray/translator menu). In the small composer above the focused field, select System language or an explicit source language and cycle through Translate, T9 only (offline), and T9 + Translate. T9 uses installed Windows spelling dictionaries for the word at the caret; click a suggestion or press Tab to accept it. It is spelling correction, not a predictive language model. Only translation modes send the draft to the online service after a brief pause. T9-only keeps the draft local. Review the current draft, then press Ctrl+Enter or Insert. The app copies the translated draft and attempts a standard paste only if the original foreground window and accessible editable field still match; otherwise it leaves the text on the clipboard for a manual paste. It never presses Enter or sends a message. Password fields and unidentified targets are not eligible for automatic insertion. No global keyboard hook is installed and only text entered in this composer is translated.

## Glass / Acrylic

The Control center glass switch cycles PILL → Windows → OFF. The default PILL mode uses a half-height capsule radius and attempts Windows Composition host-backdrop visuals clipped to rounded geometry. If the composition backend is unavailable, the exact capsule remains using a premultiplied-alpha tinted fallback. The Windows mode is the previous system Acrylic, with OS-defined corner radius. Foreground content remains separately composited. Actual blur in PILL mode depends on the compositor and system policy; no screen capture is used.

## Animation and menus

The active animation loop targets the current monitor refresh rate (for example 165 Hz → 165 FPS, 6.06 ms per frame) with a high-resolution waitable timer. It sleeps when idle, coalesces queued frames, and falls back to 60 Hz if a driver does not report a valid refresh rate. Actual displayed FPS depends on Windows composition and hardware. The panel, context menu, control center and workspace animation share the refresh-aware scheduler. Controls, color swatches, window selection and notifications use the custom pill appearance. The dock configuration never opens native personalization pages.

## Build locally

Run `Start-Island.cmd` to compile the entire application with the Windows x64 .NET Framework compiler.
The GitHub workflow builds the same executable and runs tiling geometry and refresh-cadence self-tests.

The historical experimental native module is not loaded, compiled, or shipped by the unified app. It is not required for supported customization. upyay styles its own dock instead of overriding the native Windows taskbar's XAML. Native taskbar auto-hide is the only direct shell setting exposed here; the optional UAC helper does not elevate the main app. Visual and performance testing on the target Windows build remains necessary.


## Quick panels
Click Start for searchable Start-menu shortcuts, Network for nearby Wi-Fi and saved-profile connections, Sound for default output volume and session mixer, Clock for calendar/date notes and an in-app timer, and Translator for translation settings and Live Typer. Notes are saved under LocalAppData/upyay/notes. Timers run while upyay is open. The Wi-Fi list depends on Windows WLAN access (including location permission where required); new protected networks need an existing Windows profile. Admin PowerShell is started only via an explicit button and Windows UAC. The clock readout in the island is replaced by the launcher when an attached clock is present. Custom sliders and thin scroll controls replace the previous numeric stepper and translation scrollbars.

Temporary dock and context flyouts attach to the nearest side of the clicked pill and dismiss via repeated module click, outside activation or Escape. For stable presentation, interactive flyouts and dialogs use one buffered HWND with a consistent tinted surface; no DWM-extended acrylic behind WinForms child controls and no separate backdrop HWND. They use a shared active-only refresh-aware animation scheduler for entrance, dismissal, hover, press, selection, slider values and mixer expansion. Dock icons have smooth hover feedback. The main dock keeps native optical glass, with redundant backdrop position changes suppressed.

## Native taskbar style (experimental)

The duplicate split dock has been removed. Right-click the tray icon or top island and select **Native taskbar style (experimental)** to try rounding and clipping the actual Windows taskbar into its detected control groups. This retains native app buttons, order, notifications, and system tray; it does not recreate them. Turn off Windows taskbar auto-hide first. If the taskbar accessibility controls cannot be identified safely, the mode turns off without applying a new shape. Native icon size and spacing remain controlled by Windows. The mode requests Desktop Acrylic via the supported DWM backdrop attribute when its previous value can be read and restored, and adds a click-through, edge-only optical reflection. Actual material visibility depends on the Explorer build; no iOS refraction or screenshot-based blur is used. The mode is session-only and restores the original region on disable or normal exit, with recovery of matching regions on next startup after a crash. To restore manually, exit upyay and start it with --restore-native-taskbar. No Explorer injection, privileged process, or shell replacement is used. The result depends on the Windows build and must be visually tested on a real desktop.

## Update notifications

CI builds embed the GitHub workflow run number. upyay checks public metadata for successful main-branch push builds every 15 minutes (first check shortly after launch), without a GitHub token. A new valid artifact appears in an animated top-edge update panel; **Download from GitHub** opens the official artifact download in your browser. GitHub requires sign-in for Actions artifact downloads. Review the build and replace the executable manually after closing upyay. No unsigned update is silently executed or installed. Use **Check for updates** in Quick Actions for a manual check.

Top-panel reveal now contracts its real window and glass geometry towards its own center while easing into the top edge (330 ms reveal, 280 ms dismissal). The same coordinate transform is used for painting and click targets. Native taskbar capsules use the identical optical highlight renderer and top-panel rim color; the underlying system material remains controlled by Explorer.

# upyay

A lightweight Windows 11 x64 customization application using native C# / WinForms.
One executable, with no external runtime downloads, telemetry or administrator permissions.

## Download

Open [GitHub Actions](https://github.com/0wertyx/upyay/actions), select a successful **upyay Windows build**, and download the **upyay-windows-x64** artifact. Extract the archive and run `upyay.exe`.

## Features

- The top island reveals when the pointer reaches its configured top-screen position. Click to expand CPU/RAM meters and multimedia controls.
- Left-click the tray icon or the crescent on the top panel for the custom **Control center**. Right-click for the rounded pill menu.
- Choose **Workspace** to open VioletOS shortcuts, search, system controls and the window tiler. Closing the workspace leaves upyay running in the tray.
- Choose **Control center** to toggle automatic hiding of the real Windows taskbar and open Windows personalization settings for its alignment, icons, color and transparency.
- In the same dialog, customize the upyay top panel's position, opacity, corner radius, background, border and automatic hiding. Save applies these settings and stores them in `%LOCALAPPDATA%\upyay\appearance.txt`.
- **Reset panel** restores panel defaults after Save & apply. Windows taskbar changes stay under Windows control and can be reverted via the same toggle or Settings.
- Exit via the tray menu.

## Floating modules

Open Control center → Floating modules → Modules: ON. Six optional movable pills appear just above the native taskbar: Start, running apps, volume, network status, battery, and time. Drag any pill by holding the left mouse button. On release it smoothly slides into a top or bottom row, with automatic spacing from the island and other pills. The distance-aware motion lasts 280–680 ms and all active dock animations share one refresh-aware scheduler. The Floating modules dialog also offers Dock at top / Dock at bottom. Drop it near the visible top island to merge it into the single extended silhouette. Drag an attached pill back out to detach it. Right-click a module to change its width, background, border, opacity, and corner radius, reset or detach it. Attached modules share the island theme for a seamless silhouette. Layout and enabled state persist in the local upyay modules.txt configuration. Application icons are cached high-resolution bitmaps when available; the system pictograms use antialiased vector strokes. The app list shows up to six running application groups and an overflow menu; it is not the Windows pinned-app list. The network indicator reports available network connectivity, not an internet reachability test. Native Windows taskbar and tray remain available; use the existing Windows taskbar auto-hide toggle independently.

## Glass / Acrylic

The Control center includes a Glass / Acrylic switch for the island and floating dock modules. upyay requests Windows 11 Desktop Acrylic through Desktop Window Manager, using separate rounded background windows for the header and central expansion; interactive content is rendered as independent premultiplied-alpha pixels, so the backdrop never fills the unused sides of the expanded island. Native corner radius is controlled by Windows. If the native API is unsupported, the fallback is a shaped translucent tint with independent opaque foreground content, not blur. Windows transparency/accessibility settings decide the final appearance; no desktop screenshots or background sampling are used. Disable Glass to restore custom opaque colors and normal opacity controls.

## Animation and menus

The active animation loop targets the current monitor refresh rate (for example 165 Hz → 165 FPS, 6.06 ms per frame) with a high-resolution waitable timer. It sleeps when idle, coalesces queued frames, and falls back to 60 Hz if a driver does not report a valid refresh rate. Actual displayed FPS depends on Windows composition and hardware. The panel, context menu, control center and workspace animation share the refresh-aware scheduler. Controls, color swatches, window selection and notifications use the custom pill appearance; Windows settings links still open the native system pages.

## Build locally

Run `Start-Island.cmd` to compile the entire application with the Windows x64 .NET Framework compiler.
The GitHub workflow builds the same executable and runs tiling geometry and refresh-cadence self-tests.

The historical experimental native module is not loaded, compiled, or shipped by the unified app. It is not required for supported customization. Windows taskbar color, transparency and alignment use the native Settings pages; upyay does not override the system taskbar's XAML styling. Visual and performance testing on the target Windows build remains necessary.

# MiniWin 0.23.0 — Control panel

Tiling windows for Windows 10/11, inspired by Omarchy (Hyprland). This release turns the three-line button into a control panel that lets you live without the Windows taskbar.

![MiniWin](images/desktop.jpg)

## Download

**[MiniWin-Setup-0.23.0.exe](../../releases/download/v0.23.0/MiniWin-Setup-0.23.0.exe)**: installer, Windows 10/11 x64. Per-user, no administrator rights needed.

SHA-256: `cd4afc5c0b1fa3e2ca7d014547dd17197a5be8f3577dd6e4488825b07c00587b`

**[MiniWin.exe](../../releases/download/v0.23.0/MiniWin.exe)**: portable, about 360 KB, nothing to install.

SHA-256: `c408ffd197ed03ead77bd7284c7c20bf27e4853bfefc495009bc51c34d57393c`

> The files aren't code-signed yet, so Windows SmartScreen may say "Unknown publisher". Compare the SHA-256 before running them (`certutil -hashfile <file> SHA256`).

## What's new

- **A control panel in one button.** Click the three-line button and a panel opens attached to it: workspaces, your pinned apps, the tray icons, and one quiet row of icons for everything else.
- **Pinned apps, like a dock.** On first run it picks File Explorer, your default browser and your most-used taskbar apps. Right-click an app in the grid to pin it, drag to reorder, right-click to unpin. Open apps get a dot; a click goes to their window.
- **All apps (`Win + Space`).** Every app in a grid with search: most used first, then grouped by category, with Windows tools last.
- **Tray icons.** The small apps next to the Windows clock are one click away in the panel, with the same left and right click as in the tray.
- **Controls inside the panel:** volume and microphone (mouse wheel over the icon), audio output and per-app volume, resolution and refresh rate, Wi-Fi and network details, Bluetooth with nearby devices, keyboard layout, focus timer, to-dos with date and alarm, notes with a real editor, a month calendar (click a day to add a to-do), now playing, weather.
- **Battery panel on laptops** (size, health, last 24 hours, screen-on time, last sleep, power profiles) and **a short hardware summary on desktops** (CPU, GPU, memory, disks).
- **One power button** for Lock, Sleep, Restart and Shut down.
- **Glass themes with real background blur:** Liquid (default), Pearl and Frosted, plus Dark and Automatic. Finer typography and a cleaner panel (button backgrounds only on hover).
- **One-click updates.** Once a day it checks GitHub and tells you when there is a new version. One click downloads the installer, checks its SHA-256, installs it and reopens MiniWin, keeping your settings. Nothing is downloaded until you click (`"CheckUpdates": false` turns it off).
- **Zero space between windows**, and "Start with Windows" always opens the newest copy.
- **Security:** Windows DLLs load only from System32. See [docs/SECURITY-AUDIT-0.23.0.md](SECURITY-AUDIT-0.23.0.md).

Full list in the [changelog](CHANGELOG.md). To update, just run the new installer; your settings are kept.

## Support

MiniWin is free. Donations: **BTC** `bc1qnkpm79xsymwn0w6gyq7hthrhd247r9pcysqs2w` · **ETH** `0xaaee7cd8a131bca4372ef14823a9dfe12f2108e3`

<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/logo-dark.svg">
  <img src="docs/images/logo-light.svg" alt="MiniWin" width="420">
</picture>

**Tiling windows for Windows 10/11, inspired by Omarchy (Hyprland).**
Your windows split the desktop automatically: no overlap, same gaps everywhere, and all of it driven by the left hand.

<a href="https://github.com/ElChefZ/MiniWin/releases/download/v0.23.0/MiniWin-Setup-0.23.0.exe"><img src="https://img.shields.io/badge/%E2%AC%87%20Download%20for%20Windows-MiniWin%200.23.0-2ea44f?style=for-the-badge&logo=windows11&logoColor=white" alt="Download MiniWin 0.23.0 for Windows" height="40"></a>

<sub>Free · Windows 10 and 11 · under 1 MB · click the green button, then open the downloaded file</sub>

<a href="../../releases">All versions</a> ·
<a href="#support-the-project">Support the project</a> ·
<a href="README.pt-BR.md">Português</a>

![MiniWin on Windows 11: one big window and two smaller ones, with the three-line shortcut button in the top-left corner](docs/images/desktop.jpg)

<p align="center"><img src="docs/images/panel.png" alt="The MiniWin control panel: workspaces, pinned apps, date, weather, time and a row of quiet icons" width="660"></p>

</div>

---

## Contents
- [Highlights](#highlights)
- [Install](#install)
- [Shortcuts](#shortcuts)
- [Languages](#languages)
- [Privacy and security](#privacy-and-security)
- [Configuration](#configuration)
- [Windows limitations](#windows-limitations)
- [Build from source](#build-from-source)
- [Documentation](#documentation)
- [Support the project](#support-the-project)
- [License](#license)

## Highlights

- **Dynamic tiling.** Each new window splits the focused one along its longer side, just like Hyprland's `dwindle` layout. Three windows default to one half plus two quarters.
- **Four layouts per workspace.** Dwindle, scrolling, master and floating. `Win + X` cycles through them, and each workspace remembers its own.
- **Fixed layout.** Slots keep their size no matter which app is in them. Switching windows only swaps the two windows involved.
- **Always inside the desktop.** Tiles, floating windows, the scratchpad and the drop-down terminal always fit the work area with the outer gap.
- **Full area (like F11).** By default MiniWin hides the Windows taskbar and uses the whole screen. `Win + Shift + F` toggles it.
- **All apps.** `Win + Space` (or the grid button in the panel) opens every app in a grid with a search box: most used first, then grouped by category. With the taskbar hidden, you don't need the Start menu.
- **A control panel in one button, so you can live without the taskbar.** The three-line button opens a panel attached to it: workspaces, a dock row of pinned apps (drag to reorder; open apps get a dot), the tray icons that usually sit next to the Windows clock, and one row of quiet icons for volume, microphone, display, network, Bluetooth, keyboard, battery or a short hardware summary (CPU, GPU, memory, disks), focus timer, to-dos with alarms, notes and calendar, plus one power button for Lock / Sleep / Restart / Shut down. Like Omarchy's top bar, but hidden until you want it. Liquid, Pearl and Frosted glass themes, plus Dark and Automatic.
- **Workspaces 1–10 per monitor**, a scratchpad, a Quake-style drop-down terminal and window groups (tabs).
- **No gaps.** Windows sit edge to edge, so none of the screen is wasted (`GapsIn` / `GapsOut` in `config.json` if you want space).
- **Gradient border that gets out of the way.** The active window gets Omarchy's `#33ccff → #00ff99` border when you switch windows, and it fades after 10 seconds (`BorderSeconds` in `config.json`, `0` = always on).
- **Apps that refuse to shrink** (for example Chrome's profile picker) show a live thumbnail in their slot instead of covering their neighbours.
- **Drag and drop.** Drop a window in the middle of another to swap them, or near an edge to dock it there. You can also drag the border between two windows to resize the split.
- **Lightweight.** It's a single ~360 KB `.exe` in pure C# and Win32 with no dependencies, it needs no admin rights, and it stays in the system tray.

## Install

1. Click the green **Download** button at the top of this page, or [download `MiniWin-Setup-0.23.0.exe` here](https://github.com/ElChefZ/MiniWin/releases/download/v0.23.0/MiniWin-Setup-0.23.0.exe).
2. Run it and pick your language. You can add a **desktop shortcut** and turn on **Start with Windows**.
   Two optional, unticked boxes can also install my other free apps, [CleanPano](https://github.com/CleanPano/CleanPano) and [CleanWinVista](https://github.com/CleanPano/CleanWinVista): the latest installer is downloaded from their GitHub releases and opens afterwards.
3. MiniWin opens at the end. Next time, start it from the Start menu or the desktop shortcut.

**Requirements:** Windows 10 or 11 (x64). It uses .NET Framework 4.8, which ships with Windows.

- **Per-user install.** Files go to `%LOCALAPPDATA%\Programs\MiniWin`. The installer needs no administrator rights.
- **Uninstall** from *Settings → Apps → Installed apps → MiniWin*. It closes MiniWin first (your windows and the taskbar come back) and asks whether to keep your settings.
- **Portable.** Prefer no install? Download `MiniWin.exe` from the same release and just run it.

- **Quitting or pausing** always brings back every window hidden on other workspaces. If the app ever closes unexpectedly, it restores them the next time it starts.
- **Unsigned executable.** Windows SmartScreen may show "Unknown publisher" because the `.exe` isn't code-signed yet. Check the SHA-256 published with each release (`certutil -hashfile MiniWin.exe SHA256`).

## Shortcuts

The shortcuts are built for the left hand: thumb on the Windows key, fingers on Tab, Q W A S D, Z X C, F G T and 1–5.
The **three-line button** in the top-left corner of the screen shows this list under its control panel. Click it to open, click anywhere else to close, and drag it to move it.

| Shortcut | Action |
|---|---|
| Win + Tab | Swap: the focused small window trades places with the big one (Shift reverses) |
| Win + Space | All apps: grid with search; Enter opens, right-click pins to the panel |
| Win + W A S D | Focus the window above / left / below / right |
| Win + Shift + W A S D | Move the window in that direction |
| Win + Ctrl + W A S D | Resize (A/D width, W/S height) |
| Win + Q | Close window |
| Win + F | Full screen |
| Win + Shift + F | Full area on/off (like F11) |
| Win + T | Float / tile the window |
| Win + Z | Flip the split |
| Win + X | Next layout (dwindle → scrolling → master → floating) |
| Win + G | Group into tabs |
| Win + 1…5 | Go to workspace |
| Win + Shift + 1…5 | Send window to workspace |
| Win + C | Scratchpad |
| Win + ' | Drop-down terminal (key left of 1) |
| Win + drag / right-drag | Move / resize with the mouse |

Every shortcut can be changed in `Bindings` inside `config.json`. The full list, including the less common shortcuts, is in the [Portuguese README](README.pt-BR.md#atalhos-win--tecla-windows).

## Languages

English, Português (Brasil) and Español. MiniWin follows the Windows language by default. You can pick another under **Language** in the menu (right-click the three-line button or the tray icon) or with `"Language": "en" | "pt" | "es" | "auto"` in `config.json`.

## Privacy and security

- **Almost entirely offline.** No telemetry, no accounts, no ads. Two things use the internet. Once a day MiniWin asks api.github.com for the latest release, so it can tell you when there is a new version (nothing about you is sent; turn it off with `"CheckUpdates": false` in `config.json`). Only if you click the update icon does it download the installer from this repository's release, check the SHA-256 GitHub publishes for it, and install it. The other is the optional weather in the panel: it stays off until you click the weather icon. It then uses Windows' own location (or a city you type) and asks open-meteo.com (HTTPS, no key, no account) for that place every 30 minutes, sending only coordinates rounded to two decimals. Click the icon again and type `off` to turn it off. The log keeps only the host name. Everything else in the panel is local: it shows the IP and gateway Windows already has, and asks Windows to switch Wi-Fi or Bluetooth.
- **The keyboard hook is only for shortcuts.** MiniWin uses a Windows low-level keyboard and mouse hook to recognise its shortcuts. No keystroke is recorded, saved or sent anywhere.
- **No admin rights.** It runs with your user's permissions (`asInvoker`) and only writes to `%APPDATA%\MiniWin`.
- **`exec` shortcuts** in `config.json` run whatever command is written there, so only add commands you trust.
- **Launcher history stays local.** `launcher.json` only counts how many times you opened each app from the launcher, to sort the list. What you type is never saved.
- **Wi-Fi is handled by Windows.** The panel's Wi-Fi list asks Windows' own Wi-Fi service to scan, connect and disconnect. A password you type for a new network goes straight to Windows, which stores it as it always does; MiniWin keeps no copy.
- **Small local log.** `log.txt` keeps only errors and process names (never window titles or keys) and is capped at about 1 MB.
- **Tray icons stay on your PC.** To show the tray icons in the panel, MiniWin listens as a second taskbar tray and passes every message on to the real one; it only keeps each icon and its tooltip in memory (`"TrayIcons": false` turns this off).
- **Security audit.** Every release goes through a pre-release security audit. See [docs/SECURITY-AUDIT-0.23.0.md](docs/SECURITY-AUDIT-0.23.0.md).

## Configuration

`%APPDATA%\MiniWin\config.json` is created on first run. After editing it, choose **Reload config** in the tray menu.
Gaps, border size, colours and how long the border stays (`BorderSeconds`), master ratio, layouts, float rules (regex by process or class), language and every shortcut live there.

## Windows limitations

- **Win + L** and **Ctrl + Alt + Del** can't be captured by any program.
- MiniWin's Win shortcuts replace some of Windows' own (Win + Tab, Win + D, Win + S, Win + Space…). Win + E, Win + R and Win + V still belong to Windows. To get the others back, pause MiniWin from the tray.
- Windows of apps running as administrator are only managed if MiniWin also runs as administrator.
- Windows on hidden workspaces disappear from the taskbar and Alt + Tab, just like in Hyprland.
- There are no animations, because Windows can't animate other programs' windows smoothly.

More in [docs/KNOWN-ISSUES.md](docs/KNOWN-ISSUES.md).

## Build from source

You'll need the .NET SDK (`winget install Microsoft.DotNet.SDK.8`). Then double-click **`build.bat`**: it builds `dist\MiniWin.exe` (targeting .NET Framework 4.8) and writes its SHA-256 to `dist\MiniWin.exe.sha256`.

The installer is built with [NSIS](https://nsis.sourceforge.io): `makensis -DVERSION=0.23.0 installer/MiniWin.nsi` → `dist\MiniWin-Setup-0.23.0.exe`.

```powershell
dotnet build MiniWin.csproj -c Release -o dist
```

## Documentation

[Changelog](docs/CHANGELOG.md) · [Known issues](docs/KNOWN-ISSUES.md) · [Architecture](docs/ARCHITECTURE.md) · [Security audit](docs/SECURITY-AUDIT-0.23.0.md)

## Support the project

MiniWin is free. If it keeps your desktop tidy, a donation helps keep development going. Thank you! 💛

| Coin | Network | Address |
|---|---|---|
| **Bitcoin (BTC)** | Bitcoin (Native SegWit) | `bc1qnkpm79xsymwn0w6gyq7hthrhd247r9pcysqs2w` |
| **Ethereum (ETH)** | Ethereum / ERC-20 | `0xaaee7cd8a131bca4372ef14823a9dfe12f2108e3` |

Send each coin only to its own address and network.

By the same developer: **[CleanWinVista](https://github.com/CleanPano/CleanWinVista)**, a macOS-style dock for Windows 11 that pairs well with MiniWin, and **[CleanPano](https://github.com/CleanPano/CleanPano)**, a free PC cleaner and optimizer.

## License

MiniWin is open source under the [MIT License](LICENSE). It's an independent project inspired by [Omarchy](https://omarchy.org) and Hyprland, and isn't affiliated with or endorsed by them.

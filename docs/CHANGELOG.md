# Changelog

## 0.24.0 — 2026-12-10 — Security and stability

- Installer: the optional download of CleanPano / CleanWinVista now requires the SHA-256 that GitHub publishes for the file. Without it, nothing is downloaded (the installer shows the usual "couldn't download" notice and MiniWin installs normally). Only files named exactly `<App>-Setup[-<version>].exe` are accepted.
- The app list scan (launcher and pinned apps) now releases every Windows shell object it uses, so MiniWin no longer slowly accumulates memory while running for days.
- The graphics card memory reading handles PCs without that Windows counter (shows only the GPU load).
- The log file is always kept under 1 MB, even when the old log can't be copied.

## 0.23.0 — 2026-12-07 — Control panel

- **Launcher (`Win + Space`)**: a small box in the middle of the screen opens any app by typing its name, like Omarchy's app launcher. It lists the same apps as the Start menu (desktop programs and Store apps), puts the ones you open most first, and ignores accents. `Enter` opens, `↑` / `↓` choose, `Esc` or a click outside closes. If nothing matches, `Enter` runs what you typed as a command (like `Win + R`).
- **The three-line button is now a small control panel**, organised like Omarchy's top bar but only visible when you open it: clock and date, workspaces 1–5 (click to switch; the active one is underlined, empty ones are dimmed), Lock / Sleep / Restart / Shut down as four icons (the last two ask first), and a mini control centre that uses icons instead of labels: volume and microphone sliders (click the icon to mute), audio output picker, per-app volume, brightness (laptops only), resolution and refresh rate (asks to keep the change and reverts after 12 s), network (Wi-Fi on/off, IP, gateway, networks to connect / disconnect, password box for new WPA/WPA2/WPA3 networks), Bluetooth (on/off and paired devices), power profile, and battery level with time left next to the date. The shortcut list stays below.
- **Weather** (optional, off by default): a small icon with the current temperature next to the date, the same idea as CleanWinVista's weather widget. Click it and type a city; it then asks open-meteo.com every 30 minutes (HTTPS, no key). Besides the optional update check, this is the only part of MiniWin that uses the internet; clear the city to turn it off. `WeatherFahrenheit` in `config.json` switches to °F.
- **More in the panel, taken from CleanWinVista's widgets:** a month calendar (click the clock), now playing with previous / play-pause / next, CPU and memory meters, keyboard layout switcher (shown with two or more layouts), a focus timer (15 / 25 / 45 / 60 min, tells you when it ends even with the panel closed), and quick to-dos and notes kept in `%APPDATA%\MiniWin\notes.json`.
- **All apps**: the launcher (`Win + Space`, or the new grid button in the panel) is now a grid of every app with its icon and a search box, like Omarchy's. Arrows, mouse or wheel to move, Enter or click to open.
- **Battery panel (laptops)**: charge, status and time left / to full, capacity in Wh, health and cycle count, charge or draw in W, a 24-hour history (one bar per hour, with screen-on time), battery used in 24 h, how much the last sleep used, and the three power profiles side by side. History is recorded by MiniWin while it runs, in `%APPDATA%\\MiniWin\\battery.json`.
- **System panel (desktops)**: the same icon shows a short hardware summary: processor (name, cores, load), memory, graphics card (load, video memory; temperature, power and fan on NVIDIA), disks and uptime, plus the power profiles.
- **Tray icons**: the small background apps that live next to the Windows clock now have their own icon in the bottom row; click it to see them. Left-click and right-click go to the app exactly as in the Windows tray. MiniWin listens as a second tray and passes everything on to the real taskbar, which keeps working. Turn off with `"TrayIcons": false`.
- **One-click updates**: once a day MiniWin asks GitHub for the latest release. When there is a newer one, a short notice appears once and a highlighted download icon shows in the panel. Click it and MiniWin downloads the installer from the release (HTTPS, only from this repository), checks the SHA-256 that GitHub publishes for it, closes itself properly, installs silently and opens the new version; your settings and choices (desktop shortcut, start with Windows) are kept. Nothing happens until you click, and if the release has no SHA-256 it just opens the release page. Turn off with `"CheckUpdates": false`.
- **Themes**: three glass themes that blur whatever is behind the panel, **Liquid** (the default: light blur, almost clear, soft highlights along the edges, light text with a shadow), **Pearl** (milky white with a soft diagonal sheen) and **Frosted** (strong blur with a 40% white tint), plus **Dark** and **Automatic** (Pearl or Dark, following Windows). The all-apps grid, notices and the alarm use a solid version of the same tone. Pick it under Shortcuts, or set `"Theme"` to `liquid`, `pearl`, `frosted`, `dark` or `auto`.
- Buttons in the panel have no background box: it only shows on hover, and the chosen option is marked by its accent color.
- Lock, sleep, restart and shut down are now one power button; click it to show the four options. The bottom icon row is quieter (same gray as CPU and RAM).
- Security: Windows DLLs are only loaded from System32 (the NVIDIA one only from its known folders), the tray relay gives up after 3 s if Explorer hangs, the update check accepts only plain version numbers, and the .exe no longer carries the build folder path.
- "Start with Windows" now always opens the newest copy: if the startup entry points to an older MiniWin (or a file that no longer exists), the newer one takes it over when it runs.
- **Zero space between windows**: gaps are set to 0 once on upgrade, and the 1 px line Windows 11 draws around every window is removed when there is no gap, so tiled windows sit edge to edge.
- The panel now opens attached to the three-line button, as one piece, and the button sinks slightly while pressed.
- Date, weather and time moved to a thin row just above the icon row (date left, weather middle, time right), all in the same small gray type; the panel now starts with the workspaces.
- Fixed: a pinned app could fail to show as open (Chrome, for example, when pinned from the all-apps grid). Windows are now also matched by the app identity they declare and, as a last resort, by the program name.
- **Pinned apps**: right-click an app in the grid to pin it to the panel for one-click opening; drag pinned icons sideways to reorder, right-click one to unpin. Kept in `%APPDATA%\MiniWin\pins.json`. On first run the row is filled for you: File Explorer, your default browser and the most-opened apps pinned to the Windows taskbar (five in total).
- The shortcut list is now closed by default; click its title to open it.
- **To-dos with date and alarm**: after typing a to-do the calendar opens to pick the day and time (arrows or mouse wheel). At that time a card appears at the top of the screen with a sound until you click OK or +10 min. A bell on each to-do turns its alarm on or off; click the date to change it.
- The panel has a calendar icon (month view; days with to-dos are underlined; click a day to create a to-do for it). Volume, microphone and brightness are now icons in the same row as the others: click to open the slider, or just roll the mouse wheel over the icon. Shortcuts are one more icon in that row (the app version shows there) and the button has no border. Finer typography everywhere: body text in Semilight, small titles in Semibold, large numbers in Light (Segoe UI Variable with optical sizes on Windows 11, Segoe UI on Windows 10). CPU and memory are two tiny lines at the end of that row. The all-apps button sits at the start of the pinned (quick access) row; it works like a dock: a pinned app that is open just gets a dot (a line when focused) and a click goes to its window; open apps that are not pinned follow in the same row. The all-apps grid opens with a "Most used" row and then the apps grouped by category (Internet, Development, Creative & media, Games, Work, Apps, Windows), with Windows maintenance tools last. Tooltips, the volume indicator and the text box lost their borders too.
- **Open apps in the panel**: one icon per open window (the app's own icon); click to jump to that window (and its workspace). The focused one is underlined, windows on other workspaces are dimmed.
- **Leaner panel**: volume and microphone share one row, and audio output, per-app volume, display, network, Bluetooth, keyboard, power profile, focus timer, to-dos and notes are now a single row of icons; each opens its list right below, and hovering shows the current value.
- Notes open in a larger box with word wrap and a scrollbar (mouse wheel). Writing or editing a note opens a real multi-line editor that scrolls as you type, with Save and Cancel (Ctrl+Enter / Esc); click a note to edit it. Network shows adapter, IP, gateway, DNS, link speed, current and total traffic. Bluetooth lists nearby devices and asks Windows to pair on click. The panel no longer has a border.
- Weather can use Windows' location: the first click on the weather icon turns it on without typing a city (needs Location on in Windows Settings); click again to type a city or `off`.
- The shortcut list now shows only when it fits in one column; click its title to show or hide it.
- In the panel, the mouse wheel over a slider changes it 2% per step, hovering an icon shows what it does, and opening a list folds the shortcut list so the panel never grows sideways.
- Wi-Fi goes through Windows' own Wi-Fi service: MiniWin opens no connection itself, and a password you type is handed straight to Windows, which stores it as usual.
- With the taskbar hidden by the full area mode, the launcher and the panel cover what the Windows taskbar was needed for.
- New file `%APPDATA%\MiniWin\launcher.json`: how many times you opened each app from the launcher, only to sort the list. Delete it to reset.
- Existing configs get the `Win + Space` shortcut automatically, unless that key is already bound.

## 0.22.0 — 2026-12-04 — No gaps

- **No space between windows**: windows now touch each other and the screen edges (`GapsIn` / `GapsOut` = 0). Configs still on the old 1/1 or 5/10 defaults are updated automatically; custom values are kept.
- **The active-window border is drawn inside the window**, so it no longer needs extra space or covers the neighbouring window.
- **Installer: optional CleanPano and CleanWinVista.** Two unticked options download the latest installer of my other free apps from their GitHub releases (HTTPS, SHA-256 checked) and open it when this one closes. Nothing is bundled, and nothing is downloaded unless you tick them.

## 0.21.0 — 2026-12-04 — Installer

- **Installer** (`MiniWin-Setup-0.21.0.exe`): per-user, no admin. Start menu shortcut, optional desktop shortcut and Start with Windows, English / Português / Español, and an entry in *Settings → Apps* to uninstall.
- **Clean exit**: `MiniWin.exe --exit` closes the running MiniWin properly (windows and taskbar come back). The installer and uninstaller use it, and logging off or shutting down now does the same.
- The portable `MiniWin.exe` is still published with each release.

## 0.20.0 — 2026-12-03 — Minimal gaps and a border that fades

- **Minimal gaps**: 1 px per side (2 px between windows) instead of 5 / 10. Existing configs still on the old 5 / 10 defaults are updated automatically; custom values are kept.
- **Active border for 10 seconds**: the gradient border appears when you switch windows (click, Win + Tab, Win + WASD focus or swap) and disappears after `BorderSeconds` (default 10, `0` = always visible).

## 0.19.0 — 2026-12-03 — New logo

- **New logo**: the CleanWinVista cat over three tiles in Omarchy's cyan-to-green gradient, used for the `.exe`, the tray icon and the README.
- **Security hardening** after the pre-release audit: `log.txt` rotates at 1 MB (`log.old.txt`), Notepad is launched by its full System32 path, and `build.bat` writes the SHA-256 of the build.
- **Docs**: English README, privacy and security section, architecture, known issues and the audit report.

## 0.2 – 0.18 — Nov–Dec 2026 — Development builds

- Port of Omarchy 4.5's Hyprland behaviour: dwindle, scrolling, master and floating layouts, workspaces per monitor, scratchpad, drop-down terminal and tab groups.
- Left-hand shortcut set, the three-line shortcut button in the top-left corner (draggable), full area mode (like F11), live thumbnails for windows that won't shrink, a fixed layout when swapping, F11 inside an app kept within its slot, and English / Português / Español.

# Changelog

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

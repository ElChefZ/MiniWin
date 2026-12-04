# MiniWin 0.21.0 — Installer

Tiling windows for Windows 10/11, inspired by Omarchy (Hyprland). This release adds a proper installer, so MiniWin gets a Start menu entry, an optional desktop shortcut and a clean uninstall.

![MiniWin](images/desktop.jpg)

## Download

**[MiniWin-Setup-0.21.0.exe](../../releases/download/v0.21.0/MiniWin-Setup-0.21.0.exe)**: installer, about 260 KB, Windows 10/11 x64. Per-user, no administrator rights needed.

SHA-256: `befb67bacf6f1190f8747a954c873db00e2fe8fcf0051357ca5c5c6413767a76`

**[MiniWin.exe](../../releases/download/v0.21.0/MiniWin.exe)**: portable, about 170 KB, nothing to install.

SHA-256: `c1e7ac262a53438b5d02d0e2ab9eb4bd7303d0f1a593314a378df112c282ebd0`

> The files aren't code-signed yet, so Windows SmartScreen may say "Unknown publisher". Compare the SHA-256 before running them (`certutil -hashfile <file> SHA256`).

## What's new

- **Installer**: Start menu shortcut, optional desktop shortcut and Start with Windows, in English, Português and Español. Uninstall from *Settings → Apps*: it closes MiniWin first, so your windows and the taskbar come back, and asks whether to keep your settings.
- **Clean exit**: `MiniWin.exe --exit` closes a running MiniWin properly. Logging off or shutting down does the same.

## Support

MiniWin is free. Donations: **BTC** `bc1qnkpm79xsymwn0w6gyq7hthrhd247r9pcysqs2w` · **ETH** `0xaaee7cd8a131bca4372ef14823a9dfe12f2108e3`

# MiniWin 0.22.0 — No gaps

Tiling windows for Windows 10/11, inspired by Omarchy (Hyprland). In this release windows touch each other and the screen edges, and the installer can also fetch my other free apps.

![MiniWin](images/desktop.jpg)

## Download

**[MiniWin-Setup-0.22.0.exe](../../releases/download/v0.22.0/MiniWin-Setup-0.22.0.exe)**: installer, about 260 KB, Windows 10/11 x64. Per-user, no administrator rights needed.

SHA-256: `fc964d2ca8f62a4592b8e96f0e51e39236b392616ae77a7846a56030f12aaeed`

**[MiniWin.exe](../../releases/download/v0.22.0/MiniWin.exe)**: portable, about 170 KB, nothing to install.

SHA-256: `20ea5a8ecb1ce0e14a4838aa39e3fc791eef3199a665b5fb7e503ee165a9c812`

> The files aren't code-signed yet, so Windows SmartScreen may say "Unknown publisher". Compare the SHA-256 before running them (`certutil -hashfile <file> SHA256`).

## What's new

- **No space between windows**: windows now touch each other and the screen edges (`GapsIn` / `GapsOut` = 0). Configs still on the old defaults are updated automatically; custom values are kept.
- **The active-window border is drawn inside the window**, so it no longer needs extra space or covers the neighbouring window.
- **Installer: optional CleanPano and CleanWinVista.** Two unticked options download the latest installer of my other free apps, [CleanPano](https://github.com/CleanPano/CleanPano) (PC cleaner) and [CleanWinVista](https://github.com/CleanPano/CleanWinVista) (dock for Windows 11), from their GitHub releases over HTTPS, check the SHA-256 and open it when the MiniWin installer closes. Nothing is bundled, and nothing is downloaded unless you tick them.

To update, just run the new installer; your settings are kept.

## Support

MiniWin is free. Donations: **BTC** `bc1qnkpm79xsymwn0w6gyq7hthrhd247r9pcysqs2w` · **ETH** `0xaaee7cd8a131bca4372ef14823a9dfe12f2108e3`

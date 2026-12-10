# MiniWin 0.24.0 — Security and stability

Tiling windows for Windows 10/11, inspired by Omarchy (Hyprland). A small maintenance release: safer installer downloads and better long-running stability.

## Download

**[MiniWin-Setup-0.24.0.exe](../../releases/download/v0.24.0/MiniWin-Setup-0.24.0.exe)**: installer, Windows 10/11 x64. Per-user, no administrator rights needed.

SHA-256: `b3ee85fabb4d1bb7003295ab1b6feab98b37a910cc0b903d356049c70f3aeeac`

**[MiniWin.exe](../../releases/download/v0.24.0/MiniWin.exe)**: portable, nothing to install.

SHA-256: `74681b73a9db70f1f35d3ae466bc78025c37faa3d58f27fcf657ffd624675019`

> The files aren't code-signed yet, so Windows SmartScreen may say "Unknown publisher". Compare the SHA-256 before running them (`certutil -hashfile <file> SHA256`).

## What's new

- **Safer optional downloads in the installer.** CleanPano and CleanWinVista are only downloaded when GitHub publishes the file's SHA-256, and the file is checked before it runs.
- **Better for long sessions.** The app list scan no longer keeps Windows shell objects alive, the log never grows past 1 MB, and the GPU memory reading copes with PCs that don't have that counter.

Installed with 0.23? Click the update icon in the panel; your settings are kept.

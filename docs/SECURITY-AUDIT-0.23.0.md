# Security Audit Report — MiniWin 0.23

**Date**: 2026-12-07 (first pass and re-audit before publishing)
**Scope**: `ClaudeIA\projetos\MiniWin` — C# code (`src/*.cs`, 27 files), `MiniWin.csproj`, `app.manifest`, `build.bat`, NSIS installer (`installer/`), `.github/`, `.gitignore`, `dist/MiniWin.exe` built on 2026-12-07. Focus on what is new in 0.23: own tray host (`TrayHost`), one-click update (`Update`, installer `/S`), hardware summary (`Hardware`), battery panel (`Power`), pinned apps and window matching (`AppIcons`), glass themes with Windows blur (`Theme`, `Layered.Backdrop`), note editor, "Start with Windows".
**Mode**: Read-only during analysis; fixes applied afterwards with the author's approval.
**Tools used**: secret pattern grep (AI, cloud and payment keys, Git tokens, private keys, connection strings), `strings` on the `.exe`, manual review of all new code, type-check build.
**Limitations**: the local folder is not a Git repository (history not analysed here); no dynamic analysis on Windows; the final build and the test on Windows are done by the author; gitleaks/semgrep were not available.

## Executive Scorecard

| Category                   | Status | Critical | High | Medium | Low |
|----------------------------|--------|----------|------|--------|-----|
| Secrets & Credentials      | ✅     | 0 | 0 | 0 | 0 |
| Access Control / Auth      | n/a    | 0 | 0 | 0 | 0 |
| Business Logic             | n/a    | 0 | 0 | 0 | 0 |
| Privacy & Personal Data    | ✅     | 0 | 0 | 0 | 0 |
| Frontend / Builds          | ✅ (fixed) | 0 | 0 | 0 | 1 |
| Supply Chain               | ✅     | 0 | 0 | 0 | 0 |
| Infra / Desktop            | ✅ (fixed) | 0 | 0 | 1 | 2 |

**Final verdict**: GO with restrictions
**Rationale**: no secrets, no personal data sent, no external dependencies, runs without admin (`asInvoker`). All four findings were fixed; the usual restriction remains: the binary is not code-signed (SmartScreen says "Unknown publisher"), and because of that the one-click update trusts the author's GitHub account.

## Findings (by severity)

### [MEDIUM] DLLs loaded through the default Windows search order (DLL planting) — FIXED
- **Status**: Confirmed
- **Location**: `src/Hardware.cs` (`nvml.dll`, `pdh.dll`), other `DllImport`s (powrprof, setupapi, wlanapi, bthprops…)
- **Evidence**: `[DllImport("nvml.dll")]` by short name; `nvml.dll` is not a Windows KnownDLL, so it was looked up in the program folder first.
- **Impact**: anyone able to write to MiniWin's folder (`%LOCALAPPDATA%\Programs\MiniWin`, or the folder of a portable `.exe`, e.g. Downloads) could make MiniWin load a fake DLL when the system panel opens.
- **Counter-evidence considered**: writing to that folder already requires running as the same user, so there is no privilege escalation; but the portable `.exe` often sits next to other downloaded files, which makes planting easier.
- **Fix applied**: `[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]` in `Program.cs` (every Windows DLL only from System32); `nvml.dll` is loaded first by full path, only from `System32` or `Program Files\NVIDIA Corporation\NVSMI`; without it, the panel uses the Windows counters.
- **References**: CWE-427, CWE-426

### [LOW] Tray relay without a timeout — FIXED
- **Status**: Confirmed (robustness)
- **Location**: `src/TrayHost.cs`, `Proc` → `SendMessageW` to Explorer's taskbar
- **Impact**: with Explorer hung, MiniWin hung too; it is the same thread as the keyboard hook, and Windows removes hooks that don't answer (shortcuts would stop until the app restarted).
- **Fix applied**: `SendMessageTimeoutW` with `SMTO_ABORTIFHUNG` and 3 s.
- **References**: CWE-833 / CWE-400

### [LOW] Version from GitHub without format validation — FIXED
- **Status**: Confirmed
- **Location**: `src/Update.cs`
- **Evidence**: `tag_name` was accepted with up to 20 arbitrary characters and shown in the on-screen notice.
- **Counter-evidence considered**: the response only comes from the official repository over HTTPS, without redirects, capped at 1 MB. Low risk (odd text in a notice).
- **Fix applied**: only `^\d{1,4}(\.\d{1,4}){0,3}$` is accepted (e.g. `0.24`, `1.2.3`).
- **References**: CWE-20

### [LOW] Build machine path inside the `.exe` — FIXED
- **Status**: Confirmed
- **Location**: `dist/MiniWin.exe` (`strings` showed `C:\Users\<user>\Desktop\ClaudeIA\projetos\MiniWin\obj\Release\net48\MiniWin.pdb`)
- **Impact**: exposes the Windows user name and folder layout of whoever built it (information leak, no direct risk).
- **Fix applied**: `<Deterministic>true</Deterministic>` and `<PathMap>` in `MiniWin.csproj`. Don't publish `MiniWin.pdb` with the release.
- **References**: CWE-200

### [INFO] Checks without findings
- **Secrets**: no key, token, password or connection string pattern in the code, docs, installer, `.github` or the `.exe`.
- **Own tray (`TrayHost`)**: reads `WM_COPYDATA` only within the size received (every field checked against `cbData`); ignores its own process; caps at 64 icons; icons copied with `CopyIcon`; dead windows removed every second. Any app in the same session can already send messages to the Windows taskbar, so this opens nothing new; the real taskbar still gets everything.
- **One-click update**: the check uses HTTPS only, no redirects, a 12 s timeout, 1 MB max, and ignores drafts and pre-releases. It only downloads after the user clicks, and only a `MiniWin-Setup-<version>.exe` whose address is `https://github.com/ElChefZ/MiniWin/releases/download/…`. It follows at most 5 redirects, only to `github.com`, `objects.githubusercontent.com` and `release-assets.githubusercontent.com`, and accepts up to 50 MB. The SHA-256 is checked against the `digest` GitHub publishes; with no `digest` it doesn't install and only opens the page. The installer lands in `%TEMP%\MiniWin-update` and only runs if it is in that folder with the expected name; it runs with `/S`, without admin. **Residual risk**: without code signing, trust depends on the author's GitHub account (a compromised account could publish a fake release with a valid SHA-256). Recommendation 1 (signing) reduces this; use 2FA on GitHub. Turned off with `"CheckUpdates": false`.
- **Silent installer (`/S`)**: waits for the running MiniWin to exit (up to ~10 s) before replacing the `.exe`, keeps the previous choices (desktop shortcut only recreated if it existed, "Start with Windows" untouched) and reopens MiniWin.
- **Glass themes**: `SetWindowCompositionAttribute` (accent policy) only on MiniWin's own windows, with a fixed struct; no data from outside.
- **Weather**: city escaped with `Uri.EscapeDataString`; coordinates rounded; the log keeps only the host.
- **Wi-Fi**: password and SSID escaped (`SecurityElement.Escape`) in the profile XML; the password never goes to the log or to any MiniWin file.
- **Pinned apps (first run)**: only reads the taskbar shortcuts, the default browser and Windows' own usage counts (`UserAssist`), all local; only writes `pins.json`.
- **Window matching**: `OpenProcess` with minimal access (`QUERY_LIMITED_INFORMATION`), always closed.
- **"Start with Windows"**: only changes the entry if it points to an older version or to a file that doesn't exist; writes only to `HKCU\…\Run`.
- **Battery/hardware**: readings from Windows and the driver; `battery.json` keeps only hourly percentages; nothing leaves the PC.
- **Installer**: per user, no admin; optional apps downloaded only from the GitHub Releases of their own repositories, with SHA-256 check; unticked by default.
- **Manifest**: `asInvoker`, no `uiAccess`.

## Combined Attack Paths
1. Portable `.exe` in Downloads + a malicious `nvml.dll` downloaded next to it → code running inside MiniWin (which has a keyboard hook). **Closed** by the System32-only search and loading NVML by full path.
2. Compromised GitHub account → fake release with a valid SHA-256 → installed by a user clicking "update". **Mitigated** (only on click, only from this repository); fully closed only with code signing.

## Top 5 Recommendations
1. Sign the `.exe` and the installer (code signing certificate or Azure Trusted Signing) to remove the SmartScreen warning and to let the updater verify the publisher.
2. Publish the SHA-256 of the installer and the `.exe` in the release text (`build.bat` already generates it).
3. Don't attach `MiniWin.pdb` or the old `.exe` files from `dist` to the release.
4. Keep the update only on the user's click (never automatic in the background) and 2FA on the GitHub account while there is no code signing.
5. Run this audit again for every version.

## Release Checklist
- [x] No secrets in code, docs, installer or binary
- [x] Access control: n/a (local app, no server)
- [x] No secrets in public variables or bundles
- [x] Business logic: n/a
- [x] No external dependencies (only .NET Framework and Windows DLLs)
- [x] Lean log (no keys, window titles or passwords)
- [ ] Code-signed binary (pending, known restriction)
- [ ] Build 0.23 with the fixes and test on Windows (author)

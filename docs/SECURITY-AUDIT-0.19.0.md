# Security Audit Report — MiniWin 0.19

**Date**: 2026-12-03
**Scope**: `ClaudeIA\projetos\MiniWin` — C# code (src/*.cs), csproj, app.manifest, build.bat, binaries in `dist/`, new logo assets.
**Mode**: Read-only (only the logo/icon was changed, on request)
**Tools used**: secret pattern grep, `strings` on the .exe files, manual review
**Limitations**: no Git history (the folder is not a repository); no .NET SDK in the analysis environment, so 0.19 was not built/tested here; no dynamic analysis on Windows.

## Executive Scorecard

| Category                   | Status | Critical | High | Medium | Low |
|----------------------------|--------|----------|------|--------|-----|
| Secrets & Credentials      | ✅     | 0 | 0 | 0 | 0 |
| Access Control / Auth      | n/a    | 0 | 0 | 0 | 0 |
| Business Logic             | n/a    | 0 | 0 | 0 | 0 |
| Privacy & Personal Data    | ✅     | 0 | 0 | 0 | 1 |
| Frontend / Builds          | ⚠️     | 0 | 0 | 0 | 1 |
| Supply Chain               | ✅     | 0 | 0 | 0 | 0 |
| Infra / Desktop            | ⚠️     | 0 | 0 | 0 | 2 |

**Final verdict**: GO with restrictions (after the fixes, only code signing remains)
**Rationale**: no secrets, no network, no external dependencies, runs without admin (`asInvoker`). The restrictions are about distribution: unsigned binary and global hooks that antivirus software often flags.

## Findings

### [LOW] Binary without code signing + global keyboard/mouse hooks
- **Status**: Confirmed
- **Location**: `src/Input.cs:36-37` (WH_KEYBOARD_LL / WH_MOUSE_LL); `dist/*.exe`
- **Evidence**: hooks installed; the callback only matches shortcuts — it does not record or send keys (verified).
- **Impact**: SmartScreen/antivirus may flag it as suspicious; users can't verify the authenticity of a downloaded .exe.
- **Remediation**: publish through GitHub Releases with the SHA-256 in the release text; sign the .exe (code signing certificate or Azure Trusted Signing) before selling/publishing; explain in the README that the hook is only for shortcuts.

### [LOW] `exec` commands from config.json
- **Status**: Confirmed (by design)
- **Location**: `src/WindowManager.cs:1636, 1692-1700`; `config.json` in `%APPDATA%\MiniWin`
- **Counter-evidence**: the file belongs to the user, same privilege level — no escalation. It only becomes a persistence vector for malware that already runs in the account.
- **Remediation**: optional — document in the README that `exec` runs any command.

### [LOW] Programs called by short name (`notepad.exe`, `wt.exe`)
- **Status**: Potential
- **Location**: `src/Program.cs:169,185`; `src/Config.cs:55,185`
- **Counter-evidence**: ShellExecute resolves through App Paths/System32; exploiting it requires write access to a folder in the user's PATH (already compromised).
- **Remediation**: optional — use `Environment.SystemDirectory + "\\notepad.exe"`.

### [LOW] log.txt records process/window class names
- **Status**: Confirmed
- **Location**: `src/Config.cs:218`, `src/WindowManager.cs:953`
- **Impact**: local, process names only (no window titles or keys). Low.
- **Remediation**: cap the log size (e.g. rotate at 1 MB).

### [INFO] `dist/` with 18 old executables
- `.gitignore` only covers `bin/` and `obj/`. If the project goes to GitHub, don't commit `dist/`; distribute only the current version through Releases. No personal path (`C:\Users\...`) or .pdb found in the binaries.

### [INFO] Checks without findings
- Autostart: `HKCU\...\Run` with a quoted path (no unquoted path).
- JSON: `JavaScriptSerializer` without a `TypeResolver` (no unsafe deserialization).
- No network code (Http/Socket/URL).
- New `LoadImageW` (icon from resource 32512) — no risk; falls back to the drawn icon if it fails.

## Top 5 Recommendations
1. GitHub release with the SHA-256 published.
2. Sign the .exe before selling/publishing.
3. Add `dist/` to `.gitignore`.
4. README: explain the keyboard hook and `exec`.
5. Rotate `log.txt`.

## Release Checklist
- [x] No secrets in code/binaries
- [x] No elevated permissions
- [x] No third-party dependencies
- [x] SHA-256 hash generated at build time (`dist\MiniWin.exe.sha256`)
- [ ] Signed binary (code signing — author's step)
- [x] `dist/` in `.gitignore`

## Fixes applied (2026-12-03)
- `.gitignore`: `dist/` added.
- `src/Config.cs` (Log.Write): the log rotates at 1 MB → `log.old.txt`.
- `src/Program.cs`: Notepad called by full path (`System32\notepad.exe`).
- `build.bat`: generates `dist\MiniWin.exe.sha256` and shows the hash at the end.
- `README.md`: "Privacy and security" section (hook only for shortcuts, `exec`, log, hash check).
- Re-validation: no remaining `notepad.exe` calls by short name. `wt.exe` kept by short name (Windows Terminal alias, no fixed path).
- Pending: build with `build.bat` (no .NET SDK in the analysis environment) and sign the .exe.

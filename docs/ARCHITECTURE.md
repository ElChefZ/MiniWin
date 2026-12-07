# Architecture

MiniWin is a single Win32 process written in C# (.NET Framework 4.8, no NuGet packages). It never injects into other processes: it only observes windows (WinEvent hooks) and moves them (`SetWindowPos`, DWM).

```
src/Program.cs        message loop, WinEvent hooks, tray, autostart (HKCU\...\Run)
src/WindowManager.cs  workspaces per monitor, focus, window events, commands, persistence
src/Layouts.cs        dwindle / scrolling / master / floating geometry
src/Model.cs          window, workspace and monitor model
src/Overlays.cs       gradient border, tab bar, OSD (layered windows)
src/MiniView.cs       live DWM thumbnail for windows that won't shrink to their slot
src/Input.cs          global shortcuts (WH_KEYBOARD_LL / WH_MOUSE_LL), mouse drag
src/ShortcutMenu.cs   three-line button and the on-screen shortcut list
src/Launcher.cs       app launcher (Win + Space): Start-menu app list, search, usage count
src/Sys.cs            system controls for the panel: volume / microphone (Core Audio), laptop brightness (WMI), power profile
src/Radios.cs         Wi-Fi / Bluetooth radio on-off (Windows radio API via reflection), paired Bluetooth devices
src/AppIcons.cs       app icons from the shell (background loading, cached) and the pinned-apps list (pins.json)
src/Media.cs          now playing (Windows media session, read by reflection) and media keys
src/Notes.cs          quick to-dos and notes (notes.json)
src/NoteEditor.cs     multi-line note editor window (native EDIT control, dark theme, Save / Cancel)
src/Weather.cs        optional current weather (open-meteo.com); the only network access, off until a city is set
src/Wifi.cs           Wi-Fi list / connect / disconnect through Windows' wlanapi
src/Tray.cs           tray icon and menu
src/Config.cs         config.json, default bindings, log
src/L.cs              translations (en / pt / es)
src/Native.cs         P/Invoke declarations
src/Json.cs, Compat.cs  helpers for .NET Framework 4.8
```

## Flow

1. **Start**: loads `%APPDATA%\MiniWin\config.json`, restores any windows a previous crash left hidden (`hidden.json`), enumerates monitors and top-level windows, and tiles them.
2. **Events**: `EVENT_OBJECT_SHOW/DESTROY/LOCATIONCHANGE`, foreground changes, minimize and cloak events update the model and re-run the layout of the affected workspace.
3. **Shortcuts**: the low-level keyboard hook looks up `(modifiers, key)` in the bindings map and swallows only the keys that match a binding. Nothing else is read or stored.
4. **Layout**: each workspace computes slot rectangles inside the monitor work area minus the outer gap, then applies them in a batch. A window that can't reach its slot (minimum size) gets a live thumbnail instead of overlapping its neighbours.
5. **Exit / pause**: every hidden window is shown again, the taskbar is restored and the hooks are removed.

## Files written

All inside `%APPDATA%\MiniWin`: `config.json`, `config.antigo.json` (backup on upgrade), `state.json` (layout per workspace), `menu.json` (button position), `launcher.json` (how often each app was opened from the launcher), `notes.json` (to-dos and notes from the panel), `pins.json` (apps pinned to the panel), `battery.json` (hourly battery history, laptops only), `hidden.json` (crash recovery), `atalhos.txt` (shortcut list), `log.txt` / `log.old.txt`.

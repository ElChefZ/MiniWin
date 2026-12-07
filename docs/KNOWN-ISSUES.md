# Known issues

- **Unsigned executable.** SmartScreen may warn "Unknown publisher". Check the SHA-256 published with the release.
- **Antivirus heuristics.** A global keyboard hook can be flagged by some antivirus software. MiniWin only matches its shortcuts; it only uses the network for the optional weather and the daily update check (see the [security audit](SECURITY-AUDIT-0.23.0.md)).
- **Reserved shortcuts.** Win + L and Ctrl + Alt + Del can't be captured on Windows.
- **Windows shortcuts replaced.** Win + Tab, Win + D, Win + S and others are taken by MiniWin while it runs. Pause it from the tray to use them.
- **Elevated apps.** Windows of apps running as administrator are only managed if MiniWin also runs as administrator.
- **Apps with a large minimum size** (for example Chrome's "Who's using Chrome?" screen) can't shrink into a small slot. They're shown as a live thumbnail there; bring them to the big slot to use them.
- **No animations.** Windows doesn't allow smooth animation of other programs' windows.
- **Hidden workspaces.** Windows on workspaces that aren't visible disappear from the taskbar and Alt + Tab, as in Hyprland.

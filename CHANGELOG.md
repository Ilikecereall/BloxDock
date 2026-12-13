# BloxDock 1.0.0

## What's new

- Open Sessions to see elapsed player time, process IDs, CPU and memory usage. Descriptive player titles become tab names unless you rename them.
- Set a different anti-AFK action and interval for a session or exclude it. The global switch still controls all sessions.
- Choose a startup layout, start minimized, or open BloxDock at Windows sign-in.
- Opt into notifications when a window closes or its title reports a disconnect. In-game messages alone are not detected.
- Find version, credits and release notes under Settings > About BloxDock.

- Save named layouts and restore the window position, view, grid columns and selected tab slot.
- Mute individual games or listen only to the focused game.
- Optionally minimize to the Windows system tray. Click the teal B to reopen, or right-click to restore games or exit.
- Choose Space or a Windows cursor click for optional anti-AFK, with a per-game interval of 1–120 minutes.
- Find settings in grouped sections with Save and Cancel always visible. The app, toolbar and tray now share the BloxDock icon.

## Performance and fixes

- Off-screen strip previews pause and release their frames unless needed for a fitted view. Minimizing pauses preview capture and resource sampling.
- Anti-AFK prioritizes the longest-waiting session and allows time for the game to receive input before returning focus.

## Known limits

- BloxDock groups existing desktop player windows. It does not launch additional sessions.
- Anti-AFK pauses when minimized or while another app is in front. Click mode requires an interactive view. Sending input does not guarantee a game will prevent an idle disconnect.
- Audio streams shared by multiple processes are skipped.

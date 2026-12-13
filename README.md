# <img src="src/Logo.png" width="42" alt=""> BloxDock 1.0.0

**[Download for Windows](https://github.com/Ilikecereall/BloxDock/releases/download/v1.0.0/BloxDock-1.0.0.zip)** · [Website](https://ilikecereall.github.io/BloxDock/) · [Release notes](CHANGELOG.md) · [Report a bug](https://github.com/Ilikecereall/BloxDock/issues/new/choose)

BloxDock groups open Roblox desktop player windows into one resizable area on Windows. Use **Tabs** to play in one window with previews of the others, or **Grid** to see and interact with several games at once. Keyboard and mouse input goes to the game you focus.

## Install

Download **BloxDock-1.0.0.zip** from [GitHub Releases](https://github.com/Ilikecereall/BloxDock/releases), extract the ZIP and run `BloxDock.exe`. No installer or Roblox credentials required. The executable is unsigned. The ZIP's SHA-256 is `808CFA6D0515DF425A773C978D15CB030180873CC7AAC41D02B4232A6881A0E3`.

**Need your windows back?** Click **Restore all** or press **Ctrl+Alt+Shift+R**.

## Contact

Message **Ilikecereall** on Discord at **`cereall._`** for questions or feedback. For reproducible bugs and feature requests, use [GitHub Issues](https://github.com/Ilikecereall/BloxDock/issues/new/choose).

BloxDock is an independent project and is not affiliated with Roblox Corporation.

## Build

From the repository folder in Windows PowerShell:

```powershell
.\build.ps1
```

This compiles `dist\BloxDock.exe` with the Windows .NET Framework 4.x compiler. No SDK or package download is required on a machine with that framework and WPF installed.

Alternatively, with the .NET 10 SDK on Windows, use `dotnet build BloxDock.csproj`. To publish a self-contained 64-bit Windows version:

```powershell
dotnet publish BloxDock.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

## Use

1. Run BloxDock and open your Roblox desktop games in **windowed mode**. BloxDock detects open `RobloxPlayerBeta` windows, including games opened after it starts. It does not launch additional instances or manage accounts.
2. Click a preview tab to focus a session. Right-click to rename it for this run, or drag tabs to change their order.
3. Choose **Switch to grid** and click inside any game to play directly in its tile. Under **Settings**, turn off **Play directly in grid** for scaled previews instead. Tabs have a separate **Fit the whole game** setting, enabled by default. A fitted view scales the full 1280×720 game image with black bars as needed. Click it to enter a larger playable view, then choose **Back to dock**.
4. Drag or resize BloxDock to move or resize the group. **On top** keeps the group above other apps. With the manager focused, **Ctrl+G** switches layouts and **Ctrl+Tab** / **Ctrl+Shift+Tab** cycles sessions.
5. Close BloxDock normally to restore the games' original window frames and placements.

The games remain native top-level Windows windows. BloxDock temporarily changes their ownership, frames, and positions. Live previews use Windows Graphics Capture (Windows 10 version 1903 or later), sharing each game's frames between the tab strip and fitted view. Use BloxDock and Roblox at the same permission level.

### Sessions and alerts

Open **Sessions** for elapsed time since each player process started, its process ID, CPU and RAM. Readings refresh every two seconds while the dock is visible. Windows sharing a process show the same figures; totals count each process once. Tabs use descriptive window titles, including a username or game name if present. A generic Roblox title falls back to a numbered session. Manual names take priority.

Enable **Settings → Game windows → Notify** for Windows notifications on window closure and when a title begins with “Disconnected”, “Connection lost” or “Lost connection”. Notifications depend on Windows notification settings. A message drawn only inside a game cannot be detected.

### Startup and updates

Under **Settings → Startup**, choose a saved layout, start minimized, or register this executable to run when the current Windows user signs in. Turn off sign-in startup before removing or moving the executable. The startup layout selects the saved slot among the first batch of detected sessions, falling back to the last available slot.

**Settings → About BloxDock** contains the version and embedded release notes. To add a **Visit releases** button, distribute a `releases.url.txt` file beside `BloxDock.exe` containing your public HTTPS releases URL.

### Minimize to system tray

Enable **Settings → Game windows → Minimize to system tray** and save. Minimize BloxDock to move it off the taskbar. Look for the teal B icon by the clock or under **Show hidden icons**. Click to reopen, or right-click for **Open BloxDock**, **Restore all**, or **Exit BloxDock**. The close button still exits. Preview capture and anti-AFK pause while minimized.

### Saved layouts and audio

Choose **Layouts → Save current layout** to name a setup. Select its name under **Layouts** to restore the dock's size, position, maximized state, always-on-top setting, Tabs/Grid/Focus mode, grid column setting, and selected tab slot. Profiles apply to the games currently open; they don't launch games or tie slots to accounts. If the original monitor is gone, BloxDock fits the window onto an available display.

Open **Audio** or right-click a tab to mute an individual game. **Audio → Only hear the focused game** mutes other docked players. It follows tab selection and, in interactive Grid, the foreground game on the next two-second refresh. An explicitly muted game stays muted even when selected. Windows audio streams shared by multiple processes are skipped. Restore All and normal exit undo mutes BloxDock applied to available streams; after a forced exit you may need to unmute Roblox in Windows Volume Mixer.

### Focus mode and global shortcuts

Click **Focus** to play the selected game directly in the main pane. The other games appear as live previews in a scrollable sidebar. Click a preview to swap it into the main pane. **Leave focus** returns to the previous layout. Focus previews follow the configured FPS and resolution, and stay live even when inactive tab-strip previews are paused.

Enable **Settings → Global shortcuts** to switch sessions while Roblox or another app has keyboard focus. These shortcuts are off by default:

| Default | Action |
| --- | --- |
| Alt+1 through Alt+9 | Select a session in tab order |
| Alt+G | Toggle Grid / Tabs |
| Alt+F | Enter or leave Focus |
| Alt+M | Minimize or show the dock |
| Alt+R | Refresh session detection |

Under **Customize shortcuts**, enter a combination such as `Ctrl+Shift+2` or leave a field blank to disable it. BloxDock reports conflicts rather than replacing another app's binding. The separate emergency restore shortcut stays available independently.

### Performance

Tab and Focus previews outside the scrollable viewport pause automatically, unless the game is also displayed in a fitted view. Paused previews release their cached frames. Usage sampling pauses while minimized.

Under **Settings → Performance**, set the preview refresh rate (1–30 FPS) and parked game render height (360p, 540p or 720p). These affect preview work, not the frame rate of interactive games. Lower render heights may change how a game's menus fit. Existing installations keep the previous 8 FPS / 720p defaults. **Pause inactive tab-strip previews** keeps the selected preview and visible fitted grid tiles live. Minimizing the dock pauses capture. Enable **Show Roblox CPU and RAM usage** for combined player usage in the footer and individual process usage on tab hover; RAM is working set and CPU is a percentage of total available processor capacity.

### Anti-AFK

Use **Sessions → Anti-AFK** or right-click a tab to override the action and interval or exclude a game. The global switch must be on. Overrides last until the game is undocked; they do not follow a slot to a different account.

**Left click (Windows cursor)** moves your desktop pointer to the center of the game, pauses briefly, clicks, then returns the pointer to its starting position. Moving the pointer away during the pause cancels that click and leaves the pointer where you moved it.

Enable **Settings → Anti-AFK**, choose **Space (jump)** or **Left click (Windows cursor)**, then set any interval from **1–120 minutes** (default: off, 10 minutes, Space; presets are 5, 10, and 15). Leave the dock or a docked game in front. After at least one minute without user input, BloxDock briefly focuses a due game, sends the action, then attempts to return focus. Space normally jumps but can activate a game menu or type into an open chat; a click can likewise hit whatever is at the center of the play area. Click mode briefly brings each parked session into the playable pane and restores your selection; it cannot run while fitted previews or the enlarged play view are open. It waits while you use another app, while the dock is minimized, while a key or mouse button is held, or while docking is paused. The footer reports sent input; whether that prevents an idle disconnect depends on the experience.

### Restore and recover

**Restore all** or **Ctrl+Alt+Shift+R** restores original frames and placements and pauses docking. **Resume docking** groups the games again. The button is available even if another application has claimed the shortcut.

Before modifying a game window, BloxDock saves its placement, frame style and identity under `%LOCALAPPDATA%\BloxDock\recovery`. A second, background BloxDock process waits for the manager to exit. After an unexpected exit it attempts to restore surviving windows; if both processes are stopped, the next launch retries before grouping games. Successful restores clear their records. Recovery cannot reopen a closed game or reconstruct positions lost by older BloxDock builds.

In **Settings → Background**, choose **Rimuru Tempest** (human form, the default), **Naruto Uzumaki**, or **Nezuko Kamado**. **Random character** picks a different built-in wallpaper. You can also choose a custom PNG, JPEG or BMP. Settings persist in `%LOCALAPPDATA%\BloxDock\settings.xml`. Keep custom images in place; if unavailable, the selected character theme is used.

`build.ps1` maintains one release at `dist\BloxDock.exe`. If the old build is open, the replacement waits for it to exit normally.

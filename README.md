# DeskWidgets

*[Leer en español](README.es.md)*

Six native Windows 10/11 desktop widgets and the Today panel share one process. Build with the C# compiler included in .NET Framework 4.8.

**New in 1.9.0** · [Today](#today) identifies the agent and session in each alert. Sessions finishing together get separate notifications. Nexo 0.4 also identifies which assistant request or comparison session finished.

*Preview of the new design with sample data.*

![All six DeskWidgets panels in three columns](docs/widgets.png)

| Widget | What it shows |
|---|---|
| **Connection** | SSID, Wi-Fi standard, band and channel, signal in % and dBm, link speed, live download/upload with a 60 s chart, latency to 1.1.1.1, jitter, packet loss, latency to the router, devices on the network and an on-demand speed test (Cloudflare). |
| **System** | CPU (same % as Task Manager, current GHz), RAM, GPU, disk activity and MB/s, space on each drive, uptime, processes and battery. Includes **closing heavy apps** and **analysis with Claude**. |
| **CPU** | Usage and frequency, average and peak over the last 60 samples, per-logical-processor load and four busiest process groups. |
| **Codex** | Codex limits for the ChatGPT plan, reset times, local token totals for today, 7 and 30 days and a 14-day chart. |
| **Claude** | Claude Code usage: tokens for today/week/month, cost equivalent at API prices, 14-day chart, and progress bars for the plan's **5-hour** and **weekly** limits. |
| **Kimi** | Kimi Code usage: 5-hour and weekly or monthly plan limits, local tokens for today, 7 and 30 days, and a 14-day chart. |
| **Memory** | For when you need to free up RAM: usage and committed memory with a 10 min chart, what takes the most space grouped the way you know it (Chrome, each Claude Code session with its MCPs, Claude Desktop, apps with WebView2, agent-browser browsers, orphaned MCPs), and actions to close it, **pause kDrive** for 30 min / 1 h / 2 h and **turn Chrome extensions off or on**. |

## Today

Right-click the DeskWidgets tray icon and enable **Today button on the taskbar**. The button appears in the left margin of a centered taskbar if there is enough room and the Microsoft Widgets button is hidden. Click to open Today on that screen. Click again to close it.

You can also use the tray icon, **System**, the Start menu shortcut or **Ctrl + Alt + W** when available. **Esc** closes the panel and **F5** refreshes it.

![Today with sample inboxes, sessions and news](docs/today-en.png)

- **Mail** starts with no accounts. Use **Preferences → My accounts** to add up to four inboxes. Gmail uses the unread count from an open Inbox tab. IMAP uses an existing local connector. [Add accounts](docs/today.md#email-setup).
- **Sessions** shows Codex and Claude Code activity. A notification shows the session name or a short ID when a turn ends or needs your input. Click the active count to filter the list.
- **News** starts with AI, SEO, GEO, web development, tools and projects. Turn individual topics off in **Preferences → Interests** and add up to eight feeds under **My RSS feeds**.

Notifications start when you first open Today. You can mute mail and session alerts independently. [Controls, privacy and limitations](docs/today.md#today).

**Win + W** opens the original Windows board. A regular installation leaves that board untouched and works with Developer Mode off. [About the experimental Windows 11 provider](docs/windows.md#english).

## Arrange widgets

Click **Arrange** in **System** or right-click the DeskWidgets tray icon and choose **Arrange widgets…**. The tray option works even when the System panel is hidden.

![Display, spacing and layout options](docs/arrange.en.png)

1. If you have more than one monitor, pick a display or **All**. The previews use the colors and sizes of your visible widgets.
2. Leave spacing on **Auto** to adapt to each display’s available height. To set a fixed gap between 4 and 64 px, click **−** or **+**. Each click changes the gap by 4 px. Hold **Shift** for 1 px steps.
3. Click **Left** or **Right** to group panels in columns along that edge, **Center** to center the group or **Spread out** to distribute panels across the display.

Only the preview changes until you choose a position. If space is tight, the picker shows your requested gap and the gap that fits in amber, for example **64→19 px**. DeskWidgets keeps your preference for when more space becomes available. **Spread out** also uses the gap for the outer margins and distributes the remaining space between widgets.

**Undo** restores the previous positions, sizes and spacing. You can also use the arrow keys and **Enter** in the picker, **Ctrl+Z** to undo or **Esc** to close without moving anything.

DeskWidgets remembers the layout and adapts it to each display's work area. Drag any widget to return to manual placement. If disconnecting a monitor leaves widgets outside the desktop, DeskWidgets brings the visible panels back on screen.

## CPU

Toggle the **CPU widget** independently from the tray menu and pin it with the pushpin. Each bar represents one logical processor. The list groups processes by executable name and samples 1.5 seconds of CPU time every 4 seconds as a share of total capacity. This can differ from overall usage, which accounts for frequency when supported by Windows.

![CPU widget with sample data](docs/cpu.en.png)

## Codex

Enable it under **System → Visible widgets → Codex**. It starts hidden. Click the robot to make it jump and refresh local usage. With Windows animations off, the face still changes and the robot remains clickable.

The robot uses the highest percentage among active limits. It smiles below 40%, focuses at 40%, sweats at 75%, looks alarmed at 90% and sleeps at 100%. It turns grey when neither reading is current.

![Codex robot expressions by usage](docs/codex-moods.png)

Percentages show the share used at the latest Codex reading. The time beside the title identifies that reading. Expired limits wait for a fresh reading.

While visible, the widget checks usage events in JSONL files under %USERPROFILE%\.codex\sessions and archived_sessions (or CODEX_HOME) every 15 seconds. Totals cover activity recorded on this PC, including other accounts using the same Windows profile. Cached input is part of input. Totals use the counter reported by Codex. Periods follow local calendar days including today. Regular ChatGPT conversations are excluded. This panel needs no API key and sends no conversations to any service.

![Codex widget with sample data](docs/codex.en.png) ![Single weekly limit with remaining percentage and reset date](docs/codex-single.en.png)

## Kimi

Install Kimi Code and sign in with `kimi login`. Totals come from `%USERPROFILE%\.kimi-code\sessions` on this PC. The limits come from the Kimi API with the login saved by the CLI. That login lasts 15 minutes, so when Kimi Code is not in use the widget runs `kimi web --json` for about 3 seconds, at most every 30 minutes, to let the CLI renew it. Click the cat to renew and refresh at once.

## Language

The widgets follow the display language of Windows: **Spanish** if it is Spanish, Catalan, Galician or Basque, **English** in any other case. Decimals follow the regional format of Windows.

To force one, exit the widgets, add the line `lang=en` or `lang=es` to `%APPDATA%\DeskWidgets\settings.ini` and open them again.

## Requirements

- **Windows 10 or 11** (it includes .NET Framework 4.8, so `csc.exe` is already there — nothing to install).
- **PowerShell** (the one that comes with Windows).

The **Connection** and **System** widgets work with nothing else. Whatever is related to Claude depends on what you have installed:

| Feature | What it needs |
|---|---|
| Tokens and cost for today/week/month, 14-day chart | [Claude Code](https://claude.com/claude-code) used on this machine. The widget reads its local transcripts (`%USERPROFILE%\.claude\projects`); it needs no open session, API key or plugins. |
| **5-hour** and **weekly** limit bars | Claude Code with a **subscription** (Pro/Max) and the **`sub-meter`** plugin from [better-claude](https://github.com/midudev/better-claude). With an API key there are no limits to show. |
| **Analyze with Claude** | Claude Code signed in, and the `claude` command as `claude.exe` in the `PATH` (the native installer leaves it like that). |
| Claude Code sessions in the memory widget | A recent Claude Code: the widget reads `%USERPROFILE%\.claude\sessions\<pid>.json` (project, `idle`/`busy` status). Without that file the session shows as "claude &lt;pid&gt;" and cannot be closed. |
| Turning Chrome extensions off/on | The [Disable All Extensions](https://chromewebstore.google.com/detail/disable-all-extensions/ailfldpmpboolaihojfagmmfbhcgohne) extension in your main Chrome profile, with a keyboard shortcut (see [Usage](#usage)). |

Without those pieces the widget does not fail: it shows zeros or "no data" where something is missing.

### Set up Claude Code (optional)

1. Install Claude Code with the native installer and sign in:
   ```powershell
   irm https://claude.ai/install.ps1 | iex
   claude
   ```
   Check that `where.exe claude` returns a `claude.exe`. If you installed it with `npm`, the command is `claude.cmd` and the **Analyze with Claude** button does not find it; the rest of the widget works the same.
2. For the 5-hour and weekly bars, inside Claude Code:
   ```text
   /plugin marketplace add midudev/better-claude
   /plugin install sub-meter@better-claude
   ```
   Restart Claude Code and send a message. From that answer on, the plugin saves the reading in `%USERPROFILE%\.claude\plugins\store\sub-meter_*.json`, which is what the widget reads.

It does not matter whether you install better-claude before or after the widgets: the widget checks the file on every refresh.

## Install

1. Download the `.zip` of the [latest release](https://github.com/agenciaRSE/deskwidgets/releases/latest) and unzip it, or clone the repo:
   ```powershell
   git clone https://github.com/agenciaRSE/deskwidgets.git
   cd deskwidgets
   ```
2. Run the per-user installer (no administrator rights needed):
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install.ps1
   ```
   It compiles `DeskWidgets.dll`, copies it to `%LOCALAPPDATA%\Programs\DeskWidgets`, creates the Start menu and desktop shortcuts, turns on start with Windows and opens it.

To uninstall (removes autostart, shortcuts and files; keeps the settings):
```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Uninstall
```

### Try it without installing

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1                 # compiles DeskWidgets.dll
powershell -Sta -ExecutionPolicy Bypass -File .\DeskWidgets.ps1      # runs it
```

## Automatic updates

Right-click any widget or the tray icon and select **Update automatically**. Click again to disable it. The setting is off by default and saved per user. You can also opt in with the installer switch -AutoUpdate.

While DeskWidgets is running, the first check runs after 30 seconds and repeats hourly. Only newer stable [GitHub releases](https://github.com/agenciaRSE/deskwidgets/releases/latest) are eligible. Enabling this allows DeskWidgets to download and run code published by this repository. It checks the DLL size, SHA-256, assembly name and version. Widgets restart with your settings intact. If the new process crashes within its first minute, the supervisor attempts to restore the previous version and skips the failed release. Errors go to %APPDATA%\DeskWidgets\error.log.

Users on versions before 1.2.0 need to install this version once from the source ZIP. The option is available only after running install.ps1.

## Smart App Control

Smart App Control (Windows 11) blocks unsigned executables, **even if you compiled them yourself**. That is why the app is not an `.exe`: it is compiled as `DeskWidgets.dll` and opened by `DeskWidgets.ps1`, which loads the assembly in memory inside `powershell.exe` (signed by Microsoft).

- There is no need to turn off Smart App Control (on Windows 11 that cannot be undone).
- It is not a route approved by SAC. If a Windows update closed this gap, the clean alternative is to sign the binary with a publicly trusted certificate (e.g. Azure Artifact Signing) and start it as an `.exe`.

## Usage

- Drag a widget to move it. The position is saved in `%APPDATA%\DeskWidgets\settings.ini`.
- Click **[Arrange](#arrange-widgets)** in **System** to choose a display, spacing and position for visible widgets.
- The pin in the top-right corner keeps that widget above every window, so you can watch it while you work; another click sends it back to the desktop. It is remembered per widget.
  - If Windows or another app leaves a pinned widget behind normal windows, it comes back to the front by itself without taking your focus. It checks when you switch windows, when something changes its order and every second. If something keeps pushing it down, it tries only every 30 s. It does not compete with other windows that are also "always on top".
  - Each case is recorded in `%APPDATA%\DeskWidgets\pin.log` (about 2 × 256 KB at most): what failed, what was covering it, the active app and the previous one, the last change of order and the last system event (sleep, lock, displays, Explorer). Unpinning also records what was covering the widget. Windows does not say which process changed the order, only whether it came from outside. It stores process names and window classes, never titles.
- Right-click a widget, or the tray icon, to show or hide each widget, pin them all on top, start with Windows or exit.
- Under **System → Visible widgets**, click Net, CPU, Codex, Claude or Memory to show or hide a panel. Blue indicators mark visible panels. DeskWidgets remembers your selection across restarts.
- In **CPU** and **System**, **Close** asks for confirmation and requests a normal close of the app’s windows in your session. It never forces a quit. Protected and windowless processes have no button.
- **Memory widget**: each row has its button and all of them ask for confirmation.
  - **Claude Code session**: closes Claude and its processes (MCPs, shells). Only possible when it is idle; while it is working or waiting for your answer it shows "in use". Closing it copies `cd "<project>"; claude --resume <id>` to the clipboard so you can continue the conversation. Those idle for 30 min or more show in amber.
  - **Test browser**: the Chrome that `agent-browser` opens, with the site it had open.
  - **Orphaned MCPs**: MCP servers (`node`) whose parent process no longer exists. Those opened by a live app (Warp, VS Code, Raycast…) are not listed here.
  - **Chrome tabs**: clicking the Chrome row expands one row per process, with the tab, app, frame or extension it runs ("+N" if it shares the process with others), its memory and a **Close** button. The list scrolls with the mouse wheel. Windows does not know which tab runs in each process; Chrome does, in its task manager (`Shift+Esc`): if it is not open, the widget opens it for a moment, reads it and closes it again. "Refresh" reads it again. Closing is the same as "End process" in that task manager: the tab stays open with the "Aw, Snap!" page and loads again when you reload it.
  - **Closing an app** asks its windows to close (Chrome saves the tabs) and ends whatever is left. If it is the terminal where Claude Code sessions run, the warning says so.
  - **Pausing kDrive** closes it (freeing its RAM) and reopens it by itself at the time shown. The time is saved in `settings.ini`: if the widgets restart, the pause goes on; if you close them with "Exit", kDrive reopens first. If you open it yourself earlier, the pause is forgotten.
  - **Extensions**: shows how many extensions are on in the main profile and how much RAM their processes use. The first time it says "Set up": in `chrome://extensions/shortcuts`, under "Disable All Extensions" › "Activate the extension", set `Ctrl+Shift+8` (the "In Chrome" scope is fine: Chrome does not allow "Global" for this action). After that, the button brings a window of your Chrome to the front for a moment and presses the shortcut. It checks in the extension's storage that the state changed and, if not, tries another window (in case it belonged to a profile without the extension). Then it takes you back to the app you were in. The extension turns off everything that is not on its allowlist, or turns it back on.
- **Free up memory…** (button in the memory widget or tray menu): a panel with a fresh scan in two blocks.
  - **Recommended · safe**, already ticked: orphaned MCPs, test browsers and Claude Code sessions idle for 30 min or more.
  - **More options**, not ticked, from least to most disruptive: recent sessions, pausing kDrive for 1 h, turning off Chrome extensions and closing apps. It does not offer the terminal where Claude Code sessions run.
  - The button shows how much you are about to free. When it finishes it shows the RAM before and after, copies the commands to resume the closed sessions and says when kDrive is back.
- **Memory alert**: if RAM stays at 85% or more for 30 s, a tray balloon shows what uses the most and what can be freed safely. Clicking it opens the panel. It does not repeat until RAM drops below 80%, and at most once every 20 min. Turn it off in the menu: "Alert when memory goes over 85%".
- **Analyze with Claude** (system widget or menu): sends Claude the state of the PC, the processes that use the most and the network with the devices on the LAN, and returns a diagnosis with actions (close processes, block a device on the router), in the language of the widgets. It uses your subscription through Claude Code in headless mode (`claude -p`), with no API key.

## How it works

Everything is read with native APIs, without launching `netsh`, `typeperf` or WMI:

| Data | Source |
|---|---|
| Wi-Fi | `wlanapi.dll` (`WlanQueryInterface`) |
| Traffic | differences of `NetworkInterface.GetIPStatistics()` |
| Devices | ping sweep of the /24 every 3 min, then the ARP table (`GetIpNetTable`) |
| CPU, GPU, disk | PDH with counter paths in English (`PdhAddEnglishCounter`), so it works on Windows in any language |
| RAM, uptime | `GlobalMemoryStatusEx`, `GetTickCount64` |
| Claude usage | `~/.claude/projects/**/*.jsonl` transcripts, read incrementally (only the new bytes of each file) |
| 5-hour / weekly limits | `sub-meter` plugin from better-claude (`~/.claude/plugins/store/sub-meter_*.json`: `percentUsed` + `resetsAt`) |
| Processes and memory (memory widget) | `NtQuerySystemInformation(SystemProcessInformation)`: every process with its parent, creation date and **private working set** (the "Memory" column of Task Manager) in a single call. Every 3 s, ~6 ms |
| Command line | `NtQueryInformationProcess` (class 60), only for chrome, claude and node, cached by PID + creation date |
| Tabs of each Chrome process | UI Automation on Chrome's task manager ("Tabs & extensions" tab): each row gives the task and the PID; rows without a PID belong to the process above. Recognizes Chrome in English, Spanish and Catalan |
| State of the extensions | `Secure Preferences` (enabled ones), `Preferences` (shortcut) and the LevelDB log of the extension's `chrome.storage.sync` (`isDisablingOtherExts`) |

The cost in the Claude widget is the **equivalent at API prices** (input/output/cache per model family), not what you pay with the subscription; it shows the real value of your usage.

## Limits

- No temperatures: Windows only exposes them to processes with administrator rights or to the manufacturer's drivers.
- In desktop mode, Win+D hides the widgets like any other window.
- The device scan only covers the /24 of your IP; those that do not answer ARP do not show up.
- There is no bandwidth per process (it requires ETW): "Heaviest apps" sorts by RAM/CPU.
- The memory widget does not "clean" RAM by emptying working sets or the standby list: that is cosmetic (Windows fills it again) and the latter requires administrator rights. It frees memory by closing things.
- Chrome does not tell from the outside which tab runs in each process (the command line has no URL, `chrome.processes` only exists in Dev/Canary and the debugging port is blocked on the normal profile): it is read from its task manager, which needs the "Process ID" column (on by default). A Chrome update that changes that window can break the reading; then the reason and "Retry" are shown. It does not let you turn off extensions from the outside either: that is why Disable All Extensions is used. It only acts on the main profile (the one you used last).
- Memory and Claude analysis can force a process to quit; for a Claude Code session nothing is lost (the history is already saved), but anything an app has not saved is, if it does not respond to a normal close.
- The 5-hour and weekly bars only refresh while Claude Code is running (it is what updates the `sub-meter` file).
- If a crash leaves that file full of null bytes, sub-meter no longer rewrites it. The widget detects it, moves it to `%TEMP%\sub-meter_*.corrupt.json` and shows "rebuilding…" until sub-meter creates a new one (seconds, with Claude Code open).

## Structure

```
build.ps1           Compiles src\*.cs → DeskWidgets.dll (csc.exe from .NET Framework 4.8)
DeskWidgets.ps1     Launcher: loads the .dll in memory inside powershell.exe
install.ps1         Installs/uninstalls per user (-Uninstall)
src\Lang.cs         Language: L.T("English", "Español"), percentages and times
src\Widget.cs       Base: borderless window, DPI-aware, drawing helpers, buttons/zones
src\PinGuard.cs     Watches pinned widgets: detects when they fall behind and logs the context
src\NetWidget.cs    Connection widget
src\CpuWidget.cs    CPU, logical processors and process ranking
src\PcWidget.cs     System widget (+ closing apps, + analysis button)
src\CodexWidget.cs  Codex panel and interactive robot
src\CodexUsage.cs   Incremental JSONL session reader
src\Updates.cs      Optional automatic updates
src\ClaudeWidget.cs Claude usage widget
src\MemWidget.cs    Memory widget (+ kDrive pause, + Chrome extensions)
src\ChromeTabs.cs   Reads Chrome's task manager (tabs of each process)
src\MemScan.cs      Process list, grouping by app/session and closing groups
src\FreePanel.cs    "Free up memory" panel (suggestions, progress, result)
src\Advisor.cs      Analysis with Claude (prompt, JSON schema, closing processes)
src\Native.cs       P/Invoke (WlanAPI, PDH, ARP, memory, DWM)
src\Program.cs      Startup, tray, menu, single process
docs\*.png          README screenshots (English and Spanish)
```

## License

[MIT](LICENSE). The `sub-meter` plugin belongs to [better-claude](https://github.com/midudev/better-claude) (MIT, midudev) and is not included here.

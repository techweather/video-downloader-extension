# Native UI rewrite — plan

*Decided 2026-10-14. This replaces the PyQt5 window with fully native apps. Read this before any UI work so we don't drift back to Qt.*

## Decision

dlwithit splits into a **headless Python engine** and **native shells**:

```
┌─────────────────────┐   ┌─────────────────────┐   ┌──────────────────┐
│  Mac app (SwiftUI)  │   │ Windows app (WinUI3)│   │ Browser extension│
└──────────┬──────────┘   └──────────┬──────────┘   └────────┬─────────┘
           └──────────── local API (localhost:5555) ─────────┘
                                     │
                   ┌─────────────────┴─────────────────┐
                   │  dlwithit engine (Python, no UI)  │
                   │  yt-dlp · ffmpeg · deno · encoder │
                   └───────────────────────────────────┘
```

- **Engine** stays Python because yt-dlp is Python. Each native app bundles it and launches it in the background; users never see it.
- **Mac:** SwiftUI, built with the latest Xcode. Standard controls pick up Liquid Glass automatically on macOS 26+ and look like regular macOS on older versions.
- **Windows:** WinUI 3 (Windows App SDK), Microsoft's recommended native framework. Mica backdrop on Windows 11, solid fallback on Windows 10.
- **The UIs stay thin.** Every decision (format choice, routing, encode or not, error wording) lives in the engine. A UI only displays what the engine reports and sends what the user asked for. This keeps the cost of maintaining two UIs down.

### Rejected

- **Qt 6 (PySide6).** Closer to native than Qt 5, but never real Liquid Glass, so it would mean another migration later.
- **Tauri / Electron.** The UI is a web page, so glass and Mica are imitations.
- **Flutter.** Draws its own controls, which brings back the hand-tuned spacing problem.

## Support floor

| Platform | Minimum | Notes |
|---|---|---|
| macOS | **14 Sonoma** | Gets `MenuBarExtra`, `SMAppService`, `@Observable`. Custom glass is gated with `if #available(macOS 26, *)` and falls back to `.ultraThinMaterial`. Prefer system components over custom glass, because macOS 27's clear/tinted slider only adjusts system components. |
| Windows | **Windows 10 1809** | Confirm against the exact Windows App SDK package chosen at setup. Mica is Windows 11 only. |

## Built-in replacements for current workarounds (Mac)

| Today | Native |
|---|---|
| osascript notifications, unreliable (#15) | `UNUserNotificationCenter` |
| osascript login item (#17) | `SMAppService` |
| pyobjc activation-policy toggle, tray (#17) | `MenuBarExtra` + `NSApp.setActivationPolicy` |
| `dlwithit://` handler (#8) | `onOpenURL` |
| Settings stacked at the top of the window | `Settings` scene (⌘,) + toolbar gear |

## Dev setup

- **Mac:** full Xcode from the App Store. This machine has only Command Line Tools today.
- **Windows:** no Windows dev machine. Plan: a Windows 11 ARM virtual machine on this Mac (Parallels for the least friction; VMware Fusion is free for personal use). Visual Studio + Windows App SDK run inside it. Turn on the Windows OpenSSH server so Claude can build and run tests over `ssh` from the Mac. Sam's Windows 11 PC is for real-hardware checks only, not development.
- Step-by-step VM setup, build commands and the first-run checklist: [windows/BUILD.md](windows/BUILD.md).

## Phases

1. ~~**Lock the decision and set up.**~~ Done 2026-10-14.
2. ~~**Pick a visual direction.**~~ Done 2026-10-14. Chosen: **A** (toolbar + list) with a **List | Gallery** switch from C, the **B** menu bar panel, settings in a **gear popover (S2)** backed by a **Settings window (S1, ⌘,)**. Clear lives in the "Finished" section header and Edit › Clear Finished (⌘K). Paste-a-link is a toolbar **+** and ⌘V, not a field. Canvas: https://claude.ai/artifact/1XuAFcXoTsQJwT3jNytMva
3. ~~**Separate the engine**~~ Done 2026-10-14 (`headless-engine` branch). `core/events.py` replaces QThread/pyqtSignal; `core/engine.py` owns jobs, picks and settings; `core/library.py` keeps download history; `api/flask_server.py` serves `/app/…` plus a live event stream (contract: [ENGINE_API.md](ENGINE_API.md)); `engine_main.py` runs it headless. The Qt app still works unchanged on the same workers.
4. **Build the Mac app** — feature parity reached 2026-10-14, pending Sean's hands-on test. Queue, Gallery/library, thumbnails (Quick Look of the real file), progress, Convert to MP4, paste link, video picker, error details + report, menu bar panel, settings, update check, open at login, Dock toggle, notifications, `dlwithit://` URL scheme. Added 2026-11-03: **Projects** (one folder and sidebar view per job; the rules live in the engine, see ENGINE_API.md, so the Windows app gets them for free; the Mac views are in `ProjectViews.swift`).
5. **Package the Mac app.** Started: `engine.spec` builds the engine (PyInstaller, no Qt) and Release builds embed it in `dlwithit.app/Contents/Resources/engine/`. Done 2026-10-17: `scripts/build_pkg.sh` builds the `.pkg` around the Swift app instead of the Qt app; bundle id is `com.dlwithit.app` (was `com.dlwithit.prototype`), version 1.0.0. Not yet installed on any Mac. Still to do: signing every nested binary + notarization (needs Apple enrollment; hooks are in `build_pkg.sh`), retire the Qt UI, then record the demo and screenshots.
6. **Build the Windows app** in WinUI 3 against the same engine, plus a Windows installer. **Started 2026-11-29 on the Mac, without a Windows machine** (branch `claude/windows-prep`, pushed to GitHub, unmerged). Done and tested: the engine runs on Windows paths (`core/oslayer.py`: `%LOCALAPPDATA%\dlwithit`, `.exe` tools, no console windows, a parent-process check that doesn't kill the parent), with 43 new tests that fake Windows. **Builds in CI since 2026-11-29** (the `windows-build` workflow on GitHub's Windows runners, green at [run 46298472426](https://github.com/techweather/video-downloader-extension/actions/runs/46298472426)): the Python suite passes on real Windows, `engine_windows.spec` builds `dlwithit-engine.exe` and it answers `/app/state` in a smoke test, the Core library's 88 xUnit tests pass, the WinUI 3 app (Windows App SDK 1.8) compiles and publishes, and Inno Setup produces `dlwithit-setup-2.0.0-x64.exe` (203 MB). **Never launched**: no one has opened the app's window, clicked anything, run the installer or tried the extensions on Windows. Start at [windows/BUILD.md](windows/BUILD.md): VM setup, build steps, first-run checklist. Next: on a Windows machine or VM, install the CI's `dlwithit-setup` artifact and work through the BUILD.md first-run checklist.

## Running it (development)

- **Debug build** (Xcode ⌘R, or `xcodebuild -project mac/dlwithit.xcodeproj -target dlwithit -configuration Debug SYMROOT=build build`): the app starts the repo's `.venv/bin/python3.12 engine_main.py` itself, so Python edits only need an app relaunch.
- **Release build**: first `.venv/bin/pyinstaller --noconfirm engine.spec`, then build with `-configuration Release`. The app runs the bundled engine.
- **Installer**: after the Release build, `bash scripts/build_pkg.sh` → `dist/dlwithit-installer-v<VERSION>.pkg`.
- **Engine alone**: `DLWITHIT_TOKEN=devtoken .venv/bin/python3.12 engine_main.py`, then `curl -H 'X-Dlwithit-Token: devtoken' localhost:5555/app/state`.
- Only one thing can own port 5555. If the old Qt dlwithit is running, the new app says so and waits for you to quit it. While the Qt app is installed in /Applications, the extension's `dlwithit://wake` link opens **it**, not the new app.
- Engine output goes to `~/Library/Application Support/dlwithit/engine.log`; the library is `library.sqlite3` beside it.
- File bookmarks for moved-file tracking live in `bookmarks.plist` beside it (keyed by download id).

## Testing it as Claude (what works on this Mac)

- **Clicks and keys** work through computer-use: background `app_*` tools for buttons, foreground `computer_batch` for keystrokes such as ⌘V and Space. Convert window coordinates as screen points × (1456 ÷ 3008) for the foreground frame.
- **Menus never open from Claude's clicks**: right-click menus, the menu bar panel, `Menu` buttons such as Save to and Sort. Change `@AppStorage` settings with `defaults write com.dlwithit.app <key> …` to check what a menu would do, and leave the real click to Sean. The app's main menu bar works via `app_menu`.
- **Screenshots**: the computer-use screenshot sometimes comes back black or misses windows. `screencapture -x` plus `sips` cropping is reliable.
- **Every rebuild changes the app's ad-hoc signature**, so macOS may ask again for Downloads-folder access. That's Sean's to answer, and it blocks the window until he does. Signing will fix it.
- **System log**: use `/usr/bin/log show …`. Bare `log` is a zsh builtin here.
- **The extension itself** can't be triggered by Claude, because extension shortcuts and context menus live outside the page. To exercise the app side, POST the same payloads to `localhost:5555/download`, or run the extension's scan code in a page through Claude in Chrome's `javascript_tool`.
- Only one app can own port 5555. Quit the old Qt dlwithit, or a dev `native_app.py`, before testing. A stray dev Qt process shows up as `Python … native_app.py`.

## Open questions

- Event stream transport: Server-Sent Events on the existing Flask server is the lean default. Revisit only if it falls short.
- ~~Windows installer format~~ — decided 2026-11-29: Inno Setup, see below.
- ~~Windows browser-extension wiring~~ — decided 2026-11-29: the extensions only use `localhost:5555` and `dlwithit://wake`; no native messaging. See [windows/EXTENSION_WIRING.md](windows/EXTENSION_WIRING.md).

## Windows installer (decided 2026-11-29)

**A classic per-user installer built with Inno Setup** (`windows/installer/dlwithit.iss`), around an **unpackaged** WinUI 3 app that carries its own .NET 8 and Windows App SDK (self-contained). Not MSIX, because:

- **MSIX won't install unsigned.** Windows refuses an MSIX unless its certificate is trusted, so every tester would first import a certificate by hand. An unsigned Inno installer only gets a SmartScreen warning ("More info › Run anyway"), the Windows version of right-click › Open on an unsigned `.pkg`. That matters while there's no code-signing certificate (Apple enrollment is on hold for the same reason).
- **MSIX puts the app in a container.** File writes to AppData and registry writes get redirected per package. The engine is a separate Python process that writes `%LOCALAPPDATA%\dlwithit\engine.json`, the library and settings, and the app writes the `Run` key and the `dlwithit://` key. All of that just works unpackaged and would need checking, and likely workarounds, packaged.
- **No admin prompt either way**: Inno installs per user to `%LOCALAPPDATA%\Programs\dlwithit` and writes only `HKCU`.
- **Simple and free**: one script, builds in CI (`iscc`), proper uninstaller, upgrades in place.

**WiX** (MSI) was the other classic option: more ceremony than this app needs, and per-user MSIs are awkward. **MSIX stays possible later** for the Microsoft Store; the app code doesn't assume either way except `StartupRegistration` (Run key) and `ProtocolRegistration`, which an MSIX build would swap for `StartupTask` and a manifest protocol.

## Decisions made while Sean was away (2026-11-29, Windows prep)

Sean was travelling; these are the calls a normal Windows app would make. Each is easy to reverse.

1. **Branch**: new worktree `claude/windows-prep`, cut from local `main` at `4ad6da0`. Not merged, not pushed.
2. **Data folder**: `%LOCALAPPDATA%\dlwithit` (Local, not Roaming: the library holds paths on this PC's disks). The engine previously guessed `%APPDATA%` for Windows; never shipped, so nothing to migrate.
3. **Settings file on Windows**: `%LOCALAPPDATA%\dlwithit\settings.json`, not a `.dlwithit_settings.json` dotfile in the home folder (there's no Qt app to share it with). macOS keeps the dotfile.
4. **Logs on Windows**: `%LOCALAPPDATA%\dlwithit\logs\` (macOS keeps `~/Library/Logs/dlwithit`); `engine.log` sits beside the library as on the Mac.
5. **Default save folder**: the Windows *Downloads* known folder (follows it if the user moved it to another drive) `\dlwithit`.
6. **Engine process**: a console `dlwithit-engine.exe` started with `CreateNoWindow`, so no window ever shows and its output reliably goes to `engine.log`. Every ffmpeg/ffprobe/exiftool it starts gets `CREATE_NO_WINDOW` so no black windows flash.
7. **x64 only** for the first release; Windows on ARM runs it emulated (that's also how the ARM VM will run it).
8. **ffmpeg: the GPL build** (BtbN). The LGPL build lacks libx264, which Convert to MP4 needs. Same situation as the Homebrew ffmpeg in the Mac `.pkg`; it needs a licence note (open question 6).
9. **No native-messaging host** on Windows: nothing in either extension uses native messaging.
10. **Installer**: Inno Setup, per user (section above). Its last page offers "Open dlwithit when I sign in", ticked.
11. **Closing the window** keeps dlwithit running in the notification area while that icon is on (the Mac menu bar equivalent); with the icon off, closing quits, as Windows users expect.
12. **"Show in Dock"** has no Windows equivalent, so Settings has "Show in the notification area" instead.
13. **Menu bar panel** → a small borderless panel above the clock (acrylic on Windows 11), opened by a left click on the notification-area icon; right click gives Open / Quit. Its icon is a white or black version of the menu bar glyph, following the taskbar theme.
14. **Mac menu bar commands** → toolbar buttons plus a "More" (…) menu, with Ctrl in place of ⌘ (Ctrl+V, Ctrl+L, Ctrl+Shift+N, Ctrl+K, Ctrl+1/2, Ctrl+,).
15. **Quick Look** doesn't exist on Windows: Space and Enter open the file. Thumbnails use the shell's own thumbnail of the real file.
16. **Moved-file tracking** (`bookmarks.plist`, macOS bookmarks) has no simple Windows equivalent; skipped. "Missing", Locate… and Remove Missing still work.
17. **`dlwithit://wake`**: on a cold start it opens the app and its window (like the Mac); to an app that's already running it does nothing. A second launch from Start brings the existing window forward (single instance).
18. **App-only preferences** (view, sort, notification-area icon, notifications) in `%LOCALAPPDATA%\dlwithit\app-prefs.json`; an unpackaged app has no `ApplicationData` settings store.
19. **Core library with no NuGet packages** (its own small `ObservableObject`/`RelayCommand`), so it builds and tests anywhere with just the .NET SDK.
20. **CI** is manual-trigger only, and its Python test step doesn't fail the run until the suite has passed once on Windows.
21. **Fixed in passing**: the error report's Windows-username redaction never worked (its regex excluded the letter "s"), so a Windows user's report would have carried their username. Now redacted on any drive letter, with tests.

## Open questions for Sean

1. ~~**Next step**: VM first, or push and run CI first?~~ Decided 2026-11-29: Sean approved pushing; CI is green. What's left needs a real Windows desktop: set up the VM (BUILD.md §1) or borrow a Windows PC, install the CI's `dlwithit-setup` artifact, and run the first-run checklist.
2. **Code signing on Windows**: without an Authenticode certificate every download gets a SmartScreen warning. Options: live with it for now (like the unsigned Mac `.pkg`), buy an OV certificate (~$200–400/year, still builds reputation slowly), or Azure Trusted Signing (~$10/month, needs an identity check).
3. **Chrome shortcuts on Windows**: `extension_chrome/manifest.json` only sets `mac` keys, so Windows users get no default shortcut. Add `"default": "Ctrl+Shift+1"` / `"Ctrl+Shift+2"`? (Extension change, so not done here.)
4. **Firefox `nativeMessaging` permission** is declared but unused. Drop it at the next extension release? (AMO reviewers may ask about it.)
5. **The extension's 4-second wait** after `dlwithit://wake` may be short for a Windows cold start (.NET + engine, plus a Defender scan on first run). If testing shows it, poll `/health` for up to ~10 s instead (both extensions).
6. **ffmpeg licence note**: the bundled ffmpeg is GPL (Mac and Windows). Add a "Third-party software" line to the README/About with a link to ffmpeg's source?
7. **Windows icon**: the Mac's rounded-square icon is reused for Windows (`scripts/make_windows_ico.py`). Fine, or do you want a Windows-style mark (no squircle plate)?
8. **Native ARM64 build** later (needs ARM64 ffmpeg/deno and `curl_cffi` wheels), or x64 under emulation is enough?
9. **Release assets**: the update check sends Windows users to the same GitHub release page; each release then needs the Windows `.exe` next to the Mac `.pkg`.
10. **Microsoft Store / winget** listing later? Both are free-ish distribution and help with SmartScreen; the Store would mean an MSIX build.

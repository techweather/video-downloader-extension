# Building dlwithit for Windows

> **⚠️ It builds, but nothing has been launched.** Written on 2026-11-29 on a Mac with no Windows machine. Since then the `windows-build` CI workflow compiles it on GitHub's Windows runners, green at [run 46298472426](https://github.com/techweather/video-downloader-extension/actions/runs/46298472426). That covers the Python suite on real Windows, the PyInstaller engine plus an HTTP smoke test, the Core library's xUnit tests, the WinUI 3 publish and the Inno Setup installer. Nobody has opened the app's window, clicked anything, run the installer or tried the browser extensions on Windows. Expect runtime fixes on the first launch (likely spots at the end).

## What's here

| Path | What |
|---|---|
| `windows/dlwithit.sln` | Solution: the three projects below |
| `windows/dlwithit.Core/` | Plain `net8.0` library, no WinUI: engine API client, live event stream, engine launcher, models, view models. Builds and tests on any OS. |
| `windows/dlwithit.Core.Tests/` | xUnit tests for it (`dotnet test`) |
| `windows/dlwithit.App/` | The WinUI 3 app (Windows App SDK 1.8, unpackaged, self-contained) |
| `windows/installer/dlwithit.iss` | Inno Setup installer script |
| `windows/scripts/register-protocol.ps1` | Registers `dlwithit://` by hand for testing |
| `windows/VENDOR.md` | ffmpeg / deno / exiftool for the engine: where from, licences |
| `windows/EXTENSION_WIRING.md` | How the browser extensions reach the app on Windows |
| `engine_windows.spec` | PyInstaller recipe for `dlwithit-engine.exe` |
| `requirements-engine.txt` | The engine's Python packages without Qt/pyobjc |
| `.github/workflows/windows-build.yml` | CI: engine tests + build + smoke test, Core tests, app publish, installer. Manual trigger, not pushed yet. |

## 1. Set up the Windows VM (once)

On the Mac (Apple Silicon), Windows 11 **ARM64** in a VM. It runs x64 programs through emulation, so it can build and run the x64 app and engine.

1. **VM software.** Parallels Desktop (least friction; installs Windows 11 for you from its first-run screen) or VMware Fusion Pro (free for personal use; download the Windows 11 ARM ISO from Microsoft's "Download Windows 11 Arm64" page). Give it 4+ cores, 8 GB RAM, 128 GB disk.
2. **Windows Update** until nothing's left, and turn on **Developer Mode** (Settings › System › For developers).
3. **Visual Studio 2022 Community** (free) with the workloads:
   - **.NET desktop development**, and under *Optional* tick **Windows App SDK C# Templates**
   - (that also installs the .NET 8 SDK and a Windows 11 SDK)
4. **Python 3.12** from python.org (x64 installer; tick "Add python.exe to PATH"). The x64 build matters: the engine build should be x64 to match the app and the CI.
5. **Git for Windows**, then clone the repo, e.g. into `C:\src\dlwithit`, and check out the branch (`claude/windows-prep` until it's merged).
6. **Inno Setup 6** from jrsoftware.org (for the installer only).
7. **OpenSSH server**, so Claude can build over `ssh` from the Mac:
   ```powershell
   # PowerShell as Administrator
   Add-WindowsCapability -Online -Name OpenSSH.Server~~~~0.0.1.0
   Start-Service sshd
   Set-Service -Name sshd -StartupType Automatic
   # Make PowerShell the ssh shell (cmd.exe is the default)
   New-ItemProperty -Path "HKLM:\SOFTWARE\OpenSSH" -Name DefaultShell -Value "C:\Program Files\PowerShell\7\pwsh.exe" -PropertyType String -Force
   ```
   (Install PowerShell 7 first with `winget install Microsoft.PowerShell`, or point DefaultShell at `C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe`.)
   Then from the Mac: `ssh <windows-user>@<vm-ip>` (`ipconfig` in the VM shows the IP; Parallels also gives the VM a `.shared` hostname). For key login, append the Mac's `~/.ssh/id_ed25519.pub` to `C:\Users\<you>\.ssh\authorized_keys` (for an admin account it goes in `C:\ProgramData\ssh\administrators_authorized_keys` instead, with only Administrators and SYSTEM allowed to read it).
8. Optional, for the extension check: install Chrome and Firefox in the VM.

## 2. Build and run

All commands from the repo root in PowerShell.

### Engine (Python)

```powershell
py -3.12 -m venv .venv
.venv\Scripts\python -m pip install -r requirements-engine.txt
.venv\Scripts\python -m pytest -q -m "not slow" --ignore=tests/test_real_downloads.py
```

Run it alone and poke it:

```powershell
$env:DLWITHIT_TOKEN = "devtoken"
.venv\Scripts\python engine_main.py
# another window:
curl.exe -H "X-Dlwithit-Token: devtoken" http://127.0.0.1:5555/app/state
```

Its files go to `%LOCALAPPDATA%\dlwithit\` (`engine.json`, `library.sqlite3`, `settings.json`, `logs\`).

Bundled engine (needs `windows\vendor\` filled in first, see VENDOR.md):

```powershell
.venv\Scripts\python -m PyInstaller --noconfirm engine_windows.spec
# → dist\dlwithit-engine\dlwithit-engine.exe
```

### App (C#)

```powershell
dotnet test windows\dlwithit.Core.Tests                      # Core library tests
dotnet build windows\dlwithit.App -c Debug -p:Platform=x64   # or open windows\dlwithit.sln in Visual Studio, pick x64, F5
```

A Debug build finds the engine by walking up to the repo root and using `.venv\Scripts\python.exe engine_main.py` (set `DLWITHIT_PYTHON` to use another interpreter). An installed build uses `<install dir>\engine\dlwithit-engine.exe`. Python edits only need an app restart.

### Installer

```powershell
dotnet publish windows\dlwithit.App -c Release -r win-x64 -p:Platform=x64 --self-contained true -o dist\windows-app
.venv\Scripts\python -m PyInstaller --noconfirm engine_windows.spec
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" /DAppVersion=2.0.0 windows\installer\dlwithit.iss
# → dist\dlwithit-setup-2.0.0-x64.exe
```

Or run the **windows-build** workflow on GitHub (Actions › windows-build › Run workflow) once the branch is pushed; it uploads the engine, the app and the installer as artifacts.

## 3. First-run test checklist

Tick these on the first real build. Anything that fails goes back to Claude with what you saw.

**Engine**
- [ ] The quick pytest suite passes on Windows (it was written on macOS; note any failures).
- [ ] `dlwithit-engine.exe` starts with no console window when the app starts it, and `%LOCALAPPDATA%\dlwithit\engine.log` fills up.
- [ ] Quitting the app stops `dlwithit-engine.exe` (Task Manager › Details).
- [ ] Killing the app in Task Manager stops the engine within a few seconds (the `--parent-pid` watch).
- [ ] No black console window flashes during a download, a Convert to MP4, or with metadata set to "Embedded in file".

**App**
- [ ] Opens with Mica on Windows 11 (a solid background on Windows 10), sidebar, toolbar, "Nothing recent".
- [ ] Ctrl+V with a YouTube link in the clipboard downloads it; progress moves; it lands in `Downloads\dlwithit\YouTube\`.
- [ ] YouTube at full quality, no "no JS runtime" warning in `engine.log` (deno bundled).
- [ ] A Vimeo link downloads (curl_cffi made it into the bundle).
- [ ] A WebM converts to MP4 automatically; Convert to MP4 on a finished WebM works.
- [ ] List ↔ Gallery (Ctrl+1 / Ctrl+2) keeps the selection; Sort menu works; right-click menus.
- [ ] Double-click / Enter opens a file; the magnifier button shows it selected in Explorer.
- [ ] New Project (Ctrl+Shift+N), Save in › Other…, rename, delete; downloads land in the project folder.
- [ ] A failed download: ⓘ shows Error Details; Copy Details works; Send Report sends (check the Discord channel).
- [ ] The video picker appears for a page with several videos; titles and thumbnails fill in.
- [ ] Settings (gear › All Settings…, Ctrl+,): every switch sticks after a restart.
- [ ] Notification area: icon matches the taskbar theme (switch light/dark); left click opens the panel by the clock; right click › Quit.
- [ ] Closing the window leaves dlwithit in the notification area; turning the icon off in Settings makes closing quit.
- [ ] Toast "Downloaded" when the window isn't in front; clicking it brings the window back.
- [ ] Open at login: sign out and in; dlwithit starts in the notification area with no window.
- [ ] Start dlwithit a second time from Start: the existing window comes forward, no second copy.

**Browser extensions** (Chrome and Firefox in the VM, loaded unpacked from `extension_chrome\` / `extension_minimal\`)
- [ ] With the app running: right-click a video › dlwithit downloads it.
- [ ] With the app quit: the extension shows "Opening dlwithit…", the browser asks to open dlwithit (Always allow), the app starts and the download goes through. Note how long the cold start takes (the extension waits 4 s).
- [ ] Pick Images works and downloads into the app.

**Installer**
- [ ] SmartScreen warns (unsigned): More info › Run anyway. No admin prompt.
- [ ] Installs to `%LOCALAPPDATA%\Programs\dlwithit`, Start menu entry, opens at the end.
- [ ] Installing again over it (upgrade) works with the app running.
- [ ] Uninstall (Settings › Apps) removes the app, the `dlwithit://` key and the Run entry, and keeps `%LOCALAPPDATA%\dlwithit` and the downloads.

## 4. Where the first launch will probably go wrong

It compiles, so these are now runtime risks: spots that depend on API behaviour that couldn't be checked without running it:

- **H.NotifyIcon** (`Services/TrayIcon.cs`): the `Icon` (System.Drawing.Icon), `ContextMenuMode`, `NoLeftClickDelay`, `LeftClickCommand` and `ForceCreate()` members as used in its WinUI samples. If `Icon` doesn't take a `System.Drawing.Icon`, use `IconSource = new BitmapImage(new Uri(path))`.
- **Event handlers inside DataTemplates** in `PanelWindow.xaml` (a `Window`, not a `Page`). If the XAML compiler won't wire them, move the panel's content into a `Page` like `MainPage`.
- **`Application.Current.Resources["TextFillColorSecondaryBrush"]`** (`Converters.cs`, `Dialogs.cs`): theme brushes live in theme dictionaries; if the lookup throws, read them with `TryGetValue` from `XamlControlsResources`' ThemeDictionaries or set the colours in XAML instead.
- **`Image Source="Assets/dlwithit.ico"`** in the title bar: if an unpackaged app can't resolve it, use `ms-appx:///Assets/dlwithit.ico` or drop the image.
- **Single-instance redirection** in `Program.cs` waits on a `Task.Run`; Microsoft's sample uses `CoWaitForMultipleObjects`. Switch to that if a second launch hangs.
- **Folder/file pickers** can't start in a given folder (`SuggestedStartLocation` only takes known folders), so "start in the old folder" from the Mac app is dropped.

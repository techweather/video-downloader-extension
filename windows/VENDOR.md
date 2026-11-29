# Windows third-party binaries

The Windows engine build (`engine_windows.spec`) bundles a few programs that
aren't Python. They are **not in git**. Download them on the Windows build
machine into `windows\vendor\` (git ignores that folder), or let CI fetch them
(`.github/workflows/windows-build.yml` does this, pinned to the versions below).

Nothing here was downloaded or tested from the Mac. Versions are the ones to
start with; check each one's release page for a newer one when you build.

| File in `windows\vendor\` | What it's for | Where it comes from | Licence | Notes |
|---|---|---|---|---|
| `ffmpeg.exe`, `ffprobe.exe` | Merging video+audio, Convert to MP4, codec and alpha checks | **BtbN FFmpeg-Builds**, the newest `ffmpeg-n<ver>-latest-win64-gpl-<ver>.zip` (the CI looks it up; n9.1 on 2026-11-29) from https://github.com/BtbN/FFmpeg-Builds/releases (the `bin\` folder) | **GPL v3** (the GPL build includes libx264, which Convert to MP4 needs, and libvpx for the alpha check) | Same licence situation as the Homebrew ffmpeg the Mac build ships today. GPL means: say in the README/About that ffmpeg is included under the GPL, and link its source (BtbN's release page has the exact source refs). An LGPL build would avoid that but has no libx264, so Convert to MP4 would break. There's also a `winarm64` build if a native ARM64 engine is ever made. Alternative source: https://www.gyan.dev/ffmpeg/builds/ (x64 only, also GPL v3). |
| `deno.exe` | JavaScript runtime yt-dlp needs for full YouTube format support | **Deno**, `deno-x86_64-pc-windows-msvc.zip` from https://github.com/denoland/deno/releases | **MIT** | ~100 MB+. The Mac build bundles deno for the same reason (CLAUDE.md #24). Without it YouTube still works but with fewer formats and a warning. |
| `exiftool\exiftool.exe` + `exiftool\exiftool_files\` | "Embedded in file" metadata option | **ExifTool by Phil Harvey**, "Windows Executable" `exiftool-<ver>_64.zip`, linked from https://exiftool.org and hosted on SourceForge (`ver.txt` there names the current version; old versions are removed) | **Perl's terms** (Artistic License or GPL, your choice) | The zip holds `exiftool(-k).exe`; rename it to `exiftool.exe` (the `(-k)` makes it wait for a key press). Keep the `exiftool_files` folder beside it, it's the bundled Perl. |

Already covered by pip (`requirements-engine.txt`), listed for the licence notice:

| Package | Licence |
|---|---|
| Python 3.12 (embedded by PyInstaller) | PSF License |
| PyInstaller bootloader | GPL v2 with the bootloader exception (fine to ship) |
| yt-dlp | Unlicense (public domain) |
| curl_cffi (Vimeo needs it) | MIT; bundles curl-impersonate (MIT/curl) and BoringSSL (ISC/OpenSSL-style) |
| Flask, Werkzeug, Jinja2, flask-cors, requests, certifi | BSD / MIT / MPL-2.0 (certifi) |

And on the app side (NuGet, restored at build time):

| Package | Licence |
|---|---|
| Windows App SDK runtime | Microsoft, redistributable (MIT for the SDK source; runtime under the Windows App SDK licence) |
| .NET 8 runtime (when published self-contained) | MIT |
| H.NotifyIcon.WinUI (tray icon) | MIT |

## Architecture

The first Windows build is **x64 only**. That covers Intel/AMD PCs (Sam's
included), and Windows on ARM runs x64 programs through its built-in emulation,
so the Windows 11 ARM VM on the Mac can run it too. A native ARM64 engine would
need ARM64 builds of every row above plus `curl_cffi` wheels for `win_arm64`;
worth checking later, not needed to ship.

## Layout after the build

```
<install dir>\
  dlwithit.exe                 ← the WinUI 3 app
  …app files…
  engine\
    dlwithit-engine.exe        ← PyInstaller output (dist\dlwithit-engine\)
    _internal\
      ffmpeg.exe  ffprobe.exe  deno.exe
      exiftool_bundle\exiftool.exe  exiftool_bundle\exiftool_files\
      …Python, yt-dlp…
```

`engine_main.py` puts `_internal\` first on `PATH` when frozen, so yt-dlp finds
ffmpeg and deno there; `core/encoder.py` and `core/metadata.py` look there too.

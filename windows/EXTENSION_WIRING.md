# How the browser extensions reach the Windows app

*Worked out from `extension_chrome/background.js` and `extension_minimal/background.js` on 2026-11-29. Written on the Mac; none of it has run on Windows yet.*

## What the extensions actually do

Both extensions talk to the app in exactly two ways, and neither is specific to macOS:

1. **HTTP to `http://127.0.0.1:5555`**: `POST /download` (images, videos, video lists) and `POST /classify` (scan results). No auth, open CORS. The engine serves this. Nothing changes on Windows.
2. **`dlwithit://wake`** when that POST fails (app not running): the extension opens the link in a background tab, closes the tab 1.5 s later, shows an "Opening dlwithit…" toast, waits **4 s**, and retries once. The OS hands the link to whichever app registered the `dlwithit` URL scheme. On Windows that's a registry entry (below).

**No native messaging.** Neither extension calls `connectNative` / `sendNativeMessage`. The Firefox manifest still asks for the `nativeMessaging` permission, but nothing uses it. So there's **no native-messaging host manifest and no `NativeMessagingHosts` registry key to write** on Windows (or macOS). Removing the unused permission from the Firefox manifest is a separate extension change, listed under open questions in NATIVE_UI_PLAN.md; this branch doesn't touch the extensions.

## The `dlwithit://` URL scheme on Windows

Registered per user, so no admin rights are needed:

```
HKEY_CURRENT_USER\Software\Classes\dlwithit
    (Default)      = "URL:dlwithit"
    URL Protocol   = ""                       ← this empty value marks it as a URL scheme
HKEY_CURRENT_USER\Software\Classes\dlwithit\DefaultIcon
    (Default)      = "C:\Users\<you>\AppData\Local\Programs\dlwithit\dlwithit.exe,0"
HKEY_CURRENT_USER\Software\Classes\dlwithit\shell\open\command
    (Default)      = "\"C:\Users\<you>\AppData\Local\Programs\dlwithit\dlwithit.exe\" \"%1\""
```

Who writes it:

- **The installer** (`windows/installer/dlwithit.iss`), and removes it on uninstall.
- **The app itself** at every start (`ProtocolRegistration.EnsureRegistered()` in the app): if the key is missing or points at a different exe, it rewrites it. This covers a dev build run from Visual Studio and a user who moved the install folder. It never touches the key if it already points at this exe.
- For a quick manual test without the app: `windows\scripts\register-protocol.ps1 -Exe <path to dlwithit.exe>` (and `-Remove`).

### What the browsers do with it

- **Chrome / Edge**: the first time, a dialog asks "Open dlwithit?" with an "Always allow" checkbox. Same as on the Mac. Once allowed, later wakes are silent.
- **Firefox**: the first time, a dialog asks which application to use and offers "Always use dlwithit". Same as on the Mac.
- Both browsers read `HKCU\Software\Classes` (merged into `HKEY_CLASSES_ROOT`), so a per-user key is enough.

### What the app does when woken

- **Not running**: Windows starts `dlwithit.exe "dlwithit://wake"`. The app starts the engine straight away (before building the window) so the extension's retry 4 s later finds port 5555 open, and starts hidden in the tray, the same as the Mac app, which just launches on `dlwithit://wake`.
- **Already running**: a second `dlwithit.exe` starts, finds the first one through `AppInstance.FindOrRegisterForKey("dlwithit-main")`, hands it the activation (`RedirectActivationToAsync`) and exits. The running app ignores `wake` (it's already serving the port).

### Risk: the 4-second wait

The extension retries once, 4 s after the wake link. A cold start on Windows is .NET + Windows App SDK + a PyInstaller engine importing yt-dlp, and the very first launch also gets a Defender scan of the engine folder. That may take longer than 4 s on a slow PC. If it does, the user sees "Couldn't connect to dlwithit" and the second try works. Fixes, if first-run testing shows it's a problem: open at login (on by default in the installer's last page), or lengthen the extension's wait / poll `/health` for up to ~10 s (an extension change, both browsers). Listed in NATIVE_UI_PLAN.md's open questions.

## Keyboard shortcuts in the extensions on Windows

- **Firefox** (`extension_minimal/manifest.json`): `default` is Ctrl+F1 / Ctrl+F2, so Windows gets those.
- **Chrome** (`extension_chrome/manifest.json`): only a `mac` key is set (⌘⌃1 / ⌘⌃2), so on Windows **there's no default shortcut**; users would set one in `chrome://extensions/shortcuts`. A `"default"` key (e.g. Ctrl+Shift+1 / Ctrl+Shift+2; Chrome only allows Ctrl/Alt combos with a letter or digit) would fix that. Extension change, so it's an open question rather than done here.

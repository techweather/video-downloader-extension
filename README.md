# dlwithit

Save the videos and images you find on the web. Right-click a page, pick what you want, and it lands in a folder on your Mac.

**macOS 14 or later** &nbsp;|&nbsp; **Chrome** &nbsp;|&nbsp; **Firefox 140 or later**

<!-- DEMO VIDEO: replace the line below with ![Demo](assets/screenshots/demo.mp4) or a GitHub CDN URL once recorded -->
<!-- ![Demo](assets/screenshots/demo.mp4) -->

![The dlwithit window with a project open: downloads waiting, downloading, converting and finished](assets/screenshots/app-window.png)

![The same downloads as a gallery](assets/screenshots/gallery.png)

<!-- Uncomment once captured: ![The right-click menu](assets/screenshots/context-menu.png) -->

---

## What it does

dlwithit has two parts: a **browser extension** that finds the media on a page, and a **Mac app** that downloads it. It works with YouTube, Vimeo, Instagram, TikTok and hundreds of other sites, and it also finds video files buried in pages that your browser won't let you save.

It's made for designers, filmmakers and anyone gathering visual reference.

## Install

1. Open **dlwithit-installer-v2.0.0.pkg**.
2. This version isn't signed by Apple yet, so macOS will stop it the first time. Right-click the installer and choose **Open**, then **Open** again. (If that doesn't work, see [Troubleshooting](#troubleshooting).)
3. Choose your browsers (Chrome, Firefox, or both) and finish the installer.
4. Your browser opens and asks to add the **dlwithit Connector** extension. Click **Add**.
5. Open dlwithit. If macOS asks to let it use your Downloads folder, click **Allow**.

The dlwithit icon now sits in your menu bar. Everything it needs (yt-dlp, ffmpeg) is built in.

## Using it

### Right-click a page

Right-click anywhere on a web page and choose one of the two dlwithit items:

| Menu item | What it does |
|---|---|
| 🏞️ **Image Picker** | Click the images you want. |
| ▶️ **Video Download** | Finds the videos on the page and downloads them. |

> **Embedded players (Vimeo, YouTube):** right-click just *outside* the player frame. Right-clicking the video itself opens the player's own menu, which doesn't have dlwithit in it.

**Keyboard shortcuts** do the same thing, and are faster once you know them:

| | Chrome | Firefox |
|---|---|---|
| 🏞️ Image Picker | `⌘ ⌃ 1` | `⌘ F1` |
| ▶️ Video Download | `⌘ ⌃ 2` | `⌘ F2` |

On some keyboards Firefox's shortcuts need `fn` too (`fn ⌘ F1`). You can change them at `chrome://extensions/shortcuts` or, in Firefox, `about:addons` › gear icon › Manage Extension Shortcuts.

### Image Picker

A **Pick Images · Done** pill appears at the top of the page. Hover an image to see its size, and click to download it. dlwithit grabs the largest version the page offers.

Where several images are stacked on top of each other (slideshows, hover effects), clicking opens a panel of thumbnails: pick the ones you want, or **Download All**.

Press **Esc** or click **Done** when you're finished.

### Video Download

A **Video Download · Scanning…** pill shows while dlwithit looks through the page. If it finds one video, it downloads it. If it finds several (a playlist, or a portfolio page full of players), the app shows a list: tick the ones you want and click **Download**.

**Apple product pages** (apple.com/imac, /mac-mini and so on) work too: dlwithit fetches the full-size animation files behind the page.

### No extension? Paste a link

Copy a link and press **⌘V** in the dlwithit window, or click **+** in the toolbar (**⌘L**). Handy for links from Slack or Messages, or if you use Safari or Edge.

## The app window

**Recent** shows this session's downloads. **Library** keeps everything you've ever downloaded, even after you clear Recent (**⌘K**). The sidebar also has **Downloading**, **Needs Attention** (failed or missing files), and one entry per site.

- **Projects:** pick or make one at the top of the sidebar. While a project is open, everything you download goes into its own folder.
- **List or Gallery:** switch with the toolbar buttons, **⌘1** or **⌘2**. In Gallery, choose Fill or Fit for the thumbnails.
- **Sort:** the ↑↓ button sorts by date, name, size, site or kind.
- **Quick Look:** select something and press **Space**. Double-click to open it.
- **Right-click** an item for Show in Finder, Copy Original Link, Retry and more.
- **Convert to MP4:** some sites serve WebM video, which QuickTime and Premiere can't open. dlwithit converts it to MP4 automatically. If it didn't (you turned that off, or downloaded a `.webm` directly), click **Convert to MP4** on the item.
- **See-through videos stay as they are.** Videos with a transparent background stay `.mov` or `.webm`, because converting to MP4 would lose the transparency.
- **Missing files:** if you move or delete a download, dlwithit follows it where it can. If it can't, the item is marked **Missing**. Right-click › **Locate…** to point it at the file, or **Remove Missing…** to clear them out. Nothing on disk is touched.
- **Something failed?** Right-click › **Error Details…** explains what went wrong. **Send Report** shares the error and the link with the developer, nothing else.

### Menu bar

Click the menu bar icon for a small panel: what's downloading, what just finished, where files are saved, and a button to open the main window.

### Settings

Click the gear in the toolbar for the common settings, or press **⌘,** for all of them:

| Setting | |
|---|---|
| **Save to** | `~/Downloads/dlwithit` unless you choose another folder. |
| **Organize by site** | Puts each site's downloads in its own subfolder. |
| **Metadata** | Records where each file came from: **None**, **Embedded in file**, or **Sidecar files** (kept in a `_metadata` folder next to the download). |
| **Convert WebM to MP4 automatically** | On by default. |
| **Keep the original file** | Keeps the `.webm` next to the MP4. |
| **Show in menu bar / Show in Dock** | Where dlwithit appears. |
| **Open at login** | Starts dlwithit quietly in the menu bar when you log in. |
| **Notify when downloads finish** | A macOS notification for each finished download. |

## Updating

dlwithit checks for new versions. When one is out, Settings shows **Get 2.x.x**: click it, download the new installer from GitHub, and run it. Your library and settings stay.

The download engine (yt-dlp) is built into the app, so it updates when dlwithit does.

## Troubleshooting

**"dlwithit can't be opened because it is from an unidentified developer"**
Right-click the installer (or the app) › **Open**, then **Open**. You only need to do this once. If there's no Open button, go to System Settings › Privacy & Security, scroll down to the message about dlwithit, and click **Open Anyway**.

**The browser didn't ask to add the extension**
Firefox: drag the `.xpi` file from `/Applications/dlwithit.app/Contents/Resources/extensions/firefox` onto a Firefox window. Chrome: open `chrome://extensions`, turn on **Developer mode**, click **Load unpacked** and choose `/Applications/dlwithit.app/Contents/Resources/extensions/chrome`. (To see inside the app, right-click it › Show Package Contents.)

**"Add-on appears to be corrupt" in Firefox**
Your Firefox is too old. dlwithit needs Firefox 140 or later: Help › About Firefox.

**Nothing happens when I use the extension**
dlwithit should open by itself. If it doesn't, open it from Applications and try again.

**Video Download finds nothing**
Some pages only load their video once you get to it. Scroll to the video, let it play for a few seconds, and try again.

**A site refuses the download**
Some sites block downloads, and private or removed posts can't be fetched. Error Details explains which. If a big site like YouTube suddenly stops working, a dlwithit update usually fixes it.

---

## For developers

The Python engine (`engine_main.py`, `core/`, `api/`) does all the downloading and runs headless behind a local API on `localhost:5555` ([ENGINE_API.md](ENGINE_API.md)). The SwiftUI app in `mac/` is the interface. See [NATIVE_UI_PLAN.md](NATIVE_UI_PLAN.md) for the architecture.

**Run from source** (needs Xcode, Python 3.12 and `brew install ffmpeg deno`):

```
python3.12 -m venv .venv
.venv/bin/pip install -r requirements.txt
xcodebuild -project mac/dlwithit.xcodeproj -target dlwithit -configuration Debug SYMROOT=build build
open mac/build/Debug/dlwithit.app
```

A Debug build starts the repo's `.venv` engine itself.

**Build the installer:**

```
.venv/bin/pyinstaller --noconfirm engine.spec
xcodebuild -project mac/dlwithit.xcodeproj -target dlwithit -configuration Release SYMROOT=build build
bash scripts/build_pkg.sh
```

**Load the extensions unpacked:** Chrome › `chrome://extensions` › Developer mode › Load unpacked › `extension_chrome/`. Firefox › `about:debugging#/runtime/this-firefox` › Load Temporary Add-on › `extension_minimal/manifest.json`.

**Tests:** `.venv/bin/pytest -q -m "not slow" --ignore=tests/test_real_downloads.py`

## Built with

[SwiftUI](https://developer.apple.com/xcode/swiftui/) ·
[Python](https://python.org) ·
[yt-dlp](https://github.com/yt-dlp/yt-dlp) ·
[Flask](https://flask.palletsprojects.com/) ·
[ffmpeg](https://ffmpeg.org/)

[MIT License](LICENSE)

# To test (Sean)

Running list of everything Claude couldn't check itself. Tick items off, and tell Claude about anything that's off. Claude adds to this list as new work lands.

Last updated: 2026-11-03.

## 1. Install (do this first; everything below uses the installed app)

- [ ] Quit any running dlwithit (menu bar icon › Quit).
- [ ] Open `dist/dlwithit-installer-v2.0.0.pkg` (until the `claude/musing-morse-e78c5d` branch is merged it's in `.claude/worktrees/musing-morse-e78c5d/dist/`). It isn't signed yet, so right-click › Open if macOS blocks it. Pick both Chrome and Firefox.
  - This replaces the old Qt app in /Applications with the new one. That's intended.
- [ ] dlwithit opens from /Applications, and the window looks like the one you've been testing.
- [ ] If macOS asks for Downloads-folder access, click Allow.
- [ ] Settings (⌘,) › Updates says **dlwithit 2.0.0**.

## 2. The app

- [ ] **Notifications:** System Settings › Notifications › dlwithit › Allow. Start a download, switch to another app, and a "Downloaded" banner appears.
- [ ] **Menu bar panel:** click the menu bar icon. It shows "In Progress" / "Finished", Clear, and Open Window.
- [ ] **Sort menu** (toolbar ↑↓): pick Name, then Size. The order changes.
- [ ] **Gallery** (⌘2): ⌘-click, ⇧-click, drag a box on empty space, ⌘A, Esc. Right-click a card that isn't selected: it gets selected.
- [ ] Select a few items, press ⌘1 and then ⌘2: the selection stays.
- [ ] **YouTube:** paste a YouTube link (⌘V). It downloads in full quality. Tell Claude when it's done, and Claude will check the log for the "no JS runtime" warning.
- [ ] **Open at login** *(optional)*: turn it on in Settings, log out and back in. The app starts in the menu bar with no window.

## 2b. Projects

- [ ] **Switcher by real click:** click "No Project" at the top of the sidebar. The menu shows New Project…, recent projects, Close Project, Show in Finder, Rename…, Delete….
- [ ] **New Project (⇧⌘N):** name it, press Return. A folder with that name appears inside Downloads/dlwithit, and the project becomes the top sidebar entry, selected.
- [ ] **Video Download into a project:** with a project open, use Video Download and Pick Images in the browser. The files land in the project's folder (in YouTube/, images/… subfolders if "Organize by site" is on) and show under the project.
- [ ] **Toolbar Save-to menu** (folder button, now showing the project's name): Show in Finder opens the project folder; Close Project goes back to No Project.
- [ ] **Menu bar panel:** the bottom line says "Saving to the “…” project".
- [ ] **Rename… and Delete…** from the switcher: rename changes the folder's name in Finder; Delete asks first and leaves the folder and files alone.
- [ ] Quit and reopen dlwithit: the project is still open and still lists its downloads.

## 3. Extensions (reload them first)

Chrome: `chrome://extensions` › reload **dlwithit Connector**. Firefox: `about:debugging#/runtime/this-firefox` › Reload.

- [ ] **Wake link:** quit dlwithit, then use Video Download on any page. The app should open by itself and the download start.
- [ ] **Pick Images:** the pill, highlight, panel and toasts work in Chrome **and** Firefox. Esc closes the panel, then ends picking.
- [ ] **Video Download, no videos:** on a plain text page (e.g. a Wikipedia article), a "Scanning…" pill shows, then a dark toast. There should be no grey browser alert.
- [ ] **Video Download, twice quickly:** a "Still scanning…" toast, and only one picker.
- [ ] **Apple animations:** Video Download on apple.com/macbook-neo, /imac, /mac-mini and /mac-studio. The animations land in the app and play. See-through ones stay `.mov`/`.webm` and don't convert to MP4.
- [ ] **Apple stills:** Pick Images on an apple.com product photo. The file is the large `_2x` version, not a small one.
- [ ] **Keyboard shortcuts:** Chrome ⌘⌃1 / ⌘⌃2, Firefox ⌘F1 / ⌘F2.
- [ ] **Many embeds (Vimeo):** Video Download on a portfolio page with several Vimeo players. The picker appears within ~2 s, titles and thumbnails fill in, and the chosen videos download. (andrewsiner.com no longer has Vimeo embeds; use another portfolio.)

## 4. Docs for 2.0

- [ ] Read README.md (or README.html in a browser) as if you were a friend installing it. Tell Claude anything that's wrong or unclear.
- [ ] Look at `assets/screenshots/app-window.png` and `gallery.png`. Good enough for the README and the store listings (`-1280x800` copies)?
- [ ] **Right-click screenshot:** run `python3 serve.py` in `dlwithit-demo-sites`, open http://127.0.0.1:8080/plates.html in Chrome, right-click a plate with the dlwithit submenu open, and save a window capture (⌘⇧4, Space, click) as `assets/screenshots/context-menu.png`. Tell Claude, and Claude will switch it on in both READMEs.

## Done

Move items here (or just delete them) once they pass.

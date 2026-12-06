# To test (Sean)

Running list of everything Claude couldn't check itself. Tick items off, and tell Claude about anything that's off. Claude adds to this list as new work lands.

Last updated: 2026-11-03. About 20 minutes in total.

## 1. Install (needs your password)

- [ ] Quit dlwithit (menu bar icon › Quit).
- [ ] Open `dist/dlwithit-installer-v2.0.0.pkg`. If macOS blocks it, right-click › Open. Pick both Chrome and Firefox.
- [ ] dlwithit opens from /Applications. If it asks for Downloads access, click Allow.

## 2. The app (real clicks, ~5 min)

- [ ] **Gallery** (⌘2): ⌘-click, then ⇧-click a few cards, and press Esc. Right-click a card that isn't selected: it should become selected.
- [ ] **Menu bar icon:** click it. You should see "In Progress" / "Finished", Clear, and Open Window.
- [ ] **New Project › Save in › Other…:** pick any folder and create the project. Downloads land in `<that folder>/<name>`.
- [ ] **Project switcher** (top of the sidebar) › Rename… and Delete…: each opens its sheet, and Delete asks before going ahead.
- [ ] **App icon:** System Settings › Appearance › icon style: try Dark, Clear and Tinted. The Dock icon should match the round-2 option 3 sheet (mint symbol, black pixels in Dark).
- [ ] **Notifications:** start a download and switch to another app. A "Downloaded" banner should appear. If it doesn't: System Settings › Notifications › dlwithit › Allow.

## 3. Extensions (reload them first, ~10 min)

Chrome: `chrome://extensions` › reload **dlwithit Connector**. Firefox: `about:debugging#/runtime/this-firefox` › Reload.

- [ ] **Wake link:** quit dlwithit, then use Video Download. The app opens by itself.
- [ ] **Pick Images** in Chrome **and** Firefox: the pill, highlight, panel and toasts all work. Esc closes the panel, then ends picking.
- [ ] **Video Download on a Wikipedia article:** a "Scanning…" pill, then a dark toast. No grey browser alert.
- [ ] **Video Download twice quickly:** you get a "Still scanning…" toast and only one picker.
- [ ] **Apple:** Video Download on apple.com/macbook-neo. The animations land and play.
- [ ] **Shortcuts:** Chrome ⌘⌃1 / ⌘⌃2, Firefox ⌘F1 / ⌘F2.
- [ ] **Many Vimeo embeds:** Video Download on a portfolio page with several Vimeo players. The picker shows within ~2 s.

## 4. Docs

- [ ] Skim README.md as if you were a friend installing it.
- [ ] **Right-click screenshot:** run `python3 serve.py` in `dlwithit-demo-sites`, open http://127.0.0.1:8080/plates.html in Chrome, right-click a plate with the dlwithit submenu open, and save it as `assets/screenshots/context-menu.png` (⌘⇧4, Space, click).

## Optional

- [ ] **Open at login:** turn it on in Settings, then log out and back in. The app starts in the menu bar with no window.

## 5. Windows (basement PC, DESKTOP-44SFRFS)

Built and installed on the basement PC (branch `claude/windows-fixes`). Claude has already checked a lot there by remote control: views, menus, Settings, Projects, tray icon and panel, the "Downloaded" notification, Pick Images in Chrome, the video picker, Error Details, window size kept, uninstall and reinstall. The log is `~/Coordinator/basement-pc/RESULTS.md`. Still needs your hands:

- [ ] Reload both extensions to pick up the wake fix. Chrome: `chrome://extensions` › dlwithit › the circular Reload arrow. Firefox: `about:debugging#/runtime/this-firefox` › dlwithit › Reload.
- [ ] Quit dlwithit from the tray. In Chrome, press Ctrl+Shift+2 on a video page: a tab opens with "Open dlwithit?" — click Open. The app should start, the tab closes and the download goes through. (Chrome asks every time the app isn't running; Firefox offers "Always allow".)
- [ ] With dlwithit in the tray and the browser in front, press Video Download on a page with several videos (an Instagram post, apple.com/apple-vision-pro): the picker should come to the front by itself.
- [ ] Mac, cold start: `dlwithit://` on your Mac still opens the old 1.0.0 app in /Applications, so replace that copy with the new build first. Then quit dlwithit and press Video Download in Chrome: a tab shows "Open dlwithit?" (Claude saw it appear) — click Open dlwithit; the app should start and the download go through.

Known gap: dragging a box to select cards in Gallery works on the Mac but not yet on Windows (click, Ctrl-click and Shift-click do work).

## Checked by Claude (2026-11-03, in the Release build)

New Project sheet (typing + Return), Save in a chosen folder, extension-style image and YouTube downloads landing in the project, YouTube at full quality with the bundled JS runtime (no warning), gallery click and drag-box selection, Select All, selection kept across List/Gallery, Sort By Size/Date, project kept after quit and reopen, rename moves the folder, Close Project, Open Recent Project.

<!-- shelf:start (written by /park; edit outside these markers) -->
## Where I left off
`board_id: dlwithit` · `status: active` · `machine: Home Mac` · `work: false` · `updated: 2026-11-29`

### Stopped at
On Nov 29, while you were travelling, Claude prepared the Windows app (phase 6) from the Mac on branch `claude/windows-prep`. The engine now runs on Windows paths and that part is tested. The WinUI 3 app, its Core library and the installer now build green in GitHub Actions (windows-build workflow), but nobody has launched them. See [windows/BUILD.md](windows/BUILD.md) and the end of [NATIVE_UI_PLAN.md](NATIVE_UI_PLAN.md).

### Half-done
- `claude/windows-prep`: pushed to GitHub, not merged. This note only exists on that branch until it is merged.
- The Mac app is still waiting on your hand-testing and on Apple signing (CLAUDE.md #5).
- A separate session is polishing the SwiftUI app in `mac/`.

### Needs Sean's eyes
- [TO_TEST.md](TO_TEST.md): 22 items. Mac install, app and extensions in sections 1–4, and the new Windows section 5.
- NATIVE_UI_PLAN.md ends with "Open questions for Sean". #1 is settled (pushed, CI green); the other 9 are still open.

### Broken / known issues
- The Windows app has never been launched, so expect runtime fixes the first time. BUILD.md §4 lists the likely spots.

### How to run it
- Quick checks: `.venv/bin/pytest -q -m "not slow" --ignore=tests/test_real_downloads.py` (566 passing on the Mac, 553 + 17 skipped on Windows CI, Nov 29)
- Mac app: open `dist/dlwithit-installer-v2.0.0.pkg`. Swift source is in `mac/`.
- Windows: download the `dlwithit-setup` artifact from the latest windows-build run on GitHub, or follow windows/BUILD.md.

### Next step
On a Windows VM or PC, install the `dlwithit-setup` artifact from the latest windows-build run and work through the BUILD.md §3 first-run checklist.
<!-- shelf:end -->

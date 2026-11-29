<!-- shelf:start (written by /park; edit outside these markers) -->
## Where I left off
`board_id: dlwithit` · `status: active` · `machine: Home Mac` · `work: false` · `updated: 2026-11-29`

### Stopped at
On Nov 29, while you were travelling, Claude prepared the Windows app (phase 6) from the Mac on branch `claude/windows-prep`. The engine now runs on Windows paths and that part is tested. The WinUI 3 app, its Core library, the installer and the CI workflow are written but have never been compiled. See [windows/BUILD.md](windows/BUILD.md) and the end of [NATIVE_UI_PLAN.md](NATIVE_UI_PLAN.md).

### Half-done
- `claude/windows-prep`: 9 commits, not merged and not pushed. This note only exists on that branch until it's merged.
- The Mac app is still waiting on your hand-testing and on Apple signing (CLAUDE.md #5).
- A separate session is polishing the SwiftUI app in `mac/`.

### Needs Sean's eyes
- [TO_TEST.md](TO_TEST.md): 22 items. Mac install, app and extensions in sections 1–4, and the new Windows section 5.
- NATIVE_UI_PLAN.md ends with "Open questions for Sean" (10 of them). Start with #1: set up the VM first, or push and run the CI first?

### Broken / known issues
- Nothing in `windows/` has been built yet, so expect compile fixes on the first build. BUILD.md §4 lists the likely spots.

### How to run it
- Quick checks: `.venv/bin/pytest -q -m "not slow" --ignore=tests/test_real_downloads.py` (566 passing on the branch, Nov 29)
- Mac app: open `dist/dlwithit-installer-v2.0.0.pkg`. Swift source is in `mac/`.
- Windows: follow windows/BUILD.md (needs a Windows 11 VM).

### Next step
Decide open question #1 in NATIVE_UI_PLAN.md. Then either set up the Windows 11 ARM VM (BUILD.md §1), or push `claude/windows-prep` and run the windows-build workflow.
<!-- shelf:end -->

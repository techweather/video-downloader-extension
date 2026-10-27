<!-- shelf:start (written by /park; edit outside these markers) -->
## Where I left off
`board_id: dlwithit` · `status: active` · `machine: Home Mac` · `work: false` · `updated: 2026-10-27`

### Stopped at
On Oct 17 the new SwiftUI Mac app got packaged into the `.pkg` installer, and Apple.com animation downloads, the faster video picker and the new Video Download status pill all merged to `main`. Everything is waiting on your hand-testing.

### Half-done
- Nothing uncommitted, and every branch is merged.
- 8 leftover worktrees in `.claude/worktrees/` from merged branches. Safe to clean up.
- Signing and notarizing are still blocked on Apple Developer enrollment (CLAUDE.md #5).
- Windows app (phase 6 of NATIVE_UI_PLAN.md) hasn't started.

### Needs Sean's eyes
- [TO_TEST.md](TO_TEST.md): 19 items in three groups. Install the `.pkg` → try the app → reload the extensions and try them.

### Broken / known issues
- None known. The `.pkg` hasn't been run through Installer on any Mac yet, so section 1 of TO_TEST.md is the first real check.

### How to run it
- Installed app: open `dist/dlwithit-installer-v1.0.0.pkg` (unsigned: right-click › Open).
- Dev engine: `.venv/bin/python3.12 native_app.py` (port 5555). Swift app lives in `mac/`.
- Quick checks: `.venv/bin/pytest -q -m "not slow" --ignore=tests/test_real_downloads.py` (494 passing on Oct 27)

### Next step
Install the new `.pkg` and run section 1 of TO_TEST.md (four checks, about 10 minutes).
<!-- shelf:end -->

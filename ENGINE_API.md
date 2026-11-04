# dlwithit engine API

The download engine (`core/engine.py`) runs headless (`engine_main.py`) and serves this API on `http://127.0.0.1:5555`. The native Mac app uses it today; the Windows app will use the same contract. Source of truth: `api/flask_server.py`.

## Two audiences

| Paths | Who calls them | Auth | CORS |
|---|---|---|---|
| `/download`, `/classify`, `/health`, `/` | Browser extension | none | open (echoes the caller's origin) |
| `/app/…` | Native app | `X-Dlwithit-Token` header | none — web pages can't reach them |

The token comes from `DLWITHIT_TOKEN` when the app launches the engine, or is generated. `engine_main.py` writes `{port, token, pid}` to `~/Library/Application Support/dlwithit/engine.json` (mode 0600) so an app can attach to an engine that's already running.

When the Qt window runs instead (`native_app.py`), there is no engine: `/app/…` answers 503 and `/health` reports `"engine": false`.

## Objects

**Job** — one download in the list.

```json
{
  "id": "20261014_130846_290652_2",
  "url": "https://www.youtube.com/watch?v=…",
  "page_url": "https://www.youtube.com/watch?v=…",
  "source": "YouTube",
  "kind": "video",                // image | video | direct-video
  "title": "Me at the zoo",
  "thumbnail": "https://i.ytimg.com/…",
  "state": "downloading",         // queued preparing downloading merging converting | done skipped failed cancelled
  "progress": 0.42,               // 0–1, or null when unknown
  "status_text": "12.3MiB of 29.6MiB at 1.8MiB/s",
  "file_path": null,
  "file_count": 1,
  "error": null,                  // one line, for the row
  "error_detail": null,           // full text, for Error Details / reports
  "can_convert": false,           // finished file is still WebM/VP9/AV1
  "created_at": 1792008526.29,
  "finished_at": null,
  "in_list": true,                // false once cleared; the library keeps it
  "project_id": 3                 // the project current when it was asked for, or null
}
```

**Pick** — a page or playlist with several videos, waiting for the user to choose.

```json
{ "id": "pick_…", "page_url": "…", "page_title": "…", "source": "…",
  "videos": [{ "url": "…", "title": "…", "thumbnail": "…", "duration": 61.0, "uploader": "…" }],
  "from_playlist": false }
```

**Library entry** — a finished, skipped or failed download, kept after clearing. Same fields as a job minus the live ones (`project_id` included), plus `exists` (is the file still on disk).

**Project** — a named folder for one job's reference. While a project is current, every new download (pasted links, the extension, picker choices) saves into its folder; "organize by site" subfolders still apply inside it. A job keeps the project it was created under, so switching mid-download moves nothing, and Retry goes back to the same folder.

```json
{ "id": 3, "name": "Nike Spring", "folder": "/Users/…/Downloads/dlwithit/Nike Spring",
  "created_at": 1793700000.0, "last_used_at": 1793700000.0,
  "count": 12 }                    // downloads recorded under it
```

Names are cleaned up to be safe folder names (no `/ \ : * ? " < > |`, no leading dots, at most 80 characters) and must be unique, ignoring case. The folder is `<location>/<name>` when the user chose a location, else `<base_save_path>/<name>`; it's made at creation (an existing folder with that name is used as is) and stored, so changing the save folder later doesn't move a project. Closing, switching and deleting never touch files on disk; deleting a project keeps its downloads in the library under no project. Renaming renames the folder too (refused while one of its downloads is running, or if another folder already has that name) and library paths inside it follow.

**Settings** — `encode_vp9`, `keep_original`, `organize_by_platform`, `metadata_option` (`none` | `embedded` | `sidecar`), `use_custom_location`, `custom_location`, and read-only `save_path` (where the next download goes: the project folder when one is current), `base_save_path` (the save folder without a project), `default_save_path`, `current_project` (a project, or null). Stored in `~/.dlwithit_settings.json`, shared with the Qt app; the current project is kept there as `current_project` (its id).

## Endpoints (all need the token)

| Method | Path | Body | Returns |
|---|---|---|---|
| GET | `/app/state` | | `{jobs, picks, settings, projects, version, ytdlp_version}` |
| GET | `/app/events` | | Server-Sent Events, see below |
| GET | `/app/jobs` | | jobs in the list, newest first |
| POST | `/app/jobs` | `{url}` | `{status: "queued", job_id}` · 400 with a user-facing `error` when there's no media |
| POST | `/app/jobs/<id>/cancel` | | job |
| POST | `/app/jobs/<id>/retry` | | job (failed or cancelled only) |
| POST | `/app/jobs/<id>/convert` | | job (done, file present; keeps the original) |
| POST | `/app/jobs/<id>/remove` | | `{ok}` (finished only) |
| POST | `/app/jobs/<id>/report` | | `{ok}` — sends the anonymous error report (failed only) |
| POST | `/app/jobs/clear-finished` | | `{removed: [ids]}` |
| POST | `/app/picks/<id>` | `{indices: [0, 2]}` | `{job_ids}` |
| DELETE | `/app/picks/<id>` | | `{dismissed}` |
| GET | `/app/library?source=&state=&project=&limit=` | | entries, newest first (`project`: a project id) |
| GET | `/app/library/sources` | | `[{source, count}]` |
| POST | `/app/library/remove-missing` | | `{removed: [ids]}` — forgets entries whose file is gone |
| PATCH | `/app/library/<id>` | `{file_path}` | entry — the file was found somewhere new |
| DELETE | `/app/library/<id>` | | `{ok}` — forgets the entry, never the file |
| GET | `/app/projects` | | projects, most recently used first |
| POST | `/app/projects` | `{name, location?}` | project — makes its folder (inside `location`, else inside the save folder) and makes it current · 400 on an empty or taken name, or a missing location |
| POST | `/app/projects/current` | `{id}` (or `{id: null}` for No Project) | settings · 404 for an unknown id |
| PATCH | `/app/projects/<id>` | `{name}` | project — renamed, folder too · 400 when refused |
| DELETE | `/app/projects/<id>` | | `{ok}` — forgets it (back to No Project if it was current); files untouched |
| GET | `/app/settings` | | settings |
| PATCH | `/app/settings` | any subset of the writable settings | settings · 400 on unknown keys or bad values (nothing saved) |
| GET | `/app/updates` | | `{app_version, latest_app_version, app_update_available, release_url, ytdlp_version, latest_ytdlp_version}` |
| POST | `/app/shutdown` | | `{ok}`, then the engine exits |

Errors are `{"error": "message"}` with 400 (refused), 401 (token), 404 (unknown id/action) or 503 (no engine).

## Live events (`/app/events`)

```
event: snapshot      data: {jobs, picks, settings, projects, version, ytdlp_version}   ← always first
event: job           data: <job>                                            ← any change
event: job_removed   data: {"id": "…"}
event: pick          data: <pick>                                           ← opened or grew
event: pick_closed   data: {"id": "…"}
event: settings      data: <settings>                                       ← also when the current project changes
event: projects      data: [<project>, …]                                   ← added, used, renamed, removed, or a count changed
: keepalive                                                                 ← every 15 s when idle
```

Each event has exactly one `data:` line. Progress-only job updates arrive at most 4 times a second per job; state changes are immediate. After a reconnect, the new snapshot replaces everything — no replay needed.

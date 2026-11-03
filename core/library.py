"""
The download library: a small SQLite record of every finished download.

The queue forgets a download once it is cleared; the library keeps it so the
native app's Gallery can show past downloads, filtered by site or state.
Removing an entry from the library never touches the file on disk.

It also keeps the user's projects: a named folder that every download goes to
while the project is current. Each download records the project it was made
for (`project_id`, None for "No Project"). Forgetting a project never touches
the files either.
"""

import os
import sqlite3
import sys
import threading
import time
from pathlib import Path

COLUMNS = ('id', 'url', 'page_url', 'source', 'kind', 'title', 'thumbnail',
           'file_path', 'file_count', 'state', 'error', 'created_at', 'finished_at',
           'project_id')
PROJECT_COLUMNS = ('id', 'name', 'folder', 'created_at', 'last_used_at')

# Only finished outcomes belong in the library; in-flight jobs live in the engine.
LIBRARY_STATES = frozenset({'done', 'skipped', 'failed'})


def app_support_dir():
    """Per-user folder for dlwithit's own data (library, engine info)."""
    if sys.platform == 'darwin':
        base = Path.home() / 'Library' / 'Application Support'
    elif sys.platform == 'win32':
        base = Path(os.environ.get('APPDATA', Path.home() / 'AppData' / 'Roaming'))
    else:
        base = Path(os.environ.get('XDG_DATA_HOME', Path.home() / '.local' / 'share'))
    path = base / 'dlwithit'
    path.mkdir(parents=True, exist_ok=True)
    return path


class Library:
    def __init__(self, db_path=None):
        self.db_path = str(db_path or app_support_dir() / 'library.sqlite3')
        self._lock = threading.Lock()
        # One connection shared across the engine's threads, guarded by the lock.
        self._db = sqlite3.connect(self.db_path, check_same_thread=False)
        self._db.row_factory = sqlite3.Row
        with self._lock, self._db:
            self._db.execute("""
                CREATE TABLE IF NOT EXISTS downloads (
                    id TEXT PRIMARY KEY,
                    url TEXT, page_url TEXT, source TEXT, kind TEXT,
                    title TEXT, thumbnail TEXT,
                    file_path TEXT, file_count INTEGER DEFAULT 1,
                    state TEXT, error TEXT,
                    created_at REAL, finished_at REAL
                )""")
            self._db.execute(
                "CREATE INDEX IF NOT EXISTS downloads_finished ON downloads(finished_at DESC)")
            # Libraries from before projects have no project_id; their downloads belong to none.
            have = {r['name'] for r in self._db.execute("PRAGMA table_info(downloads)")}
            if 'project_id' not in have:
                self._db.execute("ALTER TABLE downloads ADD COLUMN project_id INTEGER")
            self._db.execute(
                "CREATE INDEX IF NOT EXISTS downloads_project ON downloads(project_id)")
            # AUTOINCREMENT so a deleted project's id is never handed to a new one.
            self._db.execute("""
                CREATE TABLE IF NOT EXISTS projects (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    name TEXT NOT NULL, folder TEXT NOT NULL,
                    created_at REAL, last_used_at REAL
                )""")

    def record(self, job):
        """Insert or update a finished job (a dict with the engine's job fields)."""
        if job.get('state') not in LIBRARY_STATES:
            return
        row = {c: job.get(c) for c in COLUMNS}
        row['finished_at'] = row['finished_at'] or time.time()
        placeholders = ', '.join(':' + c for c in COLUMNS)
        with self._lock, self._db:
            self._db.execute(
                f"INSERT OR REPLACE INTO downloads ({', '.join(COLUMNS)}) VALUES ({placeholders})", row)

    def entries(self, source=None, state=None, limit=500, project_id=None):
        """Newest first. Each entry gains `exists`: whether its file is still on disk."""
        sql = "SELECT * FROM downloads"
        where, args = [], []
        if project_id is not None:
            where.append("project_id = ?")
            args.append(int(project_id))
        if source:
            where.append("source = ?")
            args.append(source)
        if state:
            where.append("state = ?")
            args.append(state)
        if where:
            sql += " WHERE " + " AND ".join(where)
        sql += " ORDER BY finished_at DESC LIMIT ?"
        args.append(int(limit))
        with self._lock:
            rows = [dict(r) for r in self._db.execute(sql, args)]
        for r in rows:
            r['exists'] = bool(r['file_path']) and os.path.exists(r['file_path'])
        return rows

    def get(self, entry_id):
        with self._lock:
            row = self._db.execute("SELECT * FROM downloads WHERE id = ?", (entry_id,)).fetchone()
        return dict(row) if row else None

    def remove(self, entry_id):
        """Forget one entry. Returns True if it existed. The file itself is left alone."""
        with self._lock, self._db:
            cur = self._db.execute("DELETE FROM downloads WHERE id = ?", (entry_id,))
        return cur.rowcount > 0

    def update_path(self, entry_id, file_path):
        """Point an entry at its file's new location (after it was moved). Returns True if it existed."""
        with self._lock, self._db:
            cur = self._db.execute("UPDATE downloads SET file_path = ? WHERE id = ?", (file_path, entry_id))
        return cur.rowcount > 0

    def remove_missing(self):
        """Forget every entry whose file is no longer on disk. Returns the ids removed."""
        with self._lock:
            rows = self._db.execute(
                "SELECT id, file_path FROM downloads WHERE file_path IS NOT NULL").fetchall()
        gone = [r['id'] for r in rows if not os.path.exists(r['file_path'])]
        with self._lock, self._db:
            self._db.executemany("DELETE FROM downloads WHERE id = ?", [(i,) for i in gone])
        return gone

    def sources(self):
        """Every source name in the library, with how many downloads came from it."""
        with self._lock:
            rows = self._db.execute(
                "SELECT source, COUNT(*) AS count FROM downloads GROUP BY source ORDER BY count DESC")
            return [dict(r) for r in rows]

    # ---- projects ----------------------------------------------------------

    def projects(self):
        """Every project, most recently used first, each with `count`: downloads recorded under it."""
        with self._lock:
            rows = self._db.execute("""
                SELECT p.*, (SELECT COUNT(*) FROM downloads d WHERE d.project_id = p.id) AS count
                FROM projects p ORDER BY p.last_used_at DESC, p.id DESC""")
            return [dict(r) for r in rows]

    def get_project(self, project_id):
        """One project (with `count`), or None."""
        if project_id is None:
            return None
        return next((p for p in self.projects() if p['id'] == project_id), None)

    def add_project(self, name, folder):
        """Create a project and return it."""
        now = time.time()
        with self._lock, self._db:
            cur = self._db.execute(
                "INSERT INTO projects (name, folder, created_at, last_used_at) VALUES (?, ?, ?, ?)",
                (name, folder, now, now))
        return self.get_project(cur.lastrowid)

    def touch_project(self, project_id):
        """Mark a project as just used, so it heads the recent list."""
        with self._lock, self._db:
            self._db.execute("UPDATE projects SET last_used_at = ? WHERE id = ?",
                             (time.time(), project_id))

    def rename_project(self, project_id, name, folder):
        """Give a project a new name and folder; entries saved inside the old folder follow it."""
        with self._lock, self._db:
            row = self._db.execute("SELECT folder FROM projects WHERE id = ?", (project_id,)).fetchone()
            if row is None:
                return None
            old = row['folder']
            self._db.execute("UPDATE projects SET name = ?, folder = ? WHERE id = ?",
                             (name, folder, project_id))
            if old != folder:
                # Only paths inside the old folder: "Nike" must not catch "Nike Air".
                self._db.execute(
                    "UPDATE downloads SET file_path = ? || substr(file_path, ?) "
                    "WHERE substr(file_path, 1, ?) = ?",
                    (folder + os.sep, len(old) + 2, len(old) + 1, old + os.sep))
        return self.get_project(project_id)

    def remove_project(self, project_id):
        """Forget a project. Its downloads stay in the library, under no project. Files are untouched."""
        with self._lock, self._db:
            cur = self._db.execute("DELETE FROM projects WHERE id = ?", (project_id,))
            self._db.execute("UPDATE downloads SET project_id = NULL WHERE project_id = ?", (project_id,))
        return cur.rowcount > 0

    def close(self):
        with self._lock:
            self._db.close()

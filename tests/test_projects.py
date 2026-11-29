"""
Tests for projects: a named folder every download saves to while it's current.

Covers the library table (and migrating an old library), the engine's rules
(folder names, switching, a job keeping its project, rename moving the folder)
and the /app/projects endpoints. Workers are never started; nothing downloads.
"""

import sqlite3
from pathlib import Path

import pytest

from api.flask_server import FlaskServer, TOKEN_HEADER
from core.engine import Engine, EngineError, project_folder_name
from core.library import Library
from tests.test_engine import MemorySettings, video_payload

AUTH = {TOKEN_HEADER: 'test-token'}


@pytest.fixture
def store(tmp_path):
    return MemorySettings({'use_custom_location': True, 'custom_location': str(tmp_path / 'saves')})


@pytest.fixture
def engine(tmp_path, store):
    eng = Engine(library=Library(tmp_path / 'lib.sqlite3'), settings_store=store, enrich=None)
    eng.project_events = []
    eng.projects_changed.connect(lambda p: eng.project_events.append([x['name'] for x in p]))
    yield eng
    eng.library.close()


def finish(engine, job_id, path):
    """Play the worker: the download finished at `path`."""
    engine.worker.download_complete.emit(job_id, str(path))


class TestFolderName:
    @pytest.mark.parametrize('name, expected', [
        ('Nike Spring', 'Nike Spring'),
        ('  lots   of\tspace  ', 'lots of space'),
        ('a/b:c', 'a-b-c'),
        ('...hidden', 'hidden'),
        ('trailing dot.', 'trailing dot'),
        ('   ', ''),
    ])
    def test_sanitizes(self, name, expected):
        assert project_folder_name(name) == expected

    def test_long_names_are_cut(self):
        assert len(project_folder_name('x' * 200)) == 80


class TestLibraryProjects:
    def test_migrates_a_library_from_before_projects(self, tmp_path):
        path = tmp_path / 'old.sqlite3'
        db = sqlite3.connect(path)
        db.execute("""CREATE TABLE downloads (
            id TEXT PRIMARY KEY, url TEXT, page_url TEXT, source TEXT, kind TEXT,
            title TEXT, thumbnail TEXT, file_path TEXT, file_count INTEGER DEFAULT 1,
            state TEXT, error TEXT, created_at REAL, finished_at REAL)""")
        db.execute("INSERT INTO downloads (id, state, finished_at) VALUES ('old', 'done', 1)")
        db.commit()
        db.close()

        lib = Library(path)
        [entry] = lib.entries()
        assert entry['id'] == 'old' and entry['project_id'] is None
        assert lib.projects() == []
        lib.close()
        Library(path).close()   # opening again doesn't try to migrate twice

    def test_deleted_project_ids_are_never_reused(self, tmp_path):
        lib = Library(tmp_path / 'lib.sqlite3')
        a = lib.add_project('A', '/x/A')
        lib.remove_project(a['id'])
        b = lib.add_project('B', '/x/B')
        assert b['id'] != a['id']
        lib.close()


class TestEngineProjects:
    def test_create_makes_the_folder_and_switches_to_it(self, engine, tmp_path):
        project = engine.create_project('Nike Spring')
        folder = tmp_path / 'saves' / 'Nike Spring'
        assert folder.is_dir()
        assert project['folder'] == str(folder) and project['count'] == 0
        settings = engine.get_settings()
        assert settings['current_project']['id'] == project['id']
        assert settings['save_path'] == str(folder)
        assert settings['base_save_path'] == str(tmp_path / 'saves')
        assert engine.project_events[-1] == ['Nike Spring']

    def test_create_in_a_chosen_location(self, engine, tmp_path):
        work = tmp_path / 'Work'
        work.mkdir()
        project = engine.create_project('Nike', str(work))
        assert (work / 'Nike').is_dir()
        assert project['folder'] == str(work / 'Nike')
        assert engine.get_settings()['save_path'] == str(work / 'Nike')
        job_id = engine.submit(video_payload())['job_id']
        assert engine.download_queue.queue[0]['save_path'] == str(work / 'Nike')
        assert engine.get_job(job_id)['project_id'] == project['id']

    def test_existing_folder_with_the_name_is_used_as_is(self, engine, tmp_path):
        (tmp_path / 'Work' / 'Nike').mkdir(parents=True)
        (tmp_path / 'Work' / 'Nike' / 'brief.pdf').write_text('x')
        engine.create_project('Nike', str(tmp_path / 'Work'))
        assert (tmp_path / 'Work' / 'Nike' / 'brief.pdf').exists()

    def test_missing_location_is_refused(self, engine, tmp_path):
        with pytest.raises(EngineError):
            engine.create_project('Nike', str(tmp_path / 'gone'))
        with pytest.raises(EngineError):
            engine.create_project('Nike', 'relative/path')
        assert engine.projects() == []

    def test_names_must_be_present_and_unique(self, engine):
        engine.create_project('Nike')
        with pytest.raises(EngineError):
            engine.create_project('  ')
        with pytest.raises(EngineError):
            engine.create_project('nike')

    def test_downloads_go_to_the_project_and_remember_it(self, engine, tmp_path):
        project = engine.create_project('Nike')
        job_id = engine.submit(video_payload())['job_id']
        assert engine.download_queue.queue[0]['save_path'] == project['folder']
        assert engine.get_job(job_id)['project_id'] == project['id']

        finish(engine, job_id, tmp_path / 'saves' / 'Nike' / 'v.mp4')
        assert engine.library.get(job_id)['project_id'] == project['id']
        assert engine.library.get_project(project['id'])['count'] == 1
        assert [e['id'] for e in engine.library.entries(project_id=project['id'])] == [job_id]

    def test_no_project_saves_to_the_normal_folder(self, engine, tmp_path):
        job_id = engine.submit(video_payload())['job_id']
        assert engine.download_queue.queue[0]['save_path'] == str(tmp_path / 'saves')
        assert engine.get_job(job_id)['project_id'] is None

    def test_switching_mid_download_keeps_the_jobs_project(self, engine, tmp_path):
        nike = engine.create_project('Nike')
        job_id = engine.submit(video_payload())['job_id']
        engine.set_current_project(None)
        engine.worker.download_error.emit(job_id, 'boom')
        engine.retry(job_id)
        retried = list(engine.download_queue.queue)[-1]
        assert retried['save_path'] == nike['folder']
        assert engine.get_settings()['save_path'] == str(tmp_path / 'saves')

    def test_close_and_switch_never_touch_files(self, engine, tmp_path):
        nike = engine.create_project('Nike')
        adidas = engine.create_project('Adidas')
        engine.set_current_project(nike['id'])
        assert [p['name'] for p in engine.projects()] == ['Nike', 'Adidas']   # most recent first
        engine.set_current_project(None)
        assert engine.get_settings()['current_project'] is None
        assert (tmp_path / 'saves' / 'Nike').is_dir() and (tmp_path / 'saves' / 'Adidas').is_dir()
        with pytest.raises(KeyError):
            engine.set_current_project(999)
        assert adidas['id'] != nike['id']

    def test_rename_moves_the_folder_and_its_downloads(self, engine, tmp_path):
        nike = engine.create_project('Nike')
        file = tmp_path / 'saves' / 'Nike' / 'web-videos' / 'v.mp4'
        file.parent.mkdir(parents=True)
        file.write_bytes(b'x')
        job_id = engine.submit(video_payload())['job_id']
        finish(engine, job_id, file)
        # A sibling whose name starts the same must not be rewritten.
        other = engine.library.record(dict(engine.get_job(job_id), id='other', project_id=None,
                                           file_path=str(tmp_path / 'saves' / 'Nike Air' / 'a.mp4')))

        renamed = engine.rename_project(nike['id'], 'Nike 2027')
        new_file = tmp_path / 'saves' / 'Nike 2027' / 'web-videos' / 'v.mp4'
        assert renamed['folder'] == str(tmp_path / 'saves' / 'Nike 2027')
        assert new_file.exists() and not (tmp_path / 'saves' / 'Nike').exists()
        assert engine.library.get(job_id)['file_path'] == str(new_file)
        assert engine.get_job(job_id)['file_path'] == str(new_file)
        assert Path(engine.library.get('other')['file_path']).parts[-2:] == ('Nike Air', 'a.mp4')
        assert engine.get_settings()['save_path'] == renamed['folder']
        assert other is None

    def test_rename_case_only(self, engine, tmp_path):
        p = engine.create_project('nike')
        assert engine.rename_project(p['id'], 'Nike')['name'] == 'Nike'
        assert (tmp_path / 'saves' / 'Nike').is_dir()

    def test_rename_refused_while_downloading_or_onto_another_folder(self, engine, tmp_path):
        p = engine.create_project('Nike')
        (tmp_path / 'saves' / 'Taken').mkdir()
        with pytest.raises(EngineError):
            engine.rename_project(p['id'], 'Taken')
        engine.submit(video_payload())
        with pytest.raises(EngineError):
            engine.rename_project(p['id'], 'Nike 2')
        assert (tmp_path / 'saves' / 'Nike').is_dir()

    def test_delete_keeps_files_and_library_entries(self, engine, tmp_path):
        p = engine.create_project('Nike')
        job_id = engine.submit(video_payload())['job_id']
        finish(engine, job_id, tmp_path / 'saves' / 'Nike' / 'v.mp4')
        engine.delete_project(p['id'])
        assert engine.projects() == []
        assert engine.get_settings()['current_project'] is None
        assert engine.library.get(job_id)['project_id'] is None
        assert (tmp_path / 'saves' / 'Nike').is_dir()
        with pytest.raises(KeyError):
            engine.delete_project(p['id'])

    def test_a_vanished_current_project_means_no_project(self, engine, store, tmp_path):
        store.data['current_project'] = 42
        assert engine.get_settings()['current_project'] is None
        assert engine.get_settings()['save_path'] == str(tmp_path / 'saves')


class TestProjectEndpoints:
    @pytest.fixture
    def client(self, engine):
        return FlaskServer(port=5559, engine=engine, token='test-token').app.test_client()

    def test_lifecycle(self, client, tmp_path):
        r = client.post('/app/projects', json={'name': 'Nike'}, headers=AUTH)
        assert r.status_code == 200
        pid = r.json['id']
        assert client.get('/app/state', headers=AUTH).json['projects'][0]['name'] == 'Nike'
        assert client.get('/app/settings', headers=AUTH).json['current_project']['id'] == pid

        r = client.post('/app/projects/current', json={'id': None}, headers=AUTH)
        assert r.json['current_project'] is None
        r = client.post('/app/projects/current', json={'id': pid}, headers=AUTH)
        assert r.json['save_path'] == str(tmp_path / 'saves' / 'Nike')

        r = client.patch(f'/app/projects/{pid}', json={'name': 'Adidas'}, headers=AUTH)
        assert r.json['name'] == 'Adidas'
        assert client.get(f'/app/library?project={pid}', headers=AUTH).json == []

        assert client.delete(f'/app/projects/{pid}', headers=AUTH).json == {'ok': True}
        assert client.get('/app/projects', headers=AUTH).json == []

    def test_refusals(self, client):
        assert client.get('/app/projects').status_code == 401
        assert client.post('/app/projects', json={'name': ' '}, headers=AUTH).status_code == 400
        assert client.post('/app/projects', json={}, headers=AUTH).status_code == 400
        assert client.post('/app/projects', json={'name': 'X', 'location': 5}, headers=AUTH).status_code == 400
        assert client.post('/app/projects/current', json={'id': 'x'}, headers=AUTH).status_code == 400
        r = client.post('/app/projects/current', json={'id': 9}, headers=AUTH)
        assert r.status_code == 404 and r.json['error'] == 'No such project'
        assert client.delete('/app/projects/9', headers=AUTH).status_code == 404
        assert client.patch('/app/settings', json={'current_project': 1}, headers=AUTH).status_code == 400

    def test_events_are_published(self, engine):
        server = FlaskServer(port=5559, engine=engine, token='test-token')
        q = server.events.subscribe()
        engine.create_project('Nike')
        names = [q.get_nowait()[0] for _ in range(q.qsize())]
        assert 'projects' in names and 'settings' in names

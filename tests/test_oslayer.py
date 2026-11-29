"""
core/oslayer.py: where the engine keeps its files and how it runs programs,
per platform. Windows is faked with monkeypatch (sys.platform + env), so this
runs on the Mac; nothing here calls a real Windows API.
"""

import ctypes
import os
import sys
from pathlib import Path

import pytest

from core import oslayer
# Imported under the real platform: yt-dlp (pulled in by the engine) checks
# sys.platform at import time and would reach for Windows-only APIs.
from core import encoder, engine, metadata  # noqa: E402
import engine_main  # noqa: E402


@pytest.fixture
def home(tmp_path, monkeypatch):
    """A throwaway home folder, so nothing touches the real one."""
    h = tmp_path / 'home'
    h.mkdir()
    monkeypatch.setattr(Path, 'home', classmethod(lambda cls: h))
    return h


@pytest.fixture
def windows(monkeypatch, tmp_path, home):
    """Pretend to be Windows, with %LOCALAPPDATA% in a temp folder."""
    local = tmp_path / 'AppData' / 'Local'
    local.mkdir(parents=True)
    monkeypatch.setattr(sys, 'platform', 'win32')
    monkeypatch.setenv('LOCALAPPDATA', str(local))
    # No real known-folder lookup off Windows.
    monkeypatch.setattr(oslayer, '_windows_downloads_folder', lambda: None)
    return local


@pytest.fixture
def mac(monkeypatch, home):
    monkeypatch.setattr(sys, 'platform', 'darwin')
    return home


# MARK: - macOS keeps exactly what it had

class TestMacUnchanged:
    def test_app_support(self, mac):
        assert oslayer.app_support_dir() == mac / 'Library' / 'Application Support' / 'dlwithit'

    def test_logs(self, mac):
        assert oslayer.log_dir() == mac / 'Library' / 'Logs' / 'dlwithit'

    def test_settings_file_is_the_shared_dotfile(self, mac):
        assert oslayer.settings_file() == mac / '.dlwithit_settings.json'

    def test_default_save_path(self, mac):
        assert oslayer.default_save_path() == str(mac / 'Downloads' / 'dlwithit')

    def test_tool_names_have_no_extension(self, mac):
        assert oslayer.exe_name('ffmpeg') == 'ffmpeg'

    def test_no_extra_subprocess_flags(self, mac):
        assert oslayer.no_window_kwargs() == {}

    def test_exiftool_runs_the_perl_script(self, mac, tmp_path):
        bundle = tmp_path / 'exiftool_bundle'
        bundle.mkdir()
        (bundle / 'exiftool').write_text('#!/usr/bin/perl')
        assert oslayer.exiftool_command(str(bundle)) == [
            '/usr/bin/perl', f'-I{bundle / "lib"}', str(bundle / 'exiftool')]

    def test_exiftool_missing(self, mac, tmp_path):
        assert oslayer.exiftool_command(str(tmp_path)) is None

    def test_homebrew_fallbacks(self, mac):
        assert '/opt/homebrew/bin/exiftool' in oslayer.system_exiftool_fallbacks()

    @pytest.mark.skipif(sys.platform == 'win32', reason='Windows has no Unix file modes')
    def test_restrict_to_user_is_0600(self, mac, tmp_path):
        f = tmp_path / 'engine.json'
        f.write_text('{}')
        os.chmod(f, 0o644)
        oslayer.restrict_to_user(f)
        assert (f.stat().st_mode & 0o777) == 0o600

    # The Mac path uses os.kill(pid, 0); on a real Windows machine that sends Ctrl+C.
    @pytest.mark.skipif(sys.platform == 'win32', reason='os.kill(pid, 0) is Ctrl+C on Windows')
    def test_pid_alive_for_this_process(self, mac):
        assert oslayer.pid_alive(os.getpid())

    @pytest.mark.skipif(sys.platform == 'win32', reason='os.kill(pid, 0) is Ctrl+C on Windows')
    def test_pid_alive_for_a_finished_process(self, mac):
        import subprocess
        p = subprocess.Popen([sys.executable, '-c', 'pass'])
        p.wait()
        assert not oslayer.pid_alive(p.pid)


@pytest.mark.skipif(sys.platform != 'win32', reason='needs real Windows (kernel32)')
class TestRealWindows:
    """Run only on Windows (CI): the real kernel32 calls, no fakes."""

    def test_pid_alive_for_this_process(self):
        assert oslayer.pid_alive(os.getpid())

    def test_pid_alive_for_a_finished_process(self):
        import subprocess
        p = subprocess.Popen([sys.executable, '-c', 'pass'])
        p.wait()
        assert not oslayer.pid_alive(p.pid)

    def test_downloads_folder_is_found(self):
        d = oslayer._windows_downloads_folder()
        assert d is not None and Path(d).is_dir()

    def test_app_support_under_localappdata(self):
        assert oslayer.app_support_dir(create=False) == Path(os.environ['LOCALAPPDATA']) / 'dlwithit'


# MARK: - Windows

class TestWindowsFolders:
    def test_app_support_is_local_appdata(self, windows):
        path = oslayer.app_support_dir()
        assert path == windows / 'dlwithit'
        assert path.is_dir()

    def test_app_support_without_the_variable(self, windows, monkeypatch, home):
        monkeypatch.delenv('LOCALAPPDATA')
        assert oslayer.app_support_dir() == home / 'AppData' / 'Local' / 'dlwithit'

    def test_never_roaming(self, windows, monkeypatch, tmp_path):
        monkeypatch.setenv('APPDATA', str(tmp_path / 'Roaming'))
        assert 'Roaming' not in str(oslayer.app_support_dir())

    def test_logs_beside_the_data(self, windows):
        assert oslayer.log_dir() == windows / 'dlwithit' / 'logs'
        assert oslayer.log_dir().is_dir()

    def test_settings_file_beside_the_data(self, windows):
        assert oslayer.settings_file() == windows / 'dlwithit' / 'settings.json'

    def test_settings_file_does_not_create_the_folder(self, windows):
        oslayer.settings_file()
        assert not (windows / 'dlwithit').exists()

    def test_default_save_path_uses_home_downloads(self, windows, home):
        assert oslayer.default_save_path() == str(home / 'Downloads' / 'dlwithit')

    def test_default_save_path_follows_a_moved_downloads_folder(self, windows, monkeypatch, tmp_path):
        moved = tmp_path / 'D' / 'Downloads'
        monkeypatch.setattr(oslayer, '_windows_downloads_folder', lambda: moved)
        assert oslayer.default_save_path() == str(moved / 'dlwithit')

    @pytest.mark.skipif(sys.platform == 'win32', reason='the real lookup works there (TestRealWindows)')
    def test_known_folder_lookup_fails_quietly_off_windows(self):
        # ctypes.windll doesn't exist here, which stands in for any API failure.
        assert oslayer._windows_downloads_folder() is None


class TestWindowsPrograms:
    def test_tool_names_get_exe(self, windows):
        assert oslayer.exe_name('ffmpeg') == 'ffmpeg.exe'
        assert oslayer.exe_name('deno') == 'deno.exe'

    def test_no_console_window(self, windows):
        assert oslayer.no_window_kwargs() == {'creationflags': 0x08000000}

    def test_exiftool_exe(self, windows, tmp_path):
        bundle = tmp_path / 'exiftool_bundle'
        bundle.mkdir()
        (bundle / 'exiftool.exe').write_bytes(b'MZ')
        assert oslayer.exiftool_command(str(bundle)) == [str(bundle / 'exiftool.exe')]

    def test_exiftool_perl_script_is_not_used_on_windows(self, windows, tmp_path):
        bundle = tmp_path / 'exiftool_bundle'
        bundle.mkdir()
        (bundle / 'exiftool').write_text('#!/usr/bin/perl')
        assert oslayer.exiftool_command(str(bundle)) is None

    def test_no_homebrew_fallbacks(self, windows):
        assert oslayer.system_exiftool_fallbacks() == []

    def test_restrict_to_user_leaves_the_file_alone(self, windows, tmp_path, monkeypatch):
        f = tmp_path / 'engine.json'
        f.write_text('{}')
        def no_chmod(*a, **k):
            raise AssertionError('chmod called on Windows')
        monkeypatch.setattr(oslayer.os, 'chmod', no_chmod)
        oslayer.restrict_to_user(f)


class FakeKernel32:
    """Stands in for ctypes.windll.kernel32 in the parent-process check."""

    def __init__(self, handle=1, exit_code=259, last_error=0, query_ok=True):
        self.handle, self.exit_code = handle, exit_code
        self.last_error, self.query_ok = last_error, query_ok
        self.closed = []

    def OpenProcess(self, access, inherit, pid):
        assert access == 0x1000  # PROCESS_QUERY_LIMITED_INFORMATION
        return self.handle

    def GetLastError(self):
        return self.last_error

    def GetExitCodeProcess(self, handle, ref):
        ref._obj.value = self.exit_code
        return self.query_ok

    def CloseHandle(self, handle):
        self.closed.append(handle)


class TestWindowsParentCheck:
    def test_running(self):
        k = FakeKernel32(exit_code=259)
        assert oslayer._windows_pid_alive(42, kernel32=k)
        assert k.closed == [1]

    def test_exited(self):
        assert not oslayer._windows_pid_alive(42, kernel32=FakeKernel32(exit_code=0))

    def test_gone(self):
        assert not oslayer._windows_pid_alive(42, kernel32=FakeKernel32(handle=0, last_error=87))

    def test_someone_elses_process_counts_as_alive(self):
        assert oslayer._windows_pid_alive(42, kernel32=FakeKernel32(handle=0, last_error=5))

    def test_query_failure_counts_as_alive(self):
        assert oslayer._windows_pid_alive(42, kernel32=FakeKernel32(query_ok=False))

    def test_never_uses_os_kill(self, windows, monkeypatch):
        # On Windows os.kill(pid, 0) terminates the process, so it must never be called.
        def boom(*a):
            raise AssertionError('os.kill called on Windows')
        monkeypatch.setattr(os, 'kill', boom)
        monkeypatch.setattr(oslayer, '_windows_pid_alive', lambda pid: False)
        assert oslayer.pid_alive(1234) is False

    def test_unknown_answer_keeps_the_engine_running(self, windows, monkeypatch):
        def broken(pid):
            raise OSError('no kernel32')
        monkeypatch.setattr(oslayer, '_windows_pid_alive', broken)
        assert oslayer.pid_alive(1234) is True


# MARK: - Callers pick the platform up

class TestCallers:
    def test_ffmpeg_in_a_windows_bundle(self, windows, monkeypatch, tmp_path):
        monkeypatch.setattr(sys, 'frozen', True, raising=False)
        monkeypatch.setattr(sys, '_MEIPASS', str(tmp_path), raising=False)
        assert encoder.get_ffmpeg_bin() == os.path.join(str(tmp_path), 'ffmpeg.exe')
        assert encoder.get_ffprobe_bin() == os.path.join(str(tmp_path), 'ffprobe.exe')

    def test_ffmpeg_in_a_mac_bundle(self, mac, monkeypatch, tmp_path):
        monkeypatch.setattr(sys, 'frozen', True, raising=False)
        monkeypatch.setattr(sys, '_MEIPASS', str(tmp_path), raising=False)
        assert encoder.get_ffmpeg_bin() == os.path.join(str(tmp_path), 'ffmpeg')

    def test_exiftool_in_a_windows_bundle(self, windows, monkeypatch, tmp_path):
        bundle = tmp_path / 'exiftool_bundle'
        bundle.mkdir()
        (bundle / 'exiftool.exe').write_bytes(b'MZ')
        monkeypatch.setattr(sys, 'frozen', True, raising=False)
        monkeypatch.setattr(sys, '_MEIPASS', str(tmp_path), raising=False)
        assert metadata._exiftool_cmd() == [str(bundle / 'exiftool.exe')]

    def test_engine_default_save_path(self, windows, monkeypatch, tmp_path):
        moved = tmp_path / 'Downloads'
        monkeypatch.setattr(oslayer, '_windows_downloads_folder', lambda: moved)
        assert engine.default_save_path() == str(moved / 'dlwithit')

    def test_library_import_still_works(self, windows):
        from core.library import app_support_dir
        assert app_support_dir() == windows / 'dlwithit'

    def test_engine_main_watcher_uses_pid_alive(self, monkeypatch):
        import threading
        gone = threading.Event()
        monkeypatch.setattr(engine_main, 'pid_alive', lambda pid: False)
        monkeypatch.setattr(engine_main.time, 'sleep', lambda s: None)
        engine_main.watch_parent(1234, gone.set)
        assert gone.wait(2)


class TestErrorReportPaths:
    def test_windows_username_removed(self):
        from core.error_reporter import redact_paths
        text = r'C:\Users\sean\AppData\Local\dlwithit\engine.log'
        assert redact_paths(text) == r'C:\Users\[user]\AppData\Local\dlwithit\engine.log'

    def test_other_drive(self):
        from core.error_reporter import redact_paths
        assert redact_paths(r'D:\Users\sam\Videos\a.mp4') == r'D:\Users\[user]\Videos\a.mp4'

    def test_mac_unchanged(self):
        from core.error_reporter import redact_paths
        assert redact_paths('/Users/sean/Downloads/a.mp4') == '/Users/[user]/Downloads/a.mp4'

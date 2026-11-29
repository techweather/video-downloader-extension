"""
The few things the engine does differently on macOS and Windows.

Everything here is picked by `sys.platform` at call time (not import time), so
tests can fake a platform with monkeypatch. macOS behaviour is exactly what it
was before this module existed; Windows gets its own folders and process
handling. Linux falls through to XDG-style folders for development only.

Where things live:

| What             | macOS                                         | Windows                         |
|------------------|-----------------------------------------------|---------------------------------|
| app data         | ~/Library/Application Support/dlwithit        | %LOCALAPPDATA%\\dlwithit         |
| settings         | ~/.dlwithit_settings.json (shared with Qt)    | %LOCALAPPDATA%\\dlwithit\\settings.json |
| logs             | ~/Library/Logs/dlwithit                       | %LOCALAPPDATA%\\dlwithit\\logs   |
| default saves    | ~/Downloads/dlwithit                          | <Downloads known folder>\\dlwithit |
"""

import os
import sys
from pathlib import Path

APP_DIR_NAME = 'dlwithit'

# Windows API constants (winbase.h / processthreadsapi.h).
_CREATE_NO_WINDOW = 0x08000000
_PROCESS_QUERY_LIMITED_INFORMATION = 0x1000
_STILL_ACTIVE = 259
_ERROR_ACCESS_DENIED = 5


def is_windows():
    """True when running on Windows."""
    return sys.platform == 'win32'


def is_macos():
    """True when running on macOS."""
    return sys.platform == 'darwin'


# MARK: - Folders

def _local_appdata():
    """%LOCALAPPDATA%, or its usual place when the variable is missing."""
    value = os.environ.get('LOCALAPPDATA')
    return Path(value) if value else Path.home() / 'AppData' / 'Local'


def app_support_dir(create=True):
    """Per-user folder for dlwithit's own data (library, engine info, engine log)."""
    if is_macos():
        base = Path.home() / 'Library' / 'Application Support'
    elif is_windows():
        # Local, not Roaming: the library holds absolute paths on this PC's disks.
        base = _local_appdata()
    else:
        base = Path(os.environ.get('XDG_DATA_HOME', Path.home() / '.local' / 'share'))
    path = base / APP_DIR_NAME
    if create:
        path.mkdir(parents=True, exist_ok=True)
    return path


def log_dir(create=True):
    """Folder for the engine's own log files (metadata.log)."""
    if is_macos():
        path = Path.home() / 'Library' / 'Logs' / APP_DIR_NAME
    else:
        path = app_support_dir(create=create) / 'logs'
    if create:
        path.mkdir(parents=True, exist_ok=True)
    return path


def settings_file():
    """The download-settings JSON file.

    macOS keeps ~/.dlwithit_settings.json, shared with the old Qt app. Windows
    has no Qt app to share with, so it keeps settings beside the library
    instead of dropping a dotfile into the user's home folder.
    """
    if is_windows():
        return app_support_dir(create=False) / 'settings.json'
    return Path.home() / '.dlwithit_settings.json'


def _windows_downloads_folder():
    """The user's Downloads known folder (it can be moved to another drive), or None."""
    try:
        import ctypes
        from ctypes import wintypes

        class GUID(ctypes.Structure):
            _fields_ = [('Data1', wintypes.DWORD), ('Data2', wintypes.WORD),
                        ('Data3', wintypes.WORD), ('Data4', ctypes.c_ubyte * 8)]

        # FOLDERID_Downloads {374DE290-123F-4565-9164-39C4925E467B}
        folder_id = GUID(0x374DE290, 0x123F, 0x4565,
                         (ctypes.c_ubyte * 8)(0x91, 0x64, 0x39, 0xC4, 0x92, 0x5E, 0x46, 0x7B))
        out = ctypes.c_wchar_p()
        shell32 = ctypes.windll.shell32
        ole32 = ctypes.windll.ole32
        if shell32.SHGetKnownFolderPath(ctypes.byref(folder_id), 0, None, ctypes.byref(out)) != 0:
            return None
        try:
            return Path(out.value)
        finally:
            ole32.CoTaskMemFree(out)
    except Exception:
        return None


def downloads_dir():
    """The user's Downloads folder."""
    if is_windows():
        found = _windows_downloads_folder()
        if found:
            return found
    return Path.home() / 'Downloads'


def default_save_path():
    """Where downloads go when the user hasn't chosen a folder."""
    return str(downloads_dir() / APP_DIR_NAME)


# MARK: - Programs

def exe_name(tool):
    """A bundled tool's file name: 'ffmpeg' on macOS, 'ffmpeg.exe' on Windows."""
    return tool + '.exe' if is_windows() else tool


def no_window_kwargs():
    """subprocess arguments that keep a console window from flashing up.

    The Windows engine runs without a console; every ffmpeg/ffprobe/exiftool
    it starts would otherwise open its own black window. Empty on macOS.
    """
    if is_windows():
        return {'creationflags': _CREATE_NO_WINDOW}
    return {}


def exiftool_command(bundle_dir):
    """How to run the exiftool shipped in `bundle_dir`, or None if it isn't there.

    macOS ships the Perl script plus its library and runs it with the system
    Perl. Windows ships ExifTool's standalone exiftool.exe (Perl built in,
    with its exiftool_files folder beside it).
    """
    if is_windows():
        exe = os.path.join(bundle_dir, 'exiftool.exe')
        return [exe] if os.path.exists(exe) else None
    script = os.path.join(bundle_dir, 'exiftool')
    lib = os.path.join(bundle_dir, 'lib')
    return ['/usr/bin/perl', f'-I{lib}', script] if os.path.exists(script) else None


def system_exiftool_fallbacks():
    """Places a separately installed exiftool usually lives."""
    if is_windows():
        return []
    return ['/opt/homebrew/bin/exiftool', '/usr/local/bin/exiftool']


# MARK: - Processes and files

def _windows_pid_alive(pid, kernel32=None):
    """Ask Windows whether process `pid` is still running.

    `os.kill(pid, 0)` is no use here: on Windows it *terminates* the process.
    """
    if kernel32 is None:
        import ctypes
        kernel32 = ctypes.windll.kernel32
    import ctypes
    handle = kernel32.OpenProcess(_PROCESS_QUERY_LIMITED_INFORMATION, False, pid)
    if not handle:
        # Access denied means it exists but belongs to someone else.
        return kernel32.GetLastError() == _ERROR_ACCESS_DENIED
    try:
        code = ctypes.c_ulong()
        if not kernel32.GetExitCodeProcess(handle, ctypes.byref(code)):
            return True
        return code.value == _STILL_ACTIVE
    finally:
        kernel32.CloseHandle(handle)


def pid_alive(pid):
    """True while process `pid` exists (including when it belongs to another user)."""
    if is_windows():
        try:
            return _windows_pid_alive(pid)
        except Exception:
            return True     # can't tell: don't shut the engine down on a guess
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except PermissionError:
        return True
    return True


def restrict_to_user(path):
    """Make a file readable only by the current user.

    On Windows %LOCALAPPDATA% is already private to the user, and chmod can
    only toggle read-only there, so this does nothing.
    """
    if is_windows():
        return
    os.chmod(path, 0o600)

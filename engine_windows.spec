# -*- mode: python ; coding: utf-8 -*-
#
# Headless dlwithit engine (engine_main.py) for the Windows app.
# Windows counterpart of engine.spec. Run it ON WINDOWS (PyInstaller can't
# cross-build):
#
#   py -3.12 -m PyInstaller --noconfirm engine_windows.spec
#
# Produces dist\dlwithit-engine\ (dlwithit-engine.exe plus _internal\), which
# the installer copies to <install dir>\engine\.
#
# Third-party programs are taken from windows\vendor\ (not in git; see
# windows\VENDOR.md for what goes there, where it comes from and its licence):
#
#   windows\vendor\ffmpeg.exe
#   windows\vendor\ffprobe.exe
#   windows\vendor\deno.exe
#   windows\vendor\exiftool\exiftool.exe  (+ exiftool_files\, the standalone build)
#
# A missing tool is a warning, not an error, as in engine.spec; the engine then
# looks on PATH, which is fine on a dev machine and broken for users.

import sys
from pathlib import Path

project_dir = Path(SPECPATH)
sys.path.append(str(project_dir))
vendor = project_dir / 'windows' / 'vendor'

binaries = []
for tool in ('ffmpeg.exe', 'ffprobe.exe', 'deno.exe'):
    path = vendor / tool
    if path.exists():
        print(f"Found {tool} at: {path}")
        # Lands in _internal\ (sys._MEIPASS); core/encoder.py and engine_main.py look there.
        binaries.append((str(path), '.'))
    else:
        print(f"Warning: {tool} not found in {vendor} — the engine build will lack it.")

datas = [('version.py', '.')]
# exiftool for "Embedded in file" metadata. core/oslayer.exiftool_command()
# runs _internal\exiftool_bundle\exiftool.exe on Windows.
exiftool = vendor / 'exiftool'
if (exiftool / 'exiftool.exe').exists():
    datas += [(str(exiftool / 'exiftool.exe'), 'exiftool_bundle')]
    if (exiftool / 'exiftool_files').exists():
        datas += [(str(exiftool / 'exiftool_files'), 'exiftool_bundle/exiftool_files')]
else:
    print("Warning: exiftool.exe not found — 'Embedded in file' metadata will be skipped.")

icon = project_dir / 'windows' / 'dlwithit.App' / 'Assets' / 'dlwithit.ico'

a = Analysis(
    ['engine_main.py'],
    pathex=[str(project_dir)],
    binaries=binaries,
    datas=datas,
    hiddenimports=[
        'flask', 'flask_cors', 'werkzeug', 'jinja2', 'markupsafe', 'itsdangerous', 'click',
        'yt_dlp', 'yt_dlp.extractor', 'yt_dlp.downloader', 'yt_dlp.postprocessor',
        'requests', 'certifi', 'charset_normalizer', 'idna', 'urllib3', 'websockets',
        'config.settings', 'api.flask_server',
        'core.engine', 'core.downloader', 'core.encoder', 'core.library', 'core.routing',
        'core.media_list', 'core.url_router', 'core.metadata', 'core.error_reporter',
        'core.updater', 'core.app_updater', 'core.events', 'core.oslayer',
    ],
    hookspath=[],
    hooksconfig={},
    runtime_hooks=[],
    excludes=[
        # No Qt window and no macOS bridges on Windows.
        'PyQt5', 'ui', 'objc', 'AppKit', 'Foundation',
        'tkinter', 'matplotlib', 'numpy', 'pandas', 'scipy', 'PIL', 'cv2',
        'pygame', 'django', 'tornado', 'unittest', 'doctest', 'pdb', 'profile', 'cProfile',
        'pytest',
    ],
    noarchive=False,
)

pyz = PYZ(a.pure)

exe = EXE(
    pyz,
    a.scripts,
    [],
    exclude_binaries=True,
    name='dlwithit-engine',
    icon=str(icon) if icon.exists() else None,
    debug=False,
    bootloader_ignore_signals=False,
    strip=False,
    # UPX-packed executables trip antivirus heuristics; keep it off.
    upx=False,
    # A console program on purpose: the app starts it with CreateNoWindow, so no
    # window ever shows, and stdout/stderr redirect to engine.log reliably
    # (a windowed build can get sys.stdout = None).
    console=True,
)

coll = COLLECT(
    exe,
    a.binaries,
    a.datas,
    strip=False,
    upx=False,
    name='dlwithit-engine',
)

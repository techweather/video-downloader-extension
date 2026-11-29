; dlwithit for Windows — Inno Setup 6 script. DRAFT: never compiled or run.
;
; Builds a per-user installer (no admin prompt) from two folders:
;   ..\..\dist\dlwithit-engine\          PyInstaller output of engine_windows.spec
;   ..\..\dist\windows-app\              dotnet publish of windows\dlwithit.App (win-x64, self-contained)
;
;   iscc /DAppVersion=2.0.0 windows\installer\dlwithit.iss
;   → dist\dlwithit-setup-<version>-x64.exe
;
; Why Inno Setup rather than MSIX: see "Windows installer" in NATIVE_UI_PLAN.md.

#ifndef AppVersion
  #define AppVersion "2.0.0"
#endif
#define AppName "dlwithit"
#define AppExe "dlwithit.exe"
#define RepoRoot "..\.."

[Setup]
; Never change AppId: it's how Windows recognises upgrades and the uninstaller.
AppId={{6B3F0E52-9A4C-4D8E-B1F7-2C5D8A9E0D11}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=dlwithit
AppPublisherURL=https://github.com/techweather/video-downloader-extension
AppSupportURL=https://github.com/techweather/video-downloader-extension/issues
VersionInfoVersion={#AppVersion}
; Per user, no UAC prompt: installs to %LOCALAPPDATA%\Programs\dlwithit.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
; x64 build; Windows on ARM runs it through its x64 emulation.
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 10 1809, the support floor.
MinVersion=10.0.17763
OutputDir={#RepoRoot}\dist
OutputBaseFilename=dlwithit-setup-{#AppVersion}-x64
SetupIconFile={#RepoRoot}\windows\dlwithit.App\Assets\dlwithit.ico
UninstallDisplayIcon={app}\{#AppExe}
LicenseFile={#RepoRoot}\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Close a running dlwithit (and its engine) before replacing files.
CloseApplications=force
RestartApplications=no
; TODO(signing): SignTool=… once there's a code-signing certificate (see NATIVE_UI_PLAN.md open questions).

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "startup"; Description: "Open dlwithit when I sign in (it waits in the notification area for the browser extension)"; GroupDescription: "Options:"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#RepoRoot}\dist\windows-app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#RepoRoot}\dist\dlwithit-engine\*"; DestDir: "{app}\engine"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#RepoRoot}\windows\VENDOR.md"; DestDir: "{app}"; DestName: "THIRD-PARTY.md"; Flags: ignoreversion

[InstallDelete]
; An older engine's files must not linger next to a newer one.
Type: filesandordirs; Name: "{app}\engine"

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; dlwithit:// — the browser extensions' wake link (windows\EXTENSION_WIRING.md). The app
; rewrites it at every start too, so a moved install still works.
Root: HKCU; Subkey: "Software\Classes\dlwithit"; ValueType: string; ValueName: ""; ValueData: "URL:dlwithit"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\dlwithit"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\dlwithit\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"",0"
Root: HKCU; Subkey: "Software\Classes\dlwithit\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""
; Open at login (the app's Settings switch reads and writes the same value).
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "dlwithit"; ValueData: """{app}\{#AppExe}"" --hidden"; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExe}"; Description: "Open dlwithit now"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Stop the app and its engine so their files can be removed.
Filename: "{sys}\taskkill.exe"; Parameters: "/IM {#AppExe} /F"; Flags: runhidden; RunOnceId: "StopApp"
Filename: "{sys}\taskkill.exe"; Parameters: "/IM dlwithit-engine.exe /F"; Flags: runhidden; RunOnceId: "StopEngine"

[UninstallDelete]
; Leaves %LOCALAPPDATA%\dlwithit (download history, settings, projects) and every
; downloaded file alone, like the Mac app. Remove that folder by hand for a clean slate.
Type: filesandordirs; Name: "{app}\engine"

[Messages]
FinishedLabel=dlwithit is installed.%n%nNext, add the browser extension: Chrome or Edge from the Chrome Web Store, Firefox from Firefox Add-ons (links in the README). The first time the extension opens dlwithit, your browser asks to allow it — choose Always allow.

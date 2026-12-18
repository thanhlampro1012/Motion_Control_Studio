; Motion Control Studio — Per-User Non-Admin Inno Setup 6 Installer Recipe (docs/07_RELEASE.md)
; Keeps installation binaries ({autopf}\MotionControlStudio) strictly separate from %LOCALAPPDATA%\MotionControlStudio user config.
; Zero Administrator privileges required (PrivilegesRequired=lowest).

#define MyAppName "Motion Control Studio"
#define MyAppVersion "1.1.0-rc.1"
#define MyAppPublisher "Motion Control Studio Contributors"
#define MyAppURL "https://github.com/thanhlampro1012/Motion_Control_Studio"
#define MyAppExeName "MotionControlStudio.exe"

[Setup]
AppId={{8F6C42C9-52F0-4E31-9B18-8E51B7F0C101}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
VersionInfoVersion=1.1.0.0
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
LicenseFile=..\..\LICENSE
DefaultDirName={autopf}\MotionControlStudio
DefaultGroupName={#MyAppName}
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline
OutputDir=..\..\artifacts\publish\installer
OutputBaseFilename=MotionControlStudio-Setup-win-x64
SetupIconFile=..\..\src\MotionControl.App\Assets\MotionControlStudio.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Tạo lối tắt ngoài màn hình Desktop (Create a Desktop shortcut)"; GroupDescription: "Lối tắt bổ sung:"

[Files]
Source: "..\..\artifacts\publish\standalone\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Mở {#MyAppName} ngay (Camera luôn TẮT mặc định)"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Cleanly remove HKCU startup, shortcuts, and Native Messaging registration while preserving user JSON config by default
Filename: "{app}\{#MyAppExeName}"; Parameters: "--uninstall-cleanup"; Flags: runhidden waituntilterminated; RunOnceId: "McsPerUserCleanup"

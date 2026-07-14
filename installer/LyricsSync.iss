#ifndef MyAppVersion
#define MyAppVersion "0.1.0"
#endif

#ifndef SourceDir
#define SourceDir "..\artifacts\release\LyricsSync-v" + MyAppVersion
#endif

[Setup]
AppId={{6F94D0D5-4A6B-46D9-9DFB-F7997D9E0C8B}
AppName=LyricsSync
AppVersion={#MyAppVersion}
AppPublisher=LyricsSync
DefaultDirName={localappdata}\Programs\LyricsSync
DefaultGroupName=LyricsSync
DisableProgramGroupPage=yes
OutputDir=..\artifacts\release
OutputBaseFilename=LyricsSync-Setup-v{#MyAppVersion}
Compression=lzma
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\LyricsSync.WinForms\Assets\LyricsSync.ico
UninstallDisplayIcon={app}\LyricsSync.exe
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"
Name: "bridge"; Description: "Install VirtualDJ bridge for the current user"; GroupDescription: "VirtualDJ integration:"; Flags: checkedonce

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\LyricsSync"; Filename: "{app}\LyricsSync.exe"
Name: "{autodesktop}\LyricsSync"; Filename: "{app}\LyricsSync.exe"; Tasks: desktopicon

[Run]
Filename: "powershell.exe"; Parameters: "-ExecutionPolicy Bypass -NoProfile -File ""{app}\Install-VirtualDJBridge.ps1"""; Description: "Install VirtualDJ bridge"; Flags: runhidden postinstall skipifsilent; Tasks: bridge
Filename: "{app}\LyricsSync.exe"; Description: "Launch LyricsSync"; Flags: nowait postinstall skipifsilent

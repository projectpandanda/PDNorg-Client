#define AppVer "1.0.0"
[Setup]
AppId={{6E1B5C2A-8F4D-4C7E-9B3A-2D5F7A1C9E40}
AppName=Pandanda.org
AppVersion={#AppVer}
AppPublisher=Pandanda.org
AppPublisherURL=https://pandanda.org
CloseApplications=yes
DefaultDirName={autopf}\Pandanda.org
DefaultGroupName=Pandanda.org
UninstallDisplayIcon={app}\Pandanda.org.exe
OutputDir=out\release
OutputBaseFilename=Pandanda.org-Client-Setup-{#AppVer}
SetupIconFile=assets\icon.ico
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"

[Files]
Source: "out\Pandanda.org.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Pandanda.org"; Filename: "{app}\Pandanda.org.exe"
Name: "{autodesktop}\Pandanda.org"; Filename: "{app}\Pandanda.org.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Pandanda.org.exe"; Description: "Open Pandanda.org Client"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Pandanda.org.exe"; Flags: nowait; Check: WizardSilent

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\Pandanda.org"
Type: filesandordirs; Name: "{userappdata}\Pandanda.org"

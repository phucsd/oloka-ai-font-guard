#define MyAppName "Oloka AI Font & Registry Guard"
#define MyAppVersion "1.1.0"
#define MyAppPublisher "Oloka Studio"
#define MyAppURL "https://oloka.net"
#define MyAppExeName "OlokaFontGuard.exe"

[Setup]
AppId={{D4B9E82A-61C4-49F2-A83D-9E517C204B18}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL=https://github.com/phucsd/oloka-ai-font-guard
AppUpdatesURL=https://github.com/phucsd/oloka-ai-font-guard/releases
DefaultDirName={autopf}\OlokaFontGuard
DefaultGroupName={#MyAppName}
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=dist
OutputBaseFilename=OlokaFontGuard_Setup_v{#MyAppVersion}
SetupIconFile=Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
DisableProgramGroupPage=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "bin\Release\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "Assets\app.ico"; DestDir: "{app}\Assets"; Flags: ignoreversion
Source: "LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Comment: "Fix Adobe Illustrator Font Freeze & CoolType.dll HKCU Registry Handle Leak"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Comment: "Fix Adobe Illustrator Font Freeze & CoolType.dll HKCU Registry Handle Leak"

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent

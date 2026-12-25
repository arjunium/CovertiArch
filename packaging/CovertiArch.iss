#define AppExe "CovertiArch.App.exe"
#define Payload "..\artifacts\publish\win-x64\"

[Setup]
AppId=CovertiArch
AppName=CovertiArch
AppVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\CovertiArch
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.19041
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=..\src\CovertiArch.App\Assets\app.ico
OutputDir=..\artifacts\release
OutputBaseFilename=CovertiArch-{#AppVersion}-win-x64-Setup
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "{#Payload}{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Payload}notices\*"; DestDir: "{app}\notices"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\CovertiArch"; Filename: "{app}\{#AppExe}"
Name: "{userdesktop}\CovertiArch"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "Launch CovertiArch"; Flags: postinstall nowait skipifsilent

; MinePortal Windows installer (Inno Setup 6).
; Build: publish the app, then compile with ISCC.
;   dotnet publish MinePortal\MinePortal.csproj -c Release -r win-x64 --self-contained true -o artifacts\publish\win-x64 -p:Version=0.1.1
;   ISCC.exe /DAppVersion=0.1.1 installer\MinePortal.iss

#ifndef AppVersion
  #define AppVersion "0.1.1"
#endif

#ifndef AppSourceDir
  #define AppSourceDir "..\artifacts\publish\win-x64"
#endif

#ifndef AppOutputDir
  #define AppOutputDir "..\artifacts"
#endif

#define AppName "MinePortal"
#define AppPublisher "MinePortal"
#define AppURL "https://github.com/M1XT3NZ/MinePortal"
#define AppExeName "MinePortal.exe"
#define AppId "{{A3F8C2E1-7B4D-4A9E-9C1F-2E8D6B5A4C30}"

[Setup]
AppId={#AppId}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL=https://github.com/M1XT3NZ/MinePortal/discussions
AppUpdatesURL={#AppURL}/releases
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE
OutputDir={#AppOutputDir}
OutputBaseFilename=MinePortal-{#AppVersion}-win-x64-Setup
SetupIconFile=..\MinePortal\Assets\mineportal-mark.ico
UninstallDisplayIcon={app}\{#AppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
CloseApplications=yes
RestartApplications=no
ChangesAssociations=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#AppSourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

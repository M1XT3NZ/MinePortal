; MinePortal Windows installer (Inno Setup 6+).
; Preferred:  powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1 [-Version 0.1.1]
; Direct ISCC always publishes a fresh framework-dependent Release build unless /DSkipPublish=1 is passed
; (used by build-installer.ps1 / CI after an explicit publish).
; Target machines need the .NET 11+ runtime (installer checks and can open the download page).

#ifndef AppVersion
  #define AppVersion "0.1.1"
#endif

#ifndef AppSourceDir
  #define AppSourceDir "..\artifacts\publish\win-x64"
#endif

#ifndef AppOutputDir
  #define AppOutputDir "..\artifacts"
#endif

#ifndef SkipPublish
  #define RepoRoot AddBackslash(SourcePath) + ".."
  #define PublishProject AddBackslash(RepoRoot) + "MinePortal\MinePortal.csproj"
  #define PublishOutDir AddBackslash(RepoRoot) + "artifacts\publish\win-x64"
  #define PublishArgs 'publish "' + PublishProject + '" -p:PublishProfile=FrameworkDependent -c Release -r win-x64 -o "' + PublishOutDir + '" -p:Version=' + AppVersion + ' -p:InformationalVersion=' + AppVersion + ' -warnaserror'
  ; Clear the output first: [Files] packages everything in this folder, so leftovers from an
  ; earlier publish (e.g. old self-contained runtime DLLs) would otherwise ship next to the new exe.
  #if Exec(GetEnv("ComSpec"), '/c if exist "' + PublishOutDir + '" rmdir /s /q "' + PublishOutDir + '"', RepoRoot, 1, SW_HIDE) != 0
    #error Failed to clear the previous publish output at artifacts\publish\win-x64.
  #endif
  #if Exec("dotnet.exe", PublishArgs, RepoRoot, 1, SW_HIDE) != 0
    #error Failed to publish a fresh Release win-x64 build for the installer. Fix the publish errors above, or run: powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
  #endif
#endif

#define AppName "MinePortal"
#define AppPublisher "MinePortal"
#define AppURL "https://github.com/M1XT3NZ/MinePortal"
#define AppExeName "MinePortal.exe"
#define AppId "{{A3F8C2E1-7B4D-4A9E-9C1F-2E8D6B5A4C30}"
#define DotNetRuntimeUrl "https://aka.ms/dotnet/11.0/dotnet-runtime-win-x64.exe"
#define MinDotNetMajor 11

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
Source: "{#AppSourceDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
{ MinePortal is an Avalonia app: it only needs Microsoft.NETCore.App (no WPF/WinForms), and
  RollForward=LatestMajor lets it run on any installed major >= MinDotNetMajor. }

function HasNetCoreAppAtLeast(const DotNetRoot: string; const MinMajor: Integer): Boolean;
var
  FindRec: TFindRec;
  SharedDir: string;
  Name: string;
  DotPos: Integer;
begin
  Result := False;
  if DotNetRoot = '' then
    Exit;

  SharedDir := AddBackslash(DotNetRoot) + 'shared\Microsoft.NETCore.App';
  if not DirExists(SharedDir) then
    Exit;

  if FindFirst(AddBackslash(SharedDir) + '*', FindRec) then
  try
    repeat
      Name := FindRec.Name;
      if ((FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0) and (Name <> '.') and (Name <> '..') then
      begin
        DotPos := Pos('.', Name);
        if DotPos > 1 then
          Name := Copy(Name, 1, DotPos - 1);
        if StrToIntDef(Name, 0) >= MinMajor then
        begin
          Result := True;
          Exit;
        end;
      end;
    until not FindNext(FindRec);
  finally
    FindClose(FindRec);
  end;
end;

function IsSupportedDotNetInstalled: Boolean;
var
  HostPath: string;
begin
  { InstalledVersions\sharedfx is often empty when the runtime came with Visual Studio or newer
    installers, so look at the host Path first. That value can be stale (folder deleted), so
    always fall back to the default Program Files location as well. }
  if RegQueryStringValue(HKLM64, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedhost', 'Path', HostPath)
     and HasNetCoreAppAtLeast(HostPath, {#MinDotNetMajor}) then
  begin
    Result := True;
    Exit;
  end;

  Result := HasNetCoreAppAtLeast(ExpandConstant('{commonpf64}\dotnet'), {#MinDotNetMajor});
end;

function InitializeSetup: Boolean;
var
  ErrorCode: Integer;
begin
  Result := True;
  if IsSupportedDotNetInstalled then
    Exit;

  if MsgBox(
       'MinePortal requires the .NET {#MinDotNetMajor} Runtime (x64) or newer, which was not detected.'#13#10#13#10 +
       'Open the download page now? After installing .NET, run this Setup again.',
       mbConfirmation, MB_YESNO) = IDYES then
  begin
    ShellExec('open', '{#DotNetRuntimeUrl}', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
  end;

  Result := False;
end;

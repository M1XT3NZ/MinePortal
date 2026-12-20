; MinePortal Windows installer (Inno Setup 6+).
; Preferred:  powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1 [-Version 0.1.1]
; Direct ISCC always publishes a fresh framework-dependent Release build unless /DSkipPublish=1 is passed
; (used by build-installer.ps1 / CI after an explicit publish).
; Needs the .NET 11+ runtime; Setup downloads and installs it silently when it is missing.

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
; Per-user install (%LocalAppData%\Programs\MinePortal): no admin needed to install or to update
; in place. Only installing a missing .NET runtime asks for elevation (it is a machine-wide install).
PrivilegesRequired=lowest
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
; In-app updates run Setup with /SILENT: relaunch MinePortal (as the signed-in user, not elevated) when done.
Filename: "{app}\{#AppExeName}"; Flags: nowait runasoriginaluser; Check: WizardSilent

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

var
  DownloadPage: TDownloadWizardPage;
  NeedsDotNet: Boolean;

function InitializeSetup: Boolean;
begin
  NeedsDotNet := not IsSupportedDotNetInstalled;
  Result := True;
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), SetupMessage(msgPreparingDesc), nil);
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := MemoDirInfo;
  if MemoGroupInfo <> '' then
    Result := Result + NewLine + NewLine + MemoGroupInfo;
  if MemoTasksInfo <> '' then
    Result := Result + NewLine + NewLine + MemoTasksInfo;
  if NeedsDotNet then
    Result := Result + NewLine + NewLine + 'Additional download:' + NewLine + Space +
      '.NET {#MinDotNetMajor} Runtime (x64), about 35 MB';
end;

{ Downloads and silently installs the .NET runtime when it is missing, before any files are copied. }
function InstallDotNet: Boolean;
var
  ResultCode: Integer;
begin
  Result := False;
  DownloadPage.Clear;
  DownloadPage.Add('{#DotNetRuntimeUrl}', 'dotnet-runtime-win-x64.exe', '');
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
    except
      if DownloadPage.AbortedByUser then
        Log('.NET runtime download cancelled by user.')
      else
        SuppressibleMsgBox('Could not download the .NET {#MinDotNetMajor} Runtime: ' + GetExceptionMessage + #13#10#13#10 +
          'Check your internet connection and run Setup again.', mbCriticalError, MB_OK, IDOK);
      Exit;
    end;

    DownloadPage.SetText('Installing the .NET {#MinDotNetMajor} Runtime...', 'This can take a minute.');
    DownloadPage.ProgressBar.Style := npbstMarquee;
    { ShellExec (not Exec) so Windows can show the UAC prompt the .NET installer needs. }
    if not ShellExec('', ExpandConstant('{tmp}\dotnet-runtime-win-x64.exe'), '/install /quiet /norestart', '',
                     SW_SHOW, ewWaitUntilTerminated, ResultCode) then
    begin
      SuppressibleMsgBox('Could not start the .NET {#MinDotNetMajor} Runtime installer: ' + SysErrorMessage(ResultCode),
        mbCriticalError, MB_OK, IDOK);
      Exit;
    end;

    { 0 = installed, 3010/1641 = installed but a reboot is pending (the app still runs). }
    if (ResultCode <> 0) and (ResultCode <> 3010) and (ResultCode <> 1641) then
    begin
      SuppressibleMsgBox('The .NET {#MinDotNetMajor} Runtime installer failed (exit code ' + IntToStr(ResultCode) + ').',
        mbCriticalError, MB_OK, IDOK);
      Exit;
    end;

    NeedsDotNet := False;
    Result := True;
  finally
    DownloadPage.ProgressBar.Style := npbstNormal;
    DownloadPage.Hide;
  end;
end;

const
  { Versions up to 0.1.6 installed machine-wide (Program Files) under the same AppId. }
  LegacyUninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{A3F8C2E1-7B4D-4A9E-9C1F-2E8D6B5A4C30}_is1';

{ Removes an old machine-wide install so the per-user copy doesn't sit next to it (two Start menu
  entries, two exes). The uninstaller asks for elevation once; user data in AppData is kept. }
procedure RemoveLegacyMachineInstall;
var
  UninstallString: string;
  ResultCode: Integer;
  Waited: Integer;
begin
  if not RegQueryStringValue(HKLM64, LegacyUninstallKey, 'UninstallString', UninstallString) then
    Exit;

  UninstallString := RemoveQuotes(UninstallString);
  if not FileExists(UninstallString) then
    Exit;

  Log('Removing the previous machine-wide install: ' + UninstallString);
  if not ShellExec('', UninstallString, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '',
                   SW_SHOW, ewWaitUntilTerminated, ResultCode) then
  begin
    Log('Could not start the previous uninstaller (declined elevation?): ' + SysErrorMessage(ResultCode));
    Exit;
  end;

  { The uninstaller relaunches itself from a temp copy and returns right away; wait for it to finish. }
  Waited := 0;
  while RegKeyExists(HKLM64, LegacyUninstallKey) and (Waited < 120) do
  begin
    Sleep(500);
    Waited := Waited + 1;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID <> wpReady then
    Exit;

  RemoveLegacyMachineInstall;
  if NeedsDotNet then
    Result := InstallDotNet;
end;

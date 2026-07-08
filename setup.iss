; SmbMounter Inno Setup Installer Script
; Requires: Inno Setup 6 (https://jrsoftware.org/isdl.php)
; Framework-dependent: auto-downloads .NET 8 Desktop Runtime if missing

#define MyAppName "SMB Mounter"
#define MyAppVersion "1.1.0"
#define MyAppPublisher "SmbMounter"
#define MyAppExeName "SmbMounter.exe"
; .NET 8.0.28 Windows Desktop Runtime (x64) - official Microsoft download
#define DotNetRuntimeUrl "https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/8.0.28/windowsdesktop-runtime-8.0.28-win-x64.exe"

[Setup]
AppId={{A1B2C3D4-E5F6-7890-ABCD-EF1234567890}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=publish
OutputBaseFilename=SmbMounter_Setup_{#MyAppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
UninstallDisplayName={#MyAppName}
SetupIconFile=app.ico
CloseApplications=force

AppModifyPath="{app}\{#MyAppExeName}"

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
Name: "autostart"; Description: "开机自动启动"; Flags: unchecked

[Files]
Source: "publish\SmbMounter.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "publish\app.ico"; DestDir: "{app}"; Flags: ignoreversion; Check: FileExists('publish\app.ico')
Source: "app.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app.ico"
Name: "{group}\卸载 {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app.ico"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "SmbMounter"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即启动 {#MyAppName}"; Flags: nowait postinstall skipifsilent

[Code]
// ── .NET 8 Desktop Runtime detection ──

function IsDotNet8DesktopInstalled: Boolean;
begin
  // Check registry for .NET 8 Windows Desktop runtime install path
  Result := RegKeyExists(HKLM, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App');
end;

// ── Download progress callback ──

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  if ProgressMax <> 0 then
    WizardForm.StatusLabel.Caption := Format('正在下载 .NET 8 运行时... %d%%', [Progress * 100 div ProgressMax])
  else
    WizardForm.StatusLabel.Caption := Format('正在下载 .NET 8 运行时... %d KB', [Progress div 1024]);
  Result := True;
end;

// ── Install .NET 8 Desktop Runtime if missing ──

procedure InstallDotNetRuntime;
var
  ResultCode: Integer;
  RuntimePath: String;
begin
  if IsDotNet8DesktopInstalled then
    Exit;

  WizardForm.StatusLabel.Caption := '正在下载 .NET 8 桌面运行时...';
  try
    DownloadTemporaryFile('{#DotNetRuntimeUrl}', 'dotnet-runtime-8.0-win-x64.exe', '', @OnDownloadProgress);
  except
    MsgBox('.NET 8 桌面运行时下载失败。' + #13#10 +
           '请手动下载安装: https://dotnet.microsoft.com/download/dotnet/8.0' + #13#10 +
           '选择 ".NET Desktop Runtime 8.x.x" (x64)', mbInformation, MB_OK);
    Exit;
  end;

  WizardForm.StatusLabel.Caption := '正在安装 .NET 8 桌面运行时...';
  RuntimePath := ExpandConstant('{tmp}\dotnet-runtime-8.0-win-x64.exe');
  if FileExists(RuntimePath) then
  begin
    Exec(RuntimePath, '/quiet /norestart', '',
         SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;

// ── Upgrade logic ──

function InitializeSetup(): Boolean;
var
  UninstallCmd: String;
  ErrorCode: Integer;
begin
  if RegQueryStringValue(HKCU,
    'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#SetupSetting("AppId")}',
    'UninstallString', UninstallCmd) then
  begin
    UninstallCmd := RemoveQuotes(UninstallCmd);
    Exec(UninstallCmd, '/SILENT /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, ErrorCode);
  end;
  Result := True;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
  begin
    InstallDotNetRuntime;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    RegDeleteValue(HKCU,
      'SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'SmbMounter');
    if MsgBox('是否删除配置文件和数据？', mbConfirmation, MB_YESNO) = IDNO then
    begin
    end
    else
    begin
      DelTree(ExpandConstant('{appdata}\SmbMounter'), True, True, True);
    end;
  end;
end;

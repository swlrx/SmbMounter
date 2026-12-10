; SmbMounter Inno Setup Installer Script
; Requires: Inno Setup 6 (https://jrsoftware.org/isdl.php)
; Self-contained Windows x64 app; no runtime download required.

#define MyAppName "SMB Mounter"
#define MyAppVersion "1.1.7"
#define MyAppPublisher "SmbMounter"
#define MyAppExeName "SmbMounter.exe"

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
; 保留 v1.1.0 的安装模式与注册表视图，以便原位升级。
ArchitecturesAllowed=x64compatible
UninstallDisplayName={#MyAppName}
SetupIconFile=app.ico
CloseApplications=yes
CloseApplicationsFilter={#MyAppExeName}
RestartApplications=no

AppModifyPath="{app}\{#MyAppExeName}"

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
Name: "autostart"; Description: "开机自动启动"; Flags: unchecked

[Files]
Source: "publish\SmbMounter.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "app.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app.ico"
Name: "{group}\卸载 {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app.ico"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "SmbMounter"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart; Check: IsManualInstall

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即启动 {#MyAppName}"; Flags: nowait postinstall skipifsilent; Check: IsManualInstall
Filename: "{app}\{#MyAppExeName}"; Flags: nowait runasoriginaluser; Check: RestartAfterUpdate

[Code]
function IsManualInstall: Boolean;
begin
  Result := ExpandConstant('{param:SMBUPDATE|}') = '';
end;

function RestartAfterUpdate: Boolean;
begin
  Result := ExpandConstant('{param:SMBUPDATE|}') = 'RESTART';
end;

function InitializeSetup: Boolean;
var
  I: Integer;
begin
  Result := True;
  if IsManualInstall then Exit;
  // The verified installer is launched first so UAC cancellation can be handled;
  // wait for the app to finish its normal exit before replacing files.
  for I := 1 to 50 do
  begin
    if not CheckForMutexes('SmbMounter_SingleInstance') then Exit;
    Sleep(200);
  end;
  Result := False;
  MsgBox('Please close SmbMounter and run the update again.', mbError, MB_OK);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    RegDeleteValue(HKCU,
      'SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'SmbMounter');
    if not UninstallSilent then
      if MsgBox('是否删除配置文件和数据？', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(ExpandConstant('{appdata}\SmbMounter'), True, True, True);
  end;
end;
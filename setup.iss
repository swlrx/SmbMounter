; SmbMounter Inno Setup Installer Script
; Requires: Inno Setup 6 (https://jrsoftware.org/isdl.php)

#define MyAppName "SMB Mounter"
#define MyAppVersion "1.0.0"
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
PrivilegesRequired=lowest
UninstallDisplayName={#MyAppName}
SetupIconFile=app.ico
CloseApplications=force

; Allow upgrade (install over existing)
AppModifyPath="{app}\{#MyAppExeName}"

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
Name: "autostart"; Description: "开机自动启动"; Flags: unchecked

[Files]
; Copy everything from publish output
Source: "publish\SmbMounter.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "publish\app.ico"; DestDir: "{app}"; Flags: ignoreversion; Check: FileExists('publish\app.ico')
Source: "app.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app.ico"
Name: "{group}\卸载 {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\app.ico"; Tasks: desktopicon

[Registry]
; Auto-start
Root: HKCU; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "SmbMounter"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即启动 {#MyAppName}"; Flags: nowait postinstall skipifsilent

[Code]
function InitializeSetup(): Boolean;
var
  OldVersion: String;
  UninstallCmd: String;
  ErrorCode: Integer;
begin
  // Check if old version exists, auto-uninstall before upgrade
  if RegQueryStringValue(HKCU,
    'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#SetupSetting("AppId")}',
    'UninstallString', UninstallCmd) then
  begin
    UninstallCmd := RemoveQuotes(UninstallCmd);
    Exec(UninstallCmd, '/SILENT /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, ErrorCode);
  end;
  Result := True;
end;

function InitializeUninstall(): Boolean;
begin
  // Try to close running instance gracefully
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // Remove auto-start registry entry (safety cleanup)
    RegDeleteValue(HKCU,
      'SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'SmbMounter');
    // Ask user if they want to remove config
    if MsgBox('是否删除配置文件和数据？', mbConfirmation, MB_YESNO) = IDNO then
    begin
      // Keep config - do nothing
    end
    else
    begin
      // Delete config directory
      DelTree(ExpandConstant('{appdata}\SmbMounter'), True, True, True);
    end;
  end;
end;

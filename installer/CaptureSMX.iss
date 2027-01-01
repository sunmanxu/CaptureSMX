; CaptureSMX Inno Setup 安装脚本
; 由 build.ps1 -Installer 调用 ISCC 编译，产物：dist\CaptureSMX-Setup-<版本>.exe
; 说明：使用自包含发布目录 dist\CaptureSMX-install（无需目标机预装 .NET 运行时）

#define MyAppName "CaptureSMX"
#define MyAppVersion "0.0.1"
#define MyAppPublisher "SUNMANXU"
#define MyAppExeName "CaptureSMX.exe"
#define MyAppId "{{7A5C4E2B-3D61-4E8F-9C1A-2B6D8E4F0A71}"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
VersionInfoVersion={#MyAppVersion}
VersionInfoDescription={#MyAppName} 安装程序
DefaultDirName={code:GetDefaultDir}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=CaptureSMX-Setup-{#MyAppVersion}
SetupIconFile=..\src\CaptureSMX\Assets\capturesmx.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ShowLanguageDialog=no

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\dist\CaptureSMX-install\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autodesktop}\CaptureSMX"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Comment: "CaptureSMX 截图与录屏"; Tasks: desktopicon
Name: "{autoprograms}\CaptureSMX"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Comment: "CaptureSMX 截图与录屏"
Name: "{autoprograms}\卸载 CaptureSMX"; Filename: "{uninstallexe}"

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,CaptureSMX}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM CaptureSMX.exe /F /T"; Flags: runhidden; RunOnceId: "KillCaptureSMX"

[Code]
function GetDefaultDir(Param: String): String;
begin
  if DirExists('E:\Program Files') then
    Result := 'E:\Program Files\CaptureSMX'
  else
    Result := ExpandConstant('{autopf}\CaptureSMX');
end;

// 安装前先结束正在运行的 CaptureSMX（托盘程序没有主窗口，Restart Manager 关不掉）
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM CaptureSMX.exe /F /T', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := '';
end;

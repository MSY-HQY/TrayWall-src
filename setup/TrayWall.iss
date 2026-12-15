; TrayWall 安装脚本（Inno Setup 6）
;
; 编译：
;   ISCC.exe /DSourceDir="<解压后的发布包目录>" /DOutDir="<输出目录>" TrayWall.iss
;
; 装到当前用户目录（{userpf}），不需要管理员权限：任务栏注入的是当前用户会话里的 explorer。

#ifndef SourceDir
  #define SourceDir "D:\Desk\壁纸轮播\发布\staging\TrayWall_20261215"
#endif
#ifndef OutDir
  #define OutDir "D:\Desk\壁纸轮播\发布"
#endif

#define MyAppName "TrayWall"
#define MyAppVersion "1.0"
#define MyAppPublisher "MSY-HQY"
#define MyAppURL "https://github.com/MSY-HQY/TrayWall"

[Setup]
AppId={{8B2F1C3A-4D5E-4F60-9A7B-2C3D4E5F6A7B}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={userpf}\{#MyAppName}
DefaultGroupName={#MyAppName}
PrivilegesRequired=lowest
ShowLanguageDialog=yes
OutputDir={#OutDir}
OutputBaseFilename=TrayWall_1.0_Setup
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
SetupIconFile={#SourceDir}\icon.ico
UninstallDisplayIcon={app}\TrayWall.exe
UninstallDisplayName={#MyAppName} {#MyAppVersion}
VersionInfoVersion=1.0.0.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} 安装程序 / Setup

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
chinesesimplified.UserGuide=使用说明
english.UserGuide=User Guide
chinesesimplified.AutoStart=开机自动启动 TrayWall
english.AutoStart=Start TrayWall automatically when I sign in
chinesesimplified.AdditionalTasks=附加任务：
english.AdditionalTasks=Additional tasks:
chinesesimplified.KillNote=TrayWall 正在运行，安装程序会先把它关掉。
english.KillNote=TrayWall is running. Setup will close it first.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "autostart"; Description: "{cm:AutoStart}"; GroupDescription: "{cm:AdditionalTasks}"

[Files]
Source: "{#SourceDir}\TrayWall.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\TrayWall.Player.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\libmpv-2.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\icon.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\tw\tw_inject.exe"; DestDir: "{app}\tw"; Flags: ignoreversion
Source: "{#SourceDir}\tw\tw_tap.dll"; DestDir: "{app}\tw"; Flags: ignoreversion
Source: "{#SourceDir}\使用说明.pdf"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\第三方许可\*"; DestDir: "{app}\第三方许可"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\TrayWall.exe"
Name: "{group}\{cm:UserGuide}"; Filename: "{app}\使用说明.pdf"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\TrayWall.exe"; Tasks: desktopicon

[Registry]
; 跟程序自己写的开机自启项同名同格式：HKCU\...\Run 下的 WallpaperSwitch，值是带引号的完整路径
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "WallpaperSwitch"; ValueData: """{app}\TrayWall.exe"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\TrayWall.exe"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[Code]
procedure KillApp;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM TrayWall.exe /T', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM TrayWall.Player.exe /T', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    KillApp;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    KillApp;
    { 程序里自己开的开机自启也要清掉，不然卸载后还留着启动项 }
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'WallpaperSwitch');
  end;
end;

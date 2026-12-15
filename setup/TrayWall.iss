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
#define MyAppVersion "1.0.2"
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
OutputBaseFilename=TrayWall_1.0.2_Setup
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
SetupIconFile={#SourceDir}\icon.ico
UninstallDisplayIcon={app}\TrayWall.exe
UninstallDisplayName={#MyAppName} {#MyAppVersion}
VersionInfoVersion=1.0.2.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} 安装程序 / Setup

[Languages]
Name: "chinesesimplified"; MessagesFile: "ChineseSimplified.isl"
Name: "english"; MessagesFile: "English.isl"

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
var
  WallpaperPage: TInputDirWizardPage;

procedure InitializeWizard;
begin
  { 选完安装目录之后，多问一句壁纸放哪。这一页中英写在一起，不跟着语言走 }
  WallpaperPage := CreateInputDirPage(wpSelectDir,
    '壁纸文件夹 / Wallpaper folder',
    '选一个位置，安装程序会在里面建 wallpaper 文件夹，里面再分 StatiWallpaper、LiveWallpaper、InteractiveWallpaper 三个子文件夹。' + #13#10 +
    'Pick a location. Setup will create a wallpaper folder inside it with three subfolders.',
    '壁纸存放位置 / Where wallpapers will be stored',
    False, 'wallpaper');
  WallpaperPage.Add('位置 / &Location:');
  WallpaperPage.Values[0] := ExpandConstant('{userdocs}');
end;

function WallpaperRoot: String;
begin
  Result := AddBackslash(WallpaperPage.Values[0]) + 'wallpaper';
end;

procedure MakeWallpaperFolders;
var
  Root: String;
begin
  Root := WallpaperRoot;
  if not ForceDirectories(Root) then
  begin
    MsgBox('建不了这个文件夹，请换一个位置：' + #13#10 + Root + #13#10 + #13#10 +
           'Cannot create this folder, please pick another location.', mbError, MB_OK);
    exit;
  end;
  ForceDirectories(Root + '\StatiWallpaper');
  ForceDirectories(Root + '\LiveWallpaper');
  ForceDirectories(Root + '\InteractiveWallpaper');
end;

procedure WriteFolderSetting;
var
  CfgDir, CfgPath, Root: String;
  Lines: TArrayOfString;
begin
  Root := WallpaperRoot;
  CfgDir := ExpandConstant('{userappdata}\TrayWall');
  CfgPath := CfgDir + '\config.txt';
  if not ForceDirectories(CfgDir) then exit;
  { 已经有配置就不动它，免得覆盖你原来的设置——程序里「壁纸资源」随时能改 }
  if FileExists(CfgPath) then exit;
  { 必须写 UTF-8：SaveStringToFile 写的是系统代码页，程序按 UTF-8 读，
    用户名带中文的话装完第一次启动读到的就是乱码路径 }
  SetArrayLength(Lines, 1);
  Lines[0] := 'folder=' + Root;
  SaveStringsToUTF8File(CfgPath, Lines, False);
end;

function AppRunning: Boolean;
var
  ResultCode: Integer;
  Tmp: String;
  Lines: TArrayOfString;
  i: Integer;
begin
  Tmp := ExpandConstant('{tmp}\tw_tasklist.txt');
  Exec(ExpandConstant('{sys}\cmd.exe'), '/C tasklist /FI "IMAGENAME eq TrayWall.exe" /NH > "' + Tmp + '"',
       '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := False;
  if LoadStringsFromFile(Tmp, Lines) then
    for i := 0 to GetArrayLength(Lines) - 1 do
      if Pos('TrayWall.exe', Lines[i]) > 0 then
        Result := True;
  DeleteFile(Tmp);
end;

{ 强杀之后任务栏可能停在亚克力/透明：注入件还在 explorer 里按样式文件刷，
  所以把样式文件写成还原档，任务栏这一半就回来了（图标那一半只能靠程序自己收尾） }
procedure RestoreTaskbarStyle;
var
  Dir, Path: String;
begin
  Dir := ExpandConstant('{userappdata}\TrayWall\tw');
  Path := Dir + '\tw_style.txt';
  if not ForceDirectories(Dir) then exit;
  { 内容全是 ASCII，用 ANSI 写出来和 UTF-8 无 BOM 一模一样，不会带 BOM 把注入件的解析搞坏 }
  SaveStringToFile(Path, 'style=0' + #13#10 + 'color=0x00000000' + #13#10 + 'line=1' + #13#10, False);
end;

procedure KillApp;
var
  ResultCode: Integer;
  i: Integer;
begin
  if not AppRunning then exit;   { 没在跑就别白等 }
  { 先请它自己退：退出前会还原任务栏和桌面图标。
    程序没有主窗口，taskkill 不带 /F 关不掉它，所以用退出标记文件 }
  ForceDirectories(ExpandConstant('{userappdata}\TrayWall'));
  SaveStringToFile(ExpandConstant('{userappdata}\TrayWall\quit.flag'), '', False);
  for i := 1 to 10 do           { 最多等 5 秒，覆盖动态壁纸最坏收尾 ≈ 2.6 秒 }
  begin
    Sleep(500);
    if not AppRunning then exit;
  end;
  { 还不走就强杀，然后把任务栏样式写成还原档 }
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM TrayWall.exe /T', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM TrayWall.Player.exe /T', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  RestoreTaskbarStyle;
  DeleteFile(ExpandConstant('{userappdata}\TrayWall\quit.flag'));
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
    KillApp;
  if CurStep = ssPostInstall then
  begin
    MakeWallpaperFolders;
    WriteFolderSetting;
  end;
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

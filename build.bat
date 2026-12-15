@echo off
setlocal
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set HERE=%~dp0
set OUT=%HERE%out
if not exist "%OUT%" mkdir "%OUT%"

"%CSC%" /nologo /target:winexe /codepage:65001 /win32icon:"%HERE%assets\icon.ico" /out:"%OUT%\TrayWall.exe" /r:System.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "%HERE%src\Native.cs" "%HERE%src\AppIcon.cs" "%HERE%src\AssemblyInfo.cs" "%HERE%src\Log.cs" "%HERE%src\AppConfig.cs" "%HERE%src\Strings.cs" "%HERE%src\Theme.cs" "%HERE%src\Wallpaper.cs" "%HERE%src\DesktopIcons.cs" "%HERE%src\TaskbarStyle.cs" "%HERE%src\PopupMenu.cs" "%HERE%src\ColorPicker.cs" "%HERE%src\IntervalDialog.cs" "%HERE%src\SourceDialog.cs" "%HERE%src\AboutDialog.cs" "%HERE%src\DesktopLayer.cs" "%HERE%src\FadeOverlay.cs" "%HERE%src\LiveHost.cs" "%HERE%src\TrayApp.cs" "%HERE%src\Program.cs"
if errorlevel 1 exit /b 1

rem 渲染进程：动态壁纸用的独立 exe，播视频崩了不连累主程序
"%CSC%" /nologo /target:winexe /codepage:65001 /out:"%OUT%\TrayWall.Player.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll "%HERE%src\Native.cs" "%HERE%src\Log.cs" "%HERE%src\DesktopLayer.cs" "%HERE%src\Mpv.cs" "%HERE%src\PlayerMain.cs"
if errorlevel 1 exit /b 1

rem libmpv 放在渲染进程旁边（LGPL，必须能被别人替换）
if exist "%HERE%vendor\mpv\libmpv-2.dll" copy /y "%HERE%vendor\mpv\libmpv-2.dll" "%OUT%\libmpv-2.dll" >nul

rem 运行时旁挂文件：图标 + 注入件（注入件启动时会复制到 AppData 的 TrayWall 目录下）
if exist "%HERE%assets\icon.ico" copy /y "%HERE%assets\icon.ico" "%OUT%\icon.ico" >nul
if not exist "%OUT%\tw" mkdir "%OUT%\tw"
if exist "%HERE%tap\out\tw_tap.dll" copy /y "%HERE%tap\out\tw_tap.dll" "%OUT%\tw\tw_tap.dll" >nul
if exist "%HERE%tap\out\tw_inject.exe" copy /y "%HERE%tap\out\tw_inject.exe" "%OUT%\tw\tw_inject.exe" >nul

echo BUILD_OK

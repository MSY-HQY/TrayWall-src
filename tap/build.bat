@echo off
setlocal
call "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul
set SDK=C:\Program Files (x86)\Windows Kits\10\Include\10.0.26100.0
if not exist out mkdir out
cl /nologo /LD /EHsc /std:c++17 /O2 /W3 /utf-8 /Zc:__cplusplus /wd4002 /I "%SDK%\um" /I "%SDK%\winrt" /I "%SDK%\cppwinrt" twtap.cpp /Fo:out\ /link /OUT:out\tw_tap.dll /EXPORT:DllGetClassObject /EXPORT:DllCanUnloadNow /EXPORT:TwHookProc ole32.lib oleaut32.lib user32.lib windowsapp.lib
if errorlevel 1 exit /b 1
cl /nologo /EHsc /std:c++17 /O2 /W3 /utf-8 /Zc:__cplusplus twinject.cpp /Fo:out\ /link /OUT:out\tw_inject.exe user32.lib
if errorlevel 1 exit /b 1
echo BUILD_OK

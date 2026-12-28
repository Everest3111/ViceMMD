@echo off
rem Builds ViceMMD.asi into plugin\out. Needs Visual Studio 2022 (or its Build Tools) with "Desktop development with C++".
setlocal
cd /d "%~dp0"
where cl >nul 2>nul && goto build
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" echo Visual Studio was not found. & exit /b 1
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%i"
if not defined VS echo Visual Studio has no C++ tools. & exit /b 1
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1

:build
if not exist out mkdir out
set MH=third_party\minhook
lib /nologo /def:third_party\vicehook\ViceHook.def /machine:x64 /out:out\ViceHook.lib || exit /b 1
cl /nologo /c /O2 /MT /W3 /I%MH% /Foout\ %MH%\buffer.c %MH%\hook.c %MH%\trampoline.c %MH%\hde\hde64.c || exit /b 1
cl /nologo /MP /c /O2 /EHsc /MT /std:c++20 /W4 /DWIN32_LEAN_AND_MEAN /DNOMINMAX /Foout\ ^
   src\pose_engine.cpp src\emote_runtime.cpp src\wheel_hud.cpp src\menu_hud.cpp src\host.cpp src\addon_main.cpp || exit /b 1
link /nologo /DLL /OUT:out\ViceMMD.asi ^
   out\pose_engine.obj out\emote_runtime.obj out\wheel_hud.obj out\menu_hud.obj out\host.obj out\addon_main.obj ^
   out\buffer.obj out\hook.obj out\trampoline.obj out\hde64.obj out\ViceHook.lib user32.lib || exit /b 1
echo Built out\ViceMMD.asi

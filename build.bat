@echo off
rem JTalk Sing build: needs Visual Studio (C++) for the DLL. JTalkSing.exe uses the csc.exe that comes with Windows.
cd /d %~dp0
set VSW="%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
for /f "usebackq delims=" %%i in (`call %VSW% -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set VS=%%i
if not defined VS for %%d in ("%ProgramFiles%\Microsoft Visual Studio\2022\Community") do if exist "%%~d\VC\Auxiliary\Build\vcvars64.bat" set VS=%%~d
if not defined VS echo Visual Studio C++ tools not found & exit /b 1
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul
if not exist obj mkdir obj
if not exist dist\JTalkSing mkdir dist\JTalkSing
set E=hts_engine_API-1.10
cl /nologo /O2 /MT /utf-8 /W2 /wd4477 /LD /D_CRT_SECURE_NO_WARNINGS /Dexit=sing_exit /I %E%\include /I %E%\lib hts_sing.c %E%\lib\HTS_*.c /Foobj\ /Fe:dist\JTalkSing\hts_sing.dll /link winmm.lib /IMPLIB:obj\hts_sing.lib || exit /b 1
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:dist\JTalkSing\JTalkSing.exe JTalkSing.cs || exit /b 1
xcopy /y /q /i voice dist\JTalkSing\voice >nul
xcopy /y /q /i demo\sakura.ust dist\JTalkSing\demo\ >nul
copy /y README.md dist\JTalkSing\README.md >nul
copy /y LICENSE dist\JTalkSing\LICENSE.txt >nul
copy /y THIRD_PARTY_LICENSES.txt dist\JTalkSing\ >nul
echo OK

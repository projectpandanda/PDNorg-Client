@echo off
setlocal EnableDelayedExpansion
cd /d "%~dp0"
set OCX=
set OCXCOUNT=0
for %%f in (lib\*.ocx) do (
  set OCX=%%f
  set /a OCXCOUNT+=1
)
if !OCXCOUNT!==0 (
  echo No .ocx in lib.
  goto end
)
if !OCXCOUNT! gtr 1 (
  echo More than one .ocx in lib.
  goto end
)
if not exist out\release mkdir out\release
del /q out\release\Pandanda.org-Client-Setup-*.exe out\release\version.txt 2>nul

set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /win32icon:assets\icon.ico "/resource:!OCX!,flash.ocx" /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:out\Pandanda.org.exe src\Pandanda.cs
if errorlevel 1 (
  echo Build failed.
  goto end
)

set ISCC=
for %%d in ("%LOCALAPPDATA%\Programs\Inno Setup 7" "%ProgramFiles%\Inno Setup 7" "%ProgramFiles(x86)%\Inno Setup 7" "%LOCALAPPDATA%\Programs\Inno Setup 6" "%ProgramFiles%\Inno Setup 6" "%ProgramFiles(x86)%\Inno Setup 6") do (
  if not defined ISCC if exist "%%~d\ISCC.exe" set ISCC=%%~d\ISCC.exe
)
if not defined ISCC for /f "delims=" %%p in ('where ISCC.exe 2^>nul') do if not defined ISCC set ISCC=%%p
if not defined ISCC (
  echo Inno Setup not found.
  goto end
)
"%ISCC%" /Q installer.iss
if errorlevel 1 (
  echo Installer failed.
  goto end
)

set ver=
for /f "tokens=3" %%v in ('findstr /b /c:"#define AppVer" installer.iss') do set ver=%%~v
set hash=
for /f "skip=1 delims=" %%h in ('certutil -hashfile out\release\Pandanda.org-Client-Setup-!ver!.exe SHA256') do if not defined hash set hash=%%h
set hash=!hash: =!
> out\release\version.txt (
  echo version=!ver!
  echo url=https://github.com/projectpandanda/PDNorg-Client/releases/download/v!ver!/Pandanda.org-Client-Setup-!ver!.exe
  echo sha256=!hash!
  echo min=
)
echo Done: v!ver! in out\release

:end
pause

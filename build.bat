@echo off
setlocal
rem Builds everything for a release: dist\MiniWin.exe, dist\MiniWin-Setup-<version>.exe, their .sha256 files,
rem and fills the SHA-256 placeholders in docs\RELEASE-<version>.md. Double-click it or run it from any folder.
cd /d "%~dp0"

rem ---- version (MiniWin.csproj is the single source; Program.cs must match)
set VER=
for /f "tokens=3 delims=<>" %%v in ('findstr /c:"<Version>" MiniWin.csproj') do set VER=%%v
if "%VER%"=="" ( echo [MiniWin] Version not found in MiniWin.csproj & pause & exit /b 1 )
set SHORT=%VER%
if "%VER:~-2%"==".0" set SHORT=%VER:~0,-2%
findstr /c:"Version = \"%SHORT%\"" src\Program.cs >nul || ( echo [MiniWin] src\Program.cs Version does not match %SHORT% ^(MiniWin.csproj says %VER%^). Fix it first. & pause & exit /b 1 )
echo [MiniWin] Version %VER%

rem ---- tools
dotnet --list-sdks 2>nul | findstr /r "^[0-9]" >nul
if not %errorlevel%==0 (
  echo [MiniWin] .NET SDK not found. Install it:  winget install Microsoft.DotNet.SDK.8
  pause
  exit /b 1
)
set NSIS=
for /f "delims=" %%m in ('where makensis 2^>nul') do if not defined NSIS set "NSIS=%%m"
if not defined NSIS if exist "%ProgramFiles(x86)%\NSIS\makensis.exe" set "NSIS=%ProgramFiles(x86)%\NSIS\makensis.exe"
if not defined NSIS if exist "%ProgramFiles%\NSIS\makensis.exe" set "NSIS=%ProgramFiles%\NSIS\makensis.exe"
if not defined NSIS (
  echo [MiniWin] NSIS not found. Install it:  winget install NSIS.NSIS
  pause
  exit /b 1
)

rem ---- if MiniWin is running, the .exe is locked: close it properly (gives the windows back) and reopen it at the end
set REOPEN=0
tasklist /fi "imagename eq MiniWin.exe" 2>nul | find /i "MiniWin.exe" >nul && set REOPEN=1
if %REOPEN%==1 if exist dist\MiniWin.exe (echo [MiniWin] Closing the running MiniWin... & start /wait "" dist\MiniWin.exe --exit)

echo [MiniWin] Building the program...
dotnet build MiniWin.csproj -c Release -o dist
if not %errorlevel%==0 goto fail

echo [MiniWin] Building the installer...
"%NSIS%" /V2 -DVERSION=%VER% installer\MiniWin.nsi
if not %errorlevel%==0 goto fail
if not exist "dist\MiniWin-Setup-%VER%.exe" goto fail

rem ---- SHA-256 files + release notes
powershell -NoProfile -ExecutionPolicy Bypass -Command "$v='%VER%'; $e=(Get-FileHash 'dist\MiniWin.exe' -Algorithm SHA256).Hash.ToLower(); $s=(Get-FileHash ('dist\MiniWin-Setup-'+$v+'.exe') -Algorithm SHA256).Hash.ToLower(); [IO.File]::WriteAllText('dist\MiniWin.exe.sha256', $e); [IO.File]::WriteAllText('dist\MiniWin-Setup-'+$v+'.exe.sha256', $s); $f='docs\RELEASE-'+$v+'.md'; if (Test-Path $f) { $t=[IO.File]::ReadAllText($f); [IO.File]::WriteAllText((Resolve-Path $f), $t.Replace('EXE_SHA256',$e).Replace('SETUP_SHA256',$s)) } else { Write-Host ('[MiniWin] No '+$f+' (release notes) yet') }; Write-Host ''; Write-Host ('MiniWin.exe                  '+$e); Write-Host ('MiniWin-Setup-'+$v+'.exe   '+$s)"
if not %errorlevel%==0 goto fail

echo.
echo [MiniWin] Done: dist\MiniWin.exe and dist\MiniWin-Setup-%VER%.exe
if %REOPEN%==1 start "" "%~dp0dist\MiniWin.exe"
pause
exit /b 0

:fail
echo.
echo [MiniWin] FAILED - see the messages above.
if %REOPEN%==1 if exist dist\MiniWin.exe start "" "%~dp0dist\MiniWin.exe"
pause
exit /b 1

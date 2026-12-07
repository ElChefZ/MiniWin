@echo off
setlocal
cd /d "%~dp0"
dotnet --list-sdks 2>nul | findstr /r "^[0-9]" >nul
if not %errorlevel%==0 (
  echo [MiniWin] .NET SDK not found. It is only needed to REBUILD.
  echo The ready-made executable is already in dist\MiniWin.exe
  echo To install the SDK:  winget install Microsoft.DotNet.SDK.8
  pause
  exit /b 1
)
rem If MiniWin is running, the .exe is locked: close it properly (gives the windows back) and reopen it at the end.
set REOPEN=0
tasklist /fi "imagename eq MiniWin.exe" 2>nul | find /i "MiniWin.exe" >nul && set REOPEN=1
if %REOPEN%==1 if exist dist\MiniWin.exe (echo [MiniWin] Closing the running MiniWin... & start /wait "" dist\MiniWin.exe --exit)
echo [MiniWin] Building...
dotnet build MiniWin.csproj -c Release -o dist
if not %errorlevel%==0 ( (if %REOPEN%==1 start "" "%~dp0dist\MiniWin.exe") & pause & exit /b 1 )
certutil -hashfile dist\MiniWin.exe SHA256 | findstr /v ":" > dist\MiniWin.exe.sha256
echo.
echo [MiniWin] SHA-256 (publish it with the release):
type dist\MiniWin.exe.sha256
echo.
echo [MiniWin] Done: %~dp0dist\MiniWin.exe
if %REOPEN%==1 start "" "%~dp0dist\MiniWin.exe"
pause

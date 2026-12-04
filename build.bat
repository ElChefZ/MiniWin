@echo off
setlocal
cd /d "%~dp0"
dotnet --list-sdks 2>nul | findstr /r "^[0-9]" >nul
if not %errorlevel%==0 (
  echo [MiniWin] .NET SDK nao encontrado. So e preciso para RECOMPILAR.
  echo O executavel pronto ja esta em dist\MiniWin.exe
  echo Para instalar o SDK:  winget install Microsoft.DotNet.SDK.8
  pause
  exit /b 1
)
echo [MiniWin] Compilando...
dotnet build MiniWin.csproj -c Release -o dist
if not %errorlevel%==0 ( pause & exit /b 1 )
certutil -hashfile dist\MiniWin.exe SHA256 | findstr /v ":" > dist\MiniWin.exe.sha256
echo.
echo [MiniWin] SHA-256 (publique junto com a release):
type dist\MiniWin.exe.sha256
echo.
echo [MiniWin] Pronto: %~dp0dist\MiniWin.exe
pause

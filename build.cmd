@echo off
cd /d "%~dp0"
echo ========================================================
echo Compilando VideoKioskSync Player.exe e VideoKioskSync Client.exe...
echo ========================================================

powershell -NoLogo -NoProfile -Command "Get-Process 'VideoKioskSync*' -ErrorAction SilentlyContinue | Stop-Process -Force" >nul 2>&1

echo [1/2] Compilando VideoKioskSync Player.exe...
"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" @"%~dp0build-player.rsp"
if %ERRORLEVEL% NEQ 0 (
    echo [ERRO] Falha ao compilar VideoKioskSync Player.exe
    if "%1" neq "--nopause" pause
    exit /b %ERRORLEVEL%
)
echo [OK] VideoKioskSync Player.exe compilado com sucesso!

echo.
echo [2/2] Compilando VideoKioskSync Client.exe...
"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" @"%~dp0build-client.rsp"
if %ERRORLEVEL% NEQ 0 (
    echo [ERRO] Falha ao compilar VideoKioskSync Client.exe
    if "%1" neq "--nopause" pause
    exit /b %ERRORLEVEL%
)
echo [OK] VideoKioskSync Client.exe compilado com sucesso!

echo.
echo ========================================================
echo [SUCESSO] Todos os executaveis foram compilados com sucesso!
echo ========================================================
if "%1" neq "--nopause" pause

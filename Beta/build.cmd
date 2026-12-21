@echo off
cd /d "%~dp0"
echo ========================================================
echo Compilando VideoKioskSync Player.exe e VideoKioskSync Remote.exe...
echo ========================================================

if "%1" neq "--nopause" (
    powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0version_bump.ps1" -Interactive
    if %ERRORLEVEL% NEQ 0 (
        echo [ERRO] Falha ao verificar/atualizar versao
        pause
        exit /b %ERRORLEVEL%
    )
)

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
echo [2/2] Compilando VideoKioskSync Remote.exe...
"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe" @"%~dp0build-client.rsp"
if %ERRORLEVEL% NEQ 0 (
    echo [ERRO] Falha ao compilar VideoKioskSync Remote.exe
    if "%1" neq "--nopause" pause
    exit /b %ERRORLEVEL%
)
echo [OK] VideoKioskSync Remote.exe compilado com sucesso!

echo.
echo ========================================================
echo [SUCESSO] Todos os executaveis foram compilados com sucesso!
echo ========================================================
if "%1" neq "--nopause" (
    powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0version_bump.ps1" -ArchiveRelease
    pause
) else (
    if "%2"=="--archive" (
        powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0version_bump.ps1" -ArchiveRelease
    ) else (
        powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0version_bump.ps1" -SignRoot
    )
)

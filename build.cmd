@echo off
setlocal EnableDelayedExpansion
cd /d "%~dp0"

set "BUILD_PLAYER=0"
set "BUILD_REMOTE=0"
set "NOPAUSE=0"
set "ARCHIVE=0"

for %%A in (%*) do (
    if /i "%%~A"=="--player" set "BUILD_PLAYER=1"
    if /i "%%~A"=="--remote" set "BUILD_REMOTE=1"
    if /i "%%~A"=="--nopause" set "NOPAUSE=1"
    if /i "%%~A"=="--archive" set "ARCHIVE=1"
)

if "!BUILD_PLAYER!"=="0" if "!BUILD_REMOTE!"=="0" (
    set "BUILD_PLAYER=1"
    set "BUILD_REMOTE=1"
)

set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

echo ========================================================
if "!BUILD_PLAYER!!BUILD_REMOTE!"=="11" echo Compilando VideoKioskSyncPlayer.exe e VideoKioskSyncRemote.exe...
if "!BUILD_PLAYER!!BUILD_REMOTE!"=="10" echo Compilando apenas VideoKioskSyncPlayer.exe...
if "!BUILD_PLAYER!!BUILD_REMOTE!"=="01" echo Compilando apenas VideoKioskSyncRemote.exe...
echo ========================================================

if "!NOPAUSE!"=="0" (
    powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0version_bump.ps1" -Interactive
    if !ERRORLEVEL! NEQ 0 (
        echo [ERRO] Falha ao verificar/atualizar versao
        pause
        exit /b !ERRORLEVEL!
    )
)

if "!BUILD_PLAYER!"=="1" (
    powershell -NoLogo -NoProfile -Command "Get-Process 'VideoKioskSyncPlayer' -ErrorAction SilentlyContinue | Stop-Process -Force" >nul 2>&1
    echo [Player] Compilando VideoKioskSyncPlayer.exe...
    "%CSC%" @"%~dp0build-player.rsp"
    if !ERRORLEVEL! NEQ 0 (
        echo [ERRO] Falha ao compilar VideoKioskSyncPlayer.exe
        if "!NOPAUSE!"=="0" pause
        exit /b !ERRORLEVEL!
    )
    echo [OK] VideoKioskSyncPlayer.exe compilado com sucesso.
    echo.
)

if "!BUILD_REMOTE!"=="1" (
    powershell -NoLogo -NoProfile -Command "Get-Process 'VideoKioskSyncRemote' -ErrorAction SilentlyContinue | Stop-Process -Force" >nul 2>&1
    echo [Remote] Compilando VideoKioskSyncRemote.exe...
    "%CSC%" @"%~dp0build-client.rsp"
    if !ERRORLEVEL! NEQ 0 (
        echo [ERRO] Falha ao compilar VideoKioskSyncRemote.exe
        if "!NOPAUSE!"=="0" pause
        exit /b !ERRORLEVEL!
    )
    echo [OK] VideoKioskSyncRemote.exe compilado com sucesso.
    echo.
)

echo ========================================================
echo [SUCESSO] Build concluido com sucesso.
echo ========================================================
if "!NOPAUSE!"=="0" (
    powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0version_bump.ps1" -ArchiveRelease
    pause
) else (
    if "!ARCHIVE!"=="1" (
        powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0version_bump.ps1" -ArchiveRelease
    ) else (
        powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0version_bump.ps1" -SignRoot
    )
)
endlocal

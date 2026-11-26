param([string]$target = "all", [string]$file = "")

$ErrorActionPreference = "Stop"

function Test-UnitSuite {
    $csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $outExe = Join-Path $PSScriptRoot "TestVideoKioskSync.tmp.exe"
    Write-Host "=== Compiling and Running TestVideoKioskSync.cs ==="
    try {
        & $csc "/out:$outExe" "@tests\build-test.rsp"
        if ($LASTEXITCODE -ne 0) {
            throw "Compilation of TestVideoKioskSync.cs failed with exit code $LASTEXITCODE"
        }
        & $outExe
        $testExit = $LASTEXITCODE
        if ($testExit -ne 0) {
            throw "TestVideoKioskSync.exe failed with exit code $testExit"
        }
    } finally {
        Remove-Item -LiteralPath $outExe -Force -ErrorAction SilentlyContinue
    }
}

function Test-Exe($relPath) {
    $fullPath = Resolve-Path $relPath -ErrorAction SilentlyContinue
    if (-not $fullPath) {
        throw "File not found: $relPath"
    }
    Write-Host "=== Testing: $fullPath ==="
    $p = Start-Process -FilePath $fullPath -PassThru -ErrorAction Stop
    Start-Sleep -Milliseconds 1500
    Write-Host "PID: $($p.Id) HasExited: $($p.HasExited)"
    if (-not $p.HasExited) {
        Stop-Process -Id $p.Id -Force
        Write-Host "Process stopped successfully"
    }
}

if ($file -ne "") {
    Test-Exe $file
} elseif ($target -eq "client") {
    Test-Exe "VideoKioskSync Client.exe"
} elseif ($target -eq "player") {
    Test-Exe "VideoKioskSync Player.exe"
} elseif ($target -eq "unit") {
    Test-UnitSuite
} else {
    Test-UnitSuite
    Test-Exe "VideoKioskSync Client.exe"
    Test-Exe "VideoKioskSync Player.exe"
}
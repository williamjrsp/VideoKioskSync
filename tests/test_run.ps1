param([string]$target = "all", [string]$file = "")

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path

function Test-UnitSuite {
    $csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $outExe = Join-Path $PSScriptRoot "TestVideoKioskSync.tmp.exe"
    Write-Host "=== Compiling and Running TestVideoKioskSync.cs ==="
    Push-Location -LiteralPath $repoRoot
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
        Pop-Location
        Remove-Item -LiteralPath $outExe -Force -ErrorAction SilentlyContinue
    }
}

function Test-Exe($relPath) {
    if ([System.IO.Path]::IsPathRooted($relPath)) {
        $candidate = $relPath
    } else {
        $candidate = Join-Path $repoRoot $relPath
    }
    if (-not (Test-Path -LiteralPath $candidate)) {
        throw "File not found: $candidate"
    }
    $fullPath = (Resolve-Path -LiteralPath $candidate).Path
    Write-Host "=== Testing: $fullPath ==="
    $p = Start-Process -FilePath $fullPath -WorkingDirectory $repoRoot -PassThru -ErrorAction Stop
    Start-Sleep -Milliseconds 1500
    $p.Refresh()
    Write-Host "PID: $($p.Id) HasExited: $($p.HasExited)"
    if ($p.HasExited) {
        $code = $p.ExitCode
        throw "Process crashed or exited prematurely: $fullPath (ExitCode=$code)"
    }
    Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue
    Write-Host "Process stopped successfully"
}

try {
    if ($file -ne "") {
        Test-Exe $file
    } elseif ($target -eq "client") {
        Test-Exe "VideoKioskSync Remote.exe"
    } elseif ($target -eq "player") {
        Test-Exe "VideoKioskSync Player.exe"
    } elseif ($target -eq "unit") {
        Test-UnitSuite
    } else {
        Test-UnitSuite
        Test-Exe "VideoKioskSync Remote.exe"
        Test-Exe "VideoKioskSync Player.exe"
    }
} catch {
    Write-Error $_
    exit 1
}

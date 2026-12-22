param(
    [switch]$Interactive,
    [switch]$Bump,
    [switch]$ArchiveRelease,
    [switch]$SignRoot,
    [string]$PreRelease = "",
    [string]$Notes = ""
)

$ErrorActionPreference = "Stop"
$rootDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$appInfoPath = Join-Path $rootDir "Shared\AppInfo.cs"
$playerAsmPath = Join-Path $rootDir "Player\AssemblyInfo.cs"
$remoteAsmPath = Join-Path $rootDir "Remote\AssemblyInfo.cs"

if (-not (Test-Path $appInfoPath)) {
    throw "Arquivo nao encontrado: $appInfoPath"
}

$appInfoContent = [System.IO.File]::ReadAllText($appInfoPath, [System.Text.Encoding]::UTF8)
$verMatch = [regex]::Match($appInfoContent, 'public const string Version = "(\d+)\.(\d+)\.(\d+)\.(\d{6})";')
if (-not $verMatch.Success) {
    throw "Formato de Version esperado (MAJOR.MINOR.PATCH.DDMMYY) nao encontrado em Shared\AppInfo.cs"
}

$major = [int]$verMatch.Groups[1].Value
$minor = [int]$verMatch.Groups[2].Value
$patch = [int]$verMatch.Groups[3].Value
$currentDateCode = $verMatch.Groups[4].Value
$currentFull = "$major.$minor.$patch.$currentDateCode"
$currentDisplay = "$major.$minor.$patch.$($currentDateCode.Substring(2, 4))"

function Get-NextTriple([int]$maj, [int]$min, [int]$pat) {
    $pat++
    if ($pat -gt 9) {
        $pat = 0
        $min++
        if ($min -gt 9) {
            $min = 0
            $maj++
        }
    }
    return @($maj, $min, $pat)
}

$now = Get-Date
$ddmmyy = $now.ToString("ddMMyy")
$mmyy = $now.ToString("MMyy")
$nextTriple = Get-NextTriple $major $minor $patch
$nextFull = "$($nextTriple[0]).$($nextTriple[1]).$($nextTriple[2]).$ddmmyy"
$nextDisplay = "$($nextTriple[0]).$($nextTriple[1]).$($nextTriple[2]).$mmyy"

$shouldBump = $Bump.IsPresent
if ($Interactive) {
    Write-Host ""
    Write-Host "Versao atual: $currentFull (detalhes: $currentDisplay)" -ForegroundColor Cyan
    Write-Host "Proxima versao: $nextFull (detalhes: $nextDisplay)" -ForegroundColor Green
    $ans = Read-Host "Deseja atualizar a versao antes de compilar? [S/N]"
    if ($ans -match '^(s|sim|y|yes)$') {
        $shouldBump = $true
    }
}

if ($shouldBump) {
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)

    $newAppInfo = [regex]::Replace(
        $appInfoContent,
        'public const string Version = "\d+\.\d+\.\d+\.\d{6}";',
        "public const string Version = `"$nextFull`";")
    $newAppInfo = [regex]::Replace(
        $newAppInfo,
        'public const string DisplayVersion = "[^"]+";',
        "public const string DisplayVersion = `"v$nextDisplay`";")
    [System.IO.File]::WriteAllText($appInfoPath, $newAppInfo, $utf8NoBom)

    foreach ($asmPath in @($playerAsmPath, $remoteAsmPath)) {
        if (Test-Path $asmPath) {
            $asmContent = [System.IO.File]::ReadAllText($asmPath, [System.Text.Encoding]::UTF8)
            $asmContent = [regex]::Replace($asmContent, '\[assembly: AssemblyVersion\("[^"]+"\)\]', "[assembly: AssemblyVersion(`"$nextDisplay`")]")
            $asmContent = [regex]::Replace($asmContent, '\[assembly: AssemblyFileVersion\("[^"]+"\)\]', "[assembly: AssemblyFileVersion(`"$nextDisplay`")]")
            $asmContent = [regex]::Replace($asmContent, '\[assembly: AssemblyInformationalVersion\("[^"]+"\)\]', "[assembly: AssemblyInformationalVersion(`"$nextFull`")]")
            [System.IO.File]::WriteAllText($asmPath, $asmContent, $utf8NoBom)
        }
    }

    $currentFull = $nextFull
    $currentDisplay = $nextDisplay
    Write-Host "[OK] Versao atualizada para $currentFull (detalhes: $currentDisplay)" -ForegroundColor Green
}

if ($ArchiveRelease -or $SignRoot) {
    $playerExe = Join-Path $rootDir "VideoKioskSyncPlayer.exe"
    $remoteExe = Join-Path $rootDir "VideoKioskSyncRemote.exe"
    if (-not (Test-Path $playerExe) -or -not (Test-Path $remoteExe)) {
        throw "Executaveis compilados nao encontrados para assinar/arquivar."
    }

    $playerSha = (Get-FileHash -LiteralPath $playerExe -Algorithm SHA256).Hash.ToLowerInvariant()
    $remoteSha = (Get-FileHash -LiteralPath $remoteExe -Algorithm SHA256).Hash.ToLowerInvariant()
    $releasedAt = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")

    $keysDir = Join-Path $rootDir "keys"
    $privKeyPath = Join-Path $keysDir "ota_signing_private.xml"
    if (-not (Test-Path $privKeyPath)) {
        New-Item -ItemType Directory -Force -Path $keysDir | Out-Null
        $genRsa = New-Object System.Security.Cryptography.RSACryptoServiceProvider(2048)
        [System.IO.File]::WriteAllText($privKeyPath, $genRsa.ToXmlString($true), (New-Object System.Text.UTF8Encoding($false)))
        $pubXml = $genRsa.ToXmlString($false)
        $aiText = [System.IO.File]::ReadAllText($appInfoPath, [System.Text.Encoding]::UTF8)
        $aiText = [regex]::Replace($aiText, 'public const string OtaPublicKeyXml = "[^"]*";', "public const string OtaPublicKeyXml = `"$pubXml`";")
        [System.IO.File]::WriteAllText($appInfoPath, $aiText, (New-Object System.Text.UTF8Encoding($false)))
    }
    $privXml = [System.IO.File]::ReadAllText($privKeyPath, [System.Text.Encoding]::UTF8)
    $signRsa = New-Object System.Security.Cryptography.RSACryptoServiceProvider
    $signRsa.FromXmlString($privXml)
    $playerBytes = [System.IO.File]::ReadAllBytes($playerExe)
    $shaAlg = [System.Security.Cryptography.SHA256]::Create()
    $playerHashBytes = $shaAlg.ComputeHash($playerBytes)
    $playerSigBytes = $signRsa.SignHash($playerHashBytes, [System.Security.Cryptography.CryptoConfig]::MapNameToOID("SHA256"))
    $playerSig = [Convert]::ToBase64String($playerSigBytes)

    $remoteBytes = [System.IO.File]::ReadAllBytes($remoteExe)
    $remoteHashBytes = $shaAlg.ComputeHash($remoteBytes)
    $remoteSigBytes = $signRsa.SignHash($remoteHashBytes, [System.Security.Cryptography.CryptoConfig]::MapNameToOID("SHA256"))
    $remoteSig = [Convert]::ToBase64String($remoteSigBytes)

    $manifestObj = [ordered]@{
        version = $currentFull
        displayVersion = $currentDisplay
        releasedAtUtc = $releasedAt
        playerFile = "VideoKioskSyncPlayer.exe"
        playerSha256 = $playerSha
        playerSignature = $playerSig
        playerSizeBytes = (Get-Item -LiteralPath $playerExe).Length
        remoteFile = "VideoKioskSyncRemote.exe"
        remoteSha256 = $remoteSha
        remoteSignature = $remoteSig
        remoteSizeBytes = (Get-Item -LiteralPath $remoteExe).Length
        notes = $Notes
    }

    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    $manifestJson = $manifestObj | ConvertTo-Json -Depth 4
    [System.IO.File]::WriteAllText((Join-Path $rootDir "manifest.json"), $manifestJson, $utf8NoBom)
    Write-Host "[OK] manifest.json assinado na raiz (SHA256: $($playerSha.Substring(0, 12))...)" -ForegroundColor Green

    if ($ArchiveRelease) {
        $verMatchFinal = [regex]::Match($currentFull, '^(\d+\.\d+\.\d+)\.')
        $shortSemVer = if ($verMatchFinal.Success) { $verMatchFinal.Groups[1].Value } else { $currentFull }
        $cleanPre = if ([string]::IsNullOrWhiteSpace($PreRelease)) { "" } else { $PreRelease.Trim().TrimStart('-') }
        $releaseTag = if ($cleanPre -ne "") { "v$shortSemVer-$cleanPre" } else { "v$shortSemVer" }
        $isPreRelease = ($cleanPre -ne "")
        $playerReleaseName = "VideoKioskSyncPlayer.exe"
        $remoteReleaseName = "VideoKioskSyncRemote.exe"

        $releasesDir = Join-Path $rootDir "releases"
        $versionDir = Join-Path $releasesDir $releaseTag
        New-Item -ItemType Directory -Force -Path $versionDir | Out-Null

        Copy-Item -LiteralPath $playerExe -Destination (Join-Path $versionDir $playerReleaseName) -Force
        Copy-Item -LiteralPath $remoteExe -Destination (Join-Path $versionDir $remoteReleaseName) -Force

        $releaseManifestObj = [ordered]@{
            version = $currentFull
            displayVersion = $currentDisplay
            tag = $releaseTag
            prerelease = $isPreRelease
            releasedAtUtc = $releasedAt
            playerFile = $playerReleaseName
            playerSha256 = $playerSha
            playerSignature = $playerSig
            playerSizeBytes = (Get-Item -LiteralPath $playerExe).Length
            remoteFile = $remoteReleaseName
            remoteSha256 = $remoteSha
            remoteSignature = $remoteSig
            remoteSizeBytes = (Get-Item -LiteralPath $remoteExe).Length
            notes = $Notes
        }
        $releaseManifestJson = $releaseManifestObj | ConvertTo-Json -Depth 4
        [System.IO.File]::WriteAllText((Join-Path $versionDir "manifest.json"), $releaseManifestJson, $utf8NoBom)

        $releaseNotesPath = Join-Path $versionDir "RELEASE_NOTES.md"
        $extractedNotes = ""
        $rootChangelog = Join-Path $rootDir "CHANGELOG.md"
        if (Test-Path $rootChangelog) {
            $clText = [System.IO.File]::ReadAllText($rootChangelog, [System.Text.Encoding]::UTF8)
            $pattern = "(?ms)^##\s+\[" + [regex]::Escape($currentFull) + "\][^\r\n]*\r?\n(.*?)(?=^##\s+\[|\z)"
            $m = [regex]::Match($clText, $pattern)
            if (-not $m.Success) {
                $patternShort = "(?ms)^##\s+\[v?" + [regex]::Escape($shortSemVer) + "[^\]]*\][^\r\n]*\r?\n(.*?)(?=^##\s+\[|\z)"
                $m = [regex]::Match($clText, $patternShort)
            }
            if ($m.Success) {
                $extractedNotes = $m.Groups[1].Value.Trim()
            }
        }
        if ([string]::IsNullOrWhiteSpace($extractedNotes)) {
            $noteLine = if ([string]::IsNullOrWhiteSpace($Notes)) { "- Atualizacao VideoKioskSync $releaseTag ($currentDisplay)." } else { $Notes }
            $extractedNotes = "## Novidades`r`n$noteLine"
        }
        $releaseNotesContent = @(
            "# VideoKioskSync $releaseTag",
            "",
            $extractedNotes,
            "",
            "---",
            "- **Versao completa:** ``$currentFull``",
            "- **Player:** ``$playerReleaseName`` (SHA-256: ``$playerSha``)",
            "- **Remote:** ``$remoteReleaseName`` (SHA-256: ``$remoteSha``)"
        ) -join "`r`n"
        [System.IO.File]::WriteAllText($releaseNotesPath, $releaseNotesContent, $utf8NoBom)

        $indexPath = Join-Path $releasesDir "index.json"
        $entries = @()
        if (Test-Path $indexPath) {
            try {
                $parsed = Get-Content -LiteralPath $indexPath -Raw -Encoding UTF8 | ConvertFrom-Json
                if ($parsed -is [System.Array]) {
                    $entries = @($parsed | Where-Object { $_.version -ne $currentFull -and $_.tag -ne $releaseTag })
                } elseif ($null -ne $parsed -and $parsed.version -ne $currentFull) {
                    $entries = @($parsed)
                }
            } catch {
                $entries = @()
            }
        }

        $newIndexEntry = [ordered]@{
            version = $currentFull
            displayVersion = $currentDisplay
            tag = $releaseTag
            prerelease = $isPreRelease
            path = "releases/$releaseTag"
            releasedAtUtc = $releasedAt
            playerFile = $playerReleaseName
            playerSha256 = $playerSha
            remoteFile = $remoteReleaseName
            remoteSha256 = $remoteSha
        }
        $allEntries = @($newIndexEntry) + $entries
        $indexJson = ConvertTo-Json -InputObject @($allEntries) -Depth 4
        [System.IO.File]::WriteAllText($indexPath, $indexJson, $utf8NoBom)

        Write-Host "[OK] Pacote da Release gerado em releases\$releaseTag ($playerReleaseName, $remoteReleaseName, manifest.json, RELEASE_NOTES.md)" -ForegroundColor Green
    }
}

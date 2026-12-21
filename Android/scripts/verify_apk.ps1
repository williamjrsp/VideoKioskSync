param(
    [string]$ApkPath = '',
    [string]$RootCopyApkPath = '',
    [string]$SdkRoot = '',
    [string]$JavaHome = ''
)

$ErrorActionPreference = 'Continue'

$androidRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($ApkPath)) {
    $ApkPath = Join-Path $androidRoot 'app\build\outputs\apk\debug\app-debug.apk'
}
if ([string]::IsNullOrWhiteSpace($SdkRoot)) {
    if (-not [string]::IsNullOrWhiteSpace($env:ANDROID_HOME)) {
        $SdkRoot = $env:ANDROID_HOME
    } else {
        $SdkRoot = 'C:\Users\WJR\AppData\Local\Android\Sdk'
    }
}
if ([string]::IsNullOrWhiteSpace($JavaHome)) {
    if (-not [string]::IsNullOrWhiteSpace($env:JAVA_HOME)) {
        $JavaHome = $env:JAVA_HOME
    } else {
        $JavaHome = 'C:\Users\WJR\AppData\Local\Android\jdk-17'
    }
}

$env:JAVA_HOME = $JavaHome

$results = New-Object System.Collections.ArrayList

function Add-CheckResult {
    param(
        [string]$Name,
        [bool]$Passed,
        [string]$Detail
    )
    $statusText = if ($Passed) { 'PASS' } else { 'FAIL' }
    $entry = New-Object PSObject -Property @{
        Name   = $Name
        Passed = $Passed
        Status = $statusText
        Detail = $Detail
    }
    [void]$results.Add($entry)
    Write-Host ("[{0}] {1}: {2}" -f $statusText, $Name, $Detail)
}

function Find-Aapt2 {
    param([string]$Root)
    $buildToolsDir = Join-Path $Root 'build-tools'
    if (-not (Test-Path $buildToolsDir)) {
        return $null
    }
    $candidates = Get-ChildItem -Path $buildToolsDir -Directory | Sort-Object Name -Descending
    foreach ($dir in $candidates) {
        $exe = Join-Path $dir.FullName 'aapt2.exe'
        if (Test-Path $exe) {
            return $exe
        }
    }
    return $null
}

function Find-ApkAnalyzer {
    param([string]$Root)
    $latest = Join-Path $Root 'cmdline-tools\latest\bin\apkanalyzer.bat'
    if (Test-Path $latest) {
        return $latest
    }
    $cmdToolsDir = Join-Path $Root 'cmdline-tools'
    if (-not (Test-Path $cmdToolsDir)) {
        return $null
    }
    $candidates = Get-ChildItem -Path $cmdToolsDir -Directory | Sort-Object Name -Descending
    foreach ($dir in $candidates) {
        $bat = Join-Path $dir.FullName 'bin\apkanalyzer.bat'
        if (Test-Path $bat) {
            return $bat
        }
    }
    return $null
}

Write-Host "=== VideoKioskSync Android APK Verification ==="
Write-Host "APK Path : $ApkPath"
if (-not [string]::IsNullOrWhiteSpace($RootCopyApkPath)) {
    Write-Host "Root Copy: $RootCopyApkPath"
}
Write-Host "SDK Root : $SdkRoot"
Write-Host "JAVA_HOME: $JavaHome"
Write-Host ""

# 0. Toolchain checks
$javaExe = Join-Path $JavaHome 'bin\java.exe'
Add-CheckResult -Name 'Toolchain.JavaHome' -Passed (Test-Path $javaExe) -Detail $javaExe

$aapt2Path = Find-Aapt2 -Root $SdkRoot
Add-CheckResult -Name 'Toolchain.Aapt2' -Passed (-not [string]::IsNullOrWhiteSpace($aapt2Path)) -Detail $(if ($aapt2Path) { $aapt2Path } else { 'aapt2.exe not found' })

$apkAnalyzerPath = Find-ApkAnalyzer -Root $SdkRoot
Add-CheckResult -Name 'Toolchain.ApkAnalyzer' -Passed (-not [string]::IsNullOrWhiteSpace($apkAnalyzerPath)) -Detail $(if ($apkAnalyzerPath) { $apkAnalyzerPath } else { 'apkanalyzer.bat not found' })

# 1. APK existence, size > 1 MB, optional SHA-256 parity
$apkExists = Test-Path $ApkPath
Add-CheckResult -Name 'Apk.Exists' -Passed $apkExists -Detail $ApkPath
if (-not $apkExists) {
    Write-Host ""
    Write-Host "RESULT: FAIL (APK file missing)"
    exit 1
}

$apkItem = Get-Item -Path $ApkPath
$apkSizeOk = $apkItem.Length -gt 1048576
Add-CheckResult -Name 'Apk.SizeGreaterThan1MB' -Passed $apkSizeOk -Detail ("{0} bytes ({1:N2} MB)" -f $apkItem.Length, ($apkItem.Length / 1MB))

if (-not [string]::IsNullOrWhiteSpace($RootCopyApkPath)) {
    $copyExists = Test-Path $RootCopyApkPath
    if (-not $copyExists) {
        Add-CheckResult -Name 'Apk.RootCopySha256Parity' -Passed $false -Detail "Root copy not found: $RootCopyApkPath"
    } else {
        $hashMain = (Get-FileHash -Path $ApkPath -Algorithm SHA256).Hash
        $hashCopy = (Get-FileHash -Path $RootCopyApkPath -Algorithm SHA256).Hash
        $parityOk = ($hashMain -eq $hashCopy)
        Add-CheckResult -Name 'Apk.RootCopySha256Parity' -Passed $parityOk -Detail ("main={0} copy={1}" -f $hashMain, $hashCopy)
    }
}

# 2. aapt2 dump badging
if ($aapt2Path) {
    $badgingRaw = (& $aapt2Path dump badging $ApkPath 2>&1 | Out-String -Width 4096)
    $badgingExit = $LASTEXITCODE
    Add-CheckResult -Name 'Aapt2.DumpBadgingExit' -Passed ($badgingExit -eq 0) -Detail "exit=$badgingExit"

    if ($badgingExit -eq 0) {
        Add-CheckResult -Name 'Aapt2.PackageName' -Passed ($badgingRaw -match "package:\s+name='com\.wjr\.videokiosksync\.client'") -Detail 'com.wjr.videokiosksync.client'
        Add-CheckResult -Name 'Aapt2.VersionCode' -Passed ($badgingRaw -match "\bversionCode='1'") -Detail '1'
        Add-CheckResult -Name 'Aapt2.VersionName' -Passed ($badgingRaw -match "\bversionName='1\.0'") -Detail '1.0'
        Add-CheckResult -Name 'Aapt2.MinSdkVersion' -Passed ($badgingRaw -match "minSdkVersion:'26'") -Detail '26'
        Add-CheckResult -Name 'Aapt2.TargetSdkVersion' -Passed ($badgingRaw -match "targetSdkVersion:'35'") -Detail '35'
        Add-CheckResult -Name 'Aapt2.ApplicationLabel' -Passed ($badgingRaw -match "(?m)^application:.*\blabel='VideoKioskSync Client'") -Detail 'VideoKioskSync Client'

        $iconMatch = [regex]::Match($badgingRaw, "(?m)^application:.*\bicon='([^']*)'")
        $iconValue = if ($iconMatch.Success) { $iconMatch.Groups[1].Value } else { '' }
        Add-CheckResult -Name 'Aapt2.NonEmptyIcon' -Passed ($iconMatch.Success -and (-not [string]::IsNullOrWhiteSpace($iconValue))) -Detail ("icon='{0}'" -f $iconValue)

        Add-CheckResult -Name 'Aapt2.LaunchableActivity' -Passed ($badgingRaw -match "(?m)^launchable-activity:\s*name='com\.wjr\.videokiosksync\.client\.MainActivity'") -Detail 'com.wjr.videokiosksync.client.MainActivity'

        $requiredPermissions = @(
            'android.permission.INTERNET',
            'android.permission.ACCESS_NETWORK_STATE',
            'android.permission.ACCESS_WIFI_STATE',
            'android.permission.CHANGE_WIFI_MULTICAST_STATE'
        )
        foreach ($perm in $requiredPermissions) {
            $escaped = [regex]::Escape($perm)
            $hasPerm = ($badgingRaw -match ("uses-permission:\s+name='{0}'" -f $escaped))
            Add-CheckResult -Name ("Aapt2.Permission.{0}" -f ($perm.Split('.')[-1])) -Passed $hasPerm -Detail $perm
        }
    }
}

# 3, 4, 5. apkanalyzer checks
if ($apkAnalyzerPath -and (Test-Path $javaExe)) {
    # 3. manifest print
    $manifestRaw = (& $apkAnalyzerPath manifest print $ApkPath 2>&1 | Out-String -Width 4096)
    $manifestExit = $LASTEXITCODE
    Add-CheckResult -Name 'ApkAnalyzer.ManifestPrintExit' -Passed ($manifestExit -eq 0) -Detail "exit=$manifestExit"

    if ($manifestExit -eq 0) {
        $xmlStart = $manifestRaw.IndexOf('<manifest')
        $xmlCandidate = if ($xmlStart -ge 0) { $manifestRaw.Substring($xmlStart) } else { $manifestRaw }
        $xmlParsed = $null
        try {
            [xml]$xmlParsed = $xmlCandidate
        } catch {
            $xmlParsed = $null
        }

        if ($null -eq $xmlParsed) {
            Add-CheckResult -Name 'Manifest.XmlParse' -Passed $false -Detail 'Failed to parse apkanalyzer manifest print XML'
        } else {
            $ns = New-Object System.Xml.XmlNamespaceManager($xmlParsed.NameTable)
            $ns.AddNamespace('android', 'http://schemas.android.com/apk/res/android')

            $appNode = $xmlParsed.SelectSingleNode('/manifest/application')
            $cleartext = if ($appNode) { $appNode.GetAttribute('usesCleartextTraffic', 'http://schemas.android.com/apk/res/android') } else { '' }
            Add-CheckResult -Name 'Manifest.UsesCleartextTraffic' -Passed ($cleartext -eq 'true') -Detail ("usesCleartextTraffic='{0}'" -f $cleartext)

            $appIcon = if ($appNode) { $appNode.GetAttribute('icon', 'http://schemas.android.com/apk/res/android') } else { '' }
            Add-CheckResult -Name 'Manifest.ApplicationIcon' -Passed (-not [string]::IsNullOrWhiteSpace($appIcon)) -Detail ("android:icon='{0}'" -f $appIcon)

            $activities = $xmlParsed.SelectNodes('/manifest/application/activity')
            $mainActivityNode = $null
            foreach ($act in $activities) {
                $actName = $act.GetAttribute('name', 'http://schemas.android.com/apk/res/android')
                if ($actName -eq 'com.wjr.videokiosksync.client.MainActivity' -or $actName -eq '.MainActivity') {
                    $mainActivityNode = $act
                    break
                }
            }

            if ($null -eq $mainActivityNode) {
                Add-CheckResult -Name 'Manifest.MainActivityExported' -Passed $false -Detail 'MainActivity not found'
                Add-CheckResult -Name 'Manifest.MainLauncherIntentFilter' -Passed $false -Detail 'MainActivity not found'
            } else {
                $exported = $mainActivityNode.GetAttribute('exported', 'http://schemas.android.com/apk/res/android')
                Add-CheckResult -Name 'Manifest.MainActivityExported' -Passed ($exported -eq 'true') -Detail ("android:exported='{0}'" -f $exported)

                $hasMainLauncher = $false
                foreach ($filter in $mainActivityNode.SelectNodes('intent-filter')) {
                    $hasMain = $false
                    $hasLauncher = $false
                    foreach ($actNode in $filter.SelectNodes('action')) {
                        if ($actNode.GetAttribute('name', 'http://schemas.android.com/apk/res/android') -eq 'android.intent.action.MAIN') {
                            $hasMain = $true
                        }
                    }
                    foreach ($catNode in $filter.SelectNodes('category')) {
                        if ($catNode.GetAttribute('name', 'http://schemas.android.com/apk/res/android') -eq 'android.intent.category.LAUNCHER') {
                            $hasLauncher = $true
                        }
                    }
                    if ($hasMain -and $hasLauncher) {
                        $hasMainLauncher = $true
                        break
                    }
                }
                Add-CheckResult -Name 'Manifest.MainLauncherIntentFilter' -Passed $hasMainLauncher -Detail 'MAIN + LAUNCHER'
            }
        }
    }

    # 4. files list
    $filesRaw = (& $apkAnalyzerPath files list $ApkPath 2>&1 | Out-String -Width 4096)
    $filesExit = $LASTEXITCODE
    Add-CheckResult -Name 'ApkAnalyzer.FilesListExit' -Passed ($filesExit -eq 0) -Detail "exit=$filesExit"

    if ($filesExit -eq 0) {
        $fileLines = $filesRaw -split "(`r`n|`n|`r)" | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' }
        $hasManifest = ($fileLines -contains '/AndroidManifest.xml')
        $hasResources = ($fileLines -contains '/resources.arsc')
        $dexMatches = @($fileLines | Where-Object { $_ -match '^/classes\d*\.dex$' })
        $mipmapMatches = @($fileLines | Where-Object { $_ -match '^/res/mipmap-[^/]+/ic_launcher' })

        Add-CheckResult -Name 'Files.AndroidManifest' -Passed $hasManifest -Detail '/AndroidManifest.xml'
        Add-CheckResult -Name 'Files.ResourcesArsc' -Passed $hasResources -Detail '/resources.arsc'
        Add-CheckResult -Name 'Files.ClassesDex' -Passed ($dexMatches.Count -gt 0) -Detail ("count={0}" -f $dexMatches.Count)
        Add-CheckResult -Name 'Files.MipmapLauncherIcon' -Passed ($mipmapMatches.Count -gt 0) -Detail ("matches={0}" -f ($mipmapMatches -join ', '))
    }

    # 5. dex packages --defined-only
    $dexRaw = (& $apkAnalyzerPath dex packages --defined-only $ApkPath 2>&1 | Out-String -Width 4096)
    $dexExit = $LASTEXITCODE
    Add-CheckResult -Name 'ApkAnalyzer.DexPackagesExit' -Passed ($dexExit -eq 0) -Detail "exit=$dexExit"

    if ($dexExit -eq 0) {
        $definedClasses = New-Object 'System.Collections.Generic.HashSet[string]'
        $definedPackages = New-Object 'System.Collections.Generic.HashSet[string]'
        $dexLines = $dexRaw -split "(`r`n|`n|`r)"
        foreach ($line in $dexLines) {
            if ($line -match '^\s*C\s+d\s+\d+\s+\d+\s+\d+\s+(\S+)\s*$') {
                [void]$definedClasses.Add($Matches[1])
            } elseif ($line -match '^\s*P\s+d\s+\d+\s+\d+\s+\d+\s+(\S+)\s*$') {
                [void]$definedPackages.Add($Matches[1])
            }
        }

        $requiredClasses = @(
            'com.wjr.videokiosksync.client.AppInfo',
            'com.wjr.videokiosksync.client.MainActivity',
            'com.wjr.videokiosksync.client.model.TotemConfigResponse',
            'com.wjr.videokiosksync.client.model.ApiResponse',
            'com.wjr.videokiosksync.client.data.ClientStorage',
            'com.wjr.videokiosksync.client.network.HostPortParser',
            'com.wjr.videokiosksync.client.network.DiscoveryClient',
            'com.wjr.videokiosksync.client.network.SyncApiClient',
            'com.wjr.videokiosksync.client.ui.VksViewModel'
        )
        foreach ($cls in $requiredClasses) {
            $shortName = $cls.Replace('com.wjr.videokiosksync.client.', '')
            Add-CheckResult -Name ("Dex.Class.{0}" -f $shortName) -Passed ($definedClasses.Contains($cls)) -Detail $cls
        }

        $requiredModelClasses = @(
            'SavedTotemEntry', 'DiscoveredTotem', 'InfoResponse', 'PairResponse',
            'SessionResponse', 'StatusResponse', 'MediaItem', 'FolderResponse'
        )
        $modelMissing = New-Object System.Collections.ArrayList
        foreach ($m in $requiredModelClasses) {
            $fq = "com.wjr.videokiosksync.client.model.$m"
            if (-not $definedClasses.Contains($fq)) {
                [void]$modelMissing.Add($m)
            }
        }
        Add-CheckResult -Name 'Dex.Package.model' -Passed ($definedPackages.Contains('com.wjr.videokiosksync.client.model') -and $modelMissing.Count -eq 0) -Detail $(if ($modelMissing.Count -eq 0) { 'All model.* DTOs present' } else { "Missing: $($modelMissing -join ', ')" })

        $themeClasses = @($definedClasses | Where-Object { $_ -like 'com.wjr.videokiosksync.client.ui.theme.*' })
        Add-CheckResult -Name 'Dex.Package.ui.theme' -Passed ($definedPackages.Contains('com.wjr.videokiosksync.client.ui.theme') -and $themeClasses.Count -gt 0) -Detail ("classes={0}" -f $themeClasses.Count)

        $componentClasses = @($definedClasses | Where-Object { $_ -like 'com.wjr.videokiosksync.client.ui.components.*' })
        Add-CheckResult -Name 'Dex.Package.ui.components' -Passed ($definedPackages.Contains('com.wjr.videokiosksync.client.ui.components') -and $componentClasses.Count -gt 0) -Detail ("classes={0}" -f $componentClasses.Count)
    }
}

$totalCount = $results.Count
$passCount = @($results | Where-Object { $_.Passed }).Count
$failCount = $totalCount - $passCount

Write-Host ""
Write-Host "=== SUMMARY ==="
Write-Host ("Total: {0} | PASS: {1} | FAIL: {2}" -f $totalCount, $passCount, $failCount)

if ($failCount -gt 0) {
    Write-Host "Failed checks:"
    foreach ($r in ($results | Where-Object { -not $_.Passed })) {
        Write-Host ("  - {0}: {1}" -f $r.Name, $r.Detail)
    }
    exit 1
}

Write-Host "ALL APK VERIFICATION CHECKS PASSED."
exit 0

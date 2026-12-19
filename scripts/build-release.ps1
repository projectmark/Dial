param (
    [string]$Version = "",
    [string]$PreRelease = "",
    [string]$ProjectPath = "",
    [string]$DownloadBaseUrl = "",
    [string]$PublishDir = "",
    [switch]$StageOnly,
    [switch]$SkipPublish,
    [switch]$IncludeMetadata
)

$ErrorActionPreference = "Stop"
$RootDir = Split-Path -Parent $PSScriptRoot

# 1. Dynamische project-detectie indien geen expliciet pad is opgegeven
if ([string]::IsNullOrWhiteSpace($ProjectPath)) {
    $candidates = Get-ChildItem -Path (Join-Path $RootDir "src") -Recurse -Filter "*.csproj" | Where-Object {
        (Get-Content $_.FullName -Raw) -match "<OutputType>\s*WinExe\s*</OutputType>"
    }
    if (-not $candidates -or $candidates.Count -eq 0) {
        throw "Geen uitvoerbaar WinExe .csproj gevonden in '$RootDir\src'."
    }
    $CsprojFile = $candidates[0].FullName
} else {
    $CsprojFile = if ([System.IO.Path]::IsPathRooted($ProjectPath)) { $ProjectPath } else { Join-Path $RootDir $ProjectPath }
    if ((Test-Path $CsprojFile) -and (Get-Item $CsprojFile).PSIsContainer) {
        $found = Get-ChildItem -Path $CsprojFile -Filter "*.csproj" | Select-Object -First 1
        if (-not $found) { throw "Geen .csproj gevonden in map: $CsprojFile" }
        $CsprojFile = $found.FullName
    }
}

$AppName = [System.IO.Path]::GetFileNameWithoutExtension($CsprojFile)
[xml]$CsprojXml = Get-Content $CsprojFile
$ReleaseExeBaseName = ($CsprojXml.Project.PropertyGroup.ReleaseExecutableName | Where-Object { $_ } | Select-Object -First 1)
if ($ReleaseExeBaseName -is [System.Xml.XmlElement]) { $ReleaseExeBaseName = $ReleaseExeBaseName.InnerText }
$OutputAppName = if (-not [string]::IsNullOrWhiteSpace($ReleaseExeBaseName)) { "$ReleaseExeBaseName".Trim() } else { $AppName }
$PropsPath = Join-Path $RootDir "Directory.Build.props"
[xml]$PropsXml = if (Test-Path $PropsPath) { Get-Content $PropsPath } else { $null }

# 2. Dynamische versieresolutie uit .csproj, Directory.Build.props of fallback naar SemVer standaard
if ([string]::IsNullOrWhiteSpace($Version)) {
    $xmlVer = ($CsprojXml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
    if ([string]::IsNullOrWhiteSpace($xmlVer) -and $PropsXml) {
        $xmlVer = ($PropsXml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1)
        if ($xmlVer -is [System.Xml.XmlElement]) { $xmlVer = $xmlVer.InnerText }
    }
    $Version = if (-not [string]::IsNullOrWhiteSpace($xmlVer)) { "$xmlVer".Trim() } else { "0.1.0" }
}
if ([string]::IsNullOrWhiteSpace($PreRelease)) {
    $infoVer = ($CsprojXml.Project.PropertyGroup.InformationalVersion | Where-Object { $_ } | Select-Object -First 1)
    if ([string]::IsNullOrWhiteSpace($infoVer) -and $PropsXml) {
        $infoVer = ($PropsXml.Project.PropertyGroup.InformationalVersion | Where-Object { $_ } | Select-Object -First 1)
        if ($infoVer -is [System.Xml.XmlElement]) { $infoVer = $infoVer.InnerText }
    }
    if (-not [string]::IsNullOrWhiteSpace($infoVer) -and "$infoVer" -match "-(.+)$") {
        $PreRelease = $Matches[1].Trim()
    } else {
        $PreRelease = ""
    }
}

$FullInfoVersion = if ([string]::IsNullOrWhiteSpace($PreRelease)) { $Version } else { "$Version-$PreRelease" }

Write-Host "=============================================" -ForegroundColor Cyan
Write-Host " Chassis Platform - Single-EXE + ZIP Release" -ForegroundColor Cyan
Write-Host " Applicatie : $AppName (Binary: $OutputAppName.exe)" -ForegroundColor Cyan
Write-Host " Versie     : v$FullInfoVersion" -ForegroundColor Cyan
Write-Host "=============================================" -ForegroundColor Cyan

$ReleasesDir = Join-Path $RootDir "releases"
$VersionDir = Join-Path $ReleasesDir "v$FullInfoVersion"
$LatestDir = Join-Path $ReleasesDir "latest"
$TempPublishDir = Join-Path $RootDir "temp_publish"
$AppStageDir = if (-not [string]::IsNullOrWhiteSpace($PublishDir)) {
    if ([System.IO.Path]::IsPathRooted($PublishDir)) { $PublishDir } else { Join-Path $RootDir $PublishDir }
} else {
    Join-Path $TempPublishDir "app"
}

# 3. Sluit eventuele actieve instanties van de applicatie af
Get-Process -Name $AppName, $OutputAppName -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

# 4. Bereid mappen voor
if (-not $SkipPublish) {
    if ([string]::IsNullOrWhiteSpace($PublishDir) -and (Test-Path $TempPublishDir)) {
        Remove-Item -Recurse -Force $TempPublishDir
    }
    New-Item -ItemType Directory -Force -Path $AppStageDir | Out-Null

    # 4b. Bouw AppxShim MSBuild task indien aanwezig en nodig
    $appxShimProj = Join-Path $RootDir "tools\AppxShim\AppxShim.csproj"
    if (Test-Path $appxShimProj) {
        $shimDll = Join-Path $RootDir "tools\AppxShim\bin\Release\net10.0\Microsoft.Build.AppxPackage.dll"
        if (-not (Test-Path $shimDll)) {
            Write-Host "Compileren van AppxShim MSBuild task..." -ForegroundColor Yellow
            & dotnet build $appxShimProj -c Release | Out-Null
        }
    }

    # Verwijder eventuele stale SxS Manifests uit obj/Release zodat CreateWinRTRegistration altijd opnieuw draait
    $appObjDir = Join-Path (Split-Path -Parent $CsprojFile) "obj\Release"
    if (Test-Path $appObjDir) {
        Get-ChildItem -Path $appObjDir -Directory -Filter "Manifests" -Recurse -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    }

    # 5. Publiceer gecomprimeerde self-contained single-file .exe (.NET 10 + WinUI 3 ingesloten)
    Write-Host "`n[1/4] Publiceren van gecomprimeerde single-file .exe ($AppName.exe)..." -ForegroundColor Yellow
    $publishArgs = @(
        "publish",
        $CsprojFile,
        "-c", "Release",
        "-r", "win-x64",
        "-o", $AppStageDir,
        "/p:SatelliteResourceLanguages=nl-NL%3Ben-US",
        "/p:DebugType=none",
        "/p:DebugSymbols=false",
        "/p:CopyOutputSymbolsToPublishDirectory=false",
        "/p:Deterministic=true",
        "/p:ContinuousIntegrationBuild=true",
        "/p:Version=$Version",
        "/p:InformationalVersion=$FullInfoVersion"
    )

    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish mislukt met foutcode $LASTEXITCODE"
    }

    Get-ChildItem -Path $AppStageDir -Recurse -Filter "*.pdb" -ErrorAction SilentlyContinue | Remove-Item -Force

    # Verwijder ongebruikte taal-satellietmappen uit de output
    $supportedCultures = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    $supportedCultures.Add("en-US") | Out-Null
    $localesDir = Join-Path $AppStageDir "Assets\Locales"
    if (Test-Path $localesDir) {
        Get-ChildItem -Path $localesDir -Filter "*.json" | ForEach-Object {
            $supportedCultures.Add($_.BaseName) | Out-Null
        }
    }
    $reservedDirs = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    foreach ($keepDir in @("Assets", "Microsoft.UI.Xaml", "runtimes")) {
        $reservedDirs.Add($keepDir) | Out-Null
    }
    Get-ChildItem -Path $AppStageDir -Directory | ForEach-Object {
        if (-not $reservedDirs.Contains($_.Name) -and
            $_.Name -match '^[a-z]{2,3}(-[A-Za-z0-9]+)+$' -and
            -not $supportedCultures.Contains($_.Name)) {
            Remove-Item -Recurse -Force $_.FullName
        }
    }

    $licenseSource = Join-Path $RootDir "LICENSE"
    if (Test-Path $licenseSource) {
        Copy-Item -Path $licenseSource -Destination (Join-Path $AppStageDir "LICENSE") -Force
    }
} else {
    Write-Host "`n[1/4] Publish overgeslagen (-SkipPublish); gebruik staged map: $AppStageDir" -ForegroundColor Yellow
}

$publishedExe = Join-Path $AppStageDir "$AppName.exe"
$sourceExe = Join-Path $AppStageDir "$OutputAppName.exe"
if ((Test-Path $publishedExe) -and ($OutputAppName -ne $AppName)) {
    Move-Item -Path $publishedExe -Destination $sourceExe -Force
}
if (-not (Test-Path $sourceExe)) {
    throw "Gepubliceerd uitvoerbaar bestand niet gevonden op: $sourceExe"
}

$exeBytes = (Get-Item $sourceExe).Length
$exeSizeMb = [math]::Round($exeBytes / 1MB, 2)
$fileCount = (Get-ChildItem -Path $AppStageDir -Recurse -File).Count
Write-Host "      -> $OutputAppName.exe : $exeSizeMb MB | Bestanden in stage: $fileCount" -ForegroundColor Green

$exeHash = (Get-FileHash -Path $sourceExe -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "      EXE SHA256 : $exeHash" -ForegroundColor Green

[System.IO.File]::WriteAllText(
    (Join-Path $AppStageDir "checksum.sha256"),
    "$exeHash *$OutputAppName.exe`n",
    [System.Text.UTF8Encoding]::new($false)
)

$readmeContent = @"
$AppName v$FullInfoVersion - Launch & Integrity Instructions (EN / NL)
========================================================================

[English]
1. Run "$OutputAppName.exe" directly (standalone compressed single-file executable; .NET 10 and WinUI 3 are bundled).
2. Integrity check (PowerShell):
   Get-FileHash ".\$OutputAppName.exe" -Algorithm SHA256
   Expected SHA256 ($OutputAppName.exe): $exeHash

[Nederlands]
1. Start "$OutputAppName.exe" direct (losse gecomprimeerde single-file executable; .NET 10 en WinUI 3 zijn ingesloten).
2. Integriteitscontrole (PowerShell):
   Get-FileHash ".\$OutputAppName.exe" -Algorithm SHA256
   Verwachte SHA256 ($OutputAppName.exe): $exeHash
"@
[System.IO.File]::WriteAllText(
    (Join-Path $AppStageDir "README.txt"),
    $readmeContent,
    [System.Text.UTF8Encoding]::new($false)
)

if ($StageOnly) {
    Write-Host "`n[STAGE ONLY] Single-file .exe gereed voor signing in: $AppStageDir" -ForegroundColor Green
    exit 0
}

New-Item -ItemType Directory -Force -Path $TempPublishDir | Out-Null
New-Item -ItemType Directory -Force -Path $VersionDir | Out-Null
New-Item -ItemType Directory -Force -Path $LatestDir | Out-Null

# 6. Bouw direct downloadbare .exe + .zip
Write-Host "`n[2/4] Verpakken van single-file .exe en .zip..." -ForegroundColor Yellow
$ReleaseExeName = "$OutputAppName-v$FullInfoVersion.exe"
$TempReleaseExePath = Join-Path $TempPublishDir $ReleaseExeName
Copy-Item -Path $sourceExe -Destination $TempReleaseExePath -Force

$ZipFileName = "$OutputAppName-v$FullInfoVersion.zip"
$TempZipPath = Join-Path $TempPublishDir $ZipFileName
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path $TempZipPath) {
    Remove-Item -Force $TempZipPath
}
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $AppStageDir,
    $TempZipPath,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false
)

$zipSizeMb = [math]::Round((Get-Item $TempZipPath).Length / 1MB, 2)
$zipHash = (Get-FileHash -Path $TempZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "      EXE        : $ReleaseExeName ($exeSizeMb MB)" -ForegroundColor Green
Write-Host "      ZIP        : $ZipFileName ($zipSizeMb MB)" -ForegroundColor Green
Write-Host "      ZIP SHA256 : $zipHash" -ForegroundColor Green

# 7. Genereer releases.json manifest & checksum.sha256
$repoUrl = ($CsprojXml.Project.PropertyGroup.RepositoryUrl | Where-Object { $_ } | Select-Object -First 1)
if ([string]::IsNullOrWhiteSpace($repoUrl) -and $PropsXml) {
    $repoUrl = ($PropsXml.Project.PropertyGroup.RepositoryUrl | Where-Object { $_ } | Select-Object -First 1)
    if ($repoUrl -is [System.Xml.XmlElement]) { $repoUrl = $repoUrl.InnerText }
}
if (-not [string]::IsNullOrWhiteSpace($repoUrl)) {
    $repoUrl = "$repoUrl".Trim().TrimEnd('/')
    if ($repoUrl.EndsWith(".git", [System.StringComparison]::OrdinalIgnoreCase)) {
        $repoUrl = $repoUrl.Substring(0, $repoUrl.Length - 4).TrimEnd('/')
    }
}

$resolvedExeUrl = if (-not [string]::IsNullOrWhiteSpace($DownloadBaseUrl)) {
    "$($DownloadBaseUrl.TrimEnd('/'))/$ReleaseExeName"
} elseif (-not [string]::IsNullOrWhiteSpace($repoUrl)) {
    "$repoUrl/releases/download/v$FullInfoVersion/$ReleaseExeName"
} else {
    "releases/v$FullInfoVersion/$ReleaseExeName"
}

$resolvedZipUrl = if (-not [string]::IsNullOrWhiteSpace($DownloadBaseUrl)) {
    "$($DownloadBaseUrl.TrimEnd('/'))/$ZipFileName"
} elseif (-not [string]::IsNullOrWhiteSpace($repoUrl)) {
    "$repoUrl/releases/download/v$FullInfoVersion/$ZipFileName"
} else {
    "releases/v$FullInfoVersion/$ZipFileName"
}

$resolvedNotesUrl = if (-not [string]::IsNullOrWhiteSpace($repoUrl)) {
    "$repoUrl/releases/tag/v$FullInfoVersion"
} else {
    ""
}

$releaseManifest = [ordered]@{
    application     = $AppName
    version         = $FullInfoVersion
    baseVersion     = $Version
    preRelease      = $PreRelease
    releaseDate     = (Get-Date -Format "yyyy-MM-dd")
    packageType     = "single-exe-and-zip"
    fileName        = $ReleaseExeName
    appBinary       = "$OutputAppName.exe"
    exeSizeMb       = $exeSizeMb
    fileCount       = $fileCount
    sha256          = $exeHash
    exeSha256       = $exeHash
    zipFileName     = $ZipFileName
    zipFileSizeMb   = $zipSizeMb
    zipSha256       = $zipHash
    downloadUrl     = $resolvedExeUrl
    zipDownloadUrl  = $resolvedZipUrl
    releaseNotesUrl = $resolvedNotesUrl
    mandatory       = $false
}

$manifestJson = $releaseManifest | ConvertTo-Json -Depth 5
$checksumText = "$exeHash *$ReleaseExeName`n$zipHash *$ZipFileName`n"

function Sync-ReleaseFolder {
    param([string]$TargetDir)

    foreach ($staleName in @("release.exe", "$AppName.exe", "$OutputAppName.exe", "releases.json", "checksum.sha256")) {
        $stalePath = Join-Path $TargetDir $staleName
        if (Test-Path $stalePath) { Remove-Item -Force $stalePath }
    }
    Get-ChildItem -Path $TargetDir -Filter "$AppName-*.zip" -ErrorAction SilentlyContinue | Remove-Item -Force
    Get-ChildItem -Path $TargetDir -Filter "$AppName-*.exe" -ErrorAction SilentlyContinue | Remove-Item -Force
    Get-ChildItem -Path $TargetDir -Filter "$OutputAppName-*.zip" -ErrorAction SilentlyContinue | Remove-Item -Force
    Get-ChildItem -Path $TargetDir -Filter "$OutputAppName-*.exe" -ErrorAction SilentlyContinue | Remove-Item -Force
    $targetAppDir = Join-Path $TargetDir "app"
    if (Test-Path $targetAppDir) {
        Remove-Item -Recurse -Force $targetAppDir
    }

    Copy-Item -Path $TempReleaseExePath -Destination (Join-Path $TargetDir $ReleaseExeName) -Force
    Copy-Item -Path $TempZipPath -Destination (Join-Path $TargetDir $ZipFileName) -Force
    if ($IncludeMetadata) {
        [System.IO.File]::WriteAllText((Join-Path $TargetDir "releases.json"), $manifestJson, [System.Text.UTF8Encoding]::new($false))
        [System.IO.File]::WriteAllText((Join-Path $TargetDir "checksum.sha256"), $checksumText, [System.Text.UTF8Encoding]::new($false))
    }
}

# 8. Distribueer naar releases/v<Version>/ en releases/latest/
Write-Host "`n[3/4] Distribueren naar versie-map ($VersionDir)..." -ForegroundColor Yellow
Sync-ReleaseFolder -TargetDir $VersionDir

Write-Host "`n[4/4] Bijwerken van releases/latest/ map..." -ForegroundColor Yellow
Sync-ReleaseFolder -TargetDir $LatestDir

if ([string]::IsNullOrWhiteSpace($PublishDir)) {
    Remove-Item -Recurse -Force $TempPublishDir -ErrorAction SilentlyContinue
}

Write-Host "`n=============================================" -ForegroundColor Green
Write-Host " Release v$FullInfoVersion succesvol voltooid!" -ForegroundColor Green
Write-Host " Single EXE  : $LatestDir\$ReleaseExeName ($exeSizeMb MB)" -ForegroundColor Cyan
Write-Host " Share Zip   : $LatestDir\$ZipFileName ($zipSizeMb MB)" -ForegroundColor Cyan
Write-Host "=============================================" -ForegroundColor Green

param(
    [string]$Version = "",
    [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

# Single source of truth: read <Version> directly from Directory.Build.props (ADR-0015)
if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$propsXml = Get-Content -Path (Join-Path $RepoRoot "Directory.Build.props")
    $Version = ($propsXml.Project.PropertyGroup.Version | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1).Trim()
    if ([string]::IsNullOrWhiteSpace($Version)) {
        throw "Could not resolve <Version> from Directory.Build.props."
    }
}

if (-not $SkipPublish) {
    Write-Host "[1/3] Publishing compressed single-file AlphaKids.exe (win-x64, v$Version)..." -ForegroundColor Cyan
    dotnet publish src\AlphaKids.Game\AlphaKids.Game.csproj `
        -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true `
        -p:EnableCompressionInSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -o publish\win-x64 `
        --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
}

$isccCandidates = @(
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) { $iscc = $cmd.Source }
}
if (-not $iscc) {
    throw "Inno Setup 6 (ISCC.exe) not found. Install via: winget install --id JRSoftware.InnoSetup"
}

Write-Host "[2/3] Compiling Windows Installer via Inno Setup ($iscc)..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path "publish\installer" | Out-Null
& $iscc "/DMyAppVersion=$Version" "installer\AlphaKids.iss"
if ($LASTEXITCODE -ne 0) { throw "ISCC.exe failed with exit code $LASTEXITCODE" }

$installerPath = Join-Path $RepoRoot "publish\installer\AlphaKids-Setup-v$Version-win-x64.exe"
if (-not (Test-Path $installerPath)) {
    throw "Expected installer not found at $installerPath"
}

$hash = (Get-FileHash $installerPath -Algorithm SHA256).Hash.ToLowerInvariant()
$sizeMb = (Get-Item $installerPath).Length / 1MB
Write-Host ("[3/3] Installer ready: {0} ({1:N2} MB)" -f $installerPath, $sizeMb) -ForegroundColor Green
Write-Host ("      SHA-256: {0}" -f $hash) -ForegroundColor Green

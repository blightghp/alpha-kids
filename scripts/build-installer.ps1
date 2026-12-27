param(
    [string]$Version = "",
    [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

# Single source of truth: VersionPrefix[-VersionSuffix] from Directory.Build.props (ADR-0015), e.g. 0.4.0-alpha.1
function Get-PropsValue([xml]$Props, [string]$Name) {
    $value = $Props.Project.PropertyGroup.$Name |
        Where-Object { -not [string]::IsNullOrWhiteSpace($_) } |
        Select-Object -First 1
    if ($null -eq $value) { return "" }
    return "$value".Trim()
}

if ([string]::IsNullOrWhiteSpace($Version)) {
    [xml]$propsXml = Get-Content -Path (Join-Path $RepoRoot "Directory.Build.props") -Encoding UTF8
    $prefix = Get-PropsValue $propsXml "VersionPrefix"
    $suffix = Get-PropsValue $propsXml "VersionSuffix"
    if ([string]::IsNullOrWhiteSpace($prefix)) {
        throw "Could not resolve <VersionPrefix> from Directory.Build.props."
    }
    $Version = if ($suffix) { "$prefix-$suffix" } else { $prefix }
}

if ($Version -notmatch '^\d{1,3}\.\d{1,3}\.\d{1,4}(-[0-9A-Za-z]+(\.[0-9A-Za-z]+)*)?$') {
    throw "Invalid version '$Version' (expected Major.Minor.Patch[-prerelease], e.g. 0.4.0-alpha.1)."
}

# The same version goes into the exe and the installer, also when -Version overrides Directory.Build.props
$core = $Version -replace '-.*$', ''

if (-not $SkipPublish) {
    # dotnet publish never deletes files: pages left from an older atlas layout must not reach the installer
    $staleAssets = Join-Path $RepoRoot "publish\win-x64\Assets"
    if (Test-Path $staleAssets) { Remove-Item -Recurse -Force $staleAssets }

    Write-Host "[1/3] Publishing single-file AlphaKids.exe (win-x64, v$Version)..." -ForegroundColor Cyan
    dotnet publish src\AlphaKids.Game\AlphaKids.Game.csproj `
        -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true `
        -p:EnableCompressionInSingleFile=false `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none `
        -p:DebugSymbols=false `
        -p:Version=$Version `
        -p:AssemblyVersion="$core.0" `
        -p:FileVersion="$core.0" `
        -o publish\win-x64 `
        --nologo
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
}

# Reserva pós-v1.0: sempre remove da pasta de publicação o mapa reservado da Ilha 6 (inclusive sob -SkipPublish)
# e falha fechado caso algum arquivo residual permaneça antes de acionar o ISCC.exe (mantido e validado localmente no repo)
$publishAtlasDir = Join-Path $RepoRoot "publish\win-x64\Assets\Toon\atlas"
if (Test-Path $publishAtlasDir) {
    $isl06Items = @(Get-ChildItem -Path $publishAtlasDir -Filter "island_map_isl06*")
    foreach ($item in $isl06Items) {
        Remove-Item -LiteralPath $item.FullName -Force
    }
    $remainingIsl06 = @(Get-ChildItem -Path $publishAtlasDir -Filter "island_map_isl06*")
    if ($remainingIsl06.Count -gt 0) {
        throw "Failed to strip reserved post-v1.0 Island 6 atlas files from publish folder: $($remainingIsl06.Name -join ', ')"
    }
}

$publishedExe = Join-Path $RepoRoot "publish\win-x64\AlphaKids.exe"
if (-not (Test-Path $publishedExe)) {
    throw "Published AlphaKids.exe not found at $publishedExe (run without -SkipPublish)."
}
$exeVersion = "$((Get-Item $publishedExe).VersionInfo.ProductVersion)" -replace '\+.*$', ''
if ($exeVersion -ne $Version) {
    throw "Published AlphaKids.exe is v$exeVersion but the installer would be v$Version (run without -SkipPublish)."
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

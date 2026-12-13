# Gera e empacota o atlas de FX/props do wallpaper animado da Tela Inicial (Micro-Fase B.1):
# 1) ArtBake splash -> art/export/{1x,1.5x,2x,3x} + art/jobs/splash_fx.job.json
# 2) AtlasPacker pack --derive-half --bc7 -> src/AlphaKids.Game/Assets/Toon/atlas/splash_fx.atlas.json (+ 0.5x..3x PNG e .bc7.dds)
# 3) AtlasPacker validate --deep
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    $exportsDir = "art/export"
    $jobPath = "art/jobs/splash_fx.job.json"
    $outDir = "src/AlphaKids.Game/Assets/Toon/atlas"

    dotnet run --project tools/AlphaKids.ArtBake -c Release -- splash `
        --exports $exportsDir `
        --job $jobPath `
        --context splash_fx `
        --no-review
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    dotnet run --project tools/AlphaKids.AtlasPacker -c Release -- pack `
        --job $jobPath `
        --exports $exportsDir `
        --out $outDir `
        --derive-half `
        --bc7
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    dotnet run --project tools/AlphaKids.AtlasPacker -c Release -- validate `
        --atlas "$outDir/splash_fx.atlas.json" `
        --deep
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Pop-Location
}

<#
.SYNOPSIS
  Regenera o atlas de exemplo `toon_lab` (moeda-estrela girando + brilho) do zero e o valida.

.DESCRIPTION
  1. Bake em CPU (tools/AlphaKids.ArtBake): `spin` rasteriza a malha plat_moeda_estrela (Kenney, MIT) e `glint` desenha o brilho
     procedural, gravando PNGs em art/export/ (ignorada pelo Git) e mesclando art/jobs/toon_lab.job.json.
  2. tools/AlphaKids.AtlasPacker `pack` empacota as exportacoes em src/AlphaKids.Game/Assets/Toon/atlas/.
  3. `validate --deep` confere o resultado.
  Nada e baixado: a malha ja esta em src/AlphaKids.Game/Assets/Packs/pindorama_meshes.akpak.
#>
[CmdletBinding()]
param([string]$Configuration = 'Release')

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$job = 'art/jobs/toon_lab.job.json'
$exports = 'art/export'
$atlasDir = 'src/AlphaKids.Game/Assets/Toon/atlas'

function Invoke-Tool([string]$project, [string[]]$toolArgs) {
    dotnet run --project $project -c $Configuration -- @toolArgs
    if ($LASTEXITCODE -ne 0) { throw "Falha em $project ($($toolArgs -join ' ')), codigo $LASTEXITCODE" }
}

Invoke-Tool 'tools/AlphaKids.ArtBake' @('spin', '--pack', 'src/AlphaKids.Game/Assets/Packs/pindorama_meshes.akpak', '--mesh', 'plat_moeda_estrela', '--id', 'prop_star_coin', '--exports', $exports, '--job', $job)
Invoke-Tool 'tools/AlphaKids.ArtBake' @('glint', '--id', 'vfx_star_glint', '--exports', $exports, '--job', $job)
Invoke-Tool 'tools/AlphaKids.AtlasPacker' @('pack', '--job', $job, '--exports', $exports, '--out', $atlasDir)
Invoke-Tool 'tools/AlphaKids.AtlasPacker' @('validate', '--atlas', "$atlasDir/toon_lab.atlas.json", '--deep')
Write-Host 'Atlas toon_lab regenerado e validado.'

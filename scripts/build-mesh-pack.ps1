<#
.SYNOPSIS
    Fetches official verified CC0 1.0 (KayKit) & MIT (KenneyNL) 3D meshes from upstream GitHub,
    runs the offline conditioning pipeline (QEM 4-LODs, Gouache Pindorama palette harmonization,
    Vertex AO, smoothed outline normals, spatial meshlets, CompactVertex16 -> .akpak),
    and updates THIRD_PARTY_ASSETS.md with immutable commit SHAs and SHA-256 hashes.
#>
[CmdletBinding()]
param(
    [string]$StageDir = ".staging\cc0_meshes",
    [string]$OutputPack = "src\AlphaKids.Game\Assets\Packs\pindorama_meshes.akpak",
    [string]$ReportJson = ".staging\cc0_meshes\pack_report.json",
    [switch]$SkipDownload
)

$ErrorActionPreference = "Stop"
$manifestPath = "tools\asset-pipeline\mesh_manifest.json"
$manifest = Get-Content $manifestPath -Raw | ConvertFrom-Json

$commitShas = @{}
if (-not $SkipDownload) {
    foreach ($srcProp in $manifest.sources.PSObject.Properties) {
        $key = $srcProp.Name
        $src = $srcProp.Value
        $sha = (gh api "repos/$($src.repo)/commits/$($src.branch)" --jq ".sha").Trim()
        $commitShas[$key] = $sha
        Write-Host "[SOURCE] $key -> $($src.repo)@$($sha.Substring(0, 10)) ($($src.license))"
    }

    foreach ($asset in $manifest.assets) {
        $src = $manifest.sources.($asset.source_key)
        $sha = $commitShas[$asset.source_key]
        $paths = @($asset.upstream_path) + @($asset.extra_files)
        foreach ($rel in $paths) {
            if ([string]::IsNullOrWhiteSpace($rel)) { continue }
            $dest = Join-Path $StageDir (Join-Path $asset.source_key ($rel -replace '/', '\'))
            if (Test-Path $dest) { continue }
            $destDir = Split-Path $dest -Parent
            New-Item -ItemType Directory -Force -Path $destDir | Out-Null
            $rawUrl = "https://raw.githubusercontent.com/$($src.repo)/$sha/$rel"
            Write-Host "  Fetching $rel ..."
            curl.exe -fsSL $rawUrl -o $dest
            if ($LASTEXITCODE -ne 0) {
                throw "Failed to download $rawUrl"
            }
        }
    }
}

Write-Host "`n[PIPELINE] Running offline QEM + Gouache Pindorama + Meshlets conditioning..."
python tools\asset-pipeline\condition_meshes.py $manifestPath $StageDir $OutputPack $ReportJson
if ($LASTEXITCODE -ne 0) {
    throw "Mesh conditioning pipeline failed with code $LASTEXITCODE"
}

# Generate/update THIRD_PARTY_ASSETS.md legal & SHA-256 audit ledger
$report = Get-Content $ReportJson -Raw | ConvertFrom-Json
$bt = [char]96
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine("# Third-Party Assets & Legal Attribution Ledger (${bt}THIRD_PARTY_ASSETS.md${bt})")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("> **Politica Zero-Risco de Propriedade Intelectual (ADR-0012):** Somente ativos de fontes oficiais sob licenca **CC0 1.0 Universal (Dominio Publico)** ou **MIT / SIL OFL 1.1** ingressam no Alpha Kids. Todos os arquivos de entrada sao verificados por hash SHA-256 e condicionados pelo pipeline offline ${bt}tools/asset-pipeline/condition_meshes.py${bt}.")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 1. Tipografia (Fontes Embutidas)")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("| Pacote | Autor / Origem | Licenca | Arquivo de Licenca |")
[void]$sb.AppendLine("|---|---|---|---|")
[void]$sb.AppendLine("| **Lexend** (Regular, SemiBold) | Thomas Jockin / Google Fonts | SIL Open Font License 1.1 | ${bt}src/AlphaKids.Game/Assets/Fonts/OFL.txt${bt} |")
[void]$sb.AppendLine("| **Fredoka** (SemiBold, Bold) | Milena Brandao / Google Fonts | SIL Open Font License 1.1 | ${bt}src/AlphaKids.Game/Assets/Fonts/Fredoka-OFL.txt${bt} |")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 2. Pacote Condicionado de Meshes 3D (${bt}pindorama_meshes.akpak${bt})")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("- **Arquivo gerado:** ${bt}src/AlphaKids.Game/Assets/Packs/pindorama_meshes.akpak${bt}")
[void]$sb.AppendLine("- **SHA-256 do .akpak:** ${bt}$($report.file_sha256)${bt}")
[void]$sb.AppendLine("- **Tamanho comprimido / descomprimido:** $([Math]::Round($report.compressed_bytes / 1024.0, 1)) KB / $([Math]::Round($report.uncompressed_bytes / 1024.0, 1)) KB ($($report.assets) ativos, 4 LODs QEM cada)")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("| ID no Alpha Kids | Pacote Oficial | Autor | Licenca | Origem | LOD0 -> LOD2 (Med) -> LOD3 (Low) | SHA-256 Fonte |")
[void]$sb.AppendLine("|---|---|---|---|---|---|---|")
foreach ($it in $report.items) {
    $l0 = $it.lods[0].tris
    $l2 = $it.lods[2].tris
    $l3 = $it.lods[3].tris
    $shortSha = $it.source_sha256.Substring(0, 16)
    [void]$sb.AppendLine("| ${bt}$($it.id)${bt} | $($it.source_pack) | $($it.author) | **$($it.license)** | $($it.upstream_url) | ${l0}t -> ${l2}t -> ${l3}t | ${bt}${shortSha}...${bt} |")
}
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 3. Registro de Commits Upstream")
[void]$sb.AppendLine("")
foreach ($k in $commitShas.Keys) {
    $src = $manifest.sources.$k
    [void]$sb.AppendLine("- **$($src.repo)**: commit ${bt}$($commitShas[$k])${bt} ($($src.license) - $($src.license_url))")
}

# Secao estatica: obras derivadas (arte 2D gerada a partir dos ativos acima) - preserva a atribuicao na regeneracao
[void]$sb.AppendLine("")
[void]$sb.AppendLine("## 4. Obras Derivadas (arte 2D produzida a partir dos ativos acima)")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("As imagens desta secao sao **obras derivadas** de ativos da secao 2 e mantem a atribuicao e a licenca da origem. Sao rascunhos funcionais do pacote TA-02 (atlas, flipbook e sockets) do Programa Toon 2D, a serem substituidos pela arte final.")
[void]$sb.AppendLine("")
[void]$sb.AppendLine("| ID no Alpha Kids | Derivado de | Autor original | Licenca da origem | Processo | Saida versionada |")
[void]$sb.AppendLine("|---|---|---|---|---|---|")
[void]$sb.AppendLine("| ${bt}prop_star_coin${bt} | ${bt}plat_moeda_estrela${bt} (Kenney Starter Kit 3D Platformer) | Kenney | **MIT** | Bake offline por rasterizacao em CPU (${bt}tools/AlphaKids.ArtBake${bt}, verbo ${bt}spin${bt}): 8 quadros de giro com contorno de tinta e bandas chapadas em 1x, 1.5x, 2x e 3x | ${bt}art/jobs/toon_lab.job.json${bt}, ${bt}src/AlphaKids.Game/Assets/Toon/atlas/toon_lab.atlas.json${bt} e paginas ${bt}toon_lab@<escala>x_<n>.png${bt} |")
[void]$sb.AppendLine("| ${bt}vfx_star_glint${bt} | (nenhum) | Alpha Kids | - | GFX procedural autoral (${bt}tools/AlphaKids.ArtBake${bt}, verbo ${bt}glint${bt}), sem material de terceiros | idem |")

$sb.ToString() | Set-Content -Path "THIRD_PARTY_ASSETS.md" -Encoding UTF8
Write-Host "`n[OK] Updated THIRD_PARTY_ASSETS.md and generated $OutputPack"

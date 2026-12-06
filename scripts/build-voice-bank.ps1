<#
.SYNOPSIS
  Empacota clipes WAV curados (gravados em estúdio ou gerados por Piper ONNX) no container
  binário .akvox do Alpha Kids (Camada 1 — Banco Vocal Fechado, Stage P-02 / ADR-0012).
.DESCRIPTION
  Estrutura esperada em -InputDir:
    lala\  (ex.: letter_a.wav, syllable_ba.wav, syllable_lha.wav, word_bola.wav, ...)
    lucas\ (ex.: letter_a.wav, syllable_ba.wav, syllable_lha.wav, word_bola.wav, ...)
    bia\   (opcional — somente se houver 3ª locutora distinta)
  Gera:
    -OutputPack (padrão: src\AlphaKids.Game\Assets\Voice\alphakids-bank.akvox)
    + arquivo .sha256 ao lado.
#>
param(
    [string]$InputDir = "assets_raw\voice_clips",
    [string]$OutputPack = "src\AlphaKids.Game\Assets\Voice\alphakids-bank.akvox"
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

$fullIn = [System.IO.Path]::GetFullPath($InputDir)
if (-not (Test-Path $fullIn)) {
    throw "Input directory not found: $fullIn. Create lala\ and lucas\ folders with curated PCM16 mono .wav clips."
}

$personaFolders = @(
    @{ Name = "lala";  Id = [byte]0 },
    @{ Name = "lucas"; Id = [byte]1 },
    @{ Name = "bia";   Id = [byte]2 }
)

$records = New-Object System.Collections.Generic.List[object]
foreach ($pf in $personaFolders) {
    $dir = Join-Path $fullIn $pf.Name
    if (-not (Test-Path $dir)) { continue }
    foreach ($wav in Get-ChildItem -Path $dir -Filter "*.wav" -File | Sort-Object Name) {
        $stem = [System.IO.Path]::GetFileNameWithoutExtension($wav.Name)
        $u = $stem.IndexOf('_')
        $key = if ($u -gt 0 -and ($u + 1) -lt $stem.Length) { $stem.Substring($u + 1) } else { $stem }
        $key = $key.Replace('_', ' ').Trim().ToLowerInvariant()
        if ([string]::IsNullOrWhiteSpace($key)) { continue }
        $bytes = [System.IO.File]::ReadAllBytes($wav.FullName)
        if ($bytes.Length -lt 44) { continue }
        $records.Add([PSCustomObject]@{ PersonaId = $pf.Id; Key = $key; Wav = $bytes })
    }
}

if ($records.Count -eq 0) {
    throw "No valid PCM16 .wav files found inside $fullIn."
}

$fullOut = [System.IO.Path]::GetFullPath($OutputPack)
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $fullOut) | Out-Null

$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ms, [System.Text.Encoding]::UTF8, $true)
$bw.Write([System.Text.Encoding]::ASCII.GetBytes("AKVX"))
$bw.Write([uint16]1)
$bw.Write([int32]$records.Count)

foreach ($rec in $records) {
    $keyBytes = [System.Text.Encoding]::UTF8.GetBytes($rec.Key)
    $bw.Write([byte]$rec.PersonaId)
    $bw.Write([uint16]$keyBytes.Length)
    $bw.Write([int32]$rec.Wav.Length)
    $bw.Write($keyBytes)
    $bw.Write($rec.Wav)
}
$bw.Flush()
[System.IO.File]::WriteAllBytes($fullOut, $ms.ToArray())
$bw.Dispose()
$ms.Dispose()

$hash = (Get-FileHash $fullOut -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $([System.IO.Path]::GetFileName($fullOut))" | Set-Content -Path "$fullOut.sha256" -Encoding ascii
$sizeMb = (Get-Item $fullOut).Length / 1MB
Write-Host ("Built .akvox voice bank: {0} ({1} clips, {2:N2} MB, SHA-256: {3})" -f $fullOut, $records.Count, $sizeMb, $hash) -ForegroundColor Green

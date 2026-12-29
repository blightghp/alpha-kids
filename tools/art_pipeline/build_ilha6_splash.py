#!/usr/bin/env python3
"""Tela inicial da Ilha 6 (A Torre Cifra-Cinza): uma camada pintada, recortada da composição original.

A composição (2030x886) traz setas de anotação brancas nas bordas. As da esquerda são apagadas (preenchimento do
entorno) para o recorte 16:9 (1576x886) começar em x=100, o que põe o Kauê e a onça à direita do poleiro da Lalá; as da
direita ficam fora do recorte. Sem as quatro camadas HD, a ilha usa esta camada única com folga para o parallax; quando
elas existirem, o lote 5 substitui este atlas.

Lê  : assets/art/_inbox_raw/lote5_krita_review/01_wallpapers_compostos/env_isl06_wallpaper_composto.png
Gera: art/export_splash_ilha6/2x/env_isl06_l1@2x.png
      art/jobs/splash_ilha6.job.json
      src/AlphaKids.Game/Assets/Toon/atlas/splash_ilha6.layout.json (e o atlas splash_ilha6, pelo empacotador)

Disco: todo caminho fica dentro do repositório, sem link simbólico nem junção em nenhum trecho (CWE-22/59); a
leitura tem teto de bytes e de pixels, conferido no cabeçalho antes de decodificar (CWE-400); PNG e JSON são gravados
de forma atômica.

Uso (na raiz do repositório, com o empacotador já compilado em Release):
    python -B tools/art_pipeline/build_ilha6_splash.py
"""
from __future__ import annotations

import io
import json
import os
import stat
import subprocess
import sys
import tempfile
from pathlib import Path

MAX_SOURCE_PIXELS = 24_000_000
MAX_SOURCE_BYTES = 32 * 1024 * 1024
TEMPO_LIMITE_S = 120
os.environ.setdefault("OPENCV_IO_MAX_IMAGE_PIXELS", str(MAX_SOURCE_PIXELS))

import cv2
import numpy as np
from PIL import Image

Image.MAX_IMAGE_PIXELS = MAX_SOURCE_PIXELS

RAIZ = Path(__file__).resolve().parents[2]
CONTEXTO = "splash_ilha6"
DESENHO = "env_isl06_l1"
ORIGEM = "assets/art/_inbox_raw/lote5_krita_review/01_wallpapers_compostos/env_isl06_wallpaper_composto.png"
EXPORTS = f"art/export_{CONTEXTO}"
JOB = f"art/jobs/{CONTEXTO}.job.json"
ATLAS = "src/AlphaKids.Game/Assets/Toon/atlas"
EMPACOTADOR = "tools/AlphaKids.AtlasPacker/bin/Release/net9.0/AlphaKids.AtlasPacker.dll"

TAMANHO_ORIGEM = (2030, 886)
RECORTE = (100, 0, 1676, 886)          # 1576x886 (par)
FAIXA_SETAS = 260                      # as setas da esquerda ficam nas primeiras colunas
AREA_SETA = 200                        # componentes brancos menores são vaga-lumes e brilhos da própria arte
TELA = (1280, 720)
FOLGA = (8.0, 4.5)                     # sobra de cada lado para o parallax não mostrar a borda
PARALLAX = 0.25


class Ilha6Error(RuntimeError):
    pass


def _e_atalho(caminho: Path) -> bool:
    info = os.lstat(caminho)
    reparse = getattr(info, "st_file_attributes", 0) & getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0x400)
    return stat.S_ISLNK(info.st_mode) or bool(reparse)


def caminho_seguro(relativo: str) -> Path:
    """Caminho dentro do repositório, sem '..' e sem link simbólico ou junção em nenhum trecho (CWE-22/59)."""
    partes = Path(relativo)
    # anchor cobre caminho absoluto, com unidade ("C:x") e a partir da raiz ("/x")
    if not partes.parts or partes.anchor or ".." in partes.parts:
        raise Ilha6Error(f"caminho recusado: {relativo}")
    atual = RAIZ
    for parte in partes.parts:
        atual = atual / parte
        # Conferido antes de resolver: resolver primeiro esconderia o atalho
        if os.path.lexists(atual) and _e_atalho(atual):
            raise Ilha6Error(f"link simbólico ou junção recusado: {relativo}")
    if not atual.resolve().is_relative_to(RAIZ):
        raise Ilha6Error(f"caminho fora do repositório: {relativo}")
    return atual


def ler_limitado(relativo: str) -> bytes:
    caminho = caminho_seguro(relativo)
    if not caminho.is_file():
        raise Ilha6Error(f"composição ausente: {relativo}")
    with caminho.open("rb") as arquivo:
        dados = arquivo.read(MAX_SOURCE_BYTES + 1)
    if len(dados) > MAX_SOURCE_BYTES:
        raise Ilha6Error(f"arquivo acima de {MAX_SOURCE_BYTES} bytes: {relativo}")
    return dados


def gravar_atomico(relativo: str, dados: bytes) -> None:
    caminho_seguro(relativo).parent.mkdir(parents=True, exist_ok=True)
    caminho = caminho_seguro(relativo)  # conferido de novo, já com a pasta criada
    descritor, temporario = tempfile.mkstemp(prefix=".tmp_", suffix=".part", dir=str(caminho.parent))
    try:
        with open(descritor, "wb") as arquivo:
            arquivo.write(dados)
            arquivo.flush()
            os.fsync(arquivo.fileno())
        os.replace(temporario, caminho)
    except BaseException:
        if os.path.exists(temporario):
            os.unlink(temporario)
        raise


def gravar_json(relativo: str, dados: dict) -> None:
    gravar_atomico(relativo, (json.dumps(dados, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))


def salvar_png_atomico(relativo: str, imagem: Image.Image) -> None:
    memoria = io.BytesIO()
    imagem.save(memoria, "PNG", optimize=True)
    gravar_atomico(relativo, memoria.getvalue())


def apagar_setas(rgb: np.ndarray) -> np.ndarray:
    """Preenche com o entorno os traços brancos puros (as setas) das primeiras colunas."""
    faixa = rgb[:, :FAIXA_SETAS].astype(np.int16)
    branco = ((faixa.min(axis=2) > 175) & (faixa.max(axis=2) - faixa.min(axis=2) < 50)).astype(np.uint8)
    total, rotulos, medidas, _ = cv2.connectedComponentsWithStats(branco, 8)
    setas = [i for i in range(1, total) if medidas[i, cv2.CC_STAT_AREA] > AREA_SETA]
    if len(setas) != 3:
        raise Ilha6Error(f"esperava 3 setas à esquerda, achei {len(setas)}")
    mascara = np.zeros(rgb.shape[:2], np.uint8)
    mascara[:, :FAIXA_SETAS] = np.isin(rotulos, setas).astype(np.uint8) * 255
    mascara = cv2.dilate(mascara, np.ones((7, 7), np.uint8))
    return cv2.inpaint(rgb, mascara, 6, cv2.INPAINT_TELEA)


def mestra() -> Image.Image:
    dados = ler_limitado(ORIGEM)
    try:
        with Image.open(io.BytesIO(dados), formats=("PNG",)) as imagem:
            # Até aqui só o cabeçalho foi lido: as dimensões são conferidas antes de decodificar os pixels
            if imagem.size != TAMANHO_ORIGEM:
                raise Ilha6Error(f"composição com {imagem.size}, esperado {TAMANHO_ORIGEM}")
            limpa = apagar_setas(np.array(imagem.convert("RGB")))
    except (OSError, SyntaxError, ValueError, Image.DecompressionBombError) as erro:  # PNG truncado ou malformado
        raise Ilha6Error(f"composição ilegível: {erro}") from erro
    return Image.fromarray(limpa).convert("RGBA").crop(RECORTE)


def disposicao(largura: int, altura: int) -> dict:
    escala = max((TELA[0] + 2 * FOLGA[0]) / largura, (TELA[1] + 2 * FOLGA[1]) / altura)
    x = (TELA[0] - largura * escala) / 2.0
    y = (TELA[1] - altura * escala) / 2.0
    return {"schema_version": 1, "context": CONTEXTO, "layers": [
        {"id": DESENHO, "x": round(x, 3), "y": round(y, 3), "scale": round(escala, 6), "parallax": PARALLAX}]}


def empacotar() -> None:
    empacotador = caminho_seguro(EMPACOTADOR)
    if not empacotador.is_file():
        raise Ilha6Error("compile antes: dotnet build tools/AlphaKids.AtlasPacker -c Release")
    atlas = caminho_seguro(ATLAS)
    comandos = (
        ["pack", "--job", str(caminho_seguro(JOB)), "--exports", str(caminho_seguro(EXPORTS)), "--out", str(atlas),
         "--scales", "0.5,1,1.5,2", "--single-master-scale", "2", "--palette"],
        ["validate", "--atlas", str(atlas / f"{CONTEXTO}.atlas.json"), "--deep"],
    )
    for argumentos in comandos:
        try:
            resultado = subprocess.run(
                ["dotnet", str(empacotador), *argumentos], cwd=str(RAIZ), capture_output=True, text=True,
                errors="replace", timeout=TEMPO_LIMITE_S)
        except subprocess.TimeoutExpired as erro:
            raise Ilha6Error(f"AtlasPacker {argumentos[0]} passou de {TEMPO_LIMITE_S} s") from erro
        if resultado.returncode != 0:
            raise Ilha6Error(f"AtlasPacker {argumentos[0]} falhou:\n{resultado.stdout}\n{resultado.stderr}")


def main() -> int:
    imagem = mestra()
    largura, altura = imagem.size[0] // 2, imagem.size[1] // 2
    salvar_png_atomico(f"{EXPORTS}/2x/{DESENHO}@2x.png", imagem)
    gravar_json(JOB, {"schema_version": 1, "context": CONTEXTO, "variants": [], "drawings": [
        {"id": DESENHO, "width": largura, "height": altura, "pivot_x": 0.0, "pivot_y": 0.0,
         "sockets": [], "rects": []}], "clips": []})
    gravar_json(f"{ATLAS}/{CONTEXTO}.layout.json", disposicao(largura, altura))
    empacotar()
    pagina = caminho_seguro(f"{ATLAS}/{CONTEXTO}@2x_0.png")
    print(f"{CONTEXTO}: {imagem.size[0]}x{imagem.size[1]} em {pagina.stat().st_size // 1024} KB")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (Ilha6Error, OSError) as erro:
        print(f"ERRO: {erro}", file=sys.stderr)
        sys.exit(1)

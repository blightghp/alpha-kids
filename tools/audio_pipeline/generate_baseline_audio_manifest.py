#!/usr/bin/env python3
"""
WBS 0.2.3 — Gerador Determinístico da Baseline do Manifesto de Áudio e Planilhas de Gravação
Normas: ISO/IEC/IEEE 29148 (REQ-ARC-002, REQ-AUD-001..005) & Audio Design Document (05_ROTEIRO_PRODUCAO_AUDIO.md).

Gera:
  1. Hierarquia padronizada /assets/art/ e /assets/audio/ (com .gitkeep e READMEs de _inbox_raw/).
  2. /assets/audio/audio_manifest.json 100% aderente a /docs/00_projeto_ativos_iso/audio_manifest.schema.json,
     extraindo diretamente do código-fonte canônico (Lexicon.cs, SentenceBank.cs, RiddleAndLadderBank.cs,
     StickerCatalog.cs) + tabelas normativas A, B, C e D do Roteiro Mestre.
  3. 7 planilhas CSV em /assets/audio/_recording_sheets/ prontas para estúdio (Audacity / ElevenLabs / Foley).
"""
from __future__ import annotations

import csv
import json
import re
import unicodedata
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[2]
AUDIO_ROOT = REPO_ROOT / "assets" / "audio"
ART_ROOT = REPO_ROOT / "assets" / "art"
SHEETS_DIR = AUDIO_ROOT / "_recording_sheets"
MANIFEST_PATH = AUDIO_ROOT / "audio_manifest.json"


def ascii_slug(text: str) -> str:
    norm = unicodedata.normalize("NFKD", text)
    clean = "".join(ch for ch in norm if not unicodedata.combining(ch))
    clean = re.sub(r"[^a-zA-Z0-9]+", "_", clean.lower()).strip("_")
    return clean or "item"


def estimate_speech_ms(text: str) -> int:
    chars = max(1, len(text.strip()))
    return max(650, min(28000, int(450 + chars * 68)))


def scaffold_asset_directories() -> None:
    art_dirs = [
        "ui/frames_9slice",
        "ui/buttons_9slice",
        "ui/buttons_round",
        "ui/portraits",
        "ui/hud_icons",
        "ui/panels_special",
        "maps/world_map",
        "maps/island_maps",
        "environments/wallpapers_parallax",
        "environments/minigame_stages",
        "characters/lala/rig",
        "characters/lucas/rig",
        "characters/bia/rig",
        "characters/tico/rig",
        "characters/hosts",
        "characters/bosses",
        "characters/npcs_enemies",
        "lexicon/word_cards",
        "lexicon/stickers",
        "lexicon/avatars",
        "tilesets/universal",
        "tilesets/ilha_01_praia",
        "tilesets/ilha_02_floresta",
        "tilesets/ilha_03_arraial",
        "tilesets/ilha_04_rio",
        "tilesets/ilha_05_folclore",
        "tilesets/ilha_06_torre",
        "vfx/particles_bursts",
        "shaders",
    ]
    audio_dirs = [
        "vozes/ui_onboarding",
        "vozes/mapas_historia",
        "vozes/instrucoes_minijogos",
        "vozes/album_figurinhas",
        "vozes/feedbacks",
        "fonetica/nomes_letras",
        "fonetica/fonemas_isolados",
        "fonetica/silabas_simples",
        "fonetica/silabas_complexas",
        "fonetica/palavras_lexico",
        "fonetica/frases_perguntas",
        "fonetica/adivinhas_saci",
        "sfx/ui_madeira",
        "sfx/pedagogico_recompensas",
        "sfx/minijogos_foley",
        "sfx/plataforma_movimento",
        "musica_ambiencia/ambiencias_ilhas",
        "musica_ambiencia/trilhas_stems",
    ]

    for rel in art_dirs:
        d = ART_ROOT / rel
        d.mkdir(parents=True, exist_ok=True)
        gk = d / ".gitkeep"
        if not any(p.name != ".gitkeep" for p in d.iterdir()):
            gk.write_text("", encoding="utf-8")

    for rel in audio_dirs:
        d = AUDIO_ROOT / rel
        d.mkdir(parents=True, exist_ok=True)
        gk = d / ".gitkeep"
        if not any(p.name != ".gitkeep" for p in d.iterdir()):
            gk.write_text("", encoding="utf-8")

    (AUDIO_ROOT / "_inbox_raw").mkdir(parents=True, exist_ok=True)
    (AUDIO_ROOT / "_inbox_raw" / "README.md").write_text(
        "# Inbox de Áudio Bruto (_inbox_raw)\n\n"
        "Solte aqui os arquivos brutos gravados/gerados (WAV, MP3 ou OGG) nomeados pelo **ID Único** "
        "(ex.: `VOX-UI-001.mp3`, `VOX-FON-010.wav`, `SFX-UI-001.wav`) ou pelo nome final do arquivo.\n\n"
        "Em seguida execute:\n"
        "```powershell\n"
        "python tools/audio_pipeline/master_audio.py\n"
        "```\n"
        "O script aplica corte de silêncio, normalização EBU R128 (-16/-18/-23/-28 LUFS), calcula o envelope "
        "`lipSyncEnvelope60Hz` e atualiza `/assets/audio/audio_manifest.json` automaticamente.\n",
        encoding="utf-8",
    )

    (ART_ROOT / "_inbox_raw").mkdir(parents=True, exist_ok=True)
    (ART_ROOT / "_inbox_raw" / "README.md").write_text(
        "# Inbox de Arte Bruta (_inbox_raw)\n\n"
        "Pasta local ignorada no Git para recortes intermediários, camadas exportadas do Krita/Photoshop "
        "e testes de remoção de fundo antes de promover os PNGs finais para `/assets/art/`.\n",
        encoding="utf-8",
    )


def parse_lexicon_words() -> list[tuple[str, list[str], str | None]]:
    src = (REPO_ROOT / "src" / "AlphaKids.Domain" / "Curriculum" / "Lexicon.cs").read_text(encoding="utf-8")
    idx = src.index("Words =")
    sub = src[idx:]
    pattern = re.compile(
        r'new\("([^"]+)",\s*\[([^\]]+)\],\s*(null|"[^"]+")',
        re.MULTILINE,
    )
    results: list[tuple[str, list[str], str | None]] = []
    for m in pattern.finditer(sub):
        word = m.group(1)
        syls = [s.strip().strip('"') for s in m.group(2).split(",") if s.strip()]
        img_raw = m.group(3)
        img = None if img_raw == "null" else img_raw.strip('"')
        results.append((word, syls, img))
    return results


def parse_minimal_pair_words() -> set[str]:
    src = (REPO_ROOT / "src" / "AlphaKids.Domain" / "Curriculum" / "Lexicon.cs").read_text(encoding="utf-8")
    start = src.index("MinimalPairs =")
    end = src.index("Words =", start)
    sub = src[start:end]
    words: set[str] = set()
    for m in re.finditer(r'new\("([^"]+)",\s*"([^"]+)"', sub):
        words.add(m.group(1).upper())
        words.add(m.group(2).upper())
    return words


def parse_sentences() -> list[tuple[str, str, bool]]:
    src = (REPO_ROOT / "src" / "AlphaKids.Domain" / "Curriculum" / "SentenceBank.cs").read_text(encoding="utf-8")
    pattern = re.compile(
        r'new\("([^"]+)",\s*"([^"]+)",\s*"[^"]+",\s*(?:null|"[^"]+"),\s*\[[^\]]+\],\s*IsSimple:\s*(true|false)\)'
    )
    return [(m.group(1), m.group(2), m.group(3) == "true") for m in pattern.finditer(src)]


def parse_riddles() -> list[tuple[str, str, str]]:
    src = (REPO_ROOT / "src" / "AlphaKids.Domain" / "Curriculum" / "RiddleAndLadderBank.cs").read_text(encoding="utf-8")
    start = src.index("Riddles =")
    end = src.index("Ladders =", start)
    sub = src[start:end]
    pattern = re.compile(
        r'new\(\s*"([^"]+)",\s*"([^"]+)",\s*"([^"]+)"',
        re.MULTILINE,
    )
    out: list[tuple[str, str, str]] = []
    for m in pattern.finditer(sub):
        riddle_text = m.group(1).replace("\\n", " ")
        question = m.group(2)
        answer = m.group(3)
        out.append((riddle_text, question, answer))
    return out


def parse_stickers() -> list[tuple[str, str, str, str]]:
    src = (REPO_ROOT / "src" / "AlphaKids.Domain" / "Progress" / "StickerCatalog.cs").read_text(encoding="utf-8")
    pattern = re.compile(
        r'new\("(fig_[^"]+)",\s*"([^"]+)",\s*"([^"]+)",\s*\d+,\s*"([^"]+)"\)'
    )
    return [(m.group(1), m.group(2), m.group(3), m.group(4)) for m in pattern.finditer(src)]


def make_voice_clip(
    clip_id: str,
    category: str,
    subcategory: str,
    character: str,
    rel_path: str,
    transcript: str,
    trigger: str,
    acting: str = "Natural, calorosa, dicção cristalina PT-BR",
    fmt: str = "ogg_vorbis",
    load_strategy: str = "stream_disk",
    priority: int = 2,
    interrupt_policy: str = "cancel_previous_fade15ms",
    variation_group: str | None = None,
    phonetic_ipa: str | None = None,
    is_isolated_phoneme: bool = False,
    duration_override_ms: int | None = None,
) -> dict:
    entry: dict = {
        "id": clip_id,
        "category": category,
        "subcategory": subcategory,
        "bus": "Voice",
        "character": character,
        "relativePath": rel_path,
        "productionStatus": "pending_recording",
        "format": fmt,
        "loadStrategy": load_strategy,
        "sampleRateHz": 44100,
        "channels": 1,
        "durationMs": duration_override_ms if duration_override_ms is not None else estimate_speech_ms(transcript),
        "integratedLufs": -16.0,
        "truePeakDbtp": -1.0,
        "transcriptPtBr": transcript,
        "actingDirection": acting,
        "triggerEvent": trigger,
        "priority": priority,
        "interruptPolicy": interrupt_policy,
        "debounceMs": 180,
    }
    if variation_group:
        entry["variationGroup"] = variation_group
    if phonetic_ipa:
        entry["phoneticIpa"] = phonetic_ipa
    if is_isolated_phoneme:
        entry["isIsolatedPhoneme"] = True
    return entry


def make_non_voice_clip(
    clip_id: str,
    subcategory: str,
    bus: str,
    rel_path: str,
    fmt: str,
    load_strategy: str,
    channels: int,
    duration_ms: int,
    target_lufs: float,
    trigger: str,
    variation_group: str | None = None,
) -> dict:
    entry: dict = {
        "id": clip_id,
        "category": "D_SfxAmbienceMusic",
        "subcategory": subcategory,
        "bus": bus,
        "character": "NONE",
        "relativePath": rel_path,
        "productionStatus": "pending_recording",
        "format": fmt,
        "loadStrategy": load_strategy,
        "sampleRateHz": 44100,
        "channels": channels,
        "durationMs": duration_ms,
        "integratedLufs": target_lufs,
        "truePeakDbtp": -1.5 if bus == "Sfx" else -2.0,
        "triggerEvent": trigger,
        "priority": 1 if bus == "Sfx" else 0,
        "interruptPolicy": "overlap_polyphonic" if bus == "Sfx" else "cancel_previous_fade15ms",
        "debounceMs": 45 if bus == "Sfx" else 0,
    }
    if variation_group:
        entry["variationGroup"] = variation_group
    return entry


def build_all_clips() -> list[dict]:
    clips: list[dict] = []

    # =========================================================================
    # CATEGORIA A — VOZES DE PERSONAGENS (UI, MAPAS, CHEFES, INSTRUÇÕES, ÁLBUM)
    # =========================================================================
    ui_items = [
        ("VOX-UI-001", "vox_ui_001_splash_boas_vindas.ogg", "LALA", "Sorridente, energia solar",
         "Olá! Bem-vindo às Ilhas de Pindorama Sonora! Vamos aprender a ler brincando?", "SplashScene.Enter"),
        ("VOX-UI-002", "vox_ui_002_splash_cta_jogar.ogg", "LALA", "Convidativa e clara",
         "Toque no botão verde Jogar para começar nossa aventura!", "SplashScene.SpeakerClick"),
        ("VOX-UI-003", "vox_ui_003_onb_quem_acessa.ogg", "NARR", "Institucional acolhedora",
         "Quem está acessando agora? Toque em Sou Criança, Sou Responsável ou Sou Professor.", "WelcomeOnboardingScene.Enter"),
        ("VOX-UI-004", "vox_ui_004_legal_resumo.ogg", "NARR", "Serena e transparente",
         "Seus dados ficam protegidos apenas neste computador, sem anúncios e com total segurança para a criança.", "LegalTermsScene.Enter"),
        ("VOX-UI-005", "vox_ui_005_perfil_primeiro.ogg", "LALA", "Entusiasmada e amigável",
         "Oi! Eu sou a Lalá! Vamos criar o seu perfil de explorador para começar a brincar?", "ProfileSelectScene.Empty"),
        ("VOX-UI-006", "vox_ui_006_perfil_escolher.ogg", "LALA", "Alegre e calorosa",
         "Quem vai brincar hoje? Toque no seu retrato!", "ProfileSelectScene.Enter"),
        ("VOX-UI-007", "vox_ui_007_perfil_saudacao.ogg", "LALA", "Afetuosa",
         "Que alegria te ver de novo! Preparado para explorar as ilhas hoje?", "ProfileSelectScene.Selected"),
        ("VOX-UI-008", "vox_ui_008_preview_lala.ogg", "LALA", "Brilhante e articulada",
         "Oi! Eu sou a Lalá! Vamos explorar as ilhas e descobrir novas palavras juntos?", "Settings.VoicePreview.Lala"),
        ("VOX-UI-009", "vox_ui_009_preview_lucas.ogg", "LUCAS", "Amigável e aventureiro",
         "Oi! Eu sou o Lucas! Cada letra que aprendemos abre um novo caminho de aventura!", "Settings.VoicePreview.Lucas"),
        ("VOX-UI-010", "vox_ui_010_preview_bia.ogg", "BIA", "Suave, pausada e expressiva",
         "Olá! Eu sou a Bia. Vamos ler com calma, no seu tempo, aproveitando cada história!", "Settings.VoicePreview.Bia"),
        ("VOX-UI-011", "vox_ui_011_plac_intro.ogg", "LALA", "Acolhedora, zero pressão de prova",
         "Antes de viajar pelo arquipélago, vamos fazer uma pequena aventura de boas-vindas para eu conhecer o que você já sabe. Não tem problema errar, é só brincar!", "PlacementScene.Intro"),
        ("VOX-UI-012", "vox_ui_012_plac_concluida.ogg", "LALA", "Celebração calorosa",
         "Aventura de boas-vindas concluída! Você ganhou sua insígnia de explorador! Vamos abrir o mapa das ilhas!", "PlacementScene.Complete"),
        ("VOX-UI-013", "vox_ui_013_modal_sair_sessao.ogg", "LALA", "Gentil e compreensiva",
         "Você está indo super bem! Quer continuar brincando ou voltar para o mapa agora?", "SessionScene.ExitModal"),
    ]
    for cid, fname, char, act, txt, trig in ui_items:
        clips.append(make_voice_clip(
            cid, "A_CharacterVoice", "ui_onboarding", char,
            f"vozes/ui_onboarding/{fname}", txt, trig, act, priority=3
        ))

    map_story_items = [
        ("VOX-MAP-001", "vox_map_001_escolha_ilha.ogg", "LALA", "Convidativa, brisa marítima",
         "Escolha uma ilha iluminada no mapa e toque em Explorar Ilha!", "WorldMapScene.Enter"),
        ("VOX-MAP-002", "vox_map_002_nova_ilha_aberta.ogg", "LALA", "Maravilhada",
         "Uau! A névoa cinzenta se espalhou e uma nova ilha surgiu brilhando no mar!", "WorldMapScene.IslandUnlocked"),
        ("VOX-MAP-003", "vox_map_003_ilha_bloqueada.ogg", "LALA", "Encorajadora",
         "Essa ilha ainda está coberta pela névoa! Vamos conquistar mais estrelas nas ilhas anteriores para iluminar o caminho!", "WorldMapScene.LockedIslandClick"),
        ("VOX-MAP-004", "vox_map_004_ilha1_praia_lala.ogg", "LALA", "Solar e alegre",
         "Bem-vindo à Praia das Vogais! Vamos brincar com rimas, palmas e as vogais.", "WorldMapScene.SelectIsland1"),
        ("VOX-MAP-005", "vox_map_005_ilha1_tico_host.ogg", "TICO", "Musical, vibrante",
         "Olá, navegante! Eu sou o Tico Tucano! As ondas da Praia das Vogais estão cantando pra você!", "Island1.HostGreeting"),
        ("VOX-MAP-006", "vox_map_006_ilha2_floresta_lala.ogg", "LALA", "Curiosa e encantada",
         "Bem-vindo à Floresta Amazônica! Aqui moram as consoantes e as famílias silábicas.", "WorldMapScene.SelectIsland2"),
        ("VOX-MAP-007", "vox_map_007_ilha2_caju_host.ogg", "CAJU", "Bem-humorado, elástico",
         "Weba! Eu sou o Caju Sapo! Vamos pular de folha em folha juntando cada sílaba da floresta!", "Island2.HostGreeting"),
        ("VOX-MAP-008", "vox_map_008_ilha3_arraial_lala.ogg", "LALA", "Festiva e animada",
         "Olha a festa junina! No Arraial vamos ler e montar palavras.", "WorldMapScene.SelectIsland3"),
        ("VOX-MAP-009", "vox_map_009_ilha3_capivara_host.ogg", "CAPI", "Maternal, musical nordestina",
         "Chegue mais perto da fogueira! Aqui na minha sanfona toda palavra vira música boa!", "Island3.HostGreeting"),
        ("VOX-MAP-010", "vox_map_010_ilha4_rio_lala.ogg", "LALA", "Fluida e aventureira",
         "Bem-vindo ao Rio dos Botos! Vamos descobrir os dígrafos e as sílabas difíceis.", "WorldMapScene.SelectIsland4"),
        ("VOX-MAP-011", "vox_map_011_ilha4_pipoca_host.ogg", "PIPO", "Risonho e ágil",
         "Oiê! Eu sou o Pipoca! Vamos mergulhar nas águas claras e destravar todos os sons do rio!", "Island4.HostGreeting"),
        ("VOX-MAP-012", "vox_map_012_ilha5_folclore_lala.ogg", "LALA", "Encantada, contadora",
         "Bem-vindo ao Sítio do Folclore! O Saci e a Iara querem ler frases com você.", "WorldMapScene.SelectIsland5"),
        ("VOX-MAP-013", "vox_map_013_ilha5_saci_host.ogg", "SACI", "Travesso amigável",
         "Haha! Trouxe um redemoinho cheio de adivinhas e histórias brasileiras pra gente desvendar!", "Island5.HostGreeting"),
        ("VOX-MAP-014", "vox_map_014_ilha6_torre_lala.ogg", "LALA", "Épica gentil, confiante",
         "Chegamos à Torre Cifra-Cinza! Com tudo o que você aprendeu a ler, vamos devolver as cores para todo o arquipélago!", "WorldMapScene.SelectIsland6"),
        ("VOX-BOS-001", "vox_bos_001_murilo_intro.ogg", "LALA", "Bem-humorada, confiante",
         "Olha quem chegou: o atrapalhado Murilo Muro-Alto tentou tampar as vogais do Farol! Vamos responder com calma para devolver todas as cores da praia!", "BossGate.Island1.Intro"),
        ("VOX-BOS-002", "vox_bos_002_murilo_vitoria.ogg", "LALA", "Risonha, festiva",
         "Murilo tropeçou no próprio megafone e recuou soltando confete colorido! O Farol das Vogais brilha de novo!", "BossGate.Island1.Victory"),
        ("VOX-BOS-003", "vox_bos_003_bauxita_intro.ogg", "LALA", "Animada, aventureira",
         "O Coronel Bento Bauxita misturou as placas da Grande Samaúma! Mostre o poder das consoantes e sílabas para fazer a floresta cantar!", "BossGate.Island2.Intro"),
        ("VOX-BOS-004", "vox_bos_004_bauxita_vitoria.ogg", "LALA", "Alegre, encantada",
         "A máquina do Coronel Bauxita soltou bolhas de sabão e flores de ipê! A Grande Samaúma voltou a brilhar!", "BossGate.Island2.Victory"),
        ("VOX-BOS-005", "vox_bos_005_clotilde_intro.ogg", "LALA", "Ritmada e calorosa",
         "A Condessa Clotilde Sem-Ritmo tentou esconder as palavras da festa junina! Leia cada desafio para a sanfona da Dona Capivara voltar a tocar!", "BossGate.Island3.Intro"),
        ("VOX-BOS-006", "vox_bos_006_clotilde_vitoria.ogg", "LALA", "Empolgada, musical",
         "A peruca-metrônomo da Condessa Clotilde começou a dançar xote! O Arraial explodiu em cores e música!", "BossGate.Island3.Victory"),
        ("VOX-BOS-007", "vox_bos_007_escoria_intro.ogg", "LALA", "Determinada e serena",
         "O Capitão Escória trancou as placas de dígrafos no Encontro das Águas! Desvende cada som para o Pipoca voltar a dar piruetas no rio!", "BossGate.Island4.Intro"),
        ("VOX-BOS-008", "vox_bos_008_escoria_vitoria.ogg", "LALA", "Radiante",
         "O papagaio de lata do Capitão Escória aplaudiu você e a barcaça virou um jardim flutuante! O rio está cristalino!", "BossGate.Island4.Victory"),
        ("VOX-BOS-009", "vox_bos_009_espelho_intro.ogg", "LALA", "Clara e inspiradora",
         "O Dr. Espelho-Torto embaralhou as histórias do Sítio do Folclore! Leia as frases com atenção ao lado do Saci e do Boi Estrela!", "BossGate.Island5.Intro"),
        ("VOX-BOS-010", "vox_bos_010_espelho_vitoria.ogg", "LALA", "Triunfante e carinhosa",
         "As antenas tortas do Dr. Espelho-Torto giraram em espiral e viraram vaga-lumes dourados! Você conquistou a Coroa do Leitor!", "BossGate.Island5.Victory"),
    ]
    for cid, fname, char, act, txt, trig in map_story_items:
        clips.append(make_voice_clip(
            cid, "A_CharacterVoice", "maps_story", char,
            f"vozes/mapas_historia/{fname}", txt, trig, act, priority=2
        ))

    instructions = [
        ("VOX-INS-001", "vox_ins_001_baloes_letra_som.ogg", "LALA", "Estoure o balão com a letra deste som:", "MiniGame.LetterSound"),
        ("VOX-INS-002", "vox_ins_002_areia_traco.ogg", "LALA", "Desenhe a letra na areia seguindo os pontinhos:", "MiniGame.LetterTrace"),
        ("VOX-INS-003", "vox_ins_003_lagoa_espelhada.ogg", "LALA", "Encontre todas as conchas com a letra:", "MiniGame.MirrorLetters"),
        ("VOX-INS-004", "vox_ins_004_rimas_sapo.ogg", "LALA", "Qual palavra rima com:", "MiniGame.Rhyme"),
        ("VOX-INS-005", "vox_ins_005_som_inicial_sapo.ogg", "LALA", "Qual palavra começa com o mesmo som de:", "MiniGame.InitialSound"),
        ("VOX-INS-006", "vox_ins_006_tambor_contagem.ogg", "LALA", "Bata o tambor uma vez para cada sílaba:", "MiniGame.SyllableCount"),
        ("VOX-INS-007", "vox_ins_007_pomar_silaba.ogg", "LALA", "Colha a fruta com a sílaba:", "MiniGame.SyllableHunt"),
        ("VOX-INS-008", "vox_ins_008_ponte_silabas.ogg", "LALA", "Qual sílaba completa a ponte da palavra?", "MiniGame.SyllableCloze"),
        ("VOX-INS-009", "vox_ins_009_trem_silabas.ogg", "LALA", "Monte a palavra nos vagões do trem:", "MiniGame.WordBuild"),
        ("VOX-INS-010", "vox_ins_010_fabrica_sons.ogg", "LALA", "Junte os sons da fábrica e descubra a palavra:", "MiniGame.PhonemeBlend"),
        ("VOX-INS-011", "vox_ins_011_pescaria_ouvir.ogg", "LALA", "Ouça e pesque o peixe com a palavra:", "MiniGame.WordListen"),
        ("VOX-INS-012", "vox_ins_012_pescaria_pares_minimos.ogg", "LALA", "Ouça com atenção e pesque a palavra certa:", "MiniGame.WordListenMinimalPair"),
        ("VOX-INS-013", "vox_ins_013_escada_magica.ogg", "LALA", "Troque uma letra para transformar a palavra:", "MiniGame.WordLadder"),
        ("VOX-INS-014", "vox_ins_014_memoria_floresta.ogg", "LALA", "Encontre os pares: junte cada palavra com sua figura!", "MiniGame.MemoryMatch"),
        ("VOX-INS-015", "vox_ins_015_livro_palavra.ogg", "LALA", "Leia a palavra e toque na figura certa:", "MiniGame.WordRead"),
        ("VOX-INS-016", "vox_ins_016_livro_frase.ogg", "LALA", "Leia a frase e responda:", "MiniGame.SentenceRead"),
        ("VOX-INS-017", "vox_ins_017_adivinha_saci.ogg", "SACI", "Leia a adivinha do Saci e descubra a resposta:", "MiniGame.RiddleRead"),
        ("VOX-INS-018", "vox_ins_018_trem_frases.ogg", "LALA", "Coloque as palavras em ordem para formar a frase:", "MiniGame.SentenceBuild"),
    ]
    for cid, fname, char, txt, trig in instructions:
        clips.append(make_voice_clip(
            cid, "A_CharacterVoice", "minigame_instruction", char,
            f"vozes/instrucoes_minijogos/{fname}", txt, trig,
            "Articulada, clara e encorajadora", priority=2
        ))

    clips.append(make_voice_clip(
        "VOX-FIG-000", "A_CharacterVoice", "sticker_album", "BIA",
        "vozes/album_figurinhas/vox_fig_000_instrucao_album.ogg",
        "Toque em uma figurinha colorida para conhecer uma curiosidade brasileira!",
        "StickerAlbumScene.Enter",
        "Suave, curiosa, diário de campo", priority=2
    ))
    stickers = parse_stickers()
    for idx, (skey, sname, sfact, snote) in enumerate(stickers, start=1):
        slug = skey.replace("fig_", "")
        clips.append(make_voice_clip(
            f"VOX-FIG-{idx:03d}", "A_CharacterVoice", "sticker_album", "BIA",
            f"vozes/album_figurinhas/vox_fig_{idx:03d}_{slug}.ogg",
            f"{sname}. {sfact} {snote}",
            f"StickerAlbumScene.Sticker.{skey}",
            "Contadora encantada, ritmo sereno de leitura", priority=2
        ))

    # =========================================================================
    # CATEGORIA B — BANCO FONÉTICO E PEDAGÓGICO (LETRAS vs. FONEMAS PUROS!)
    # =========================================================================
    letter_names = [
        ("A", "á"), ("B", "bê"), ("C", "cê"), ("D", "dê"), ("E", "é"), ("F", "éfe"),
        ("G", "gê"), ("H", "agá"), ("I", "i"), ("J", "jóta"), ("K", "cá"), ("L", "éle"),
        ("M", "éme"), ("N", "éne"), ("O", "ó"), ("P", "pê"), ("Q", "quê"), ("R", "érre"),
        ("S", "ésse"), ("T", "tê"), ("U", "u"), ("V", "vê"), ("W", "dáblio"), ("X", "xis"),
        ("Y", "ípsilon"), ("Z", "zê"),
    ]
    for let, spoken in letter_names:
        clips.append(make_voice_clip(
            f"VOX-LET-{let}", "B_PhoneticsAndLexicon", "letter_name", "LALA",
            f"fonetica/nomes_letras/let_{let.lower()}.wav",
            spoken,
            f"Phonetics.LetterName.{let}",
            f"NOME da letra {let} ('{spoken}'). Seco, nítido, sem confundir com fonema isolado.",
            fmt="wav_pcm16", load_strategy="resident_ram", duration_override_ms=480
        ))

    isolated_phonemes = [
        ("VOX-FON-001", "fon_001_a_aberto.wav", "/a/", "A aberto [aː] (~450ms)", "Phonetics.Phoneme.A_Open", 450),
        ("VOX-FON-002", "fon_002_a_nasal.wav", "/ɐ̃/", "A nasal [ɐ̃ː] (~450ms)", "Phonetics.Phoneme.A_Nasal", 450),
        ("VOX-FON-003", "fon_003_b.wav", "/b/", "Oclusiva bilabial sonora pura [b] (~140ms) — PROIBIDO falar 'bê' ou 'bã'", "Phonetics.Phoneme.B", 160),
        ("VOX-FON-004", "fon_004_k.wav", "/k/", "Plosão velar surda seca [k] (~120ms) — zero vogal residual", "Phonetics.Phoneme.K", 140),
        ("VOX-FON-005", "fon_005_s_ceci.wav", "/s/", "Fricativa alveolar surda contínua [ssss] (CE/CI)", "Phonetics.Phoneme.S_SoftC", 500),
        ("VOX-FON-006", "fon_006_d.wav", "/d/", "Oclusiva alveolar sonora limpa [d] (~140ms) — evitar africada [dʒ]", "Phonetics.Phoneme.D", 160),
        ("VOX-FON-007", "fon_007_e_aberto.wav", "/ɛ/", "E aberto [ɛː] como em 'pé' (~450ms)", "Phonetics.Phoneme.E_Open", 450),
        ("VOX-FON-008", "fon_008_e_fechado.wav", "/e/", "E fechado [eː] como em 'elefante' (~450ms)", "Phonetics.Phoneme.E_Closed", 450),
        ("VOX-FON-009", "fon_009_e_nasal.wav", "/ẽ/", "E nasal [ẽː] (~450ms)", "Phonetics.Phoneme.E_Nasal", 450),
        ("VOX-FON-010", "fon_010_f.wav", "/f/", "Apenas sopro labiodental surdo [ffff] (~500ms) — PROIBIDO falar 'fê'", "Phonetics.Phoneme.F", 500),
        ("VOX-FON-011", "fon_011_g.wav", "/g/", "Oclusiva velar sonora curta [g] (~150ms) — zero vogal", "Phonetics.Phoneme.G", 160),
        ("VOX-FON-012", "fon_012_j_gegi.wav", "/ʒ/", "Fricativa pós-alveolar sonora [ʒʒʒʒ] (GE/GI)", "Phonetics.Phoneme.ZH_SoftG", 500),
        ("VOX-FON-013", "fon_013_i.wav", "/i/", "Vogal alta [iː] (~450ms)", "Phonetics.Phoneme.I", 450),
        ("VOX-FON-014", "fon_014_i_nasal.wav", "/ĩ/", "Vogal nasal [ĩː] (~450ms)", "Phonetics.Phoneme.I_Nasal", 450),
        ("VOX-FON-015", "fon_015_j.wav", "/ʒ/", "Fricativa pós-alveolar sonora contínua [ʒʒʒʒ] (~500ms)", "Phonetics.Phoneme.J", 500),
        ("VOX-FON-016", "fon_016_l.wav", "/l/", "Lateral alveolar sonora sustentada [llll] (~500ms) sem vogal final", "Phonetics.Phoneme.L", 500),
        ("VOX-FON-017", "fon_017_m.wav", "/m/", "Nasal bilabial lábios fechados [mmmm] (~500ms) sem abrir boca no fim", "Phonetics.Phoneme.M", 500),
        ("VOX-FON-018", "fon_018_n.wav", "/n/", "Nasal alveolar contínua [nnnn] (~500ms) sem vogal final", "Phonetics.Phoneme.N", 500),
        ("VOX-FON-019", "fon_019_o_aberto.wav", "/ɔ/", "O aberto [ɔː] como em 'sol' (~450ms)", "Phonetics.Phoneme.O_Open", 450),
        ("VOX-FON-020", "fon_020_o_fechado.wav", "/o/", "O fechado [oː] como em 'ovo' (~450ms)", "Phonetics.Phoneme.O_Closed", 450),
        ("VOX-FON-021", "fon_021_o_nasal.wav", "/õ/", "O nasal [õː] (~450ms)", "Phonetics.Phoneme.O_Nasal", 450),
        ("VOX-FON-022", "fon_022_p.wav", "/p/", "Plosão bilabial surda seca [p] (~110ms) — PROIBIDO falar 'pê'", "Phonetics.Phoneme.P", 130),
        ("VOX-FON-023", "fon_023_r_forte.wav", "/ʁ/", "Fricativa velar/glotal forte [ʁː] como em 'rato'/'carro' (~450ms)", "Phonetics.Phoneme.R_Strong", 450),
        ("VOX-FON-024", "fon_024_r_brando.wav", "/ɾ/", "Tepe alveolar brando curto [ɾ] como em 'arara' (~140ms)", "Phonetics.Phoneme.R_Tap", 150),
        ("VOX-FON-025", "fon_025_s.wav", "/s/", "Fricativa alveolar surda pura [ssss] (~500ms) — zero corda vocal", "Phonetics.Phoneme.S", 500),
        ("VOX-FON-026", "fon_026_t.wav", "/t/", "Plosão alveolar surda seca [t] (~110ms) — evitar [tʃ] e vogal", "Phonetics.Phoneme.T", 130),
        ("VOX-FON-027", "fon_027_u.wav", "/u/", "Vogal arredondada [uː] (~450ms)", "Phonetics.Phoneme.U", 450),
        ("VOX-FON-028", "fon_028_u_nasal.wav", "/ũ/", "Vogal nasal [ũː] (~450ms)", "Phonetics.Phoneme.U_Nasal", 450),
        ("VOX-FON-029", "fon_029_v.wav", "/v/", "Fricativa labiodental sonora contínua [vvvv] (~500ms) — contraste com /f/", "Phonetics.Phoneme.V", 500),
        ("VOX-FON-030", "fon_030_x_ch.wav", "/ʃ/", "Fricativa pós-alveolar surda contínua [ʃʃʃʃ] (~500ms) — contraste com /ʒ/", "Phonetics.Phoneme.SH", 500),
        ("VOX-FON-031", "fon_031_z.wav", "/z/", "Fricativa alveolar sonora contínua [zzzz] (~500ms) — contraste com /s/", "Phonetics.Phoneme.Z", 500),
        ("VOX-FON-032", "fon_032_lh.wav", "/ʎ/", "Lateral palatal sonora suave [ʎː] (dígrafo LH ~400ms)", "Phonetics.Phoneme.LH", 400),
        ("VOX-FON-033", "fon_033_nh.wav", "/ɲ/", "Nasal palatal sonora suave [ɲː] (dígrafo NH ~400ms)", "Phonetics.Phoneme.NH", 400),
    ]
    for cid, fname, ipa, note, trig, dur in isolated_phonemes:
        clips.append(make_voice_clip(
            cid, "B_PhoneticsAndLexicon", "isolated_phoneme", "LALA",
            f"fonetica/fonemas_isolados/{fname}",
            ipa,
            trig,
            f"GRAVAÇÃO HUMANA PURA (Audacity/Reaper): {note}",
            fmt="wav_pcm16", load_strategy="resident_ram",
            phonetic_ipa=ipa, is_isolated_phoneme=True, duration_override_ms=dur
        ))

    cues = [
        ("A", "A de abacaxi"), ("E", "E de elefante"), ("I", "I de ilha"), ("O", "O de ovo"), ("U", "U de uva"),
        ("F", "F de foca"), ("V", "V de vaca"), ("M", "M de macaco"), ("N", "N de navio"), ("L", "L de lua"),
        ("S", "S de sapo"), ("J", "J de jacaré"), ("Z", "Z de zebra"), ("P", "P de pipa"), ("B", "B de bola"),
        ("T", "T de tatu"), ("D", "D de dado"), ("C", "C de caju"), ("G", "G de gato"), ("R", "R de rato"),
        ("X", "X de xícara"), ("H", "H de hipopótamo"),
    ]
    for let, cue_txt in cues:
        clips.append(make_voice_clip(
            f"VOX-CUE-{let}", "B_PhoneticsAndLexicon", "phonics_cue", "LALA",
            f"fonetica/fonemas_isolados/vox_cue_{let.lower()}.ogg",
            cue_txt,
            f"Phonetics.LetterCue.{let}",
            "Pista fônica letra + palavra-chave com articulação clara"
        ))

    # Sílabas simples e complexas (união das famílias canônicas + todas as sílabas de Lexicon.Words)
    simple_consonants = ["F", "V", "M", "N", "L", "S", "J", "Z", "P", "B", "T", "D", "C", "G", "R", "X", "H"]
    vowels = ["A", "E", "I", "O", "U"]
    simple_set: list[str] = []
    for c in simple_consonants:
        for v in vowels:
            simple_set.append(f"{c}{v}")
    for accented in ["FÁ", "FÉ", "JÁ", "PÓ", "XÍ", "RÉ"]:
        if accented not in simple_set:
            simple_set.append(accented)

    lex_words = parse_lexicon_words()
    complex_seed = [
        "CHA", "CHE", "CHI", "CHO", "CHU",
        "LHA", "LHE", "LHI", "LHO", "LHU",
        "NHA", "NHE", "NHI", "NHO", "NHU",
        "RRA", "RRE", "RRI", "RRO", "RRU",
        "SSA", "SSE", "SSI", "SSO", "SSU",
        "QUA", "QUE", "QUI", "GUA", "GUE", "GUI",
        "AN", "EN", "IN", "ON", "UN", "ÃO",
        "AR", "ER", "OR", "AL", "EL", "OL", "AS", "ES", "OS",
        "BRA", "PRA", "TRA", "CRA", "GRA", "DRA", "FRA", "PLA", "FLO", "BRI",
    ]
    simple_lookup = set(simple_set)
    single_vowels = set(vowels)
    complex_list: list[str] = []
    for s in complex_seed:
        if s not in simple_lookup and s not in single_vowels and s not in complex_list:
            complex_list.append(s)
    for _, syls, _ in lex_words:
        for s in syls:
            su = s.upper()
            if su not in simple_lookup and su not in single_vowels and su not in complex_list:
                complex_list.append(su)

    used_syl_ids: set[str] = set()
    for idx, syl in enumerate(simple_set, start=1):
        slug = ascii_slug(syl)
        cid = f"VOX-SIL-S{idx:03d}-{slug.upper()}"
        used_syl_ids.add(cid)
        clips.append(make_voice_clip(
            cid, "B_PhoneticsAndLexicon", "simple_syllable", "LALA",
            f"fonetica/silabas_simples/sil_s{idx:03d}_{slug}.wav",
            syl.lower(),
            f"Phonetics.SimpleSyllable.{syl}",
            f"Sílaba simples '{syl}' em leitura escolar neutra PT-BR (~480ms, seca)",
            fmt="wav_pcm16", load_strategy="resident_ram", duration_override_ms=480
        ))

    for idx, syl in enumerate(complex_list, start=1):
        slug = ascii_slug(syl)
        cid = f"VOX-SIL-C{idx:03d}-{slug.upper()}"
        clips.append(make_voice_clip(
            cid, "B_PhoneticsAndLexicon", "complex_syllable", "LALA",
            f"fonetica/silabas_complexas/sil_c{idx:03d}_{slug}.wav",
            syl.lower(),
            f"Phonetics.ComplexSyllable.{syl}",
            f"Sílaba complexa/dígrafo/nasal '{syl}' nítida (~540ms, seca)",
            fmt="wav_pcm16", load_strategy="resident_ram", duration_override_ms=540
        ))

    # Todas as 317 palavras do Lexicon.Words (ordenadas: P1 52 ilustradas -> P2 pares mínimos -> P3 demais)
    minimal_pairs = parse_minimal_pair_words()
    p1 = [w for w in lex_words if w[2] is not None]
    p1_set = {w[0] for w in p1}
    p2 = [w for w in lex_words if w[0] not in p1_set and w[0].upper() in minimal_pairs]
    p2_set = {w[0] for w in p2}
    p3 = [w for w in lex_words if w[0] not in p1_set and w[0] not in p2_set]
    ordered_words = p1 + p2 + p3

    for idx, (word, syls, img_key) in enumerate(ordered_words, start=1):
        slug = ascii_slug(word)
        tier_note = (
            "PRIORIDADE P1 (Palavra Ilustrada)"
            if img_key is not None
            else ("PRIORIDADE P2 (Par Mínimo Surda/Sonora — ataque consonantal ultra-nítido!)"
                  if word.upper() in minimal_pairs else "Lote P3 (Léxico Geral)")
        )
        clips.append(make_voice_clip(
            f"VOX-PAL-{idx:03d}", "B_PhoneticsAndLexicon", "lexicon_word", "LALA",
            f"fonetica/palavras_lexico/pal_{idx:03d}_{slug}.ogg",
            word.lower(),
            f"Lexicon.Word.{word}",
            f"{tier_note}. Sílabas: {'-'.join(syls)}. Dicção clara e natural.",
            duration_override_ms=780
        ))

    # 150 Frases + 150 Perguntas de Compreensão
    sentences = parse_sentences()
    for idx, (sent, quest, is_simple) in enumerate(sentences, start=1):
        kind_label = "Frase Simples (3-4 palavras)" if is_simple else "Frase de Compreensão (4-7 palavras)"
        clips.append(make_voice_clip(
            f"VOX-FRA-{idx:03d}", "B_PhoneticsAndLexicon", "sentence", "LALA",
            f"fonetica/frases_perguntas/fra_{idx:03d}.ogg",
            sent.capitalize(),
            f"SentenceBank.Sentence.{idx:03d}",
            f"{kind_label} — leitura pausada e expressiva"
        ))
        clips.append(make_voice_clip(
            f"VOX-PRG-{idx:03d}", "B_PhoneticsAndLexicon", "comprehension_question", "LALA",
            f"fonetica/frases_perguntas/prg_{idx:03d}.ogg",
            quest.capitalize(),
            f"SentenceBank.Question.{idx:03d}",
            "Pergunta de compreensão curiosa e acolhedora"
        ))

    # 20 Adivinhas Rimadas do Saci
    riddles = parse_riddles()
    for idx, (rtext, rquest, ranswer) in enumerate(riddles, start=1):
        slug = ascii_slug(ranswer)
        clips.append(make_voice_clip(
            f"VOX-ADV-{idx:03d}", "B_PhoneticsAndLexicon", "riddle", "SACI",
            f"fonetica/adivinhas_saci/adv_{idx:03d}_{slug}.ogg",
            f"{rtext} {rquest}",
            f"RiddleBank.Riddle.{idx:03d}.{ranswer}",
            "Quadra popular rimada com ritmo alegre e pergunta final instigante"
        ))

    # =========================================================================
    # CATEGORIA C — 40 VARIAÇÕES DE FEEDBACK (8 GRUPOS × 5 VARIAÇÕES)
    # =========================================================================
    feedback_groups = [
        ("fdb_correct_first", "fdb_acerto1", "Acerto de 1ª tentativa — alegre e vibrante", [
            "Isso mesmo! Você acertou de primeira!",
            "Brilhou! Que leitura caprichada!",
            "Muito bem! Seu ouvido está super afiado!",
            "Maravilha! Mais uma estrela pro nosso caminho!",
            "Certinho! Continue assim, explorador!",
        ]),
        ("fdb_correct_retry", "fdb_acertopersist", "Acerto após dica/persistência — valoriza o esforço", [
            "Aê! Viu como tentar de novo deu certo?",
            "Muito bem! Com calma você descobriu a resposta!",
            "Isso! Cada tentativa deixa sua leitura mais forte!",
            "Conseguiu! Eu sabia que você ia encontrar!",
            "Boa! Passo a passo a gente chega lá!",
        ]),
        ("fdb_gentle_error_1", "fdb_erro1", "1º Erro (Dúvida Gentil) — zero tom de bronca", [
            "Quase! Vamos ouvir o som mais uma vez com calma?",
            "Hmm, será que é essa? Tente olhar as outras opções!",
            "Boa tentativa! Escute devagarinho e tente de novo.",
            "Ainda não é essa, mas você está pertinho!",
            "Sem pressa! Vamos observar cada pedacinho outra vez?",
        ]),
        ("fdb_scaffold_error_2", "fdb_erro2", "2º Erro (Incentivo + Apontamento IK)", [
            "Olhe para onde minha asa está apontando! Essa dica ajuda bastante!",
            "Vamos juntos! Deixei uma luz dourada brilhando perto do caminho certo.",
            "Repare no som do comecinho... olhe a carta que está brilhando!",
            "Você consegue! Siga o brilho dourado que eu acendi pra você!",
            "Olha só essa pista especial que separei pra te ajudar!",
        ]),
        ("fdb_modeled_error_3", "fdb_erro3", "3º Erro (Modelagem Guiada Acolhedora)", [
            "Vamos descobrir essa juntos! Olhe a resposta brilhando e toque nela comigo.",
            "Eu te mostro essa agora, e na próxima a gente pratica de novo!",
            "Aprender juntos é mais gostoso! Veja qual era o par certinho.",
            "Olha aqui a resposta iluminada! Toque nela para seguirmos viagem.",
            "Sem problema nenhum! Guardamos essa palavra na memória e seguimos em frente!",
        ]),
        ("fdb_idle_nudge", "fdb_pausa", "Pausa/Hesitação (>6,5s) — convite sereno sem pressa", [
            "Se quiser ouvir de novo, é só tocar no botão azul de som!",
            "Pode ir no seu tempo! Se precisar de ajuda, toque em Dica.",
            "Estou aqui do seu lado! Quer uma dica brilhante?",
            "Toque no alto-falante quantas vezes quiser para escutar o som.",
            "Respire fundo e escolha com calma, não tem relógio correndo!",
        ]),
        ("fdb_hint_activated", "fdb_dica", "Dica ativada — brilho mágico e entusiasmo", [
            "Olhe a dica brilhando em dourado!",
            "Acendi uma pista especial! Escute o som com atenção.",
            "Minha bússola apontou o caminho! Veja onde está brilhando.",
            "Aqui vai uma ajudinha luminosa pra você!",
            "Preste atenção na peça iluminada e no som que vou repetir!",
        ]),
        ("fdb_stage_victory", "fdb_vitoria", "Vitória de fase / abertura de baú — celebração", [
            "Isso é mega-hiper-estrambólico! Você completou a jornada com brilho total!",
            "Uau, quantas estrelas! Sua leitura iluminou toda a ilha!",
            "Parabéns, grande leitor! Vamos abrir o nosso prêmio?",
            "Festa em Pindorama Sonora! Você mandou super bem em todos os desafios!",
            "Que orgulho da sua aventura! O caminho para a próxima etapa está aberto!",
        ]),
    ]
    fdb_counter = 1
    for vgroup, prefix, act, lines in feedback_groups:
        for v_idx, line in enumerate(lines, start=1):
            clips.append(make_voice_clip(
                f"VOX-FDB-{fdb_counter:03d}", "C_FeedbackVariation", "feedback_variation", "LALA",
                f"vozes/feedbacks/{prefix}_v{v_idx:02d}.ogg",
                line,
                f"Feedback.{vgroup}.v{v_idx}",
                act,
                priority=1 if vgroup != "fdb_idle_nudge" else 0,
                interrupt_policy="cancel_previous_fade15ms" if vgroup != "fdb_idle_nudge" else "drop_if_busy",
                variation_group=vgroup,
            ))
            fdb_counter += 1

    # =========================================================================
    # CATEGORIA D — EFEITOS SONOROS (SFX), FOLEY, AMBIÊNCIAS E TRILHAS (3 STEMS)
    # =========================================================================
    sfx_ui = [
        ("SFX-UI-001", "sfx_ui_wood_tap_01.wav", 55, "SfxId.Click.v1", "sfx_ui_wood_tap"),
        ("SFX-UI-002", "sfx_ui_wood_tap_02.wav", 55, "SfxId.Click.v2", "sfx_ui_wood_tap"),
        ("SFX-UI-003", "sfx_ui_wood_tap_03.wav", 55, "SfxId.Click.v3", "sfx_ui_wood_tap"),
        ("SFX-UI-004", "sfx_ui_wood_hover_tick.wav", 28, "UI.Hover", None),
        ("SFX-UI-005", "sfx_ui_cta_green_confirm.wav", 190, "UI.PrimaryConfirm", None),
        ("SFX-UI-006", "sfx_ui_back_soft.wav", 120, "UI.Back", None),
        ("SFX-UI-007", "sfx_ui_parchment_unroll.wav", 280, "UI.ModalOpen", None),
        ("SFX-UI-008", "sfx_ui_card_flip.wav", 130, "UI.CardFlip", None),
    ]
    for cid, fname, dur, trig, vgrp in sfx_ui:
        clips.append(make_non_voice_clip(
            cid, "sfx_ui", "Sfx", f"sfx/ui_madeira/{fname}",
            "wav_pcm16", "resident_ram", 1, dur, -18.0, trig, vgrp
        ))

    sfx_ped = [
        ("SFX-PED-001", "sfx_ped_correct_chime_01.wav", "wav_pcm16", "resident_ram", 2, 420, "SfxId.Correct.v1", "sfx_ped_correct"),
        ("SFX-PED-002", "sfx_ped_correct_chime_02.wav", "wav_pcm16", "resident_ram", 2, 420, "SfxId.Correct.v2", "sfx_ped_correct"),
        ("SFX-PED-003", "sfx_ped_correct_chime_03.wav", "wav_pcm16", "resident_ram", 2, 420, "SfxId.Correct.v3", "sfx_ped_correct"),
        ("SFX-PED-004", "sfx_ped_gentle_try_01.wav", "wav_pcm16", "resident_ram", 1, 240, "SfxId.TryAgain.v1", None),
        ("SFX-PED-005", "sfx_ped_gentle_try_02.wav", "wav_pcm16", "resident_ram", 1, 240, "SfxId.TryAgain.v2", None),
        ("SFX-PED-006", "sfx_ped_hint_sparkle.wav", "wav_pcm16", "resident_ram", 2, 550, "SfxId.Sparkle", None),
        ("SFX-PED-007", "sfx_ped_star_pop_1.wav", "wav_pcm16", "resident_ram", 2, 350, "Reward.Star1", None),
        ("SFX-PED-008", "sfx_ped_star_pop_2.wav", "wav_pcm16", "resident_ram", 2, 350, "Reward.Star2", None),
        ("SFX-PED-009", "sfx_ped_star_pop_3.wav", "wav_pcm16", "resident_ram", 2, 380, "Reward.Star3", None),
        ("SFX-PED-010", "sfx_ped_chest_unlock_open.ogg", "ogg_vorbis", "stream_disk", 2, 1800, "SfxId.Fanfare", None),
        ("SFX-PED-011", "sfx_ped_sticker_stamp.wav", "wav_pcm16", "resident_ram", 1, 260, "SfxId.Unlock", None),
        ("SFX-PED-012", "sfx_ped_fog_clear_whoosh.ogg", "ogg_vorbis", "stream_disk", 2, 1400, "SfxId.Whoosh", None),
    ]
    for cid, fname, fmt, strat, ch, dur, trig, vgrp in sfx_ped:
        clips.append(make_non_voice_clip(
            cid, "sfx_pedagogical", "Sfx", f"sfx/pedagogico_recompensas/{fname}",
            fmt, strat, ch, dur, -18.0, trig, vgrp
        ))

    sfx_mg = [
        ("SFX-MG-001", "sfx_mg_balloon_pop.wav", 160, "SfxId.Pop"),
        ("SFX-MG-002", "sfx_mg_sand_brush.wav", 320, "MiniGame.SandTrace"),
        ("SFX-MG-003", "sfx_mg_shell_clink.wav", 180, "MiniGame.ShellTap"),
        ("SFX-MG-004", "sfx_mg_frog_hop.wav", 240, "MiniGame.FrogHop"),
        ("SFX-MG-005", "sfx_mg_zabumba_hit.wav", 290, "SfxId.Drum"),
        ("SFX-MG-006", "sfx_mg_fruit_pluck.wav", 190, "MiniGame.FruitPluck"),
        ("SFX-MG-007", "sfx_mg_bridge_plank_snap.wav", 230, "MiniGame.PlankSnap"),
        ("SFX-MG-008", "sfx_mg_train_whistle_friendly.wav", 680, "MiniGame.TrainWhistle"),
        ("SFX-MG-009", "sfx_mg_brass_funnel_blend.wav", 520, "MiniGame.SoundBlend"),
        ("SFX-MG-010", "sfx_mg_water_splash_fish.wav", 380, "SfxId.Splash"),
        ("SFX-MG-011", "sfx_mg_book_page_turn.wav", 310, "SfxId.PageTurn"),
        ("SFX-MG-012", "sfx_mg_accordion_chord.wav", 620, "MiniGame.AccordionChord"),
    ]
    for cid, fname, dur, trig in sfx_mg:
        clips.append(make_non_voice_clip(
            cid, "sfx_minigame", "Sfx", f"sfx/minijogos_foley/{fname}",
            "wav_pcm16", "resident_ram", 1, dur, -18.0, trig
        ))

    sfx_plt = [
        ("SFX-PLT-001", "sfx_plt_wing_flap_soft.wav", 180, "Platformer.WingFlap"),
        ("SFX-PLT-002", "sfx_plt_jump_impulse.wav", 210, "Platformer.Jump"),
        ("SFX-PLT-003", "sfx_plt_glide_breeze_loop.wav", 1200, "Platformer.Glide"),
        ("SFX-PLT-004", "sfx_plt_land_sand.wav", 140, "Platformer.LandSand"),
        ("SFX-PLT-005", "sfx_plt_land_wood.wav", 140, "Platformer.LandWood"),
        ("SFX-PLT-006", "sfx_plt_land_stone.wav", 140, "Platformer.LandStone"),
        ("SFX-PLT-007", "sfx_plt_collect_caju.wav", 260, "Platformer.CollectSnack"),
        ("SFX-PLT-008", "sfx_plt_collect_note_coin.wav", 240, "Platformer.CollectCoin"),
        ("SFX-PLT-009", "sfx_plt_checkpoint_bell.wav", 650, "Platformer.Checkpoint"),
        ("SFX-PLT-010", "sfx_plt_villain_spring_boing.wav", 540, "Platformer.VillainMalfunction"),
    ]
    for cid, fname, dur, trig in sfx_plt:
        clips.append(make_non_voice_clip(
            cid, "sfx_platformer", "Sfx", f"sfx/plataforma_movimento/{fname}",
            "wav_pcm16", "resident_ram", 1, dur, -18.0, trig
        ))

    ambiences = [
        ("AMB-ISL-01", "amb_ilha01_ondas_gaivotas.ogg", "Ambience.Praia"),
        ("AMB-ISL-02", "amb_ilha02_floresta_riacho.ogg", "Ambience.Floresta"),
        ("AMB-ISL-03", "amb_ilha03_noite_fogueira_suave.ogg", "Ambience.Arraial"),
        ("AMB-ISL-04", "amb_ilha04_aguas_amazonicas.ogg", "Ambience.Rio"),
        ("AMB-ISL-05", "amb_ilha05_vento_ipes_grilos.ogg", "Ambience.Folclore"),
        ("AMB-ISL-06", "amb_ilha06_engrenagens_vento.ogg", "Ambience.Torre"),
    ]
    for cid, fname, trig in ambiences:
        clips.append(make_non_voice_clip(
            cid, "ambience_loop", "Ambience", f"musica_ambiencia/ambiencias_ilhas/{fname}",
            "ogg_vorbis", "stream_disk", 2, 36000, -28.0, trig
        ))

    clips.append(make_non_voice_clip(
        "MUS-MAP-00", "music_stem", "Music",
        "musica_ambiencia/trilhas_stems/mus_tema_mapa_mundi.ogg",
        "ogg_vorbis", "stream_disk", 2, 72000, -23.0, "Music.WorldMap"
    ))
    island_music = [
        (1, "bossa", "Praia"),
        (2, "marimba", "Floresta"),
        (3, "baiao", "Arraial"),
        (4, "choro", "Rio"),
        (5, "ciranda", "Folclore"),
        (6, "marchinha", "Torre"),
    ]
    for isl_num, style, theme_key in island_music:
        for stem_idx, stem_slug in [(1, "stem1_base"), (2, "stem2_harm"), (3, "stem3_full")]:
            clips.append(make_non_voice_clip(
                f"MUS-ISL-0{isl_num}-S{stem_idx}", "music_stem", "Music",
                f"musica_ambiencia/trilhas_stems/mus_ilha0{isl_num}_{style}_{stem_slug}.ogg",
                "ogg_vorbis", "stream_disk", 2, 72000, -23.0,
                f"Music.{theme_key}.Stem{stem_idx}"
            ))

    return clips


def export_csv_sheets(clips: list[dict]) -> None:
    SHEETS_DIR.mkdir(parents=True, exist_ok=True)
    buckets: dict[str, list[dict]] = {
        "A_personagens_ui_mapas_chefes_album.csv": [
            c for c in clips if c["category"] == "A_CharacterVoice"
        ],
        "B1_B2_nomes_letras_e_33_fonemas_puros_audacity.csv": [
            c for c in clips if c["subcategory"] in ("letter_name", "isolated_phoneme", "phonics_cue")
        ],
        "B3_silabas_simples_e_complexas.csv": [
            c for c in clips if c["subcategory"] in ("simple_syllable", "complex_syllable")
        ],
        "B4_lexico_317_palavras_priorizadas.csv": [
            c for c in clips if c["subcategory"] == "lexicon_word"
        ],
        "B5_frases_150_perguntas_150_adivinhas_20.csv": [
            c for c in clips if c["subcategory"] in ("sentence", "comprehension_question", "riddle")
        ],
        "C_feedbacks_40_variacoes.csv": [
            c for c in clips if c["category"] == "C_FeedbackVariation"
        ],
        "D_sfx_ambiencias_trilhas.csv": [
            c for c in clips if c["category"] == "D_SfxAmbienceMusic"
        ],
    }

    fields = [
        "id", "subcategory", "character", "relativePath", "format",
        "integratedLufs", "isIsolatedPhoneme", "phoneticIpa",
        "transcriptPtBr", "actingDirection", "triggerEvent", "variationGroup",
    ]
    for filename, rows in buckets.items():
        out_path = SHEETS_DIR / filename
        with out_path.open("w", encoding="utf-8-sig", newline="") as f:
            writer = csv.DictWriter(f, fieldnames=fields, extrasaction="ignore")
            writer.writeheader()
            for r in rows:
                writer.writerow(r)


def main() -> None:
    scaffold_asset_directories()
    clips = build_all_clips()

    manifest = {
        "schemaVersion": "1.0.0",
        "baselineTag": "baseline-ativos-gate0-1.0.0",
        "generatedAtUtc": "2026-12-13T18:45:00Z",
        "loudnessStandards": {
            "voiceTargetLufs": -16.0,
            "sfxTargetLufs": -18.0,
            "musicTargetLufs": -23.0,
            "ambienceTargetLufs": -28.0,
            "maxTruePeakDbtp": -1.0,
            "musicDuckingDbOnVoice": -9.0,
        },
        "buses": [
            {"busId": "Voice", "defaultVolume": 1.0, "maxPolyphony": 1},
            {"busId": "Sfx", "defaultVolume": 0.8, "maxPolyphony": 8},
            {"busId": "Music", "defaultVolume": 0.35, "maxPolyphony": 2},
            {"busId": "Ambience", "defaultVolume": 0.25, "maxPolyphony": 2},
        ],
        "characters": [
            {"characterCode": "LALA", "displayName": "Lalá (Arara-Azul)", "vocalProfilePtBr": "Feminina jovem (16-22a), luminosa, articulada e alegre"},
            {"characterCode": "LUCAS", "displayName": "Lucas (Explorador)", "vocalProfilePtBr": "Masculina juvenil (14-18a), simpática e encorajadora"},
            {"characterCode": "BIA", "displayName": "Bia (Contadora)", "vocalProfilePtBr": "Feminina jovem serena, contadora de histórias suave"},
            {"characterCode": "TICO", "displayName": "Tico Tucano", "vocalProfilePtBr": "Masculina leve e musical, anfitrião da Praia das Vogais"},
            {"characterCode": "CAJU", "displayName": "Caju Sapo", "vocalProfilePtBr": "Masculina amigável e elástica, anfitrião da Floresta"},
            {"characterCode": "CAPI", "displayName": "Dona Capivara", "vocalProfilePtBr": "Feminina maternal musical nordestina, anfitriã do Arraial"},
            {"characterCode": "PIPO", "displayName": "Pipoca (Boto)", "vocalProfilePtBr": "Juvenil vibrante e fluida, anfitrião do Rio dos Botos"},
            {"characterCode": "SACI", "displayName": "Saci-Pererê", "vocalProfilePtBr": "Juvenil risonha e poética, contador de adivinhas"},
            {"characterCode": "BOI", "displayName": "Boi Estrela", "vocalProfilePtBr": "Musical festiva de Parintins"},
            {"characterCode": "CHEF", "displayName": "Chefes Cômicos", "vocalProfilePtBr": "Teatral cômico atrapalhado, zero agressividade"},
            {"characterCode": "NARR", "displayName": "Locução Institucional", "vocalProfilePtBr": "Feminina adulta clara e acolhedora para responsáveis/educadores"},
            {"characterCode": "NONE", "displayName": "Instrumental / Foley", "vocalProfilePtBr": "Sem voz humana (SFX, ambiência ou música)"},
        ],
        "clips": clips,
    }

    MANIFEST_PATH.write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )
    export_csv_sheets(clips)
    print(f"GENERATED_MANIFEST: {MANIFEST_PATH} (total_clips={len(clips)})")


if __name__ == "__main__":
    main()

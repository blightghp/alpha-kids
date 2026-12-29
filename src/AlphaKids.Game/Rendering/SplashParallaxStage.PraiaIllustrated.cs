using System.Numerics;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Caminho <b>ilustrado</b> da Ilha 1 (Praia das Vogais): cinco camadas parallax pintadas do atlas <c>splash_ilha1</c>,
/// adereços animados por transformação (veleiros, caranguejo, feixe do farol e pauta de notas) e os efeitos do atlas
/// <c>splash_fx</c> em sprites. Nenhuma forma primitiva é desenhada: arte ausente apenas não aparece. No Modo Conforto os
/// adereços ficam parados. Zero alocações por quadro.
/// </summary>
public sealed partial class SplashParallaxStage
{
    private const string PraiaAtlasContext = "splash_ilha1";
    private const string LalaRigAtlasContext = "lala_rig";

    // Layout na tela virtual 1280×720. A arte-fonte tem o dobro do tamanho lógico e as camadas sobram nas bordas para o parallax.
    private const float PraiaLayerScale = 740f / 730f;
    private const float NotesSheetStartX = 1000f;
    private const float NotesSheetEndX = 1080f;
    private const float NotesSheetY = 160f;

    private static readonly Vector2 SkyTopLeft = new(-73.64f, -10f);
    private static readonly Vector2 PromontoryTopLeft = new(-73.64f, 67.04f);
    private static readonly Vector2 ShoreTopLeft = new(-73.64f, 373.18f);
    private static readonly Vector2 PalmsLeftTopLeft = new(-73.64f, -10f);
    private static readonly Vector2 PalmsRightTopLeft = new(712.99f, -10f);

    // Âncoras: onde cai o pivô de cada adereço com o parallax em zero
    private static readonly Vector2 LampGlowAnchor = new(265f, 121f);
    private static readonly Vector2 BeamApexAnchor = new(271f, 124f);
    private static readonly Vector2 BoatFarAnchor = new(400f, 425f);
    private static readonly Vector2 BoatRightAnchor = new(890f, 420f);
    private static readonly Vector2 BoatMainAnchor = new(1000f, 475f);
    private static readonly Vector2 CrabAnchor = new(950f, 665f);
    private static readonly Color VowelGlowGold = new(255, 214, 110, 255);

    // Tico pintado na camada da direita (parallax em zero): pés na placa, pescoço e área que ele ocupa
    private static readonly PaintedCharacter TicoOnSign = new(
        new Vector2(1143f, 547f), new Vector2(1136f, 464f), new Vector2(1122f, 466f), new Vector2(102f, 108f));

    // Face da placa de seta (inclinada) e a palavra entalhada nela
    private static readonly Vector2 TicoSignFace = new(1132f, 578f);
    private const float TicoSignTiltDeg = 11f;
    private const string TicoSignText = "PRAIA";

    private ToonSprite _praiaSky;
    private ToonSprite _praiaPromontory;
    private ToonSprite _praiaShore;
    private ToonSprite _praiaPalmsLeft;
    private ToonSprite _praiaPalmsRight;
    private ToonSprite _praiaBeam;
    private ToonSprite _praiaBoatFar;
    private ToonSprite _praiaBoatRight;
    private ToonSprite _praiaBoatMain;
    private ToonSprite _praiaCrab;
    private ToonSprite _praiaNotesSheet;
    private ToonSprite _fxLampGlow;
    private ToonSprite _fxNoteEighth;
    private ToonSprite _fxNoteBeamed;

    // Modo Conforto: adereços, feixe e pauta de notas ficam parados
    private float PraiaMotion =>
        _frameProfile.VisualComfortModeActive ? 0f : Math.Clamp(_frameProfile.MotionAmplitude, 0f, 1f);

    // ───────────────────────────── Ligação dos sprites ─────────────────────────────

    // Sem as cinco camadas completas o atlas da praia é ignorado e vale o desenho procedural
    private void BindPraiaSprites()
    {
        _praiaSky = SpriteOrEmpty(_praiaAtlas, "env_isl01_l1_sky_horizon");
        _praiaPromontory = SpriteOrEmpty(_praiaAtlas, "env_isl01_l2_promontory_lighthouse");
        _praiaShore = SpriteOrEmpty(_praiaAtlas, "env_isl01_l3_pier_shore");
        _praiaPalmsLeft = SpriteOrEmpty(_praiaAtlas, "env_isl01_l4_foreground_left");
        _praiaPalmsRight = SpriteOrEmpty(_praiaAtlas, "env_isl01_l4_foreground_right");
        _praiaBeam = SpriteOrEmpty(_praiaAtlas, "env_isl01_lighthouse_beam_cone");
        _praiaBoatFar = SpriteOrEmpty(_praiaAtlas, "env_isl01_sailboat_far");
        _praiaBoatRight = SpriteOrEmpty(_praiaAtlas, "env_isl01_sailboat_right");
        _praiaBoatMain = SpriteOrEmpty(_praiaAtlas, "env_isl01_sailboat_main");
        _praiaCrab = SpriteOrEmpty(_praiaAtlas, "env_isl01_crab_idle");
        _praiaNotesSheet = SpriteOrEmpty(_praiaAtlas, "vfx_floating_notes_beam");
        _fxLampGlow = SpriteOrEmpty(_fxAtlas, "prop_lantern_glow_00");
        _fxNoteEighth = SpriteOrEmpty(_fxAtlas, "vfx_note_eighth_00");
        _fxNoteBeamed = SpriteOrEmpty(_fxAtlas, "vfx_note_beamed_00");

        if (_praiaSky.IsEmpty || _praiaPromontory.IsEmpty || _praiaShore.IsEmpty || _praiaPalmsLeft.IsEmpty || _praiaPalmsRight.IsEmpty)
            _praiaAtlas = null;
    }

    private static ToonSprite SpriteOrEmpty(ToonAtlas? atlas, string id) =>
        atlas is not null && atlas.TryGetRegion(id, out var region) ? atlas.Sprite(region) : default;

    // ───────────────────────────── Z 10..220 — céu, promontório e orla ─────────────────────────────

    private Vector2 ParallaxOffset(float factor) => new(_parallaxBaseX * factor, _parallaxBaseY * factor);

    private void DrawPraiaSky() =>
        _praiaSky.Draw(SkyTopLeft + ParallaxOffset(SplashWallpaperCatalog.Layer1SkyFactor), PraiaLayerScale, 0f, Color.White);

    private void DrawPraiaPromontory() =>
        _praiaPromontory.Draw(PromontoryTopLeft + ParallaxOffset(SplashWallpaperCatalog.Layer2MidBgFactor), PraiaLayerScale, 0f, Color.White);

    private void DrawPraiaShore()
    {
        _praiaShore.Draw(ShoreTopLeft + ParallaxOffset(SplashWallpaperCatalog.Layer3MidgroundFactor), PraiaLayerScale, 0f, Color.White);

        // Veleiros no plano do farol (0,25×), por cima do píer: do mais distante ao mais próximo
        var shift = ParallaxOffset(SplashWallpaperCatalog.Layer2MidBgFactor);
        var motion = PraiaMotion;
        DrawSailboat(_praiaBoatFar, BoatFarAnchor + shift, 0f, motion);
        DrawSailboat(_praiaBoatRight, BoatRightAnchor + shift, 2.1f, motion);
        DrawSailboat(_praiaBoatMain, BoatMainAnchor + shift, 4.2f, motion);
    }

    // Sobe e desce ±2,5 px e balança ±1,5° a 0,35 Hz, cada barco na sua fase
    private void DrawSailboat(ToonSprite boat, Vector2 anchor, float phase, float motion)
    {
        var wave = (_frameTime * MathF.Tau * 0.35f) + phase;
        var position = anchor + new Vector2(0f, MathF.Sin(wave) * 2.5f * motion);
        boat.Draw(position, 1f, MathF.Cos(wave) * 1.5f * motion, Color.White);
    }

    // ───────────────────────────── Z 640 — coqueiros, caranguejo, FX e anfitriã ─────────────────────────────

    private void DrawPraiaForeground()
    {
        var shift = ParallaxOffset(SplashWallpaperCatalog.Layer4ForegroundFactor);
        _praiaPalmsLeft.Draw(PalmsLeftTopLeft + shift, PraiaLayerScale, 0f, Color.White);
        DrawPraiaRightPalmsWithTico(shift);
        DrawPraiaCrab(shift);
        DrawPraiaFlowFx();
        ForegroundOverlay?.Invoke();
    }

    // O Tico respira e olha em volta sem sair da placa, que leva o nome da praia
    private void DrawPraiaRightPalmsWithTico(Vector2 shift)
    {
        var motion = PraiaMotion;
        var tico = new PaintedCharacter(
            TicoOnSign.Feet + shift, TicoOnSign.Neck + shift, TicoOnSign.Center + shift, TicoOnSign.Radius);
        var breathe = 0.018f * MathF.Sin(_frameTime * MathF.Tau * 0.4f) * motion;
        var look = (MathF.Sin(_frameTime * MathF.Tau * 0.19f) + (0.4f * MathF.Sin((_frameTime * MathF.Tau * 0.09f) + 1f)))
            * (3f * MathF.PI / 180f) * motion;

        PaintedWarp.Draw(_praiaPalmsRight, PalmsRightTopLeft + shift, PraiaLayerScale, tico, breathe, look);
        Text.DrawCarved(TicoSignText, TicoSignFace + shift, 30f, TicoSignTiltDeg);
    }

    private void DrawPraiaCrab(Vector2 shift)
    {
        var motion = PraiaMotion;
        var breathe = 1f + (0.02f * (1f + MathF.Sin(_frameTime * MathF.PI)) * motion); // 1,00..1,04 a 0,5 Hz

        // Passinho lateral de ±8 px a cada ~6 s: anda em 0,7 s e descansa do outro lado
        var cycle = _frameTime / 6f;
        var turn = MathF.Floor(cycle);
        var walk = Math.Clamp((cycle - turn) * 6f / 0.7f, 0f, 1f);
        walk = walk * walk * (3f - (2f * walk));
        var direction = ((int)turn & 1) == 0 ? 1f : -1f;
        var step = 8f * direction * ((2f * walk) - 1f) * motion;

        _praiaCrab.Draw(CrabAnchor + shift + new Vector2(step, 0f), breathe, 0f, Color.White);
    }

    // Brisa, notas e vogais guiadas pelo FlowField2D, só com sprites do splash_fx
    private void DrawPraiaFlowFx()
    {
        var motion = PraiaMotion;
        var sparkle = _sparklePlayer.RegionIndex >= 0 ? _sparklePlayer.CurrentSprite : default;
        for (var i = 0; i < _activeBreezeCount; i++)
        {
            var twinkle = 0.45f + (0.55f * MathF.Sin((_frameTime * 3.2f) + _breezePhase[i]));
            var scale = 0.22f + (_breezeSize[i] * 0.07f) + (0.12f * twinkle);
            sparkle.Draw(new Vector2(_breezeX[i], _breezeY[i]), scale, 0f, Color.White.WithAlpha(0.78f * twinkle));
        }

        // Halo das vogais primeiro: cor dourada (aparece sobre o céu claro) e um brilho aditivo por cima
        for (var i = 0; i < MaxFloatingNotes; i++)
        {
            if (_noteKind[i] == 2)
                _fxLampGlow.Draw(NoteDrawPosition(i, motion), 0.9f, 0f, VowelGlowGold);
        }

        BeginAdditive();
        for (var i = 0; i < MaxFloatingNotes; i++)
        {
            if (_noteKind[i] == 2)
                _fxLampGlow.Draw(NoteDrawPosition(i, motion), 0.7f, 0f, Color.White.WithAlpha(0.8f));
        }

        EndAdditive();

        var glyphs = _spec.FloatingGlyphs;
        for (var i = 0; i < MaxFloatingNotes; i++)
        {
            var position = NoteDrawPosition(i, motion);
            if (_noteKind[i] == 2)
            {
                if (glyphs.Count > 0)
                    DrawPraiaGlyph(glyphs[_noteGlyphIdx[i] % glyphs.Count], position);

                continue;
            }

            var tilt = MathF.Sin((_frameTime * 1.7f) + _notePhase[i]) * 7f * motion;
            var note = _noteKind[i] == 0 ? _fxNoteEighth : _fxNoteBeamed;
            note.Draw(position, 0.95f, tilt, Color.White.WithAlpha(0.94f));
        }
    }

    private Vector2 NoteDrawPosition(int index, float motion) =>
        new(_noteX[index], _noteY[index] + (MathF.Sin((_frameTime * 2.3f) + _notePhase[index]) * 4f * motion));

    private static void DrawPraiaGlyph(string glyph, Vector2 center)
    {
        if (!Raylib.IsWindowReady())
            return;

        var size = glyph.Length > 1 ? 17f : 23f;

        // Contorno creme para o glifo continuar legível sobre o céu e as folhas pintadas
        Text.DrawCentered(glyph, center + new Vector2(-1.6f, 0f), size, ToonPalette.ReadBackground, bold: true);
        Text.DrawCentered(glyph, center + new Vector2(1.6f, 0f), size, ToonPalette.ReadBackground, bold: true);
        Text.DrawCentered(glyph, center + new Vector2(0f, -1.6f), size, ToonPalette.ReadBackground, bold: true);
        Text.DrawCentered(glyph, center + new Vector2(0f, 1.6f), size, ToonPalette.ReadBackground, bold: true);
        Text.DrawCentered(glyph, center, size, ToonPalette.Ink, bold: true);
    }

    // ───────────────────────────── Z 710 — luz do farol e pauta de notas ─────────────────────────────

    private void DrawPraiaLightAndNotes()
    {
        var motion = PraiaMotion;
        var lighthouse = ParallaxOffset(SplashWallpaperCatalog.Layer2MidBgFactor);
        var wave = _frameTime * MathF.Tau * 0.3f;
        var pulse = MathF.Sin(wave) * motion;

        // Feixe aditivo (alpha 0,55..0,85 a 0,3 Hz, varredura de ±2°) e halo da lanterna; no Modo Conforto ficam parados
        var beamAlpha = motion > 0f ? 0.70f + (0.15f * pulse) : 0.60f;
        BeginAdditive();
        _fxLampGlow.Draw(LampGlowAnchor + lighthouse, 1.1f + (0.1f * pulse), 0f, Color.White.WithAlpha(0.55f));
        _praiaBeam.Draw(BeamApexAnchor + lighthouse, 1f, MathF.Cos(wave) * 2f * motion, Color.White.WithAlpha(beamAlpha));
        EndAdditive();

        // Pauta de notas no céu à direita (espaço de tela, alpha normal): deriva e esvanece num ciclo de 8 s
        var u = motion > 0f ? (_frameTime / 8f) % 1f : 0.5f;
        var fade = Math.Clamp(MathF.Min(u, 1f - u) * 6f, 0f, 1f);
        var sheetPosition = new Vector2(NotesSheetStartX + ((NotesSheetEndX - NotesSheetStartX) * u), NotesSheetY);
        _praiaNotesSheet.Draw(sheetPosition, 1f, 0f, Color.White.WithAlpha(0.92f * fade));
    }

    // Mistura aditiva só com janela: sem contexto gráfico a chamada crua do Raylib não é segura
    private static void BeginAdditive()
    {
        if (Raylib.IsWindowReady())
            Raylib.BeginBlendMode(BlendMode.Additive);
    }

    private static void EndAdditive()
    {
        if (Raylib.IsWindowReady())
            Raylib.EndBlendMode();
    }
}

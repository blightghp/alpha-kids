using System.Numerics;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Art;
using AlphaKids.Game.Core;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Desenho das camadas 2 (Meio-Fundo), 3 (Plano Médio) e 4 (Primeiro Plano) para os 6 wallpapers animados
/// (<c>PR-PAISAGEM-1…6</c>), com atenção especial à composição fiel da Ilha 1 (Praia das Vogais):
/// Farol das Vogais, veleiros, ondas em loop, píer de madeira com cordas, bote, caranguejo, coqueiros ao vento
/// e Tico Tucano pousado na placa de madeira (Micro-Fase B.1).
/// </summary>
public sealed partial class SplashParallaxStage
{
    private void DrawLayer2MidBackground()
    {
        if (!Raylib.IsWindowReady())
            return;

        var dx = _parallaxBaseX * SplashWallpaperCatalog.Layer2MidBgFactor;
        var dy = _parallaxBaseY * SplashWallpaperCatalog.Layer2MidBgFactor;
        var pal = _spec.Palette;

        switch (_spec.Id)
        {
            case SplashWallpaperId.Ilha1Praia:
                DrawIlha1MidBackground(dx, dy);
                break;
            case SplashWallpaperId.Ilha2Floresta:
                DrawIlha2MidBackground(dx, dy, pal);
                break;
            case SplashWallpaperId.Ilha3Arraial:
                DrawIlha3MidBackground(dx, dy, pal);
                break;
            case SplashWallpaperId.Ilha4Rio:
                DrawIlha4MidBackground(dx, dy, pal);
                break;
            case SplashWallpaperId.Ilha5Folclore:
                DrawIlha5MidBackground(dx, dy, pal);
                break;
            default:
                DrawIlha6MidBackground(dx, dy, pal);
                break;
        }
    }

    private void DrawLayer3Midground()
    {
        if (!Raylib.IsWindowReady())
            return;

        var dx = _parallaxBaseX * SplashWallpaperCatalog.Layer3MidgroundFactor;
        var dy = _parallaxBaseY * SplashWallpaperCatalog.Layer3MidgroundFactor;
        var pal = _spec.Palette;

        switch (_spec.Id)
        {
            case SplashWallpaperId.Ilha1Praia:
                DrawIlha1Midground(dx, dy, pal);
                break;
            case SplashWallpaperId.Ilha2Floresta:
                DrawIlha2Midground(dx, dy, pal);
                break;
            case SplashWallpaperId.Ilha3Arraial:
                DrawIlha3Midground(dx, dy, pal);
                break;
            case SplashWallpaperId.Ilha4Rio:
                DrawIlha4Midground(dx, dy, pal);
                break;
            case SplashWallpaperId.Ilha5Folclore:
                DrawIlha5Midground(dx, dy, pal);
                break;
            default:
                DrawIlha6Midground(dx, dy, pal);
                break;
        }
    }

    private void DrawLayer4ForegroundAndFx()
    {
        if (!Raylib.IsWindowReady())
            return;

        var dx = _parallaxBaseX * SplashWallpaperCatalog.Layer4ForegroundFactor;
        var dy = _parallaxBaseY * SplashWallpaperCatalog.Layer4ForegroundFactor;

        switch (_spec.Id)
        {
            case SplashWallpaperId.Ilha1Praia:
                DrawIlha1Foreground(dx, dy);
                break;
            case SplashWallpaperId.Ilha2Floresta:
                DrawIlha2Foreground(dx, dy);
                break;
            case SplashWallpaperId.Ilha3Arraial:
                DrawIlha3Foreground(dx, dy);
                break;
            case SplashWallpaperId.Ilha4Rio:
                DrawIlha4Foreground(dx, dy);
                break;
            case SplashWallpaperId.Ilha5Folclore:
                DrawIlha5Foreground(dx, dy);
                break;
            default:
                DrawIlha6Foreground(dx, dy);
                break;
        }

        if (_frameServices is not null)
            DrawFlowFieldNotesAndBreeze(_frameServices, _frameProfile, _frameTime);
    }

    // ═══════════════════════ ILHA 1: PRAIA DAS VOGAIS (PR-PAISAGEM-1) ═══════════════════════

    private void DrawIlha1MidBackground(float dx, float dy)
    {
        var ink = ToonPalette.Ink;
        var pal = _spec.Palette;

        // Mar distante (faixa horizontal logo abaixo do sol)
        _shaders.DrawLoopingWater(
            new Rectangle(-30f, 345f + dy, VirtualScreen.Width + 60f, 235f),
            sunNormalizedX: (_spec.SunOrMoonX + dx) / VirtualScreen.Width,
            Theme.Hex(pal.WaterDeep),
            Theme.Hex(pal.WaterShallow),
            Theme.Hex(pal.WaterFoam),
            Theme.Hex(pal.SunOrMoon),
            _frameTime,
            _frameProfile);

        // Promontório rochoso esquerdo sustentando o Farol das Vogais
        var cliffBase = new Vector2(180f + dx, 378f + dy);
        VectorArt.Tri(cliffBase + new Vector2(-210f, 20f), cliffBase + new Vector2(-30f, -88f), cliffBase + new Vector2(125f, 18f), Theme.Hex(0x8E7A68));
        VectorArt.Tri(cliffBase + new Vector2(-45f, 14f), cliffBase + new Vector2(120f, -74f), cliffBase + new Vector2(226f, 14f), Theme.Hex(0xA48C72));
        VectorArt.Tri(cliffBase + new Vector2(85f, 14f), cliffBase + new Vector2(150f, -76f), cliffBase + new Vector2(215f, 14f), Theme.Hex(0x7B6859));
        // Relva verde-oliva no topo do promontório
        Raylib.DrawEllipseV(cliffBase + new Vector2(70f, -66f), 148f, 30f, Theme.Hex(0x7FA854));
        Raylib.DrawEllipseV(cliffBase + new Vector2(142f, -68f), 78f, 22f, Theme.Hex(0x95BC62));
        Raylib.DrawLineEx(cliffBase + new Vector2(-30f, -88f), cliffBase + new Vector2(226f, 14f), 2.2f, ink.WithAlpha(0.55f));

        // Rochedos menores saindo da água junto ao cabo
        Raylib.DrawEllipseV(new Vector2(432f + dx, 368f + dy), 24f, 16f, Theme.Hex(0x8C796A));
        Raylib.DrawEllipseV(new Vector2(476f + dx, 374f + dy), 16f, 11f, Theme.Hex(0x9C8877));

        // Casinha do faroleiro (branca + telhado terracota)
        var cottage = new Rectangle(252f + dx, 276f + dy, 46f, 30f);
        ToonShapes.InkRoundedRect(cottage, 0.08f, Theme.Hex(0xF8EED8), 2.2f);
        VectorArt.Tri(new Vector2(cottage.X - 6f, cottage.Y + 2f), new Vector2(cottage.X + 23f, cottage.Y - 18f), new Vector2(cottage.X + 52f, cottage.Y + 2f), Theme.Hex(0xC95238));
        Raylib.DrawLineEx(new Vector2(cottage.X - 6f, cottage.Y + 2f), new Vector2(cottage.X + 23f, cottage.Y - 18f), 2.2f, ink);
        Raylib.DrawLineEx(new Vector2(cottage.X + 23f, cottage.Y - 18f), new Vector2(cottage.X + 52f, cottage.Y + 2f), 2.2f, ink);
        Raylib.DrawRectangle((int)(cottage.X + 10f), (int)(cottage.Y + 10f), 8, 10, ink);
        Raylib.DrawRectangle((int)(cottage.X + 26f), (int)(cottage.Y + 10f), 8, 10, ink);

        // Farol das Vogais (listrado branco/vermelho-terracota com lanterna quente no socket LightOrigin)
        var fx = _spec.LightOriginX + dx;
        var fy = _spec.LightOriginY + dy;
        DrawToonLighthouse(new Vector2(fx, fy));

        // 3 Veleiros/jangadas balançando suavemente no horizonte (PR-PAISAGEM-1)
        var sway = Math.Max(0.25f, _frameProfile.MotionAmplitude);
        DrawToonSailboat(new Vector2(582f + dx, 386f + dy), 0.56f, MathF.Sin((_frameTime * 1.6f)) * 2.0f * sway);
        DrawToonSailboat(new Vector2(692f + dx, 362f + dy), 0.34f, MathF.Sin((_frameTime * 1.9f) + 1.4f) * 1.5f * sway);
        DrawToonSailboat(new Vector2(786f + dx, 424f + dy), 0.92f, MathF.Sin((_frameTime * 1.4f) + 2.3f) * 2.2f * sway);
        DrawToonSailboat(new Vector2(936f + dx, 392f + dy), 0.62f, MathF.Sin((_frameTime * 1.7f) + 0.8f) * 1.8f * sway);
    }

    private void DrawToonLighthouse(Vector2 lampCenter)
    {
        var ink = ToonPalette.Ink;
        var cream = Theme.Hex(0xF8EED8);
        var red = Theme.Hex(0xC95238);

        // Torre cônica em 5 faixas alternadas creme / terracota
        for (var band = 0; band < 5; band++)
        {
            var y0 = lampCenter.Y + 24f + (band * 24f);
            var y1 = y0 + 24f;
            var w0 = 15f + (band * 2.6f);
            var w1 = 15f + ((band + 1) * 2.6f);
            var col = band % 2 == 0 ? red : cream;
            VectorArt.Quad(
                new Vector2(lampCenter.X - w0, y0),
                new Vector2(lampCenter.X + w0, y0),
                new Vector2(lampCenter.X + w1, y1),
                new Vector2(lampCenter.X - w1, y1),
                col);
        }

        // Contorno externo quente da torre
        Raylib.DrawLineEx(new Vector2(lampCenter.X - 15f, lampCenter.Y + 24f), new Vector2(lampCenter.X - 28f, lampCenter.Y + 144f), 2.6f, ink);
        Raylib.DrawLineEx(new Vector2(lampCenter.X + 15f, lampCenter.Y + 24f), new Vector2(lampCenter.X + 28f, lampCenter.Y + 144f), 2.6f, ink);

        // Varanda superior
        ToonShapes.InkRoundedRect(new Rectangle(lampCenter.X - 22f, lampCenter.Y + 14f, 44f, 11f), 0.35f, Theme.Hex(0x8D5A36), 2.2f);

        // Sala de vidro da lanterna (acesa em ouro quente)
        var pulse = 0.85f + (0.15f * MathF.Sin(_frameTime * 2.6f));
        ToonShapes.InkRoundedRect(new Rectangle(lampCenter.X - 13f, lampCenter.Y - 12f, 26f, 26f), 0.15f, Theme.Hex(0xFFF3B0).WithAlpha(pulse), 2.2f);
        Raylib.DrawCircleV(lampCenter, 8f, Color.White.WithAlpha(0.92f));

        // Cúpula vermelha e para-raios
        VectorArt.Tri(
            new Vector2(lampCenter.X - 16f, lampCenter.Y - 12f),
            new Vector2(lampCenter.X, lampCenter.Y - 30f),
            new Vector2(lampCenter.X + 16f, lampCenter.Y - 12f),
            red);
        Raylib.DrawLineEx(new Vector2(lampCenter.X - 16f, lampCenter.Y - 12f), new Vector2(lampCenter.X, lampCenter.Y - 30f), 2.2f, ink);
        Raylib.DrawLineEx(new Vector2(lampCenter.X, lampCenter.Y - 30f), new Vector2(lampCenter.X + 16f, lampCenter.Y - 12f), 2.2f, ink);
        Raylib.DrawLineEx(new Vector2(lampCenter.X, lampCenter.Y - 30f), new Vector2(lampCenter.X, lampCenter.Y - 38f), 2.2f, ink);
    }

    private static void DrawToonSailboat(Vector2 waterBase, float scale, float tiltDeg)
    {
        var ink = ToonPalette.Ink;
        var tilt = tiltDeg * (MathF.PI / 180f);
        var up = new Vector2(MathF.Sin(tilt), -MathF.Cos(tilt));
        var right = new Vector2(MathF.Cos(tilt), MathF.Sin(tilt));

        // Sombra suave na água
        Raylib.DrawEllipseV(waterBase + new Vector2(0f, 6f * scale), 42f * scale, 7f * scale, Theme.Hex(0x285B6B).WithAlpha(0.35f));

        // Vela triangular creme-dourada principal + bujarrona
        var mastBase = waterBase + (up * (10f * scale));
        var mastTop = mastBase + (up * (82f * scale));
        var sailFront = mastBase + (right * (36f * scale)) + (up * (12f * scale));
        var sailBack = mastBase - (right * (22f * scale)) + (up * (6f * scale));

        VectorArt.Tri(mastTop, sailFront, mastBase + (up * (8f * scale)), Theme.Hex(0xFAF0D4));
        VectorArt.Tri(mastTop - (up * (8f * scale)), mastBase + (up * (6f * scale)), sailBack, Theme.Hex(0xEDD8AA));
        Raylib.DrawLineEx(mastBase, mastTop, 2.6f * scale, ink);
        Raylib.DrawLineEx(mastTop, sailFront, 1.8f * scale, ink);
        Raylib.DrawLineEx(sailFront, mastBase + (up * (8f * scale)), 1.8f * scale, ink);

        // Casco de madeira curvado com listra vermelha
        VectorArt.Quad(
            waterBase - (right * (38f * scale)) + (up * (12f * scale)),
            waterBase + (right * (42f * scale)) + (up * (14f * scale)),
            waterBase + (right * (30f * scale)),
            waterBase - (right * (28f * scale)),
            Theme.Hex(0x9C6238));
        Raylib.DrawLineEx(waterBase - (right * (38f * scale)) + (up * (12f * scale)), waterBase + (right * (42f * scale)) + (up * (14f * scale)), 2.2f * scale, ink);
    }

    private void DrawIlha1Midground(float dx, float dy, SplashWallpaperPalette pal)
    {
        var ink = ToonPalette.Ink;
        var sand = Theme.Hex(pal.LandPrimary);
        var wetSand = Theme.Hex(0xD8B478);

        // Faixa de praia arenosa curva acompanhando a baía (esquerda -> centro -> direita)
        Raylib.DrawEllipseV(new Vector2(210f + dx, 632f + dy), 390f, 118f, wetSand);
        Raylib.DrawEllipseV(new Vector2(820f + dx, 650f + dy), 580f, 126f, wetSand);
        Raylib.DrawRectangle(0, (int)(575f + dy), VirtualScreen.Width, 165, sand);
        Raylib.DrawEllipseV(new Vector2(640f + dx, 588f + dy), 710f, 44f, sand);

        // Espuma costeira orgânica contínua em loop (faixa ondulada sem "colar de bolinhas")
        var foamShift = MathF.Sin(_frameTime * 1.9f * Math.Max(0.3f, _frameProfile.MotionAmplitude)) * 4.5f;
        var foamCol = Theme.Hex(pal.WaterFoam);
        var shallowWash = Theme.Hex(pal.WaterShallow).WithAlpha(0.42f);
        const int surfSegments = 28;
        for (var i = 0; i < surfSegments; i++)
        {
            var x0 = -30f + (i * ((VirtualScreen.Width + 60f) / surfSegments)) + dx;
            var x1 = -30f + ((i + 1) * ((VirtualScreen.Width + 60f) / surfSegments)) + dx;
            var wave0 = 556f + dy + (MathF.Sin((i * 0.55f) + (_frameTime * 1.7f)) * 7f) + (MathF.Cos((i * 1.1f) - (_frameTime * 1.1f)) * 3f) + foamShift;
            var wave1 = 556f + dy + (MathF.Sin(((i + 1) * 0.55f) + (_frameTime * 1.7f)) * 7f) + (MathF.Cos(((i + 1) * 1.1f) - (_frameTime * 1.1f)) * 3f) + foamShift;

            // Faixa rasa translúcida logo atrás da crista
            VectorArt.Quad(
                new Vector2(x0, wave0 - 15f),
                new Vector2(x1, wave1 - 15f),
                new Vector2(x1, wave1 + 4f),
                new Vector2(x0, wave0 + 4f),
                shallowWash);

            // Crista contínua de espuma creme-branca sobre a areia molhada
            VectorArt.Quad(
                new Vector2(x0, wave0 - 4f),
                new Vector2(x1, wave1 - 4f),
                new Vector2(x1, wave1 + 9f),
                new Vector2(x0, wave0 + 9f),
                foamCol.WithAlpha(0.92f));
            Raylib.DrawLineEx(new Vector2(x0, wave0 + 9f), new Vector2(x1, wave1 + 9f), 1.6f, ink.WithAlpha(0.22f));
        }

        // Píer de madeira contínuo em perspectiva saindo do canto inferior esquerdo até a baía (PR-PAISAGEM-1)
        DrawWoodenBeachPier(dx, dy);

        // Bote de madeira na areia direita + remo encostado
        DrawBeachedRowboat(new Vector2(812f + dx, 588f + dy));

        // Conchas costeiras (do atlas empacotado splash_fx!) + Caranguejo simpático fora da faixa da legenda inferior
        DrawSeashellProp(new Vector2(448f + dx, 608f + dy), 1.05f, -8f);
        DrawSeashellProp(new Vector2(978f + dx, 648f + dy), 0.90f, 14f);
        DrawCoastalCrab(new Vector2(914f + dx, 620f + dy));

        // Linha sutil de contorno na borda da praia
        Raylib.DrawLineEx(new Vector2(0f, 578f + dy), new Vector2(180f + dx, 560f + dy), 1.8f, ink.WithAlpha(0.28f));
    }

    private void DrawWoodenBeachPier(float dx, float dy)
    {
        var ink = ToonPalette.Ink;
        var plankLight = Theme.Hex(0xC99056);
        var plankMid = Theme.Hex(0xB67D46);
        var plankDark = Theme.Hex(0x9A6436);
        var postCol = Theme.Hex(0x7D4F2B);

        // Quatro cantos do tablado contínuo em perspectiva (sem degraus quebrados — fiel à PR-PAISAGEM-1!)
        var nearLeft = new Vector2(-42f + dx, 622f + dy);
        var nearRight = new Vector2(182f + dx, 718f + dy);
        var farLeft = new Vector2(494f + dx, 462f + dy);
        var farRight = new Vector2(560f + dx, 480f + dy);

        // Sombra suave projetada pelo píer na água e na areia
        VectorArt.Quad(
            nearLeft + new Vector2(10f, 30f),
            nearRight + new Vector2(12f, 24f),
            farRight + new Vector2(4f, 24f),
            farLeft + new Vector2(4f, 24f),
            ink.WithAlpha(0.18f));

        // Estacas de sustentação sob o tablado (zero alocação)
        ReadOnlySpan<Vector2> pilings =
        [
            new(548f + dx, 476f + dy),
            new(472f + dx, 496f + dy),
            new(384f + dx, 528f + dy),
            new(284f + dx, 574f + dy),
        ];
        for (var i = 0; i < pilings.Length; i++)
        {
            var p = pilings[i];
            Raylib.DrawEllipseV(p + new Vector2(0f, 40f), 14f, 4f, Theme.Hex(0x285B6B).WithAlpha(0.42f));
            ToonShapes.InkRoundedRect(new Rectangle(p.X - 6f, p.Y, 12f, 44f), 0.25f, postCol, 2f);
        }

        // Espessura lateral (viga longitudinal direita visível em perspectiva)
        VectorArt.Quad(
            nearRight,
            farRight,
            farRight + new Vector2(0f, 12f),
            nearRight + new Vector2(0f, 22f),
            plankDark);
        Raylib.DrawLineEx(nearRight + new Vector2(0f, 22f), farRight + new Vector2(0f, 12f), 2.2f, ink);

        // 16 tábuas contínuas perfeitamente encaixadas ao longo do trapézio em perspectiva
        const int plankCount = 16;
        for (var i = plankCount - 1; i >= 0; i--)
        {
            var t0 = i / (float)plankCount;
            var t1 = (i + 1) / (float)plankCount;
            // Curva de perspectiva suave (tábuas mais largas perto, mais estreitas ao fundo)
            var p0 = MathF.Pow(t0, 0.86f);
            var p1 = MathF.Pow(t1, 0.86f);

            var l0 = Vector2.Lerp(nearLeft, farLeft, p0);
            var r0 = Vector2.Lerp(nearRight, farRight, p0);
            var l1 = Vector2.Lerp(nearLeft, farLeft, p1);
            var r1 = Vector2.Lerp(nearRight, farRight, p1);

            var col = (i % 3) switch
            {
                0 => plankLight,
                1 => plankMid,
                _ => plankLight.Darken(0.06f),
            };
            VectorArt.Quad(l0, r0, r1, l1, col);
            Raylib.DrawLineEx(l0, r0, 1.8f, ink.WithAlpha(0.68f));
        }

        // Bordas contínuas de tinta quente nas duas laterais e ponta do píer
        Raylib.DrawLineEx(nearLeft, farLeft, 2.8f, ink);
        Raylib.DrawLineEx(nearRight, farRight, 2.8f, ink);
        Raylib.DrawLineEx(farLeft, farRight, 2.6f, ink);

        // Postes laterais com cordas penduradas seguindo exatamente a borda esquerda do píer (zero alocação)
        ReadOnlySpan<Vector2> ropePosts =
        [
            new(26f + dx, 548f + dy),
            new(134f + dx, 514f + dy),
            new(240f + dx, 482f + dy),
            new(340f + dx, 456f + dy),
        ];
        for (var i = 0; i < ropePosts.Length - 1; i++)
        {
            var a = ropePosts[i] + new Vector2(0f, 12f);
            var b = ropePosts[i + 1] + new Vector2(0f, 12f);
            var sag = ((a + b) * 0.5f) + new Vector2(0f, 16f);
            VectorArt.BezierCurve(a, sag, b, 5.2f, ink, 8);
            VectorArt.BezierCurve(a, sag, b, 3.0f, Theme.Hex(0xE0C08A), 8);
        }

        for (var i = 0; i < ropePosts.Length; i++)
        {
            var rp = ropePosts[i];
            ToonShapes.InkRoundedRect(new Rectangle(rp.X - 7f, rp.Y, 14f, 52f), 0.3f, postCol, 2.2f);
        }
    }

    private static void DrawBeachedRowboat(Vector2 center)
    {
        var ink = ToonPalette.Ink;
        ToonShapes.DropShadow(center + new Vector2(4f, 22f), 64f, 12f, 0.28f);

        // Interior escuro do bote
        Raylib.DrawEllipseV(center + new Vector2(0f, -2f), 60f, 16f, Theme.Hex(0x6B4326));
        // Casco externo de madeira
        VectorArt.Quad(
            center + new Vector2(-62f, -4f),
            center + new Vector2(62f, 4f),
            center + new Vector2(44f, 24f),
            center + new Vector2(-46f, 18f),
            Theme.Hex(0xAD7342));
        Raylib.DrawLineEx(center + new Vector2(-62f, -4f), center + new Vector2(62f, 4f), 2.5f, ink);
        Raylib.DrawLineEx(center + new Vector2(-46f, 18f), center + new Vector2(44f, 24f), 2.4f, ink);
        // Remo encostado na lateral
        Raylib.DrawLineEx(center + new Vector2(-70f, 20f), center + new Vector2(-12f, -10f), 4.6f, ink);
        Raylib.DrawLineEx(center + new Vector2(-70f, 20f), center + new Vector2(-12f, -10f), 2.6f, Theme.Hex(0xD8A76C));
    }

    private void DrawSeashellProp(Vector2 pos, float scale, float rotDeg)
    {
        if (_frameServices is not null && _atlasLoaded)
        {
            var sp = _frameServices.ToonAtlases.Sprite(SplashWallpaperCatalog.SplashFxAtlasContext, "prop_seashell_00");
            sp.Draw(pos, new Vector2(scale, scale), rotDeg, Color.White);
            return;
        }

        Raylib.DrawEllipseV(pos, 16f * scale, 12f * scale, ToonPalette.Ink);
        Raylib.DrawEllipseV(pos, 14f * scale, 10f * scale, Theme.Hex(0xFAEBD2));
    }

    private void DrawCoastalCrab(Vector2 pos)
    {
        var ink = ToonPalette.Ink;
        var bob = MathF.Sin(_frameTime * 3.1f * Math.Max(0.3f, _frameProfile.MotionAmplitude)) * 2f;
        var p = pos + new Vector2(0f, bob);

        ToonShapes.DropShadow(pos + new Vector2(0f, 12f), 22f, 5f, 0.25f);
        // Perninhas
        for (var side = -1; side <= 1; side += 2)
        {
            for (var l = 0; l < 3; l++)
            {
                var start = p + new Vector2(side * 12f, 2f + (l * 2f));
                var end = p + new Vector2(side * (24f + (l * 2f)), 8f + (l * 3f));
                Raylib.DrawLineEx(start, end, 2.6f, ink);
            }
        }

        // Pinças levantadas
        Raylib.DrawCircleV(p + new Vector2(-18f, -12f), 7f, ink);
        Raylib.DrawCircleV(p + new Vector2(-18f, -12f), 5f, Theme.Hex(0xDE593E));
        Raylib.DrawCircleV(p + new Vector2(18f, -12f), 7f, ink);
        Raylib.DrawCircleV(p + new Vector2(18f, -12f), 5f, Theme.Hex(0xDE593E));

        // Casco coral
        Raylib.DrawEllipseV(p, 19f, 12f, ink);
        Raylib.DrawEllipseV(p, 16.5f, 9.8f, Theme.Hex(0xE86446));

        // Olhinhos simpáticos
        Raylib.DrawCircleV(p + new Vector2(-6f, -10f), 4f, Color.White);
        Raylib.DrawCircleV(p + new Vector2(6f, -10f), 4f, Color.White);
        Raylib.DrawCircleV(p + new Vector2(-6f, -10f), 1.8f, ink);
        Raylib.DrawCircleV(p + new Vector2(6f, -10f), 1.8f, ink);
    }

    private void DrawIlha1Foreground(float dx, float dy)
    {
        var amp = Math.Clamp(_frameProfile.MotionAmplitude, 0f, 1f);

        // Coqueiros altos enquadrando esquerda e direita com palmas balançando ao vento (PR-PAISAGEM-1)
        DrawSwayingPalmTree(new Vector2(38f + dx, 540f + dy), new Vector2(118f + dx, 142f + dy), scale: 1.08f, phase: 0.2f, amp);
        DrawSwayingPalmTree(new Vector2(124f + dx, 505f + dy), new Vector2(198f + dx, 255f + dy), scale: 0.72f, phase: 1.3f, amp);
        DrawSwayingPalmTree(new Vector2(1235f + dx, 590f + dy), new Vector2(1118f + dx, 128f + dy), scale: 1.18f, phase: 2.1f, amp);
        DrawSwayingPalmTree(new Vector2(1265f + dx, 515f + dy), new Vector2(1216f + dx, 265f + dy), scale: 0.74f, phase: 3.0f, amp);

        // Folhagem e flores tropicais nos cantos inferiores
        DrawCornerFoliage(new Vector2(72f + dx, 695f + dy), flipX: false);
        DrawCornerFoliage(new Vector2(1215f + dx, 695f + dy), flipX: true);

        // Placa de madeira apontando à direita + Tico Tucano pousado (chapéu de palha + lenço creme — PR-PAISAGEM-1!)
        var signPos = new Vector2(1070f + dx, 588f + dy);
        DrawWoodenArrowSignpost(signPos, "PRAIA");

        // Com o rig local, o Tico texturizado (com o galho dele) ocupa a placa
        if (ShowsTexturedHost)
        {
            _tico!.Draw();
            return;
        }

        var cheerHop = _hostCheerTimer > 0f ? MathF.Abs(MathF.Sin(_hostCheerTimer * 8.4f)) * 12f : 0f;
        var ticoPos = new Vector2(signPos.X, signPos.Y - 62f - cheerHop);
        CastRenderer.DrawTicoTucano(ticoPos, 1.06f, _frameTime, flipX: true);

        // Chapéu de palha e lenço creme canônicos do Tico na PR-PAISAGEM-1
        var ink = ToonPalette.Ink;
        var scarfCenter = ticoPos + new Vector2(-10f, -10f);
        VectorArt.Tri(scarfCenter + new Vector2(-14f, -3f), scarfCenter + new Vector2(14f, -1f), scarfCenter + new Vector2(-3f, 16f), ink);
        VectorArt.Tri(scarfCenter + new Vector2(-11f, -2f), scarfCenter + new Vector2(11f, 0f), scarfCenter + new Vector2(-2f, 13f), Theme.Hex(0xF6EAD0));
        Raylib.DrawCircleV(scarfCenter + new Vector2(-6f, 6f), 4.5f, ink);
        Raylib.DrawCircleV(scarfCenter + new Vector2(-6f, 6f), 3.0f, Theme.Hex(0xEAD8B4));

        var hatPos = ticoPos + new Vector2(4f, -44f);
        Raylib.DrawEllipseV(hatPos + new Vector2(0f, 5f), 26f, 7f, ink);
        Raylib.DrawEllipseV(hatPos + new Vector2(0f, 5f), 23.5f, 5f, Theme.Hex(0xE8C87A));
        Raylib.DrawEllipseV(hatPos - new Vector2(0f, 3f), 14f, 9f, ink);
        Raylib.DrawEllipseV(hatPos - new Vector2(0f, 3f), 12f, 7f, Theme.Hex(0xF3D78B));
        Raylib.DrawRectangle((int)(hatPos.X - 12f), (int)(hatPos.Y - 1f), 24, 4, Theme.Hex(0xC95238));
    }

    private void DrawSwayingPalmTree(Vector2 root, Vector2 crown, float scale, float phase, float motionAmp)
    {
        var ink = ToonPalette.Ink;
        var sway = SplashAtmosphereShaders.ComputePalmSwayRad(_frameTime, phase, motionAmp);
        var swayedCrown = crown + new Vector2(MathF.Sin(sway) * 90f * scale, MathF.Abs(sway) * 14f * scale);
        var ctrl = ((root + swayedCrown) * 0.5f) + new Vector2((root.X < 640f ? -36f : 36f) * scale, -18f * scale);

        // Tronco curvado com contorno quente e anéis de madeira
        VectorArt.BezierCurve(root, ctrl, swayedCrown, 24f * scale, ink, 10);
        VectorArt.BezierCurve(root, ctrl, swayedCrown, 18.5f * scale, Theme.Hex(0xA67042), 10);
        VectorArt.BezierCurve(root + new Vector2(-3f, 0f), ctrl + new Vector2(-3f, 0f), swayedCrown, 7f * scale, Theme.Hex(0xC68C58), 10);

        // 7 Palmas longas balançando com o vento
        ReadOnlySpan<float> baseAngles = [-165f, -130f, -92f, -48f, -12f, 24f, 152f];
        var swayDeg = sway * (180f / MathF.PI) * 1.4f;
        for (var i = 0; i < baseAngles.Length; i++)
        {
            var deg = baseAngles[i] + swayDeg + (MathF.Sin((_frameTime * 2.1f) + phase + i) * 3.2f * motionAmp);
            var len = (96f + ((i % 3) * 22f)) * scale;
            var leafCol = i % 2 == 0 ? Theme.Hex(0x4E8E3E) : Theme.Hex(0x73AD4B);
            VectorArt.Petal(swayedCrown, len + 5f, 21f * scale, deg, ink, 6);
            VectorArt.Petal(swayedCrown, len, 17f * scale, deg, leafCol, 6);
        }

        // Cacho de 3 cocos sob a copa
        for (var c = -1; c <= 1; c++)
        {
            var cp = swayedCrown + new Vector2(c * 11f * scale, (14f + (Math.Abs(c) * 4f)) * scale);
            Raylib.DrawCircleV(cp, 10f * scale, ink);
            Raylib.DrawCircleV(cp, 8f * scale, Theme.Hex(0x7D4F28));
        }
    }

    private static void DrawWoodenArrowSignpost(Vector2 center, string label)
    {
        var ink = ToonPalette.Ink;
        ToonShapes.DropShadow(center + new Vector2(0f, 90f), 36f, 9f, 0.28f);

        // Poste vertical fincado na areia
        ToonShapes.InkRoundedRect(new Rectangle(center.X - 11f, center.Y - 10f, 22f, 104f), 0.25f, Theme.Hex(0x8C5932), 2.6f);

        // Placa seta de madeira apontando para a direita (PR-PAISAGEM-1)
        var board = new Rectangle(center.X - 66f, center.Y - 34f, 118f, 44f);
        VectorArt.Tri(
            new Vector2(board.X + board.Width - 2f, board.Y - 4f),
            new Vector2(board.X + board.Width + 26f, board.Y + (board.Height * 0.5f)),
            new Vector2(board.X + board.Width - 2f, board.Y + board.Height + 4f),
            ink);
        ToonShapes.InkRoundedRect(board, 0.16f, Theme.Hex(0xBA824D), 2.8f);
        VectorArt.Tri(
            new Vector2(board.X + board.Width - 4f, board.Y + 2f),
            new Vector2(board.X + board.Width + 20f, board.Y + (board.Height * 0.5f)),
            new Vector2(board.X + board.Width - 4f, board.Y + board.Height - 2f),
            Theme.Hex(0xBA824D));

        // Veios e pregos
        Raylib.DrawLineEx(new Vector2(board.X + 12f, board.Y + 7f), new Vector2(board.X + 94f, board.Y + 7f), 1.6f, ink.WithAlpha(0.32f));
        Raylib.DrawLineEx(new Vector2(board.X + 18f, board.Y + 37f), new Vector2(board.X + 102f, board.Y + 37f), 1.6f, ink.WithAlpha(0.32f));
        // Nome do lugar entalhado na tábua
        Text.DrawCarved(label, new Vector2(board.X + (board.Width * 0.5f) + 2f, board.Y + (board.Height * 0.5f)), 26f);
    }

    private static void DrawCornerFoliage(Vector2 origin, bool flipX)
    {
        var ink = ToonPalette.Ink;
        var dir = flipX ? -1f : 1f;
        for (var i = 0; i < 5; i++)
        {
            var deg = flipX ? (-115f - (i * 14f)) : (-65f + (i * 14f));
            var col = i % 2 == 0 ? Theme.Hex(0x4D8B3D) : Theme.Hex(0x6FA84B);
            VectorArt.Petal(origin + new Vector2(dir * i * 18f, 0f), 64f, 18f, deg, ink, 5);
            VectorArt.Petal(origin + new Vector2(dir * i * 18f, 0f), 58f, 14f, deg, col, 5);
        }

        Raylib.DrawCircleV(origin + new Vector2(dir * 28f, -26f), 8f, Theme.Hex(0xF08B7D));
        Raylib.DrawCircleV(origin + new Vector2(dir * 28f, -26f), 3f, Theme.Yellow);
        Raylib.DrawCircleV(origin + new Vector2(dir * 64f, -18f), 7f, Theme.Hex(0xFBE498));
    }

    // ═══════════════════════ ILHAS 2–6 (PR-PAISAGEM-2…6) ═══════════════════════

    private void DrawIlha2MidBackground(float dx, float dy, SplashWallpaperPalette pal)
    {
        _shaders.DrawLoopingWater(new Rectangle(-30f, 360f + dy, VirtualScreen.Width + 60f, 360f), 0.30f, Theme.Hex(pal.WaterDeep), Theme.Hex(pal.WaterShallow), Theme.Hex(pal.WaterFoam), Theme.Hex(pal.SunOrMoon), _frameTime, _frameProfile);
        // Margens da floresta amazônica em perspectiva
        Raylib.DrawEllipseV(new Vector2(210f + dx, 365f + dy), 360f, 95f, Theme.Hex(0x4C7A3C));
        Raylib.DrawEllipseV(new Vector2(1070f + dx, 368f + dy), 320f, 88f, Theme.Hex(0x5E8B42));
        Raylib.DrawEllipseV(new Vector2(640f + dx, 345f + dy), 260f, 52f, Theme.Hex(0x7DA362).WithAlpha(0.75f));
    }

    private void DrawIlha2Midground(float dx, float dy, SplashWallpaperPalette pal)
    {
        var ink = ToonPalette.Ink;
        // Vitórias-régias com flores cor-de-rosa flutuando no rio (PR-PAISAGEM-2 — zero alocação)
        ReadOnlySpan<Vector2> pads = [new(760f + dx, 590f + dy), new(900f + dx, 635f + dy), new(1045f + dx, 610f + dy), new(655f + dx, 540f + dy)];
        for (var i = 0; i < pads.Length; i++)
        {
            var bob = MathF.Sin((_frameTime * 1.8f) + i) * 3f * _frameProfile.MotionAmplitude;
            var p = pads[i] + new Vector2(0f, bob);
            var rx = 56f - (i * 7f);
            Raylib.DrawEllipseV(p, rx + 3f, (rx * 0.36f) + 2f, ink);
            Raylib.DrawEllipseV(p, rx, rx * 0.36f, Theme.Hex(0x639A46));
            if (i % 2 == 1)
                Raylib.DrawCircleV(p + new Vector2(0f, -6f), 11f, Theme.Hex(0xF59AB4));
        }

        // Canoa e píer pequeno à direita
        DrawBeachedRowboat(new Vector2(1055f + dx, 535f + dy));
        ToonShapes.InkRoundedRect(new Rectangle(1110f + dx, 495f + dy, 130f, 18f), 0.2f, Theme.Hex(pal.LandAccent), 2.2f);
    }

    private void DrawIlha2Foreground(float dx, float dy)
    {
        var ink = ToonPalette.Ink;
        // Grande tronco de Samaúma à esquerda + galho inclinado com Lalá respirando (PR-PAISAGEM-2)
        VectorArt.Quad(new Vector2(0f, 0f), new Vector2(185f + dx, 0f), new Vector2(265f + dx, 620f + dy), new Vector2(0f, 620f + dy), Theme.Hex(0x6E4B2E));
        VectorArt.BezierCurve(new Vector2(40f + dx, 660f + dy), new Vector2(310f + dx, 565f + dy), new Vector2(585f + dx, 678f + dy), 26f, ink, 10);
        VectorArt.BezierCurve(new Vector2(40f + dx, 660f + dy), new Vector2(310f + dx, 565f + dy), new Vector2(585f + dx, 678f + dy), 20f, Theme.Hex(0x7D5432), 10);

        var cheer = _hostCheerTimer > 0f ? MascotMood.Celebrating : MascotMood.Happy;
        MascotRenderer.Draw(new Vector2(248f + dx, 558f + dy), 1.15f, cheer, _frameTime);
        DrawCornerFoliage(new Vector2(45f + dx, 695f + dy), flipX: false);
        DrawCornerFoliage(new Vector2(1225f + dx, 695f + dy), flipX: true);
    }

    private void DrawIlha3MidBackground(float dx, float dy, SplashWallpaperPalette pal)
    {
        var ink = ToonPalette.Ink;
        // Chão arenoso da praça + morros ao fundo
        Raylib.DrawRectangle(0, (int)(360f + dy), VirtualScreen.Width, 380, Theme.Hex(pal.LandPrimary));
        Raylib.DrawEllipseV(new Vector2(320f + dx, 365f + dy), 460f, 80f, Theme.Hex(0x6B5A76));
        Raylib.DrawEllipseV(new Vector2(960f + dx, 365f + dy), 440f, 76f, Theme.Hex(0x5E4E6E));

        // Coreto Junino iluminado (centro-direita — PR-PAISAGEM-3)
        var coreto = new Vector2(780f + dx, 285f + dy);
        ToonShapes.InkRoundedRect(new Rectangle(coreto.X - 78f, coreto.Y + 46f, 156f, 52f), 0.1f, Theme.Hex(0x8C5836), 2.4f);
        Raylib.DrawRectangle((int)(coreto.X - 66f), (int)(coreto.Y - 38f), 132, 86, Theme.Hex(0xFFDA88).WithAlpha(0.68f));
        VectorArt.Tri(coreto + new Vector2(-94f, -38f), coreto + new Vector2(0f, -96f), coreto + new Vector2(94f, -38f), Theme.Hex(0xC95C3A));
        Raylib.DrawLineEx(coreto + new Vector2(-94f, -38f), coreto + new Vector2(0f, -96f), 2.6f, ink);
        Raylib.DrawLineEx(coreto + new Vector2(0f, -96f), coreto + new Vector2(94f, -38f), 2.6f, ink);

        // Casario colonial colorido à esquerda
        ToonShapes.InkRoundedRect(new Rectangle(95f + dx, 310f + dy, 128f, 108f), 0.06f, Theme.Hex(0xE8B968), 2.4f);
        ToonShapes.InkRoundedRect(new Rectangle(232f + dx, 336f + dy, 96f, 82f), 0.06f, Theme.Hex(0x7AB0B8), 2.4f);
    }

    private void DrawIlha3Midground(float dx, float dy, SplashWallpaperPalette pal)
    {
        var ink = ToonPalette.Ink;
        // Fogueira central crepitando (PR-PAISAGEM-3)
        var fire = new Vector2(640f + dx, 558f + dy);
        var fireAmp = _frameProfile.VisualComfortModeActive ? 0f : Math.Max(0.3f, _frameProfile.MotionAmplitude);
        var flicker = 0.88f + (0.14f * MathF.Sin(_frameTime * 9.5f * fireAmp));
        Raylib.DrawLineEx(fire + new Vector2(-34f, 18f), fire + new Vector2(34f, -2f), 9f, ink);
        Raylib.DrawLineEx(fire + new Vector2(-34f, -2f), fire + new Vector2(34f, 18f), 9f, ink);
        Raylib.DrawLineEx(fire + new Vector2(-34f, 18f), fire + new Vector2(34f, -2f), 5.5f, Theme.Hex(0x8C532E));
        Raylib.DrawLineEx(fire + new Vector2(-34f, -2f), fire + new Vector2(34f, 18f), 5.5f, Theme.Hex(0x9E623A));
        VectorArt.Tri(fire + new Vector2(-28f, 8f), fire + new Vector2(0f, -66f * flicker), fire + new Vector2(28f, 8f), Theme.Hex(0xFF7B2E));
        VectorArt.Tri(fire + new Vector2(-16f, 8f), fire + new Vector2(0f, -44f * flicker), fire + new Vector2(16f, 8f), Theme.Hex(pal.BeamGlow));
    }

    private void DrawIlha3Foreground(float dx, float dy)
    {
        // Varal superior de bandeirinhas coloridas + lanternas subindo + Dona Capivara à direita (PR-PAISAGEM-3)
        ReadOnlySpan<Color> flags = [Theme.Red, Theme.Yellow, Theme.Primary, Theme.Green, Theme.Orange];
        for (var i = 0; i < 14; i++)
        {
            var x = (i * 94f) + (dx * 0.6f);
            var y = 78f + (MathF.Sin(i * 0.55f) * 18f);
            var sway = MathF.Sin((_frameTime * 3.1f) + i) * 4f * _frameProfile.MotionAmplitude;
            VectorArt.Tri(new Vector2(x, y), new Vector2(x + 42f, y + 2f), new Vector2(x + 21f + sway, y + 34f), flags[i % flags.Length]);
        }

        ToonShapes.InkRoundedRect(new Rectangle(920f + dx, 588f + dy, 330f, 130f), 0.08f, Theme.Hex(0x9C8E82), 2.4f);
        CastRenderer.DrawCajuSapo(new Vector2(1030f + dx, 558f + dy), 1.05f, _frameTime);
    }

    private void DrawIlha4MidBackground(float dx, float dy, SplashWallpaperPalette pal)
    {
        _shaders.DrawLoopingWater(new Rectangle(-30f, 345f + dy, VirtualScreen.Width + 60f, 375f), (_spec.SunOrMoonX + dx) / VirtualScreen.Width, Theme.Hex(pal.WaterDeep), Theme.Hex(pal.WaterShallow), Theme.Hex(pal.WaterFoam), Theme.Hex(pal.SunOrMoon), _frameTime, _frameProfile);
        // Palafitas distantes nas duas margens
        ToonShapes.InkRoundedRect(new Rectangle(120f + dx, 295f + dy, 110f, 70f), 0.06f, Theme.Hex(0x9C724A), 2.2f);
        ToonShapes.InkRoundedRect(new Rectangle(1020f + dx, 295f + dy, 120f, 72f), 0.06f, Theme.Hex(0x9C724A), 2.2f);
    }

    private void DrawIlha4Midground(float dx, float dy, SplashWallpaperPalette pal)
    {
        // Palafita principal à esquerda + Pipoca (Boto-Rosa) saltando no rio (PR-PAISAGEM-4)
        ToonShapes.InkRoundedRect(new Rectangle(230f + dx, 280f + dy, 178f, 108f), 0.06f, Theme.Hex(pal.LandPrimary), 2.4f);
        VectorArt.Tri(new Vector2(210f + dx, 282f + dy), new Vector2(319f + dx, 212f + dy), new Vector2(428f + dx, 282f + dy), Theme.Hex(0xC99E5C));
        CastRenderer.DrawLeapingBoto(new Vector2(760f + dx, 515f + dy), 1.12f, _frameTime);
    }

    private void DrawIlha4Foreground(float dx, float dy)
    {
        // Deque rústico direito com lampião pendurado (PR-PAISAGEM-4)
        ToonShapes.InkRoundedRect(new Rectangle(920f + dx, 580f + dy, 360f, 140f), 0.08f, Theme.Hex(0x8E5D36), 2.8f);
        ToonShapes.InkRoundedRect(new Rectangle(970f + dx, 480f + dy, 22f, 130f), 0.25f, Theme.Hex(0x754929), 2.4f);
        ToonShapes.InkRoundedRect(new Rectangle(1014f + dx, 536f + dy, 34f, 44f), 0.3f, Theme.Hex(0xFFE38E), 2.2f);
        DrawCornerFoliage(new Vector2(56f + dx, 695f + dy), flipX: false);
    }

    private void DrawIlha5MidBackground(float dx, float dy, SplashWallpaperPalette pal)
    {
        // Colinas verdes suaves + casinha do moinho d'água + Boi Estrela (PR-PAISAGEM-5)
        Raylib.DrawEllipseV(new Vector2(320f + dx, 430f + dy), 520f, 145f, Theme.Hex(0x769446));
        Raylib.DrawEllipseV(new Vector2(980f + dx, 440f + dy), 500f, 155f, Theme.Hex(pal.LandPrimary));
        Raylib.DrawRectangle(0, (int)(440f + dy), VirtualScreen.Width, 290, Theme.Hex(pal.LandPrimary));

        // Casinha da fazenda
        var house = new Rectangle(600f + dx, 315f + dy, 200f, 118f);
        ToonShapes.InkRoundedRect(house, 0.06f, Theme.Hex(0xE8D4A8), 2.6f);
        VectorArt.Tri(new Vector2(house.X - 18f, house.Y + 4f), new Vector2(house.X + 100f, house.Y - 62f), new Vector2(house.X + 218f, house.Y + 4f), Theme.Hex(0xB85C34));
    }

    private void DrawIlha5Midground(float dx, float dy, SplashWallpaperPalette pal)
    {
        // Riacho azul-prata + roda d'água girando continuamente (PR-PAISAGEM-5)
        var ink = ToonPalette.Ink;
        VectorArt.BezierCurve(new Vector2(460f + dx, 430f + dy), new Vector2(610f + dx, 540f + dy), new Vector2(820f + dx, 710f + dy), 56f, Theme.Hex(pal.WaterShallow), 10);
        var wheelCenter = new Vector2(575f + dx, 468f + dy);
        var rot = _frameTime * 0.9f * Math.Max(0.25f, _frameProfile.MotionAmplitude);
        Raylib.DrawCircleV(wheelCenter, 46f, ink);
        Raylib.DrawCircleV(wheelCenter, 41f, Theme.Hex(0x8D5A36));
        Raylib.DrawCircleV(wheelCenter, 28f, Theme.Hex(pal.WaterShallow));
        for (var s = 0; s < 8; s++)
        {
            var a = rot + (s * (MathF.PI / 4f));
            Raylib.DrawLineEx(wheelCenter, wheelCenter + new Vector2(MathF.Cos(a) * 44f, MathF.Sin(a) * 44f), 3.2f, ink);
        }
    }

    private void DrawIlha5Foreground(float dx, float dy)
    {
        // Ipê amarelo à esquerda + cerca rústica com personagem (PR-PAISAGEM-5)
        DrawSwayingPalmTree(new Vector2(86f + dx, 640f + dy), new Vector2(142f + dx, 180f + dy), 0.95f, 0.5f, _frameProfile.MotionAmplitude);
        Raylib.DrawCircleV(new Vector2(150f + dx, 175f + dy), 98f, Theme.Hex(0xF5C242).WithAlpha(0.88f));
        ToonShapes.InkRoundedRect(new Rectangle(120f + dx, 570f + dy, 300f, 18f), 0.2f, Theme.Hex(0x9C683E), 2.4f);
        ToonShapes.InkRoundedRect(new Rectangle(120f + dx, 610f + dy, 300f, 18f), 0.2f, Theme.Hex(0x9C683E), 2.4f);
    }

    private void DrawIlha6MidBackground(float dx, float dy, SplashWallpaperPalette pal)
    {
        var ink = ToonPalette.Ink;
        // Montanhas rochosas + A Torre Cifra-Cinza iluminada (PR-PAISAGEM-6)
        VectorArt.Tri(new Vector2(-40f, 520f + dy), new Vector2(220f + dx, 240f + dy), new Vector2(540f + dx, 520f + dy), Theme.Hex(0x5B576C));
        VectorArt.Tri(new Vector2(720f + dx, 520f + dy), new Vector2(1060f + dx, 230f + dy), new Vector2(1320f, 520f + dy), Theme.Hex(0x4E4A62));

        var towerX = _spec.LightOriginX + dx;
        var towerTopY = _spec.LightOriginY + dy;
        ToonShapes.InkRoundedRect(new Rectangle(towerX - 58f, towerTopY + 34f, 116f, 290f), 0.06f, Theme.Hex(pal.LandPrimary), 2.8f);
        ToonShapes.InkRoundedRect(new Rectangle(towerX - 30f, towerTopY - 12f, 60f, 46f), 0.14f, Theme.Hex(pal.BeamGlow), 2.4f);
        VectorArt.Tri(new Vector2(towerX - 38f, towerTopY - 12f), new Vector2(towerX, towerTopY - 46f), new Vector2(towerX + 38f, towerTopY - 12f), Theme.Hex(0x7E787C));

        // Engrenagem dourada girando lentamente na fachada da torre
        var gearCenter = new Vector2(towerX, towerTopY + 146f);
        var rot = _frameTime * 0.45f * Math.Max(0.25f, _frameProfile.MotionAmplitude);
        Raylib.DrawCircleV(gearCenter, 34f, ink);
        Raylib.DrawCircleV(gearCenter, 29f, Theme.Hex(0xD49A48));
        for (var t = 0; t < 8; t++)
        {
            var a = rot + (t * (MathF.PI / 4f));
            Raylib.DrawCircleV(gearCenter + new Vector2(MathF.Cos(a) * 34f, MathF.Sin(a) * 34f), 6f, Theme.Hex(0xD49A48));
        }
    }

    private void DrawIlha6Midground(float dx, float dy, SplashWallpaperPalette pal)
    {
        // Ponte suspensa + cachoeira luminosa à direita (PR-PAISAGEM-6)
        VectorArt.BezierCurve(new Vector2(460f + dx, 635f + dy), new Vector2(610f + dx, 575f + dy), new Vector2(760f + dx, 510f + dy), 22f, Theme.Hex(pal.LandAccent), 8);
        Raylib.DrawRectangle((int)(980f + dx), (int)(450f + dy), 118, 270, Theme.Hex(pal.WaterShallow).WithAlpha(0.85f));
        Raylib.DrawEllipseV(new Vector2(1040f + dx, 640f + dy), 120f, 32f, Theme.Hex(pal.WaterFoam).WithAlpha(0.85f));
    }

    private void DrawIlha6Foreground(float dx, float dy)
    {
        // Mirante de madeira à esquerda com placa musical + Kauê (PR-PAISAGEM-6)
        ToonShapes.InkRoundedRect(new Rectangle(0f, 590f + dy, 520f + dx, 130f), 0.06f, Theme.Hex(0x8C5D38), 2.8f);
        DrawWoodenArrowSignpost(new Vector2(165f + dx, 505f + dy), "TORRE");
        CastRenderer.DrawLucasExplorador(new Vector2(365f + dx, 535f + dy), 1.05f, _frameTime);
    }
}

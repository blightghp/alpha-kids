using System.Numerics;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Art;

/// <summary>
/// Procedural storybook portraits for all 8 <see cref="Domain.Art.ArtKeys.Avatars"/>
/// and all 24 <see cref="Domain.Progress.StickerCatalog"/> collectible Brazilian stickers (<c>fig_*</c>).
/// </summary>
internal static class StickerAndAvatarIcons
{
    public static bool TryDrawAvatar(string key, Vector2 c, float size, float time)
    {
        var inner = size * 0.68f;
        var pCenter = c + new Vector2(0f, size * 0.02f);

        switch (key)
        {
            case "avatar_arara":
                VectorArt.DrawAvatarFrame(c, size, Theme.Hex(0xCFEFFF), Theme.Primary);
                WordIconsPart1.DrawArara(pCenter, inner, time);
                return true;
            case "avatar_tucano":
                VectorArt.DrawAvatarFrame(c, size, Theme.Hex(0xD8F5E5), Theme.Green);
                WordIconsPart2.DrawTucano(pCenter, inner);
                return true;
            case "avatar_onca":
                VectorArt.DrawAvatarFrame(c, size, Theme.Hex(0xFFE9C7), Theme.Orange);
                WordIconsPart2.DrawOnca(pCenter, inner);
                return true;
            case "avatar_boto":
                VectorArt.DrawAvatarFrame(c, size, Theme.Hex(0xD4F6F4), Theme.Pink);
                WordIconsPart1.DrawBoto(pCenter, inner, time);
                return true;
            case "avatar_mico":
                VectorArt.DrawAvatarFrame(c, size, Theme.Hex(0xD8F3DC), Theme.Hex(0xF59B1A));
                DrawMicoLeao(pCenter, inner);
                return true;
            case "avatar_tatu":
                VectorArt.DrawAvatarFrame(c, size, Theme.Hex(0xFBE5C8), Theme.Wood);
                WordIconsPart2.DrawTatu(pCenter, inner);
                return true;
            case "avatar_capivara":
                VectorArt.DrawAvatarFrame(c, size, Theme.Hex(0xE2F0CB), Theme.GreenDark);
                DrawCapivara(pCenter, inner);
                return true;
            case "avatar_jabuti":
                VectorArt.DrawAvatarFrame(c, size, Theme.Hex(0xD9F0E6), Theme.Hex(0x2E8B57));
                DrawJabuti(pCenter, inner);
                return true;
            default:
                return false;
        }
    }

    public static bool TryDrawSticker(string key, Vector2 c, float size, float time)
    {
        var inner = size * 0.66f;
        var pCenter = c + new Vector2(0f, size * 0.01f);

        switch (key)
        {
            case "fig_arara_azul":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xCBEAFF), Theme.Primary);
                WordIconsPart1.DrawArara(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_tucano":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xD4F7DF), Theme.Green);
                WordIconsPart2.DrawTucano(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_onca_pintada":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFFE8C2), Theme.Orange);
                WordIconsPart2.DrawOnca(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_mico_leao":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xD3F2D7), Theme.Hex(0xF59B1A));
                DrawMicoLeao(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_boto":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xCFF5F3), Theme.Pink);
                WordIconsPart1.DrawBoto(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_tatu_bola":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFAE1C3), Theme.Wood);
                WordIconsPart2.DrawTatu(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_capivara":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xE0F0C7), Theme.GreenDark);
                DrawCapivara(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_jabuti":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xD5EFE3), Theme.Forest);
                DrawJabuti(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_peixe_boi":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xCBEFF5), Theme.Sea);
                DrawPeixeBoi(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_tamandua":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xF9E3C6), Theme.Hex(0x8C5E35));
                DrawTamandua(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_lobo_guara":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFFE4C9), Theme.Hex(0xD96426));
                DrawLoboGuara(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_preguica":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xD7F2D9), Theme.Green);
                DrawPreguica(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_saci":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFCE5C7), Theme.Red);
                DrawSaci(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_curupira":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xD2F0D3), Theme.Orange);
                DrawCurupira(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_iara":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xCCF0F8), Theme.Purple);
                DrawIara(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_boitata":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0x3B3E66), Theme.Orange);
                DrawBoitata(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_boi_bumba":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFFE7D9), Theme.Red);
                DrawBoiBumba(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_caju":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFFF0C9), Theme.Orange);
                WordIconsPart1.DrawCaju(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_acai":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xEFE0FA), Theme.Purple);
                DrawAcai(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_pipa":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xD4F0FF), Theme.Primary);
                WordIconsPart2.DrawPipa(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_peteca":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFFF2C9), Theme.Yellow.Darken(0.1f));
                WordIconsPart2.DrawPeteca(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_fogueira":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0x45436B), Theme.Orange);
                WordIconsPart1.DrawFogueira(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_sanfona":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFFE9C9), Theme.Red);
                DrawSanfona(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_pao_de_queijo":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFFF3D4), Theme.Hex(0xD98B2B));
                DrawPaoDeQueijo(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            // 24 figurinhas regionais (Nº 25–48) — fallback vetorial em clones sem arte privada
            case "fig_cuica_de_couro" or "fig_maraca" or "fig_rabeca_do_sertao" or "fig_tambor_da_mare_cheia":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFFEBD2), Theme.Orange);
                DrawSanfona(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_coroa_do_fandango" or "fig_centelha_do_pampa":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFFF2C8), Theme.Yellow.Darken(0.12f));
                Shapes.DrawStar(pCenter, inner * 0.42f, Theme.Yellow, time * 16f);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_lobo_guara_e_lobeira":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFFE5CA), Theme.Hex(0xD96426));
                DrawLoboGuara(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_chuveirinho_do_cerrado" or "fig_cacho_de_buriti" or "fig_raizes_escora" or "fig_xique_xique_em_flor" or "fig_cipo_escada" or "fig_butiazal_rasteiro":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xDAF2D8), Theme.Green);
                DrawRegionalFlora(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_olho_dagua_do_sumidouro" or "fig_pedra_do_letreiro" or "fig_eco_da_mata_fechada":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xD0EEF7), Theme.Sea);
                DrawRegionalLandmark(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_guara_vermelho" or "fig_uirapuru_do_sub_bosque" or "fig_quero_quero_sentinela":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFFE0D6), Theme.Red);
                WordIconsPart1.DrawArara(pCenter, inner, time);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_aratu_das_raizes" or "fig_calango_do_lajedo":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xF6E5C8), Theme.Wood);
                DrawJabuti(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            case "fig_cumbuca_de_alua" or "fig_beiju_na_folha" or "fig_panela_de_ferro":
                VectorArt.DrawStickerBase(c, size, Theme.Hex(0xFFF0D4), Theme.Orange);
                DrawAcai(pCenter, inner);
                VectorArt.DrawStickerOverlay(c, size, time);
                return true;
            default:
                return false;
        }
    }

    private static void DrawRegionalFlora(Vector2 c, float size)
    {
        var s = size * 0.5f;
        VectorArt.Capsule(VectorArt.P(c, s, 0f, 0.58f), VectorArt.P(c, s, 0f, -0.10f), 0.08f * s, Theme.GreenDark);
        VectorArt.Petal(VectorArt.P(c, s, -0.06f, 0.14f), 0.48f * s, 0.22f * s, -145f, Theme.Green);
        VectorArt.Petal(VectorArt.P(c, s, 0.06f, 0.06f), 0.48f * s, 0.22f * s, -35f, Theme.Green.Lighten(0.1f));
        for (var i = 0; i < 6; i++)
            VectorArt.Petal(VectorArt.P(c, s, 0f, -0.22f), 0.34f * s, 0.16f * s, i * 60f, Theme.Yellow);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, -0.22f), 0.13f * s, Theme.Orange);
    }

    private static void DrawRegionalLandmark(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.36f), 0.64f * s, 0.26f * s, Theme.Sea);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.36f), 0.42f * s, 0.14f * s, Theme.Hex(0x8FE3F5));
        VectorArt.Tri(VectorArt.P(c, s, -0.52f, 0.28f), VectorArt.P(c, s, -0.10f, -0.44f), VectorArt.P(c, s, 0.28f, 0.28f), Theme.Wood);
        VectorArt.Tri(VectorArt.P(c, s, -0.06f, 0.28f), VectorArt.P(c, s, 0.30f, -0.28f), VectorArt.P(c, s, 0.60f, 0.28f), Theme.Wood.Lighten(0.14f));
        Shapes.DrawSparkle(VectorArt.P(c, s, 0.02f, -0.56f), 0.16f * s, Theme.Yellow, time * 24f);
    }

    private static void DrawMicoLeao(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var gold = Theme.Hex(0xFFA819);
        var goldBright = Theme.Yellow;
        var orange = Theme.Hex(0xEB721A);
        var face = Theme.Hex(0x6E452A);
        var faceLight = Theme.Hex(0x8F5E3B);

        // Glorious golden lion-tamarin sunburst mane!
        for (var i = 0; i < 12; i++)
        {
            var a = i * 30f;
            var col = i % 2 == 0 ? orange : gold;
            VectorArt.Petal(c, 0.86f * s, 0.34f * s, a, col, 7);
        }

        Raylib.DrawCircleV(c, 0.62f * s, goldBright);
        Raylib.DrawCircleV(c, 0.54f * s, gold);

        // Cute warm-brown tamarin face inside the golden mane
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.04f), 0.38f * s, 0.42f * s, face);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.16f), 0.28f * s, 0.22f * s, faceLight);

        // Bright friendly eyes, tiny nose & happy smile
        VectorArt.CuteEye(VectorArt.P(c, s, -0.14f, -0.04f), 0.095f * s, 0f, 0f);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.14f, -0.04f), 0.095f * s, 0f, 0f);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.04f, 0.10f), 0.028f * s, Theme.Hex(0x2B1B10));
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.04f, 0.10f), 0.028f * s, Theme.Hex(0x2B1B10));
        VectorArt.Smile(VectorArt.P(c, s, 0f, 0.18f), 0.15f * s, 0.09f * s, MathF.Max(1.3f, 0.038f * s), Theme.Hex(0x2B1B10));
    }

    private static void DrawCapivara(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var coat = Theme.Hex(0x9E6F49);
        var coatDark = Theme.Hex(0x754E30);
        var snout = Theme.Hex(0xB8875E);

        // Tiny rounded ears perched cleanly on top
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.44f, -0.34f), 0.14f * s, coatDark);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.44f, -0.34f), 0.14f * s, coatDark);

        // Adorable chill blocky-oval capybara head!
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.14f), 1.24f * s, 0.96f * s, 0.52f, coat);
        // Lighter broad snout bridge
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.28f), 0.86f * s, 0.54f * s, 0.55f, snout);

        // Iconic tiny orange tangerine ("mexerica") balancing peacefully on its head!
        var orangePos = VectorArt.P(c, s, 0f, -0.48f);
        Raylib.DrawCircleV(orangePos, 0.20f * s, Theme.Orange);
        VectorArt.Gloss(orangePos + new Vector2(-0.06f * s, -0.06f * s), 0.06f * s, 0.04f * s, -25f, 0.5f);
        VectorArt.Petal(orangePos + new Vector2(0.02f * s, -0.18f * s), 0.20f * s, 0.11f * s, -22f, Theme.Green);

        // Tranquil happy capybara eyes & cozy nose/smile
        VectorArt.CuteEye(VectorArt.P(c, s, -0.28f, -0.04f), 0.11f * s, 0f, 0f, happy: true);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.28f, -0.04f), 0.11f * s, 0f, 0f, happy: true);
        VectorArt.Cheek(VectorArt.P(c, s, -0.42f, 0.14f), 0.09f * s, 0.055f * s, 0.45f);
        VectorArt.Cheek(VectorArt.P(c, s, 0.42f, 0.14f), 0.09f * s, 0.055f * s, 0.45f);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.20f), 0.12f * s, 0.08f * s, coatDark);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0f, 0.26f), VectorArt.P(c, s, 0f, 0.36f), MathF.Max(1.3f, 0.036f * s), coatDark);
        VectorArt.Smile(VectorArt.P(c, s, 0f, 0.34f), 0.18f * s, 0.08f * s, MathF.Max(1.3f, 0.036f * s), coatDark);
    }

    private static void DrawJabuti(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var shellDark = Theme.Hex(0x3D352E);
        var shellGold = Theme.Hex(0xE8B43C);
        var skin = Theme.Hex(0x6E6454);
        var redSpot = Theme.Hex(0xE05638);

        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.62f), 0.74f * s, 0.12f * s);

        // Sturdy tortoise legs with signature jabuti-piranga red-orange scales!
        VectorArt.Capsule(VectorArt.P(c, s, -0.40f, 0.34f), VectorArt.P(c, s, -0.44f, 0.54f), 0.10f * s, skin);
        VectorArt.Capsule(VectorArt.P(c, s, 0.14f, 0.34f), VectorArt.P(c, s, 0.18f, 0.54f), 0.10f * s, skin);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.42f, 0.46f), 0.045f * s, redSpot);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.17f, 0.46f), 0.045f * s, redSpot);

        // Cute neck & smiling tortoise head extending right
        VectorArt.Capsule(VectorArt.P(c, s, 0.28f, 0.20f), VectorArt.P(c, s, 0.58f, 0.04f), 0.12f * s, skin);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.62f, 0.00f), 0.22f * s, skin);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.60f, -0.14f), 0.055f * s, redSpot);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.66f, -0.04f), 0.075f * s, 0.2f, 0f);
        VectorArt.Smile(VectorArt.P(c, s, 0.68f, 0.08f), 0.10f * s, 0.05f * s, MathF.Max(1.2f, 0.032f * s), shellDark);

        // High domed dark shell patterned with golden scutes!
        VectorArt.Pie(VectorArt.P(c, s, -0.12f, 0.38f), 0.58f * s, 180f, 360f, shellDark, 22);
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.12f, 0.02f), 0.16f * s, 0.12f * s, shellGold);
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.40f, 0.18f), 0.14f * s, 0.11f * s, shellGold);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0.16f, 0.18f), 0.14f * s, 0.11f * s, shellGold);
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.12f, 0.24f), 0.15f * s, 0.10f * s, shellGold);
        // Shell bottom rim
        VectorArt.Capsule(VectorArt.P(c, s, -0.68f, 0.38f), VectorArt.P(c, s, 0.44f, 0.38f), 0.055f * s, shellGold.Darken(0.18f));
    }

    private static void DrawPeixeBoi(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var bob = MathF.Sin(time * 2.4f) * 0.04f * s;
        var mc = c + new Vector2(0f, bob);

        var body = Theme.Hex(0x7B8D9E);
        var bodyLight = Theme.Hex(0xA6B6C4);
        var bodyDark = Theme.Hex(0x5A6A7A);

        // Iconic wide rounded flat paddle tail on left
        Raylib.DrawEllipseV(VectorArt.P(mc, s, -0.58f, 0.08f), 0.26f * s, 0.30f * s, bodyDark);
        // Plump, gentle chubby manatee body
        Raylib.DrawEllipseV(VectorArt.P(mc, s, -0.02f, 0.04f), 0.62f * s, 0.42f * s, body);
        Raylib.DrawEllipseV(VectorArt.P(mc, s, 0.04f, 0.18f), 0.44f * s, 0.22f * s, bodyLight);

        // Cute rounded flipper
        VectorArt.RotatedEllipse(VectorArt.P(mc, s, 0.10f, 0.34f), 0.18f * s, 0.12f * s, 32f, bodyDark);

        // Chubby adorable whiskered snout + tiny aquatic leaf it's munching!
        Raylib.DrawCircleV(VectorArt.P(mc, s, 0.56f, 0.12f), 0.22f * s, bodyLight);
        VectorArt.Petal(VectorArt.P(mc, s, 0.64f, 0.22f), 0.28f * s, 0.16f * s, 12f, Theme.Green);
        VectorArt.CuteEye(VectorArt.P(mc, s, 0.36f, -0.04f), 0.085f * s, 0.2f, 0f);
        VectorArt.Smile(VectorArt.P(mc, s, 0.56f, 0.18f), 0.12f * s, 0.07f * s, MathF.Max(1.2f, 0.035f * s), bodyDark);

        // Gentle bubbles
        Raylib.DrawCircleV(VectorArt.P(mc, s, 0.66f, -0.34f), 0.07f * s, Color.White.WithAlpha(0.75f));
        Raylib.DrawCircleV(VectorArt.P(mc, s, 0.52f, -0.48f), 0.045f * s, Color.White.WithAlpha(0.65f));
    }

    private static void DrawTamandua(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var fur = Theme.Hex(0x8C6B4F);
        var furDark = Theme.Hex(0x302925);
        var stripeWhite = Theme.Panel;

        // Huge iconic bushy flag-tail ("bandeira") flaring on left!
        VectorArt.Petal(VectorArt.P(c, s, -0.22f, 0.12f), 0.68f * s, 0.52f * s, 168f, furDark);
        VectorArt.Petal(VectorArt.P(c, s, -0.22f, 0.06f), 0.60f * s, 0.38f * s, 178f, fur);

        // Sturdy legs
        VectorArt.Capsule(VectorArt.P(c, s, -0.22f, 0.34f), VectorArt.P(c, s, -0.26f, 0.62f), 0.09f * s, furDark);
        VectorArt.Capsule(VectorArt.P(c, s, 0.14f, 0.34f), VectorArt.P(c, s, 0.18f, 0.62f), 0.09f * s, stripeWhite);

        // Torso with iconic bold black-and-white diagonal shoulder stripe!
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.02f, 0.14f), 0.44f * s, 0.30f * s, fur);
        Span<Vector2> whiteV =
        [
            VectorArt.P(c, s, -0.18f, 0.38f),
            VectorArt.P(c, s, 0.24f, -0.10f),
            VectorArt.P(c, s, 0.36f, 0.04f),
            VectorArt.P(c, s, 0.04f, 0.42f),
        ];
        VectorArt.Poly(whiteV, stripeWhite);
        Span<Vector2> blackV =
        [
            VectorArt.P(c, s, -0.10f, 0.38f),
            VectorArt.P(c, s, 0.24f, -0.04f),
            VectorArt.P(c, s, 0.32f, 0.06f),
            VectorArt.P(c, s, 0.04f, 0.40f),
        ];
        VectorArt.Poly(blackV, furDark);

        // Long signature tapered anteater snout + cute pink tongue!
        Span<Vector2> snout =
        [
            VectorArt.P(c, s, 0.22f, -0.12f),
            VectorArt.P(c, s, 0.80f, 0.22f),
            VectorArt.P(c, s, 0.74f, 0.34f),
            VectorArt.P(c, s, 0.20f, 0.20f),
        ];
        VectorArt.Poly(snout, fur);
        VectorArt.BezierCurve(VectorArt.P(c, s, 0.76f, 0.28f), VectorArt.P(c, s, 0.86f, 0.42f), VectorArt.P(c, s, 0.68f, 0.48f), MathF.Max(1.4f, 0.042f * s), Theme.Pink, 8);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.28f, -0.14f), 0.08f * s, furDark);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.36f, 0.02f), 0.07f * s, 0.25f, 0f);
    }

    private static void DrawLoboGuara(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var rufous = Theme.Hex(0xE06F2B);
        var rufousLight = Theme.Hex(0xF5964C);
        var maneDark = Theme.Hex(0x2B2524);
        var cream = Theme.Panel;

        // Signature black dorsal mane crest behind ears
        VectorArt.Petal(VectorArt.P(c, s, 0f, -0.26f), 0.50f * s, 0.38f * s, -90f, maneDark);

        // Iconic HUGE tall maned-wolf ears with bright white insides!
        VectorArt.Tri(VectorArt.P(c, s, -0.52f, -0.12f), VectorArt.P(c, s, -0.54f, -0.84f), VectorArt.P(c, s, -0.08f, -0.34f), rufous);
        VectorArt.Tri(VectorArt.P(c, s, -0.44f, -0.22f), VectorArt.P(c, s, -0.46f, -0.68f), VectorArt.P(c, s, -0.18f, -0.36f), cream);
        VectorArt.Tri(VectorArt.P(c, s, 0.52f, -0.12f), VectorArt.P(c, s, 0.54f, -0.84f), VectorArt.P(c, s, 0.08f, -0.34f), rufous);
        VectorArt.Tri(VectorArt.P(c, s, 0.44f, -0.22f), VectorArt.P(c, s, 0.46f, -0.68f), VectorArt.P(c, s, 0.18f, -0.36f), cream);

        // Sleek fox-like wolf face
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.06f), 0.54f * s, 0.44f * s, rufous);
        // Fluffy cream cheek & throat ruff
        VectorArt.Tri(VectorArt.P(c, s, -0.46f, 0.16f), VectorArt.P(c, s, 0.46f, 0.16f), VectorArt.P(c, s, 0f, 0.72f), cream);
        // Slender reddish muzzle bridge + dark nose tip
        VectorArt.Tri(VectorArt.P(c, s, -0.22f, 0.06f), VectorArt.P(c, s, 0.22f, 0.06f), VectorArt.P(c, s, 0f, 0.54f), rufousLight);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, 0.48f), 0.105f * s, maneDark);
        VectorArt.Smile(VectorArt.P(c, s, 0f, 0.54f), 0.13f * s, 0.06f * s, MathF.Max(1.2f, 0.035f * s), maneDark);

        // Warm golden wolf eyes
        VectorArt.CuteEye(VectorArt.P(c, s, -0.22f, 0.00f), 0.105f * s, 0f, 0f, irisColor: Theme.Yellow.Darken(0.1f));
        VectorArt.CuteEye(VectorArt.P(c, s, 0.22f, 0.00f), 0.105f * s, 0f, 0f, irisColor: Theme.Yellow.Darken(0.1f));
    }

    private static void DrawPreguica(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var sway = MathF.Sin(time * 1.6f) * 0.04f * s;
        var sc = c + new Vector2(sway, 0f);

        var fur = Theme.Hex(0x8C7B6B);
        var faceCream = Theme.Hex(0xF5E8D3);
        var mask = Theme.Hex(0x5E4B3B);

        // Leafy tree branch across the top!
        VectorArt.Capsule(VectorArt.P(c, s, -0.82f, -0.34f), VectorArt.P(c, s, 0.82f, -0.46f), 0.09f * s, Theme.Wood);
        VectorArt.Petal(VectorArt.P(c, s, 0.56f, -0.44f), 0.34f * s, 0.18f * s, -36f, Theme.Green);
        VectorArt.Petal(VectorArt.P(c, s, -0.60f, -0.36f), 0.30f * s, 0.16f * s, -145f, Theme.Green);

        // Cozy hugging sloth arms gripping the branch
        VectorArt.Capsule(VectorArt.P(sc, s, -0.34f, 0.18f), VectorArt.P(c, s, -0.44f, -0.36f), 0.12f * s, fur);
        VectorArt.Capsule(VectorArt.P(sc, s, 0.34f, 0.18f), VectorArt.P(c, s, 0.44f, -0.42f), 0.12f * s, fur);

        // Furry round sloth body & head
        Raylib.DrawEllipseV(VectorArt.P(sc, s, 0f, 0.32f), 0.44f * s, 0.38f * s, fur);
        Raylib.DrawEllipseV(VectorArt.P(sc, s, 0f, 0.12f), 0.46f * s, 0.38f * s, fur);
        // Creamy oval face & iconic brown sloth eye-mask patches!
        Raylib.DrawEllipseV(VectorArt.P(sc, s, 0f, 0.16f), 0.38f * s, 0.28f * s, faceCream);
        VectorArt.RotatedEllipse(VectorArt.P(sc, s, -0.20f, 0.14f), 0.16f * s, 0.11f * s, -16f, mask);
        VectorArt.RotatedEllipse(VectorArt.P(sc, s, 0.20f, 0.14f), 0.16f * s, 0.11f * s, 16f, mask);

        // Blissful smiling eyes, cute button nose & gentle sloth grin
        VectorArt.CuteEye(VectorArt.P(sc, s, -0.18f, 0.13f), 0.08f * s, 0f, 0f, happy: true);
        VectorArt.CuteEye(VectorArt.P(sc, s, 0.18f, 0.13f), 0.08f * s, 0f, 0f, happy: true);
        Raylib.DrawEllipseV(VectorArt.P(sc, s, 0f, 0.22f), 0.08f * s, 0.055f * s, mask);
        VectorArt.Smile(VectorArt.P(sc, s, 0f, 0.26f), 0.18f * s, 0.10f * s, MathF.Max(1.3f, 0.036f * s), mask);
    }

    private static void DrawSaci(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var skin = Theme.Hex(0x6E4427);
        var skinLight = Theme.Hex(0x8C5937);
        var capRed = Theme.Red;
        var capDark = Theme.Hex(0xB5282D);

        // Magical golden swirling whirlwind ("redemoinho") below Saci!
        var spin = MathF.Sin(time * 5f) * 0.06f;
        var swirlCol = Theme.Hex(0xE8C882);
        VectorArt.EllipseArc(VectorArt.P(c, s, spin, 0.68f), 0.34f * s, 0.10f * s, 0f, 340f, MathF.Max(1.5f, 0.048f * s), swirlCol, 14);
        VectorArt.EllipseArc(VectorArt.P(c, s, -spin, 0.54f), 0.48f * s, 0.12f * s, 10f, 350f, MathF.Max(1.5f, 0.048f * s), swirlCol.Lighten(0.18f), 14);
        VectorArt.Petal(VectorArt.P(c, s, -0.56f, 0.42f), 0.22f * s, 0.11f * s, -45f + (spin * 120f), Theme.Green);
        VectorArt.Petal(VectorArt.P(c, s, 0.56f, 0.36f), 0.22f * s, 0.11f * s, -135f - (spin * 120f), Theme.Green);

        // Red shorts & playful torso
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.38f), 0.44f * s, 0.36f * s, 0.35f, skin);
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.50f), 0.46f * s, 0.20f * s, 0.3f, capRed);

        // Warm smiling face
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.34f, 0.06f), 0.09f * s, skin);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.34f, 0.06f), 0.09f * s, skin);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, 0.04f), 0.36f * s, skin);
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.12f), 0.26f * s, 0.20f * s, skinLight.WithAlpha(0.35f));

        // Iconic bright red pointed Saci stocking cap ("gorro vermelho")!
        Span<Vector2> cap =
        [
            VectorArt.P(c, s, -0.38f, -0.10f),
            VectorArt.P(c, s, -0.12f, -0.78f),
            VectorArt.P(c, s, 0.42f, -0.68f),
            VectorArt.P(c, s, 0.58f, -0.44f),
            VectorArt.P(c, s, 0.38f, -0.10f),
        ];
        VectorArt.Poly(cap, capRed);
        // Cute drooping cap tip
        VectorArt.Petal(VectorArt.P(c, s, 0.34f, -0.60f), 0.34f * s, 0.20f * s, 26f, capDark);
        // Rolled cap brim
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, -0.12f), 0.80f * s, 0.16f * s, 0.55f, capDark);

        // Joyful playful eyes & big bright grin!
        VectorArt.CuteEye(VectorArt.P(c, s, -0.14f, 0.04f), 0.085f * s, 0.15f, -0.1f);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.14f, 0.04f), 0.085f * s, 0.15f, -0.1f, happy: true);
        VectorArt.Pie(VectorArt.P(c, s, 0f, 0.16f), 0.16f * s, 10f, 170f, Color.White, 10);
    }

    private static void DrawCurupira(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var skin = Theme.Hex(0xD49263);
        var flame = MathF.Sin(time * 7f) * 5f;

        // Forest-green leaf collar & tunic
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.56f), 0.62f * s, 0.34f * s, 0.4f, Theme.GreenDark);
        VectorArt.Petal(VectorArt.P(c, s, -0.26f, 0.40f), 0.34f * s, 0.18f * s, 130f, Theme.Green);
        VectorArt.Petal(VectorArt.P(c, s, 0f, 0.38f), 0.36f * s, 0.20f * s, 90f, Theme.Green.Lighten(0.12f));
        VectorArt.Petal(VectorArt.P(c, s, 0.26f, 0.40f), 0.34f * s, 0.18f * s, 50f, Theme.Green);

        // Blazing fiery red-orange Curupira flame hair!
        var hairBase = VectorArt.P(c, s, 0f, -0.06f);
        VectorArt.Petal(hairBase + new Vector2(-0.24f * s, 0f), 0.66f * s, 0.30f * s, -128f + flame, Theme.Red);
        VectorArt.Petal(hairBase + new Vector2(0.24f * s, 0f), 0.66f * s, 0.30f * s, -52f - flame, Theme.Red);
        VectorArt.Petal(hairBase + new Vector2(-0.10f * s, -0.04f * s), 0.78f * s, 0.34f * s, -104f - flame, Theme.Orange);
        VectorArt.Petal(hairBase + new Vector2(0.10f * s, -0.04f * s), 0.78f * s, 0.34f * s, -76f + flame, Theme.Orange);
        VectorArt.Petal(hairBase + new Vector2(0f, -0.08f * s), 0.64f * s, 0.26f * s, -90f + (flame * 0.6f), Theme.Yellow);

        // Warm smiling forest guardian face
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, 0.08f), 0.36f * s, skin);
        // Little flame bangs
        VectorArt.Tri(VectorArt.P(c, s, -0.28f, -0.14f), VectorArt.P(c, s, -0.04f, -0.22f), VectorArt.P(c, s, -0.14f, -0.02f), Theme.Red);
        VectorArt.Tri(VectorArt.P(c, s, 0.02f, -0.22f), VectorArt.P(c, s, 0.28f, -0.14f), VectorArt.P(c, s, 0.14f, -0.02f), Theme.Orange);

        // Bright emerald eyes & happy smile
        VectorArt.CuteEye(VectorArt.P(c, s, -0.14f, 0.08f), 0.085f * s, 0f, 0f, irisColor: Theme.Green);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.14f, 0.08f), 0.085f * s, 0f, 0f, irisColor: Theme.Green);
        VectorArt.Cheek(VectorArt.P(c, s, -0.22f, 0.20f), 0.07f * s, 0.04f * s, 0.45f);
        VectorArt.Cheek(VectorArt.P(c, s, 0.22f, 0.20f), 0.07f * s, 0.04f * s, 0.45f);
        VectorArt.Smile(VectorArt.P(c, s, 0f, 0.20f), 0.15f * s, 0.09f * s, MathF.Max(1.4f, 0.04f * s), Theme.Hex(0x6E3B22));
    }

    private static void DrawIara(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var hair = Theme.Hex(0x362218);
        var skin = Theme.Hex(0xE0A576);
        var tail = Theme.Sea;
        var tailDark = Theme.Hex(0x1B8F85);
        var sway = MathF.Sin(time * 2.5f) * 4f;

        // Flowing long dark Amazon river hair behind shoulders
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.08f, -0.04f), 0.44f * s, 0.54f * s, hair);

        // Shimmering curving turquoise mermaid tail + fin!
        VectorArt.BezierCurve(VectorArt.P(c, s, -0.06f, 0.28f), VectorArt.P(c, s, 0.04f, 0.64f), VectorArt.P(c, s, 0.42f, 0.52f), 0.26f * s, tail, 10);
        VectorArt.Petal(VectorArt.P(c, s, 0.40f, 0.50f), 0.38f * s, 0.20f * s, -42f + sway, tailDark);
        VectorArt.Petal(VectorArt.P(c, s, 0.40f, 0.50f), 0.36f * s, 0.20f * s, 14f + sway, tail);

        // Graceful torso & sea-shell top
        VectorArt.RoundedBox(VectorArt.P(c, s, -0.08f, 0.18f), 0.36f * s, 0.32f * s, 0.45f, skin);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.16f, 0.18f), 0.10f * s, Theme.Pink);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.00f, 0.18f), 0.10f * s, Theme.Pink);

        // Serene warm face
        var headC = VectorArt.P(c, s, -0.08f, -0.26f);
        Raylib.DrawCircleV(headC, 0.30f * s, skin);
        VectorArt.Pie(headC, 0.32f * s, 195f, 345f, hair, 14);

        // Iconic pink Vitória-régia river lily flower in her hair!
        var fl = VectorArt.P(c, s, 0.16f, -0.44f);
        VectorArt.Petal(fl, 0.22f * s, 0.14f * s, -135f, Theme.Pink);
        VectorArt.Petal(fl, 0.22f * s, 0.14f * s, -45f, Theme.Pink);
        VectorArt.Petal(fl, 0.22f * s, 0.14f * s, -90f, Theme.Pink.Lighten(0.25f));
        Raylib.DrawCircleV(fl, 0.06f * s, Theme.Yellow);

        // Sweet singing expression
        VectorArt.CuteEye(VectorArt.P(c, s, -0.18f, -0.24f), 0.07f * s, 0.15f, 0f);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.02f, -0.24f), 0.07f * s, 0.15f, 0f);
        VectorArt.Cheek(VectorArt.P(c, s, -0.22f, -0.14f), 0.06f * s, 0.04f * s, 0.45f);
        VectorArt.Smile(VectorArt.P(c, s, -0.08f, -0.14f), 0.11f * s, 0.07f * s, MathF.Max(1.2f, 0.035f * s), Theme.Hex(0x8C3A3A));
    }

    private static void DrawBoitata(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var flick = MathF.Sin(time * 8f) * 6f;

        // Warm luminous fire aura
        Raylib.DrawCircleV(c, 0.72f * s, Theme.Orange.WithAlpha(0.22f));

        // Flickering flame crest along the fire serpent's back!
        VectorArt.Petal(VectorArt.P(c, s, -0.34f, -0.24f), 0.42f * s, 0.20f * s, -120f + flick, Theme.Red);
        VectorArt.Petal(VectorArt.P(c, s, -0.10f, -0.42f), 0.46f * s, 0.22f * s, -90f - flick, Theme.Orange);
        VectorArt.Petal(VectorArt.P(c, s, 0.18f, -0.36f), 0.38f * s, 0.18f * s, -62f + flick, Theme.Yellow);
        VectorArt.Petal(VectorArt.P(c, s, -0.52f, 0.36f), 0.36f * s, 0.18f * s, 150f + flick, Theme.Orange);

        // Graceful S-curved fiery serpent body!
        VectorArt.BezierCurve(VectorArt.P(c, s, -0.56f, 0.56f), VectorArt.P(c, s, 0.42f, 0.74f), VectorArt.P(c, s, 0.18f, 0.24f), 0.24f * s, Theme.Red, 12);
        VectorArt.BezierCurve(VectorArt.P(c, s, 0.18f, 0.24f), VectorArt.P(c, s, -0.56f, -0.02f), VectorArt.P(c, s, 0.06f, -0.26f), 0.26f * s, Theme.Orange, 12);
        VectorArt.BezierCurve(VectorArt.P(c, s, -0.46f, 0.52f), VectorArt.P(c, s, 0.30f, 0.64f), VectorArt.P(c, s, 0.12f, 0.24f), 0.12f * s, Theme.Yellow, 10);

        // Cute friendly glowing serpent head!
        var headC = VectorArt.P(c, s, 0.24f, -0.24f);
        Raylib.DrawEllipseV(headC, 0.32f * s, 0.25f * s, Theme.Orange);
        Raylib.DrawEllipseV(headC + new Vector2(0.04f * s, -0.02f * s), 0.24f * s, 0.18f * s, Theme.Yellow);
        // Bright friendly golden eye & smile
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.26f, -0.28f), 0.105f * s, Theme.Hex(0xFFF6C2));
        VectorArt.CuteEye(VectorArt.P(c, s, 0.26f, -0.28f), 0.085f * s, 0.25f, 0f, irisColor: Theme.Orange);
        VectorArt.Smile(VectorArt.P(c, s, 0.36f, -0.16f), 0.12f * s, 0.06f * s, MathF.Max(1.2f, 0.035f * s), Theme.Red.Darken(0.25f));
    }

    private static void DrawBoiBumba(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var velvet = Theme.Hex(0x262B36);
        var horn = Theme.Hex(0xF5E3B3);
        var muzzle = Theme.Hex(0xF5D4C1);

        // Colorful Parintins embroidered manto collar at bottom!
        VectorArt.Pie(VectorArt.P(c, s, 0f, 0.38f), 0.62f * s, 10f, 170f, Theme.Red, 16);
        VectorArt.Arc(VectorArt.P(c, s, 0f, 0.38f), 0.52f * s, 18f, 162f, MathF.Max(1.8f, 0.08f * s), Theme.Yellow, 14);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.24f, 0.56f), 0.065f * s, Theme.Primary);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0f, 0.62f), 0.065f * s, Theme.Green);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.24f, 0.56f), 0.065f * s, Theme.Primary);

        // Festive colorful ribbons hanging from the curved horns!
        VectorArt.Capsule(VectorArt.P(c, s, -0.52f, -0.34f), VectorArt.P(c, s, -0.64f, 0.04f), 0.038f * s, Theme.Yellow);
        VectorArt.Capsule(VectorArt.P(c, s, -0.46f, -0.30f), VectorArt.P(c, s, -0.54f, 0.12f), 0.038f * s, Theme.Primary);
        VectorArt.Capsule(VectorArt.P(c, s, 0.52f, -0.34f), VectorArt.P(c, s, 0.64f, 0.04f), 0.038f * s, Theme.Green);
        VectorArt.Capsule(VectorArt.P(c, s, 0.46f, -0.30f), VectorArt.P(c, s, 0.54f, 0.12f), 0.038f * s, Theme.Pink);

        // Curved ivory bull horns & ears
        VectorArt.Crescent(VectorArt.P(c, s, -0.36f, -0.38f), 0.30f * s, 0.42f, 145f, 88f, horn, 12);
        VectorArt.Crescent(VectorArt.P(c, s, 0.36f, -0.38f), 0.30f * s, 0.42f, 35f, 88f, horn, 12);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, -0.50f, -0.14f), 0.18f * s, 0.10f * s, -22f, velvet);
        VectorArt.RotatedEllipse(VectorArt.P(c, s, 0.50f, -0.14f), 0.18f * s, 0.10f * s, 22f, velvet);

        // Velvet-black bull head + iconic golden star on forehead!
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, -0.02f), 0.46f * s, 0.44f * s, velvet);
        Shapes.DrawStar(VectorArt.P(c, s, 0f, -0.22f), 0.17f * s, Theme.Yellow);

        // Friendly warm muzzle & joyful eyes
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.28f), 0.42f * s, 0.24f * s, muzzle);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.14f, 0.22f), 0.05f * s, velvet);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.14f, 0.22f), 0.05f * s, velvet);
        VectorArt.Smile(VectorArt.P(c, s, 0f, 0.30f), 0.18f * s, 0.09f * s, MathF.Max(1.3f, 0.038f * s), velvet);
        VectorArt.CuteEye(VectorArt.P(c, s, -0.22f, 0.00f), 0.09f * s, 0f, 0f);
        VectorArt.CuteEye(VectorArt.P(c, s, 0.22f, 0.00f), 0.09f * s, 0f, 0f);
    }

    private static void DrawAcai(Vector2 c, float size)
    {
        var s = size * 0.5f;
        var acaiDeep = Theme.Hex(0x4E1B6E);
        var acaiMid = Theme.Hex(0x752EA3);
        var bowl = Theme.Hex(0xC97036);
        var bowlDark = Theme.Hex(0x944D20);

        VectorArt.SoftShadow(VectorArt.P(c, s, 0f, 0.72f), 0.56f * s, 0.11f * s);

        // Fresh little palm leaf behind bowl
        VectorArt.Petal(VectorArt.P(c, s, 0.26f, -0.18f), 0.48f * s, 0.20f * s, -42f, Theme.Green);

        // Creamy mound of deep-purple Amazonian açaí!
        Raylib.DrawEllipseV(VectorArt.P(c, s, 0f, 0.02f), 0.62f * s, 0.42f * s, acaiDeep);
        Raylib.DrawEllipseV(VectorArt.P(c, s, -0.04f, -0.06f), 0.52f * s, 0.32f * s, acaiMid);

        // Sunny banana slices & glossy dark açaí berries on top!
        var ban = Theme.Hex(0xFFF0A6);
        var banRim = Theme.Yellow;
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.24f, -0.14f), 0.14f * s, banRim);
        Raylib.DrawCircleV(VectorArt.P(c, s, -0.24f, -0.14f), 0.105f * s, ban);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.00f, -0.24f), 0.14f * s, banRim);
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.00f, -0.24f), 0.105f * s, ban);
        // Glossy berries
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.26f, -0.14f), 0.105f * s, acaiDeep.Darken(0.25f));
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.23f, -0.17f), 0.035f * s, Color.White.WithAlpha(0.65f));
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.12f, -0.04f), 0.095f * s, acaiDeep.Darken(0.25f));
        Raylib.DrawCircleV(VectorArt.P(c, s, 0.09f, -0.07f), 0.03f * s, Color.White.WithAlpha(0.65f));

        // Cozy terracotta/wooden bowl
        VectorArt.Pie(VectorArt.P(c, s, 0f, 0.08f), 0.72f * s, 0f, 180f, bowl, 20);
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.08f), 1.46f * s, 0.14f * s, 0.5f, bowlDark);
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.68f), 0.66f * s, 0.12f * s, 0.45f, bowlDark);
        VectorArt.Gloss(VectorArt.P(c, s, -0.32f, 0.34f), 0.12f * s, 0.06f * s, 26f, 0.28f);
    }

    private static void DrawSanfona(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        // Gentle accordion squeeze-and-expand rhythm!
        var squeeze = MathF.Sin(time * 3.6f) * 0.07f;
        var red = Theme.Red;
        var redDark = Theme.Hex(0xA8282D);
        var cream = Theme.Panel;
        var fold = Theme.Hex(0xA6A096);

        // Pleated accordion bellows in the center
        var bw = (0.72f + (squeeze * 2f)) * s;
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.06f), bw, 0.86f * s, 0.08f, cream, fold, MathF.Max(1.3f, 0.032f * s));
        for (var i = -2; i <= 2; i++)
        {
            var x = i * (0.12f + (squeeze * 0.3f));
            Raylib.DrawLineEx(VectorArt.P(c, s, x, -0.35f), VectorArt.P(c, s, x, 0.47f), MathF.Max(1.4f, 0.042f * s), fold);
        }

        // Left crimson bass box with golden buttons
        var lx = -0.46f - squeeze;
        VectorArt.RoundedBox(VectorArt.P(c, s, lx, 0.06f), 0.40f * s, 1.02f * s, 0.22f, red, redDark, MathF.Max(1.4f, 0.036f * s));
        for (var r = -1; r <= 1; r++)
        {
            Raylib.DrawCircleV(VectorArt.P(c, s, lx - 0.05f, 0.06f + (r * 0.22f)), 0.055f * s, Theme.Yellow);
            Raylib.DrawCircleV(VectorArt.P(c, s, lx + 0.08f, 0.06f + (r * 0.22f)), 0.045f * s, Color.White);
        }

        // Right crimson treble box with piano keyboard keys!
        var rx = 0.46f + squeeze;
        VectorArt.RoundedBox(VectorArt.P(c, s, rx, 0.06f), 0.42f * s, 1.02f * s, 0.22f, red, redDark, MathF.Max(1.4f, 0.036f * s));
        VectorArt.RoundedBox(VectorArt.P(c, s, rx + 0.08f, 0.06f), 0.20f * s, 0.82f * s, 0.12f, Color.White);
        for (var k = -2; k <= 2; k++)
        {
            var ky = 0.06f + (k * 0.15f);
            Raylib.DrawLineEx(VectorArt.P(c, s, rx - 0.01f, ky), VectorArt.P(c, s, rx + 0.17f, ky), MathF.Max(1f, 0.025f * s), Theme.Text);
            if (k is -2 or -1 or 1)
                VectorArt.RoundedBox(VectorArt.P(c, s, rx + 0.04f, ky + 0.07f), 0.11f * s, 0.075f * s, 0.2f, Theme.Text);
        }

        // Joyful little musical note floating above!
        var noteY = -0.62f + (MathF.Sin(time * 4.5f) * 0.05f);
        var nPos = VectorArt.P(c, s, 0.04f, noteY);
        Raylib.DrawEllipseV(nPos, 0.10f * s, 0.075f * s, Theme.Yellow.Darken(0.15f));
        VectorArt.Capsule(nPos + new Vector2(0.08f * s, 0f), nPos + new Vector2(0.08f * s, -0.26f * s), 0.026f * s, Theme.Yellow.Darken(0.15f));
        VectorArt.Capsule(nPos + new Vector2(0.08f * s, -0.26f * s), nPos + new Vector2(0.22f * s, -0.20f * s), 0.026f * s, Theme.Yellow.Darken(0.15f));
    }

    private static void DrawPaoDeQueijo(Vector2 c, float size, float time)
    {
        var s = size * 0.5f;
        var golden = Theme.Hex(0xF0B24C);
        var toasted = Theme.Hex(0xC97D24);
        var highlight = Theme.Hex(0xFFE094);
        var basket = Theme.Hex(0xB87E46);
        var basketDark = Theme.Hex(0x87572A);

        // Warm aroma wisps rising gently
        var w = MathF.Sin(time * 2.8f) * 0.06f;
        var stCol = Theme.Hex(0xC9B8A3).WithAlpha(0.7f);
        VectorArt.BezierCurve(VectorArt.P(c, s, -0.18f, -0.44f), VectorArt.P(c, s, -0.26f + w, -0.62f), VectorArt.P(c, s, -0.14f - w, -0.78f), MathF.Max(1.3f, 0.036f * s), stCol, 8);
        VectorArt.BezierCurve(VectorArt.P(c, s, 0.16f, -0.44f), VectorArt.P(c, s, 0.24f - w, -0.62f), VectorArt.P(c, s, 0.12f + w, -0.78f), MathF.Max(1.3f, 0.036f * s), stCol, 8);

        // Pile of 5 plump golden puffed Minas Gerais pães de queijo!
        ReadOnlySpan<(float X, float Y, float R)> rolls =
        [
            (-0.34f, 0.04f, 0.24f),
            (0.34f, 0.04f, 0.24f),
            (-0.18f, -0.18f, 0.24f),
            (0.18f, -0.18f, 0.24f),
            (0.00f, 0.06f, 0.26f),
        ];

        for (var i = 0; i < rolls.Length; i++)
        {
            var rp = VectorArt.P(c, s, rolls[i].X, rolls[i].Y);
            var rr = rolls[i].R * s;
            Raylib.DrawCircleV(rp, rr, toasted);
            Raylib.DrawCircleV(rp + new Vector2(-0.02f * s, -0.02f * s), rr * 0.88f, golden);
            Raylib.DrawCircleV(rp + new Vector2(-0.06f * s, -0.07f * s), rr * 0.42f, highlight);
            // Crispy toasted cheese spots
            Raylib.DrawCircleV(rp + new Vector2(0.06f * s, 0.02f * s), MathF.Max(1f, rr * 0.14f), toasted.WithAlpha(0.7f));
            Raylib.DrawCircleV(rp + new Vector2(-0.04f * s, 0.07f * s), MathF.Max(1f, rr * 0.12f), toasted.WithAlpha(0.65f));
        }

        // Red-and-white checkered napkin lining peeking over basket rim!
        for (var i = -3; i <= 3; i++)
        {
            var nx = i * 0.20f;
            VectorArt.Tri(
                VectorArt.P(c, s, nx - 0.11f, 0.16f),
                VectorArt.P(c, s, nx + 0.11f, 0.16f),
                VectorArt.P(c, s, nx, 0.34f),
                i % 2 == 0 ? Theme.Red : Color.White);
        }

        // Woven wicker basket
        Span<Vector2> bShape =
        [
            VectorArt.P(c, s, -0.72f, 0.16f),
            VectorArt.P(c, s, 0.72f, 0.16f),
            VectorArt.P(c, s, 0.54f, 0.72f),
            VectorArt.P(c, s, -0.54f, 0.72f),
        ];
        VectorArt.Poly(bShape, basket);
        // Basket weave lines
        var wt = MathF.Max(1.3f, 0.036f * s);
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.66f, 0.36f), VectorArt.P(c, s, 0.66f, 0.36f), wt, basketDark);
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.60f, 0.54f), VectorArt.P(c, s, 0.60f, 0.54f), wt, basketDark);
        Raylib.DrawLineEx(VectorArt.P(c, s, -0.26f, 0.18f), VectorArt.P(c, s, -0.20f, 0.70f), wt, basketDark);
        Raylib.DrawLineEx(VectorArt.P(c, s, 0.26f, 0.18f), VectorArt.P(c, s, 0.20f, 0.70f), wt, basketDark);
        VectorArt.RoundedBox(VectorArt.P(c, s, 0f, 0.18f), 1.50f * s, 0.13f * s, 0.5f, basketDark);
    }
}

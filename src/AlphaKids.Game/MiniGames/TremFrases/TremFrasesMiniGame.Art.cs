using System.Numerics;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.TremFrases;

/// <summary>
/// Peças pintadas de <c>mg_14</c>: trilho, locomotiva, vagões, fichas, vapor, a Lalá maquinista e a estação.
/// As palavras ficam em plaquinhas creme opacas, com a mesma letra e o mesmo tamanho do desenho vetorial.
/// </summary>
public sealed partial class TremFrasesMiniGame
{
    private const float OopsSeconds = 1.2f;
    private const float CheerSeconds = 1.1f;
    private const float RailY = 362f;          // onde as rodas encostam no trilho
    private const float LocoHeight = 114f;
    private const float LocoHalfWidth = 84.7f; // peça 257x173 na altura acima
    private const float TrackPeriod = 186.5f;  // seis dormentes da peça, para repetir sem emenda aparente
    private const float TrainLeft = 266f;      // até onde as plaquinhas podem chegar de cada lado
    private const float TrainRight = 1262f;

    private static readonly NineSliceMargins TileSlices = new(14, 14, 14, 14);
    private static readonly string[] SlotNumbers = ["1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "11", "12"];

    // Quatro estouros de confete atrás dos vagões e dos lados da figura, sem ampliar a peça além de ~1,2x
    private static readonly Vector2[] ConfettiSpots = [new(330f, 262f), new(500f, 228f), new(780f, 228f), new(950f, 262f)];

    private float _oopsTimer;
    private float _cheerTimer;
    private float _tilesRight;
    private float[] _slotTextWidths = [];
    private float[] _tileTextWidths = [];
    private float[] _plateWidths = [];
    private float[] _wagonCenters = []; // centro desenhado de cada vagão, sem o deslocamento da partida
    private float[] _wagonTargets = [];
    private int _layoutWords;

    private void ResetArtState(int slotCount, int tileCount)
    {
        _oopsTimer = 0f;
        _cheerTimer = 0f;
        _slotTextWidths = new float[slotCount];
        _tileTextWidths = new float[tileCount];
        _plateWidths = new float[_slotRects.Count];
        _wagonCenters = new float[_slotRects.Count];
        _wagonTargets = new float[_slotRects.Count];
        for (var i = 0; i < _slotRects.Count; i++)
            _wagonCenters[i] = _wagonTargets[i] = _slotRects[i].X + (_slotRects[i].Width * 0.5f);
        _layoutWords = -1;
        _tilesRight = 0f;
        foreach (var r in _tileRects)
            _tilesRight = MathF.Max(_tilesRight, r.X + r.Width);
    }

    // Enfeites da estação, atrás de tudo
    private static void DrawStationDecor(MiniGameStageArt art)
    {
        var bunting = art.Prop("mg_14_scenery_bunting");
        MiniGameStageArt.DrawStanding(bunting, new Vector2(176f, 232f), 54f);
        MiniGameStageArt.DrawStanding(bunting, new Vector2(1104f, 232f), 54f, mirror: true);
        // Abaixo do trilho (que cobriria o relógio) e fora do poleiro
        MiniGameStageArt.DrawStanding(art.Prop("mg_14_prop_clock"), new Vector2(36f, 514f), 120f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_14_prop_lever"), new Vector2(1238f, 470f), 66f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_14_scenery_bench"), new Vector2(1088f, 716f), 66f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_14_scenery_crates_suitcase"), new Vector2(1230f, 716f), 74f);
    }

    private static bool DrawArtTrack(MiniGameStageArt? art)
    {
        var track = art?.Prop("mg_14_scenery_track") ?? default;
        if (!track.IsAlive)
            return false;

        var part = new Rectangle(10f, 0f, TrackPeriod, 73f);
        for (var x = -20f; x < VirtualScreen.Width; x += TrackPeriod)
            Mg11To15ArtKit.Crop(track, part, new Rectangle(x, RailY - 59f, TrackPeriod + 0.5f, 73f));
        return true;
    }

    private static float WagonWidth(Rectangle slot) => MathF.Min(slot.Width + 10f, 160f);

    // Os vagões deslizam até o lugar quando uma palavra longa pede espaço
    private void GlideWagons(float dt)
    {
        var glide = 1f - MathF.Exp(-12f * dt);
        for (var i = 0; i < _wagonCenters.Length; i++)
            _wagonCenters[i] = float.Lerp(_wagonCenters[i], _wagonTargets[i], glide);
    }

    // Palavra longa afasta os vagões vizinhos, para as plaquinhas nunca se cobrirem. Vagão vazio não muda de
    // tamanho, então a posição não entrega qual palavra vem depois. Refaz só quando entra uma palavra.
    private void LayoutWagons()
    {
        var count = _plateWidths.Length;
        if (_layoutWords == _placedWords.Count || count == 0)
            return;

        _layoutWords = _placedWords.Count;
        for (var i = 0; i < count; i++)
        {
            var textWidth = 0f;
            if (i < _placedWords.Count)
            {
                if (_slotTextWidths[i] <= 0f)
                    _slotTextWidths[i] = Text.Measure(Text.FormatReading(_placedWords[i]), 26f, bold: true).X;
                textWidth = _slotTextWidths[i];
            }

            // A plaquinha acompanha a palavra: nunca estreita a ponto de deixar letra fora do creme
            var slot = _slotRects[i];
            _plateWidths[i] = MathF.Max(MathF.Min(MathF.Max(textWidth + 22f, WagonWidth(slot) * 0.76f), slot.Width + 6f), textWidth + 14f);
        }

        // Passo preferido é o do desenho original; o mínimo é o que separa duas plaquinhas
        var pitch = count > 1 ? _slotRects[1].X - _slotRects[0].X : 0f;
        var preferred = 0f;
        var slack = 0f;
        for (var i = 0; i + 1 < count; i++)
        {
            var required = ((_plateWidths[i] + _plateWidths[i + 1]) * 0.5f) + 4f;
            preferred += MathF.Max(pitch, required);
            slack += MathF.Max(pitch, required) - required;
        }

        var left = TrainLeft + (_plateWidths[0] * 0.5f);
        var right = TrainRight - (_plateWidths[count - 1] * 0.5f);
        var squeeze = slack > 0f ? Math.Clamp((preferred - (right - left)) / slack, 0f, 1f) : 0f;
        var span = preferred - (slack * squeeze);
        var x = MathF.Max(left, MathF.Min(_slotRects[0].X + (_slotRects[0].Width * 0.5f), right - span));
        for (var i = 0; i < count; i++)
        {
            _wagonTargets[i] = x;
            if (i + 1 >= count)
                break;

            var required = ((_plateWidths[i] + _plateWidths[i + 1]) * 0.5f) + 4f;
            var step = MathF.Max(pitch, required);
            x += step - ((step - required) * squeeze);
        }
    }

    // Locomotiva, tênder quando cabe entre ela e o primeiro vagão, e os engates entre os vagões
    private void DrawArtTrain(MiniGameStageArt art, ToonSprite loco, float chugX)
    {
        var couplingColor = Theme.Hex(0x3E4552);
        var previousRight = 182f + chugX + LocoHalfWidth - 6f;

        for (var i = 0; i < _wagonCenters.Length; i++)
        {
            var w = WagonWidth(_slotRects[i]);
            var left = _wagonCenters[i] + chugX - (w * 0.5f);
            var y = RailY - (w * (111f / 161f) * 0.32f);
            var gap = left - previousRight;

            var tender = i == 0 && gap >= 72f ? art.Prop("mg_14_prop_tender") : default;
            if (tender.IsAlive)
            {
                var width = MathF.Min(gap + 8f, 104f);
                Raylib.DrawLineEx(new Vector2(previousRight - 8f, y), new Vector2(left + 8f, y), 6f, couplingColor);
                MiniGameStageArt.DrawStanding(tender, new Vector2((previousRight + left) * 0.5f, RailY), width * (133f / 147f));
            }
            else if (gap > 1f)
            {
                Raylib.DrawLineEx(new Vector2(previousRight - 6f, y), new Vector2(left + 6f, y), 6f, couplingColor);
            }

            previousRight = left + w;
        }

        var bob = MathF.Sin(Time * 5.2f) * 1.2f;
        MiniGameStageArt.DrawStanding(loco, new Vector2(182f + chugX, RailY + MathF.Min(0f, bob)), LocoHeight);
    }

    // Vapor que sai da chaminé e some devagar (sem piscar); cresce um pouco a cada palavra certa
    private void DrawArtSteam(MiniGameStageArt art, float chugX)
    {
        var steam = art.Prop("mg_14_vfx_steam");
        var stack = new Vector2(182f + chugX - LocoHalfWidth + 49f, RailY - LocoHeight + 3f);
        var part = new Rectangle(0f, 0f, 107f, 73f);

        for (var p = 0; p < 2; p++)
        {
            var phase = ((Time * 0.42f) + (p * 0.5f)) % 1f;
            var scale = (0.42f + (0.42f * phase)) * (1f + (_whistlePulse * 0.22f));
            var alpha = MathF.Sin(phase * MathF.PI) * 0.92f;
            var origin = new Vector2(stack.X - (20f * scale), stack.Y - (73f * scale) - (phase * 8f));
            Mg11To15ArtKit.Crop(steam, part, new Rectangle(origin.X, origin.Y, 107f * scale, 73f * scale), alpha: alpha);
        }
    }

    // Vagão pintado com a plaquinha da palavra no painel
    private void DrawWagonSlot(ToonSprite wagon, int index, float chugX, bool filled, bool next, RadianceCascades2D? rc)
    {
        if (index >= _wagonCenters.Length)
            return;

        var w = WagonWidth(_slotRects[index]);
        var h = w * (111f / 161f);
        var cx = _wagonCenters[index] + chugX;
        MiniGameStageArt.DrawStanding(wagon, new Vector2(cx, RailY), h);

        var plateW = _plateWidths[index];
        var plate = new Rectangle(cx - (plateW * 0.5f), RailY - h + (h * 0.31f) - 23f, plateW, 46f);
        var fill = filled ? Theme.Hex(0xFFF6D6) : next ? Theme.Hex(0xFFF3C4) : Theme.Panel;
        var border = filled ? Theme.Green : next ? Theme.Orange : Theme.Hex(0x9E7B56);
        Shapes.DrawCard(plate, fill, border, 0.3f, next ? 4f : 3f);

        if (next)
            rc?.AddEmitter(new Vector2(cx, plate.Y + (plate.Height * 0.5f)), 110f, Theme.Yellow, 0.78f);

        if (filled)
            Text.DrawInRect(Text.FormatReading(_placedWords[index]), plate, 26f, Theme.Text, bold: true);
        else if (index < SlotNumbers.Length)
            Text.DrawCentered(SlotNumbers[index], cx, plate.Y + (plate.Height * 0.5f), 28f, next ? Theme.Orange.Darken(0.55f) : Theme.Hex(0x5A3B1E), bold: true);
    }

    // Ficha pintada sobre o corpo tátil; palavra muito longa ganha uma base creme para não encostar na madeira
    private void DrawArtTile(ToonSprite tile, int index, string word, Rectangle vis, float alpha, bool hinted)
    {
        Mg11To15ArtKit.Slice(tile, TileSlices, Mg11To15ArtKit.Inset(vis, -2f, -2f), alpha);

        if (index < _tileTextWidths.Length)
        {
            if (_tileTextWidths[index] <= 0f)
                _tileTextWidths[index] = Text.Measure(word, 27f, bold: true).X;
            if (_tileTextWidths[index] > vis.Width - 28f)
                Mg11To15ArtKit.Plate(new Rectangle(vis.X + 3f, vis.Y + (vis.Height * 0.5f) - 22f, vis.Width - 6f, 44f), Mg11To15ArtKit.Cream, alpha);
        }

        if (hinted)
            Raylib.DrawRectangleRoundedLinesEx(vis, 0.3f, 10, 4f, Theme.Orange);
    }

    // Festa atrás dos vagões (a frase montada continua legível)
    private void DrawCelebrationBehind(MiniGameStageArt art)
    {
        if (!IsCompleting || RevealedAnswer)
            return;

        var size = 136f * MathF.Min(1f, 0.55f + (_trainChugOffset / 90f));
        var confetti = art.Prop("mg_14_vfx_confetti_burst");
        for (var i = 0; i < ConfettiSpots.Length; i++)
        {
            var spot = ConfettiSpots[i];
            MiniGameStageArt.DrawFit(confetti, new Rectangle(spot.X - (size * 0.5f), spot.Y - (size * 0.5f), size, size), mirror: (i & 1) != 0);
        }
    }

    // Lalá maquinista: bandeira à espera, pulinho a cada palavra certa, confere o relógio com calma no erro
    private void DrawConductor(MiniGameStageArt art)
    {
        if (IsCompleting && !RevealedAnswer)
            MiniGameStageArt.DrawFit(art.Prop("mg_14_vfx_success_check"), new Rectangle(704f, 178f, 70f, 70f));

        if (SuppressStaticLalaHost)
            return;

        // Com nove fichas em duas fileiras largas o canto de baixo fica ocupado: ela sobe para a plataforma
        var side = _tilesRight <= 1100f;
        var feet = side ? new Vector2(1184f, 616f) : new Vector2(1202f, 254f);
        var height = side ? 120f : 88f;

        if (IsCompleting && !RevealedAnswer)
        {
            var hop = MathF.Abs(MathF.Sin(Time * 6f)) * 7f * Motion;
            MiniGameStageArt.DrawStanding(art.Prop("mg_14_pose_lala_celebrate"), new Vector2(feet.X, feet.Y - hop), height + 6f);
        }
        else if (_oopsTimer > 0f)
        {
            var bounds = new Rectangle(feet.X - (height * 0.5f), feet.Y - height, height, height);
            MiniGameStageArt.DrawFit(art.Prop("mg_14_host_lala_conductor"), bounds, 1f, MathF.Sin(Time * 5f) * 3.5f * Motion, mirror: true);
        }
        else if (_cheerTimer > 0f)
        {
            MiniGameStageArt.DrawStanding(art.Prop("mg_14_pose_lala_celebrate"), feet, height);
        }
        else
        {
            MiniGameStageArt.DrawStanding(art.Prop("mg_14_pose_lala_flag"), feet, height);
        }
    }
}

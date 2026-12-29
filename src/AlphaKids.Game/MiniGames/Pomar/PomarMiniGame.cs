using System.Numerics;
using AlphaKids.Domain.Exercises;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames.Pomar;

/// <summary>
/// Minigame 2: Pomar do Cajueiro (<see cref="ExerciseType.SyllableHunt"/>).
/// A lush Brazilian cashew tree canopy holds ripe tropical fruits (caju, manga, goiaba) carrying syllables;
/// tapping the matching fruit drops it joyfully into the woven wicker harvest basket.
/// </summary>
[MiniGame(ExerciseType.SyllableHunt)]
public sealed class PomarMiniGame : MiniGameBase
{
    private static readonly Vector2 BasketCenter = new(968f, 572f);

    // Fruta pintada por posição (mesma rotação de espécies da vetorial, caju vermelho e amarelo alternados)
    private static readonly FruitArt[] FruitArts =
    [
        new("mg_02_fruit_cashew_red", new Vector2(36.5f, -0.8f), new Vector2(7.5f, -78.5f)),
        new("mg_02_fruit_mango", new Vector2(38.8f, 12.5f), new Vector2(22.5f, -75f)),
        new("mg_02_fruit_guava", new Vector2(38f, 13.8f), new Vector2(13f, -71.5f)),
        new("mg_02_fruit_cashew_yellow", new Vector2(35.3f, -1f), new Vector2(8.8f, -78.5f)),
        new("mg_02_fruit_mango", new Vector2(38.8f, 12.5f), new Vector2(22.5f, -75f)),
        new("mg_02_fruit_guava", new Vector2(38f, 13.8f), new Vector2(13f, -71.5f)),
    ];

    private const float FruitArtScale = 0.94f;

    // A etiqueta com a sílaba fica um pouco à direita do centro do toque; a borda dela vai no máximo até TagReach
    // (com o destaque de 1,11x continua dentro do círculo de 64 px)
    private const float TagShiftX = 25.5f;
    private const float TagReach = 57f;

    // Camadas da copa (x, y, raio): fundo com contorno, meio e brilhos
    private static readonly Vector3[] CanopyBack =
    [
        new(445f, 318f, 122f), new(585f, 268f, 132f), new(755f, 248f, 144f), new(930f, 266f, 136f),
        new(1070f, 326f, 124f), new(560f, 396f, 116f), new(760f, 396f, 124f), new(960f, 396f, 118f),
    ];

    private static readonly Vector3[] CanopyMidPuffs =
    [
        new(465f, 314f, 96f), new(615f, 266f, 104f), new(775f, 252f, 112f), new(945f, 272f, 104f),
        new(1055f, 332f, 92f), new(585f, 384f, 90f), new(775f, 384f, 96f), new(955f, 384f, 92f),
    ];

    private static readonly Vector3[] CanopyLightPuffs =
    [
        new(505f, 280f, 54f), new(685f, 232f, 66f), new(880f, 238f, 62f), new(1030f, 298f, 50f),
    ];

    // Recortes das folhas soltas dentro de mg_02_vfx_leaves_twig_fall (coordenadas lógicas da peça)
    private static readonly Rectangle[] LeafCrops =
    [
        new(101.5f, 3.5f, 27f, 22.5f),
        new(134f, 11f, 33f, 34.5f),
        new(62f, 30f, 34.5f, 32.5f),
        new(27.5f, 57.5f, 33.5f, 31f),
    ];

    private static readonly LeafStamp[] CanopyLeaves = BuildCanopyLeaves();

    private readonly List<FruitItem> _fruits = [];
    private bool _harvesting;
    private float _basketBounce;
    private float _hintSparkleTimer;
    private float _surprisedTimer;
    private float _leavesTimer;
    private Vector2 _leavesPos;
    private float _splashTimer;

    protected override int StageArtNumber => 2;

    protected override void OnStart()
    {
        _fruits.Clear();
        _harvesting = false;
        _basketBounce = 0f;
        _hintSparkleTimer = 0f;
        _surprisedTimer = 0f;
        _leavesTimer = 0f;
        _splashTimer = 0f;

        var count = Exercise.Options.Count;
        if (count == 0) return;

        var positions = ComputeCanopyPositions(count);

        for (var i = 0; i < count; i++)
        {
            var opt = Exercise.Options[i];
            var fruit = new FruitItem
            {
                Option = opt,
                Kind = (FruitKind)(i % 3),
                ArtSlot = i % FruitArts.Length,
                AnchorPos = positions[i],
                CurrentPos = positions[i],
                Phase = (i * 1.28f) + 0.3f,
                Radius = 56f,
                EntryScale = 0f,
                HoverScale = 1f,
                Alpha = 1f,
            };
            _fruits.Add(fruit);

            var captured = fruit;
            Timeline.Tween(
                duration: 0.48f,
                onStep: v => captured.EntryScale = v,
                ease: Easing.OutBack,
                delaySeconds: i * 0.06f);
        }
    }

    protected override void OnUpdate(float dt)
    {
        if (_basketBounce > 0f)
            _basketBounce = MathF.Max(0f, _basketBounce - (dt * 2.8f));

        _surprisedTimer = MathF.Max(0f, _surprisedTimer - dt);
        _leavesTimer = MathF.Max(0f, _leavesTimer - dt);
        _splashTimer = MathF.Max(0f, _splashTimer - dt);

        if (HintActive && !IsCompleting && !_harvesting)
        {
            _hintSparkleTimer += dt;
            if (_hintSparkleTimer >= 0.5f)
            {
                _hintSparkleTimer = 0f;
                foreach (var f in _fruits)
                {
                    if (f.Option.IsCorrect && f.State == FruitState.Hanging)
                        Particles.BurstSparkles(f.CurrentPos, Theme.Yellow, count: 6, spread: 85f);
                }
            }
        }

        for (var i = 0; i < _fruits.Count; i++)
        {
            var f = _fruits[i];

            switch (f.State)
            {
                case FruitState.Hanging:
                {
                    var swayAngle = MathF.Sin((Time * 1.85f) + f.Phase) * 0.08f * Motion;
                    var swayX = MathF.Sin(swayAngle) * 32f;
                    var swayY = Motion > 0f ? MathF.Abs(MathF.Cos((Time * 1.85f) + f.Phase)) * 3f : 0f;
                    f.CurrentPos = f.AnchorPos + new Vector2(swayX, swayY);
                    f.RotationDeg = swayAngle * 65f;

                    var eliminated = EliminatedOptionIds.Contains(f.Option.Id);
                    var interactive = !IsCompleting && !_harvesting && !eliminated && f.EntryScale > 0.65f;
                    var hitRadius = f.Radius + 8f;
                    var hovered = interactive && Input.IsHoverCircle(f.CurrentPos, hitRadius);
                    var targetHover = hovered ? 1.11f : 1.0f;
                    f.HoverScale += (targetHover - f.HoverScale) * MathF.Min(1f, dt * 14f);
                    f.IsHovered = hovered;

                    if (interactive && Input.ClickedInCircle(f.CurrentPos, hitRadius))
                        HandleFruitClick(f);
                    break;
                }

                case FruitState.Harvesting:
                {
                    f.AnimTimer += dt;
                    var t = Math.Clamp(f.AnimTimer / 0.56f, 0f, 1f);
                    var start = f.AnimStartPos;
                    var target = BasketCenter + new Vector2(0, -34f);

                    // Joyful curved horizontal glide with OutBounce landing into basket
                    var x = Easing.Lerp(start.X, target.X, Easing.OutQuad(t));
                    var bounceY = Easing.Lerp(start.Y, target.Y, Easing.OutBounce(t));
                    var popArc = -MathF.Sin(Math.Clamp(t * 1.6f, 0f, 1f) * MathF.PI) * 44f * (1f - t);

                    f.CurrentPos = new Vector2(x, bounceY + popArc);
                    f.RotationDeg = Easing.Lerp(0f, 24f, t) * MathF.Sin(t * MathF.PI);
                    f.HoverScale = Easing.Lerp(1.1f, 0.86f, t);

                    f.TrailTimer += dt;
                    if (f.TrailTimer >= 0.08f)
                    {
                        f.TrailTimer = 0f;
                        Particles.BurstSparkles(f.CurrentPos, Theme.Yellow, count: 4, spread: 55f);
                    }

                    if (t >= 1f)
                    {
                        f.State = FruitState.InBasket;
                        f.CurrentPos = target;
                        f.RotationDeg = -8f;
                        _basketBounce = 1f;
                        _splashTimer = 0.7f;
                        Particles.BurstSparkles(BasketCenter + new Vector2(0, -24f), Theme.Yellow, count: 18, spread: 140f);
                        RecordCorrect(BasketCenter + new Vector2(0, -24f));
                    }
                    break;
                }

                case FruitState.ShakingWrong:
                {
                    f.AnimTimer += dt;
                    var shakeT = f.AnimTimer / 0.24f;
                    var wobble = MathF.Sin(f.AnimTimer * 16f) * 10f * (1f - Math.Clamp(shakeT, 0f, 1f)) * Motion;
                    f.CurrentPos = f.AnchorPos + new Vector2(wobble, 0f);
                    f.RotationDeg = MathF.Sin(f.AnimTimer * 16f) * 14f * Motion;

                    if (f.AnimTimer >= 0.24f)
                    {
                        f.State = FruitState.DroppingWrong;
                        f.AnimTimer = 0f;
                        f.FallVelocityY = 40f;
                    }
                    break;
                }

                case FruitState.DroppingWrong:
                {
                    f.FallVelocityY += 540f * dt;
                    f.CurrentPos += new Vector2(0, f.FallVelocityY * dt);
                    f.RotationDeg += 85f * dt;
                    f.Alpha = MathF.Max(0f, f.Alpha - (dt * 1.75f));
                    break;
                }

                case FruitState.InBasket:
                {
                    var bounceOffset = -MathF.Sin(_basketBounce * MathF.PI) * 14f;
                    f.CurrentPos = BasketCenter + new Vector2(0, -34f + bounceOffset);
                    break;
                }
            }
        }
    }

    private void HandleFruitClick(FruitItem fruit)
    {
        Services.Sfx.Play(SfxId.Pop);

        if (fruit.Option.IsCorrect)
        {
            _harvesting = true;
            fruit.State = FruitState.Harvesting;
            fruit.AnimTimer = 0f;
            fruit.TrailTimer = 0f;
            fruit.AnimStartPos = fruit.CurrentPos;
            Particles.BurstSparkles(fruit.CurrentPos, Theme.Yellow, count: 12, spread: 90f);
            ShakeLeaves(fruit.AnchorPos);
            return;
        }

        // Wrong fruit shakes gently on the branch then drops softly & fades
        fruit.State = FruitState.ShakingWrong;
        fruit.AnimTimer = 0f;
        ShakeLeaves(fruit.AnchorPos);
        if (!RecordWrong(fruit.Option.Text, fruit.Option.Id))
            _surprisedTimer = 1.2f;
    }

    private void ShakeLeaves(Vector2 anchor)
    {
        _leavesPos = anchor + new Vector2(0f, -40f);
        _leavesTimer = 0.8f;
    }

    protected override Vector2? GetHintTargetPosition()
    {
        foreach (var f in _fruits)
        {
            if (f.Option.IsCorrect && f.State == FruitState.Hanging && !EliminatedOptionIds.Contains(f.Option.Id))
                return f.CurrentPos;
        }

        return null;
    }

    protected override void OnRevealAnswer()
    {
        foreach (var f in _fruits)
        {
            if (f.Option.IsCorrect)
            {
                Particles.BurstSparkles(f.CurrentPos, Theme.Yellow, count: 22, spread: 130f);
            }
            else if (f.State == FruitState.Hanging)
            {
                f.State = FruitState.DroppingWrong;
                f.FallVelocityY = 20f;
            }
        }
    }

    protected override void OnDraw()
    {
        DrawCajueiroTree();
        DrawOrchardDecor();
        DrawHost();
        DrawInstructionBar();
        DrawWoodenSign();
        DrawFallingLeaves();

        // Draw hanging and dropping fruits behind the basket rim
        foreach (var f in _fruits)
        {
            if (f.State == FruitState.InBasket || f.Alpha <= 0.02f) continue;
            DrawFruit(f);
        }

        DrawBasket();
        DrawOrchardEffects();
    }

    // Galhos floridos, escada e caixas de caju em volta da árvore (nunca sobre as frutas)
    private void DrawOrchardDecor()
    {
        if (StageArt is not { } art) return;

        var branch = art.Prop("mg_02_scenery_branch_flowering");
        MiniGameStageArt.DrawStanding(branch, new Vector2(1204f, 332f), 126f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_02_prop_ladder"), new Vector2(640f, 620f), 130f);
        MiniGameStageArt.DrawStanding(art.Prop("mg_02_prop_cashew_crates"), new Vector2(1190f, 716f), 118f);
    }

    // Lalá de cena sobre as caixas: segura a cesta na espera, comemora no acerto e se espanta de leve no erro
    private void DrawHost()
    {
        if (SuppressStaticLalaHost || StageArt is not { } art) return;

        var feet = new Vector2(1192f, 604f - (MathF.Abs(MathF.Sin(Time * 2.4f)) * 4f * Motion));
        if (IsCompleting && !RevealedAnswer
            && MiniGameStageArt.DrawStanding(art.Prop("mg_02_host_lala_cheer"), feet, 126f))
        {
            return;
        }

        if (_surprisedTimer > 0f
            && MiniGameStageArt.DrawStanding(art.Prop("mg_02_pose_lala_surprised_drop"), feet, 122f))
        {
            return;
        }

        MiniGameStageArt.DrawStanding(art.Prop("mg_02_pose_lala_fruit_basket"), feet, 128f);
    }

    // As folhas caem atrás das frutas, para nunca cobrir as sílabas das etiquetas
    private void DrawFallingLeaves()
    {
        if (StageArt is not { } art || _leavesTimer <= 0f) return;

        var k = 1f - (_leavesTimer / 0.8f);
        var leaves = art.Prop("mg_02_vfx_leaves_twig_fall");
        leaves.Draw(_leavesPos + new Vector2(0f, 70f * k * k), 0.9f, 8f * k, Color.White.WithAlpha(1f - (k * k)));
    }

    private void DrawOrchardEffects()
    {
        if (StageArt is not { } art) return;

        if (_splashTimer > 0f)
        {
            var k = 1f - (_splashTimer / 0.7f);
            var alpha = 1f - (k * k);
            var center = BasketCenter + new Vector2(0f, -40f);
            art.Prop("mg_02_vfx_juice_splash").Draw(center + new Vector2(0f, 16f), Easing.Lerp(0.8f, 1.15f, Easing.OutCubic(k)), 0f, Color.White.WithAlpha(alpha));
            art.Prop("mg_02_vfx_sparkles").Draw(center + new Vector2(0f, -30f - (20f * k)), 1.1f, k * 40f, Color.White.WithAlpha(alpha));
        }
    }

    private void DrawCajueiroTree()
    {
        // Com a arte, a copa e o tronco ganham contorno, folhas pintadas e galhos; sem ela, o desenho vetorial
        var leaves = StageArt?.Prop("mg_02_vfx_leaves_twig_fall") ?? default;
        if (leaves.IsAlive)
        {
            DrawPaintedCajueiro(leaves);
            return;
        }

        // Soft sunlit orchard hillside behind trunk & basket
        Raylib.DrawEllipseV(new Vector2(740f, 648f), 640f, 118f, Theme.Green.Darken(0.14f).WithAlpha(0.75f));
        Raylib.DrawEllipseV(new Vector2(960f, 650f), 380f, 92f, Theme.Green.WithAlpha(0.65f));

        // Storybook curved cajueiro trunk
        var trunkDark = Theme.Wood.Darken(0.20f);
        var trunkLight = Theme.Wood.Lighten(0.12f);

        // Roots flare
        Raylib.DrawEllipseV(new Vector2(735f, 595f), 88f, 24f, trunkDark);
        // Main trunk body
        Raylib.DrawRectangleRounded(new Rectangle(685f, 365f, 98f, 232f), 0.25f, 10, Theme.Wood);
        Raylib.DrawRectangleRounded(new Rectangle(702f, 375f, 24f, 210f), 0.4f, 8, trunkLight.WithAlpha(0.45f));
        Raylib.DrawRectangleRounded(new Rectangle(756f, 375f, 20f, 210f), 0.4f, 8, trunkDark.WithAlpha(0.45f));

        // Spreading gnarled branches into the canopy
        Raylib.DrawLineEx(new Vector2(715f, 415f), new Vector2(495f, 345f), 26f, Theme.Wood);
        Raylib.DrawLineEx(new Vector2(755f, 410f), new Vector2(985f, 340f), 26f, Theme.Wood);
        Raylib.DrawLineEx(new Vector2(735f, 385f), new Vector2(740f, 270f), 22f, trunkDark);

        // Back foliage layer (deep tropical green)
        var canopyDark = Theme.Forest.Darken(0.22f);
        var sway = MathF.Sin(Time * 1.2f) * 3.5f * Motion;
        Raylib.DrawCircleV(new Vector2(445f + sway, 318f), 122f, canopyDark);
        Raylib.DrawCircleV(new Vector2(585f + sway, 268f), 132f, canopyDark);
        Raylib.DrawCircleV(new Vector2(755f + sway, 248f), 144f, canopyDark);
        Raylib.DrawCircleV(new Vector2(930f + sway, 266f), 136f, canopyDark);
        Raylib.DrawCircleV(new Vector2(1070f + sway, 326f), 124f, canopyDark);
        Raylib.DrawCircleV(new Vector2(560f + sway, 396f), 116f, canopyDark);
        Raylib.DrawCircleV(new Vector2(760f + sway, 396f), 124f, canopyDark);
        Raylib.DrawCircleV(new Vector2(960f + sway, 396f), 118f, canopyDark);

        // Middle foliage layer (rich Amazonian emerald)
        var canopyMid = Theme.Forest;
        Raylib.DrawCircleV(new Vector2(465f + sway, 314f), 108f, canopyMid);
        Raylib.DrawCircleV(new Vector2(615f + sway, 266f), 118f, canopyMid);
        Raylib.DrawCircleV(new Vector2(775f + sway, 252f), 126f, canopyMid);
        Raylib.DrawCircleV(new Vector2(945f + sway, 272f), 118f, canopyMid);
        Raylib.DrawCircleV(new Vector2(1055f + sway, 332f), 104f, canopyMid);
        Raylib.DrawCircleV(new Vector2(585f + sway, 384f), 102f, canopyMid);
        Raylib.DrawCircleV(new Vector2(775f + sway, 384f), 108f, canopyMid);
        Raylib.DrawCircleV(new Vector2(955f + sway, 384f), 104f, canopyMid);

        // Top sunlit leaf puffs
        var canopyLight = Theme.Green.Lighten(0.06f);
        Raylib.DrawCircleV(new Vector2(505f + sway, 286f), 64f, canopyLight.WithAlpha(0.75f));
        Raylib.DrawCircleV(new Vector2(685f + sway, 240f), 74f, canopyLight.WithAlpha(0.75f));
        Raylib.DrawCircleV(new Vector2(880f + sway, 246f), 70f, canopyLight.WithAlpha(0.75f));
        Raylib.DrawCircleV(new Vector2(1025f + sway, 298f), 58f, canopyLight.WithAlpha(0.7f));
        Raylib.DrawCircleV(new Vector2(665f + sway, 360f), 56f, canopyLight.WithAlpha(0.55f));
        Raylib.DrawCircleV(new Vector2(875f + sway, 362f), 58f, canopyLight.WithAlpha(0.55f));
    }

    // Cajueiro 100% pintado (mg_polish: tronco esculpido + copa tropical frondosa); recua para o recorte cartum se faltar
    private void DrawPaintedCajueiro(ToonSprite leaves)
    {
        var ink = ToonPalette.Ink;
        var sway = MathF.Sin(Time * 1.2f) * 3.5f * Motion;

        // O fundo pintado já traz o chão
        if (StageArt is not { HasBackdrop: true })
            Raylib.DrawEllipseV(new Vector2(740f, 648f), 640f, 118f, Theme.Green.Darken(0.14f).WithAlpha(0.75f));

        var paintedTrunk = StageArt?.Prop("mg_02_tree_trunk") ?? default;
        var paintedCanopy = StageArt?.Prop("mg_02_tree_canopy") ?? default;
        if (paintedTrunk.IsAlive && paintedCanopy.IsAlive)
        {
            // Ramo florido pintado que liga a copa ao topo da placa "Ouvir sílaba" (zero traço vetorial)
            if ((StageArt?.Prop("mg_02_prop_sign_hanging") ?? default).IsAlive)
            {
                var floweringBranch = StageArt?.Prop("mg_02_scenery_branch_flowering") ?? default;
                if (floweringBranch.IsAlive)
                {
                    floweringBranch.Draw(new Vector2(236f, 256f), new Vector2(-0.72f, 0.72f), 16f, Color.White);
                    floweringBranch.Draw(new Vector2(334f, 264f), new Vector2(-0.62f, 0.62f), -8f, Color.White);
                }
            }

            MiniGameStageArt.DrawStanding(paintedTrunk, new Vector2(738f, 646f), 322f);
            MiniGameStageArt.DrawFit(paintedCanopy, new Rectangle(310f + sway, 104f, 896f, 384f));
            return;
        }

        var trunkDark = Theme.Wood.Darken(0.28f);
        var trunkLight = Theme.Wood.Lighten(0.14f);

        // Contorno do tronco e dos galhos
        Raylib.DrawEllipseV(new Vector2(735f, 595f), 93f, 28f, ink);
        Raylib.DrawRectangleRounded(new Rectangle(680f, 360f, 108f, 240f), 0.25f, 10, ink);
        Raylib.DrawLineEx(new Vector2(715f, 415f), new Vector2(492f, 343f), 34f, ink);
        Raylib.DrawLineEx(new Vector2(755f, 410f), new Vector2(988f, 338f), 34f, ink);

        Raylib.DrawEllipseV(new Vector2(735f, 595f), 87f, 23f, trunkDark);
        Raylib.DrawRectangleRounded(new Rectangle(685f, 365f, 98f, 232f), 0.25f, 10, Theme.Wood);
        Raylib.DrawRectangleRounded(new Rectangle(699f, 378f, 20f, 204f), 0.5f, 8, trunkLight.WithAlpha(0.55f));
        Raylib.DrawRectangleRounded(new Rectangle(754f, 378f, 22f, 204f), 0.5f, 8, trunkDark.WithAlpha(0.6f));
        Raylib.DrawLineEx(new Vector2(728f, 452f), new Vector2(734f, 512f), 4f, trunkDark);
        Raylib.DrawLineEx(new Vector2(744f, 496f), new Vector2(741f, 574f), 4f, trunkDark);
        Raylib.DrawLineEx(new Vector2(712f, 520f), new Vector2(716f, 566f), 3f, trunkDark);
        Raylib.DrawEllipseV(new Vector2(752f, 462f), 7f, 11f, ink);
        Raylib.DrawEllipseV(new Vector2(752f, 462f), 4f, 7f, trunkDark);
        Raylib.DrawLineEx(new Vector2(715f, 415f), new Vector2(495f, 345f), 26f, Theme.Wood);
        Raylib.DrawLineEx(new Vector2(755f, 410f), new Vector2(985f, 340f), 26f, Theme.Wood);

        // Galho que sai da copa, afina até a ponta florida e segura as cordas da placa
        if ((StageArt?.Prop("mg_02_prop_sign_hanging") ?? default).IsAlive)
        {
            DrawTaperedBranch(new Vector2(420f, 282f), new Vector2(84f, 252f), 15f, 6f, 4f, ink);
            DrawTaperedBranch(new Vector2(420f, 282f), new Vector2(84f, 252f), 15f, 6f, 0f, Theme.Wood);
            DrawLeaf(leaves, 2, new Vector2(290f, 244f), 210f, 1f, Color.White);
            DrawLeaf(leaves, 3, new Vector2(222f, 238f), 160f, 0.95f, Color.White);
            DrawLeaf(leaves, 1, new Vector2(256f, 274f), 40f, 0.9f, Color.White);
        }

        var deep = new Color((byte)54, (byte)94, (byte)42, (byte)255);
        var mid = new Color((byte)74, (byte)118, (byte)48, (byte)255);
        var light = new Color((byte)98, (byte)142, (byte)56, (byte)255);

        foreach (var c in CanopyBack)
            DrawScallop(new Vector2(c.X + sway, c.Y), c.Z, 5f, ink);
        foreach (var c in CanopyBack)
            DrawScallop(new Vector2(c.X + sway, c.Y), c.Z, 0f, deep);
        foreach (var c in CanopyMidPuffs)
            DrawScallop(new Vector2(c.X + sway, c.Y), c.Z, 0f, mid);
        foreach (var c in CanopyLightPuffs)
            DrawScallop(new Vector2(c.X + sway, c.Y), c.Z, 0f, light.WithAlpha(0.8f));

        foreach (var stamp in CanopyLeaves)
            DrawLeaf(leaves, stamp.Crop, new Vector2(stamp.X + sway, stamp.Y), stamp.Rotation, stamp.Scale, stamp.Shade);
    }

    // Galho levemente curvo que afina (raio de "thick" a "thin"), feito de discos sobrepostos
    private static void DrawTaperedBranch(Vector2 from, Vector2 to, float thick, float thin, float grow, Color color)
    {
        const int Steps = 56;
        for (var i = 0; i <= Steps; i++)
        {
            var t = i / (float)Steps;
            var at = Vector2.Lerp(from, to, t) + new Vector2(0f, -MathF.Sin(t * MathF.PI) * 16f);
            Raylib.DrawCircleV(at, Easing.Lerp(thick, thin, t) + grow, color);
        }
    }

    // Disco de folhagem com a borda recortada em gomos
    private static void DrawScallop(Vector2 center, float radius, float grow, Color color)
    {
        Raylib.DrawCircleV(center, (radius * 0.94f) + grow, color);
        var bump = radius * 0.2f;
        for (var k = 0; k < 14; k++)
        {
            var ang = k * MathF.Tau / 14f;
            var at = center + (new Vector2(MathF.Cos(ang), MathF.Sin(ang)) * (radius * 0.86f));
            Raylib.DrawCircleV(at, bump + grow, color);
        }
    }

    // Uma folha pintada recortada da peça das folhas caindo, centrada em "at"
    private static void DrawLeaf(ToonSprite leaves, int crop, Vector2 at, float rotation, float scale, Color tint)
    {
        if (leaves.Atlas is not { } atlas || !atlas.TryGetPageTexture(atlas.GetPage(leaves.RegionIndex), out var texture))
            return;

        var region = atlas.GetSourceRect(leaves.RegionIndex);
        var part = LeafCrops[crop];
        var k = atlas.Scale;
        var source = new Rectangle(region.X + (part.X * k), region.Y + (part.Y * k), part.Width * k, part.Height * k);
        var destination = new Rectangle(at.X, at.Y, part.Width * scale, part.Height * scale);
        Raylib.DrawTexturePro(texture, source, destination, new Vector2(destination.Width / 2f, destination.Height / 2f), rotation, tint);
    }

    // Folhas em volta do contorno da copa e algumas dentro, sempre nas mesmas posições
    private static LeafStamp[] BuildCanopyLeaves()
    {
        var sunny = Color.White;
        var shaded = new Color((byte)196, (byte)206, (byte)176, (byte)255);
        var deepShade = new Color((byte)148, (byte)172, (byte)126, (byte)255);
        var stamps = new List<LeafStamp>();

        for (var p = 0; p < CanopyBack.Length; p++)
        {
            var puff = CanopyBack[p];
            for (var k = 0; k < 10; k++)
            {
                var ang = ((k * 36f) + (p * 13f)) * MathF.PI / 180f;
                var x = puff.X + (MathF.Cos(ang) * puff.Z * 0.96f);
                var y = puff.Y + (MathF.Sin(ang) * puff.Z * 0.96f);
                if (InsideCanopy(x, y, p)) continue;

                var rotation = (ang * 180f / MathF.PI) + 20f + ((k % 3) * 25f);
                var crop = (p + (k * 3)) % LeafCrops.Length;
                stamps.Add(new LeafStamp(x, y, crop, rotation, 1.02f + ((k % 3) * 0.09f), y < 330f ? sunny : shaded));
            }

            // Folhas na sombra entre o miolo e a borda, para a copa não virar uma mancha lisa
            for (var k = 0; k < 7; k++)
            {
                var ang = ((k * 51.4f) + (p * 29f)) * MathF.PI / 180f;
                var x = puff.X + (MathF.Cos(ang) * puff.Z * 0.72f);
                var y = puff.Y + (MathF.Sin(ang) * puff.Z * 0.72f);
                var crop = ((p * 2) + k) % LeafCrops.Length;
                stamps.Add(new LeafStamp(x, y, crop, (ang * 180f / MathF.PI) + 35f + ((k % 2) * 40f), 0.92f, deepShade));
            }

            for (var k = 0; k < 4; k++)
            {
                var ang = ((k * 90f) + (p * 37f) + 25f) * MathF.PI / 180f;
                var x = puff.X + (MathF.Cos(ang) * puff.Z * 0.5f);
                var y = puff.Y + (MathF.Sin(ang) * puff.Z * 0.5f);
                var crop = (p + k + 1) % LeafCrops.Length;
                stamps.Add(new LeafStamp(x, y, crop, (ang * 180f / MathF.PI) - 30f, 0.86f, shaded));
            }
        }

        return [.. stamps];
    }

    private static bool InsideCanopy(float x, float y, int skip)
    {
        for (var i = 0; i < CanopyBack.Length; i++)
        {
            if (i == skip) continue;
            var other = CanopyBack[i];
            var dx = x - other.X;
            var dy = y - other.Y;
            if ((dx * dx) + (dy * dy) < other.Z * other.Z * 0.72f) return true;
        }

        return false;
    }

    private void DrawWoodenSign()
    {
        var signArt = StageArt?.Prop("mg_02_prop_sign_hanging") ?? default;
        if (signArt.IsAlive)
        {
            DrawPaintedSign(signArt);
            return;
        }

        // Wooden signpost on center-left (x: 68..278, y: 274..446), safely above Lalá (y >= 560)
        var post = new Rectangle(160f, 434f, 26f, 102f);
        Raylib.DrawRectangleRounded(post, 0.2f, 6, Theme.Wood.Darken(0.18f));
        Raylib.DrawRectangleRounded(new Rectangle(165f, 436f, 8f, 94f), 0.3f, 6, Theme.Wood.Lighten(0.08f).WithAlpha(0.45f));

        // Little grass tuft at post base
        Raylib.DrawEllipseV(new Vector2(173f, 536f), 34f, 10f, Theme.Forest);

        var signRect = new Rectangle(68f, 274f, 210f, 168f);
        var hover = Input.IsHover(signRect);
        LessonHudKit.DrawToonReadingCard(signRect, highlighted: hover || HintActive);

        // Big inviting speaker button
        var speakerPos = new Vector2(signRect.X + (signRect.Width / 2f), signRect.Y + 68f);
        var muted = !Services.Speech.Enabled;
        var clickedSpeaker = Widgets.SpeakerButton(speakerPos, 35f, Services.Speech.IsSpeaking, Time, Theme.Orange, muted: muted);

        Text.DrawCentered("Ouvir sílaba", signRect.X + (signRect.Width / 2f), signRect.Y + 128f, 23f, Theme.Wood.Darken(0.35f), bold: true);

        if (clickedSpeaker || Input.ClickedIn(signRect))
        {
            if (muted) Services.ToggleNarration();
            ReplayAudio();
        }
    }

    // Placa pintada pendurada num galho: mesma área de toque (68,274 210x168) da placa vetorial
    private void DrawPaintedSign(ToonSprite signArt)
    {
        var signRect = new Rectangle(68f, 274f, 210f, 168f);
        var hover = Input.IsHover(signRect);

        if (StageArt is { } art)
            MiniGameStageArt.DrawStanding(art.Prop("mg_02_scenery_branch_flowering"), new Vector2(88f, 300f), 118f, mirror: true);

        MiniGameStageArt.DrawStanding(signArt, new Vector2(173f, 444f), 188f);

        // Tábua da placa (da altura das cordas para baixo)
        var board = new Rectangle(76f, 342f, 194f, 100f);
        if (hover || HintActive)
            Raylib.DrawRectangleRoundedLinesEx(board, 0.2f, 12, 4.5f, ToonPalette.Gold);

        var speakerPos = new Vector2(173f, 368f);
        var muted = !Services.Speech.Enabled;
        var clickedSpeaker = Widgets.SpeakerButton(speakerPos, 33f, Services.Speech.IsSpeaking, Time, Theme.Orange, muted: muted);

        var label = new Rectangle(84f, 406f, 178f, 32f);
        Raylib.DrawRectangleRounded(label, 0.6f, 8, Theme.Background);
        Raylib.DrawRectangleRoundedLinesEx(label, 0.6f, 8, 2.5f, Theme.Wood.Darken(0.3f));
        Text.DrawInRect("Ouvir sílaba", label, 23f, Theme.Wood.Darken(0.35f), bold: true);

        if (clickedSpeaker || Input.ClickedIn(signRect))
        {
            if (muted) Services.ToggleNarration();
            ReplayAudio();
        }
    }

    private void DrawFruit(FruitItem f)
    {
        var scale = f.EntryScale * f.HoverScale;
        if (scale <= 0.02f) return;

        var art = StageArt?.Prop(FruitArts[f.ArtSlot].Id) ?? default;
        if (art.IsAlive)
        {
            DrawPaintedFruit(f, art, scale);
            return;
        }

        var pos = f.CurrentPos;
        var alpha = f.Alpha;
        var isHinted = (HintActive || RevealedAnswer) && f.Option.IsCorrect && f.State == FruitState.Hanging;

        // Stem attaching hanging fruit to canopy
        if (f.State is FruitState.Hanging or FruitState.ShakingWrong)
        {
            var stemTop = f.AnchorPos + new Vector2(0, -64f);
            var stemBottom = pos + new Vector2(0, -44f * scale);
            Raylib.DrawLineEx(stemTop, stemBottom, 5f, Theme.Wood.Darken(0.22f).WithAlpha(alpha));
        }

        // Golden hint halo & orbiting sparkles
        DrawFruitHalo(f, isHinted, scale);

        // Drop shadow on foliage
        Raylib.DrawCircleV(pos + new Vector2(4f, 7f), f.Radius * 0.96f * scale, Theme.Shadow.WithAlpha(0.26f * alpha));

        switch (f.Kind)
        {
            case FruitKind.Caju:
                DrawCajuBody(pos, scale, alpha, f.RotationDeg);
                break;
            case FruitKind.Manga:
                DrawMangaBody(pos, scale, alpha, f.RotationDeg);
                break;
            case FruitKind.Goiaba:
                DrawGoiabaBody(pos, scale, alpha, f.RotationDeg);
                break;
        }

        // Crisp cream syllable pill for dyslexia-friendly high-contrast legibility
        var syllable = Text.FormatReading(f.Option.Text);
        var fontSize = syllable.Length >= 4 ? 30f : syllable.Length == 3 ? 34f : 38f;
        var pillW = MathF.Max(84f, (Text.Measure(syllable, fontSize, bold: true).X + 26f)) * scale;
        var pillH = 48f * scale;
        var pill = new Rectangle(pos.X - (pillW / 2f), pos.Y - (pillH / 2f) + (2f * scale), pillW, pillH);

        var borderCol = isHinted ? Theme.Orange : Theme.Wood.Darken(0.2f);
        Raylib.DrawRectangleRounded(pill, 0.55f, 10, Theme.Panel.WithAlpha(0.96f * alpha));
        Raylib.DrawRectangleRoundedLinesEx(pill, 0.55f, 10, isHinted ? 3.5f : 2.5f, borderCol.WithAlpha(alpha));

        var textCol = isHinted ? Theme.PrimaryDark : Theme.Text;
        Text.DrawCentered(syllable, new Vector2(pos.X, pos.Y + (2f * scale)), fontSize * scale, textCol.WithAlpha(alpha), bold: true);
    }

    private void DrawFruitHalo(FruitItem f, bool isHinted, float scale)
    {
        var pos = f.CurrentPos;
        var alpha = f.Alpha;
        if (isHinted)
        {
            var animT = Time * Motion;
            var pulse = Motion > 0f ? Easing.SmoothPulse(Time, 5.4f) : 0.45f;
            Raylib.DrawCircleV(pos, (f.Radius + 20f + (pulse * 8f)) * scale, Theme.Yellow.WithAlpha(0.34f * alpha));
            Raylib.DrawCircleV(pos, (f.Radius + 10f + (pulse * 5f)) * scale, Theme.Yellow.WithAlpha(0.28f * alpha));

            var sparkle = StageArt?.Vfx.Sparkle ?? default;
            for (var s = 0; s < 5; s++)
            {
                var ang = (animT * 2.1f) + (s * (MathF.PI * 2f / 5f));
                var orbitR = (f.Radius + 22f) * scale;
                var sp = pos + new Vector2(MathF.Cos(ang) * orbitR, MathF.Sin(ang) * orbitR);
                var size = 10f + (pulse * 4f);
                var box = new Rectangle(sp.X - size, sp.Y - size, size * 2f, size * 2f);
                if (!MiniGameStageArt.DrawFit(sparkle, box, alpha, animT * 90f))
                    Shapes.DrawSparkle(sp, size, Theme.Yellow.WithAlpha(alpha), animT * 90f);
            }
        }
        else if (f.IsHovered)
        {
            Raylib.DrawCircleV(pos, (f.Radius + 12f) * scale, Color.White.WithAlpha(0.5f * alpha));
        }
    }

    // Fruta pintada com a sílaba numa etiqueta creme sobre a etiqueta redonda do desenho
    private void DrawPaintedFruit(FruitItem f, ToonSprite art, float scale)
    {
        var info = FruitArts[f.ArtSlot];
        var pos = f.CurrentPos;
        var alpha = f.Alpha;
        var isHinted = (HintActive || RevealedAnswer) && f.Option.IsCorrect && f.State == FruitState.Hanging;
        var artScale = FruitArtScale * scale;
        var radians = f.RotationDeg * MathF.PI / 180f;
        var syllable = Text.FormatReading(f.Option.Text);
        var fontSize = syllable.Length >= 4 ? 30f : syllable.Length == 3 ? 34f : 38f;
        var tagWidth = MathF.Max(62f, Text.Measure(syllable, fontSize, bold: true).X + 20f);
        // A etiqueta larga puxa a fruta para o centro
        var shift = Math.Clamp((TagReach - (tagWidth * 0.5f)) / FruitArtScale, 0f, TagShiftX);
        var pivot = pos + RotateOffset(new Vector2(shift - info.Tag.X, 0f), radians, artScale);

        DrawFruitHalo(f, isHinted, scale);

        // Cabinho até a copa enquanto a fruta está pendurada
        // (o cabinho aparece junto com a fruta, sem deixar um fio solto durante a entrada)
        var grown = Math.Clamp((f.EntryScale * 2f) - 1f, 0f, 1f) * alpha;
        if (f.State is FruitState.Hanging or FruitState.ShakingWrong && grown > 0f)
        {
            var stem = pivot + RotateOffset(info.Stem, radians, artScale);
            var top = new Vector2(f.AnchorPos.X + info.Stem.X + shift - info.Tag.X, f.AnchorPos.Y - 90f);
            Raylib.DrawLineEx(top, stem + new Vector2(0f, 4f), 7f, ToonPalette.Ink.WithAlpha(grown));
            Raylib.DrawLineEx(top, stem + new Vector2(0f, 4f), 3f, Theme.Wood.WithAlpha(grown));
            var leaves = StageArt?.Prop("mg_02_vfx_leaves_twig_fall") ?? default;
            DrawLeaf(leaves, 1, top + new Vector2(-10f, 0f), 200f, 0.9f, Color.White.WithAlpha(grown));
            DrawLeaf(leaves, 0, top + new Vector2(12f, -2f), 10f, 0.9f, Color.White.WithAlpha(grown));
        }

        art.Draw(pivot, artScale, f.RotationDeg, Color.White.WithAlpha(alpha));

        var tagCenter = pivot + RotateOffset(info.Tag, radians, artScale);
        var tagW = tagWidth * scale;
        var tagH = 54f * scale;
        var tag = new Rectangle(tagCenter.X - (tagW / 2f), tagCenter.Y - (tagH / 2f), tagW, tagH);
        var border = isHinted ? Theme.Orange : Theme.Wood.Darken(0.3f);

        Raylib.DrawRectangleRounded(tag, 0.7f, 12, Theme.Panel.WithAlpha(alpha));
        Raylib.DrawRectangleRoundedLinesEx(tag, 0.7f, 12, isHinted ? 4f : 3f, border.WithAlpha(alpha));
        Text.DrawCentered(syllable, tagCenter, fontSize * scale, Theme.Text.WithAlpha(alpha), bold: true);
    }

    private static void DrawCajuBody(Vector2 pos, float scale, float alpha, float rotationDeg)
    {
        // Iconic Brazilian caju (golden-orange & crimson cashew apple + curved brown cashew nut underneath!)
        var cajuTop = Theme.Hex(0xF54B42).WithAlpha(alpha);
        var cajuBody = Theme.Hex(0xFF9F1C).WithAlpha(alpha);
        var rad = rotationDeg * MathF.PI / 180f;

        // Leaf on top
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(20f, -48f), rad, scale), 20f * scale, 9f * scale, Theme.Green.Lighten(0.1f).WithAlpha(alpha));

        // Curved grey-brown cashew nut (castanha) hanging below the fruit
        var nutPos = pos + RotateOffset(new Vector2(4f, 54f), rad, scale);
        Raylib.DrawEllipseV(nutPos, 17f * scale, 13f * scale, Theme.Hex(0x8A6D53).WithAlpha(alpha));
        Raylib.DrawEllipseV(nutPos + new Vector2(8f * scale, 4f * scale), 11f * scale, 9f * scale, Theme.Hex(0x6E543E).WithAlpha(alpha));
        Raylib.DrawEllipseLinesV(nutPos, 17f * scale, 13f * scale, Theme.Hex(0x5A4331).WithAlpha(alpha));

        // Plump pear-shaped cashew apple
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(0, -14f), rad, scale), 42f * scale, 38f * scale, cajuTop);
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(0, 8f), rad, scale), 54f * scale, 44f * scale, cajuBody);
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(-18f, -14f), rad, scale), 14f * scale, 22f * scale, Color.White.WithAlpha(0.32f * alpha));
        Raylib.DrawEllipseLinesV(pos + RotateOffset(new Vector2(0, 6f), rad, scale), 54f * scale, 46f * scale, Theme.Orange.Darken(0.28f).WithAlpha(alpha));
    }

    private static void DrawMangaBody(Vector2 pos, float scale, float alpha, float rotationDeg)
    {
        // Lush tropical Brazilian mango (warm crimson shoulder blending into sunny mango gold)
        var mangoGold = Theme.Hex(0xFFB703).WithAlpha(alpha);
        var mangoBlush = Theme.Hex(0xFB5607).WithAlpha(alpha);
        var rad = rotationDeg * MathF.PI / 180f;

        // Curved green leaf
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(-20f, -50f), rad, scale), 22f * scale, 9f * scale, Theme.Green.Lighten(0.08f).WithAlpha(alpha));

        Raylib.DrawEllipseV(pos, 56f * scale, 50f * scale, mangoGold);
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(-14f, -12f), rad, scale), 36f * scale, 32f * scale, mangoBlush.WithAlpha(0.75f * alpha));
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(-22f, -20f), rad, scale), 12f * scale, 18f * scale, Color.White.WithAlpha(0.35f * alpha));
        Raylib.DrawEllipseLinesV(pos, 56f * scale, 50f * scale, Theme.Orange.Darken(0.3f).WithAlpha(alpha));
    }

    private static void DrawGoiabaBody(Vector2 pos, float scale, float alpha, float rotationDeg)
    {
        // Ripe Brazilian guava (fresh sunny lime-green exterior with warm rosy blush)
        var guavaGreen = Theme.Hex(0x8AC926).WithAlpha(alpha);
        var guavaBlush = Theme.Hex(0xFF758F).WithAlpha(alpha);
        var rad = rotationDeg * MathF.PI / 180f;

        // Twin leaves on top
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(-16f, -50f), rad, scale), 18f * scale, 8f * scale, Theme.Forest.Lighten(0.15f).WithAlpha(alpha));
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(16f, -50f), rad, scale), 18f * scale, 8f * scale, Theme.Green.WithAlpha(alpha));

        Raylib.DrawCircleV(pos, 54f * scale, guavaGreen);
        Raylib.DrawCircleV(pos + RotateOffset(new Vector2(14f, 10f), rad, scale), 28f * scale, guavaBlush.WithAlpha(0.38f * alpha));
        Raylib.DrawEllipseV(pos + RotateOffset(new Vector2(-18f, -18f), rad, scale), 12f * scale, 18f * scale, Color.White.WithAlpha(0.34f * alpha));
        Raylib.DrawCircleLinesV(pos, 54f * scale, Theme.Forest.Darken(0.15f).WithAlpha(alpha));
    }

    private static Vector2 RotateOffset(Vector2 offset, float radians, float scale)
    {
        var cos = MathF.Cos(radians);
        var sin = MathF.Sin(radians);
        return new Vector2((offset.X * cos) - (offset.Y * sin), (offset.X * sin) + (offset.Y * cos)) * scale;
    }

    private void DrawBasket()
    {
        var basket = StageArt?.Prop("mg_02_prop_cashew_basket") ?? default;
        if (!basket.IsAlive)
        {
            DrawWickerBasket();
            return;
        }

        // Cesta pintada apoiada no chão; a fruta colhida fica por cima da pilha
        var squash = MathF.Sin(_basketBounce * MathF.PI);
        var scale = new Vector2(1.02f * (1f + (squash * 0.12f)), 1.02f * (1f - (squash * 0.10f)));
        Raylib.DrawEllipseV(new Vector2(BasketCenter.X, BasketCenter.Y + 58f), 96f, 14f, Theme.Shadow);
        basket.Draw(new Vector2(BasketCenter.X, BasketCenter.Y + 62f), scale, 0f, Color.White);

        foreach (var f in _fruits)
        {
            if (f.State == FruitState.InBasket)
                DrawFruit(f);
        }
    }

    private void DrawWickerBasket()
    {
        var squash = MathF.Sin(_basketBounce * MathF.PI);
        var sx = 1f + (squash * 0.12f);
        var sy = 1f - (squash * 0.10f);
        var c = BasketCenter + new Vector2(0, squash * 5f);

        var wickerBase = Theme.Hex(0xC98A4B);
        var wickerDark = Theme.Hex(0x9A622D);
        var wickerLight = Theme.Hex(0xE3B073);

        // Ground shadow
        Raylib.DrawEllipseV(new Vector2(c.X, c.Y + 42f), 112f * sx, 18f, Theme.Shadow);

        // Back rim & interior cavity
        Raylib.DrawEllipseV(new Vector2(c.X, c.Y - 22f * sy), 104f * sx, 22f * sy, wickerDark);

        // Draw any harvested fruit nestled inside the basket (between back rim and front weave!)
        foreach (var f in _fruits)
        {
            if (f.State == FruitState.InBasket)
                DrawFruit(f);
        }

        // Front woven basket body (trapezoid built from rounded rect + bottom ellipse)
        var bodyW = 196f * sx;
        var bodyH = 74f * sy;
        var bodyRect = new Rectangle(c.X - (bodyW / 2f), c.Y - (18f * sy), bodyW, bodyH);
        Raylib.DrawRectangleRounded(bodyRect, 0.35f, 10, wickerBase);

        // Crisscross wicker weave pattern lines
        for (var row = 0; row < 3; row++)
        {
            var y = bodyRect.Y + 14f + (row * 20f * sy);
            Raylib.DrawLineEx(
                new Vector2(bodyRect.X + 12f, y),
                new Vector2(bodyRect.X + bodyRect.Width - 12f, y),
                3.5f,
                wickerDark.WithAlpha(0.7f));
        }

        for (var col = -3; col <= 3; col++)
        {
            var x = c.X + (col * 24f * sx);
            Raylib.DrawLineEx(
                new Vector2(x, bodyRect.Y + 6f),
                new Vector2(x, bodyRect.Y + bodyRect.Height - 10f),
                3f,
                wickerLight.WithAlpha(0.65f));
        }

        Raylib.DrawRectangleRoundedLinesEx(bodyRect, 0.35f, 10, 3.5f, wickerDark);

        // Thick braided top rim
        var rimRect = new Rectangle(c.X - (108f * sx), c.Y - (30f * sy), 216f * sx, 24f * sy);
        Raylib.DrawRectangleRounded(rimRect, 0.8f, 10, wickerLight);
        Raylib.DrawRectangleRoundedLinesEx(rimRect, 0.8f, 10, 3f, wickerDark);

        // Braided diagonal dashes along rim
        for (var i = -4; i <= 4; i++)
        {
            var rx = c.X + (i * 21f * sx);
            Raylib.DrawLineEx(
                new Vector2(rx - 6f, rimRect.Y + 4f),
                new Vector2(rx + 6f, rimRect.Y + rimRect.Height - 4f),
                3f,
                wickerDark.WithAlpha(0.75f));
        }

        // Cute side handles
        Raylib.DrawRing(new Vector2(c.X - (104f * sx), c.Y - (12f * sy)), 10f, 16f, 90f, 270f, 12, wickerDark);
        Raylib.DrawRing(new Vector2(c.X + (104f * sx), c.Y - (12f * sy)), 10f, 16f, -90f, 90f, 12, wickerDark);
    }

    private static Vector2[] ComputeCanopyPositions(int count) => count switch
    {
        1 => [new(745f, 325f)],
        2 => [new(585f, 320f), new(905f, 320f)],
        3 => [new(505f, 332f), new(750f, 286f), new(995f, 332f)],
        4 => [new(515f, 260f), new(895f, 258f), new(610f, 404f), new(995f, 402f)],
        5 => [new(475f, 260f), new(748f, 248f), new(1022f, 262f), new(598f, 404f), new(898f, 404f)],
        _ => BuildTwoRowGrid(count),
    };

    private static Vector2[] BuildTwoRowGrid(int count)
    {
        var result = new Vector2[count];
        var topCount = (count + 1) / 2;
        var bottomCount = count - topCount;

        for (var i = 0; i < topCount; i++)
        {
            var t = topCount > 1 ? (float)i / (topCount - 1) : 0.5f;
            result[i] = new Vector2(Easing.Lerp(470f, 1020f, t), 258f + (i % 2 == 1 ? -10f : 4f));
        }

        for (var i = 0; i < bottomCount; i++)
        {
            var t = bottomCount > 1 ? (float)i / (bottomCount - 1) : 0.5f;
            result[topCount + i] = new Vector2(Easing.Lerp(510f, 1055f, t), 406f + (i % 2 == 1 ? -6f : 4f));
        }

        return result;
    }

    private enum FruitKind
    {
        Caju,
        Manga,
        Goiaba,
    }

    private enum FruitState
    {
        Hanging,
        Harvesting,
        InBasket,
        ShakingWrong,
        DroppingWrong,
    }

    private readonly record struct FruitArt(string Id, Vector2 Tag, Vector2 Stem);

    private readonly record struct LeafStamp(float X, float Y, int Crop, float Rotation, float Scale, Color Shade);

    private sealed class FruitItem
    {
        public required ExerciseOption Option { get; init; }
        public FruitKind Kind { get; init; }
        public int ArtSlot { get; init; }
        public Vector2 AnchorPos { get; init; }
        public Vector2 CurrentPos { get; set; }
        public Vector2 AnimStartPos { get; set; }
        public float Phase { get; init; }
        public float Radius { get; init; }
        public float EntryScale { get; set; }
        public float HoverScale { get; set; }
        public float Alpha { get; set; }
        public float RotationDeg { get; set; }
        public float AnimTimer { get; set; }
        public float TrailTimer { get; set; }
        public float FallVelocityY { get; set; }
        public bool IsHovered { get; set; }
        public FruitState State { get; set; } = FruitState.Hanging;
    }
}

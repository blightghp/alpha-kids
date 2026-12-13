using System.Globalization;
using System.Numerics;
using AlphaKids.Domain.Toon;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Aba 4 do Laboratório Toon 2D (TA-02): o <b>atlas de exemplo</b> <c>toon_lab</c> carregado pelo runtime real —
/// <see cref="ToonAtlasLibrary"/>, <see cref="FlipbookPlayer"/> e <see cref="SocketRig"/> — com a moeda-estrela girando
/// (<c>prop_star_coin</c>) e o brilho (<c>vfx_star_glint</c>) preso ao socket <c>glint</c> da moeda. Se o atlas não existir
/// no build, a aba mostra o sprite de substituição e o motivo, sem lançar.
/// Atalhos: Espaço pausa, M espelha, R recarrega o atlas (descarrega e carrega de novo).
/// </summary>
public sealed partial class ToonStyleLabScene
{
    /// <summary>Contexto do atlas de amostra empacotado em <c>Assets/Toon/atlas</c>.</summary>
    internal const string AtlasContext = "toon_lab";

    internal const string CoinClipId = "prop_star_coin";
    internal const string GlintClipId = "vfx_star_glint";
    internal const string GlintSocketName = "glint";
    internal const float GlintInterval = 1.6f;
    internal const int AtlasTabIndex = 3;

    private const float AtlasDrawScale = 3f;
    private const float MegaByte = 1024f * 1024f;

    private readonly FlipbookPlayer _coinPlayer = new();
    private readonly FlipbookPlayer _glintPlayer = new();
    private ToonAtlasLibrary? _atlasLibrary;
    private ToonAtlasLoadResult? _atlasLoad;
    private ToonRenderTier _atlasTier;
    private float _glintClock;

    /// <summary>Pasta dos atlas (padrão: <see cref="ToonAtlasLibrary.DefaultDirectory"/>); os testes apontam para outra.</summary>
    internal string AtlasDirectory { get; set; } = ToonAtlasLibrary.DefaultDirectory;

    /// <summary>Resultado da última carga do atlas (<c>null</c> enquanto a aba 4 não foi aberta).</summary>
    internal ToonAtlasLoadResult? AtlasLoad => _atlasLoad;

    internal bool AtlasMirrored { get; private set; }

    internal bool AtlasPaused { get; private set; }

    internal FlipbookPlayer CoinPlayer => _coinPlayer;

    internal FlipbookPlayer GlintPlayer => _glintPlayer;

    internal ToonAtlasLibrary? AtlasLibrary => _atlasLibrary;

    internal void ToggleAtlasMirror() => AtlasMirrored = !AtlasMirrored;

    internal void ToggleAtlasPause()
    {
        AtlasPaused = !AtlasPaused;
        if (AtlasPaused)
        {
            _coinPlayer.Pause();
            _glintPlayer.Pause();
        }
        else
        {
            _coinPlayer.Resume();
            _glintPlayer.Resume();
        }
    }

    /// <summary>Descarrega o atlas; a próxima atualização da aba 4 o carrega de novo.</summary>
    internal void ReloadAtlas() => ReleaseAtlas();

    private void ResetAtlasState()
    {
        ReleaseAtlas();
        AtlasMirrored = false;
        AtlasPaused = false;
    }

    private void ReleaseAtlas()
    {
        _coinPlayer.Stop();
        _glintPlayer.Stop();
        _atlasLibrary?.Dispose();
        _atlasLibrary = null;
        _atlasLoad = null;
        _glintClock = 0f;
    }

    /// <summary>Carrega (ou recarrega, se o tier mudou) o atlas e arma os dois reprodutores.</summary>
    private void EnsureAtlas(ToonRenderProfile profile)
    {
        if (_atlasLibrary is not null && _atlasTier == profile.Tier)
            return;

        _atlasLibrary ??= new ToonAtlasLibrary(AtlasDirectory);
        _atlasTier = profile.Tier;
        _atlasLoad = _atlasLibrary.Load(AtlasContext, profile, profile.MaxRenderScale);
        _coinPlayer.Stop();
        _glintPlayer.Stop();
        _glintClock = 0f;

        if (!_atlasLibrary.TryGetAtlas(AtlasContext, out var atlas))
            return;

        if (atlas.TryGetClip(CoinClipId, out var coin))
            _coinPlayer.Play(coin);
        if (atlas.TryGetClip(GlintClipId, out var glint))
            _glintPlayer.Play(glint);

        if (AtlasPaused)
        {
            _coinPlayer.Pause();
            _glintPlayer.Pause();
        }
    }

    private void UpdateAtlasTab(float dt)
    {
        if (Input.KeyPressed(KeyboardKey.Space))
            ToggleAtlasPause();
        if (Input.KeyPressed(KeyboardKey.M))
            ToggleAtlasMirror();
        if (Input.KeyPressed(KeyboardKey.R))
            ReloadAtlas();

        var profile = ActiveProfile;
        EnsureAtlas(profile);
        _coinPlayer.SetProfile(profile);
        _glintPlayer.SetProfile(profile);
        _coinPlayer.Update(dt);
        _glintPlayer.Update(dt);

        // O brilho é de uma só passada: repete a cada GlintInterval s, enquanto a moeda gira.
        if (_glintPlayer.Clip is { IsAlive: true } glint && !AtlasPaused)
        {
            _glintClock += dt;
            if (_glintPlayer.IsFinished && _glintClock >= GlintInterval)
            {
                _glintPlayer.Play(glint);
                _glintClock = 0f;
            }
        }
    }

    // ───────────────────────────── Aba 4: Atlas, flipbook e sockets (TA-02) ─────────────────────────────

    private void DrawAtlasTab(ToonRenderProfile profile)
    {
        DrawAtlasStage();
        DrawAtlasStrips();
        DrawAtlasInfo(profile);
        DrawAtlasControls(profile);
    }

    private void DrawAtlasStage()
    {
        var stage = new Rectangle(32f, 96f, 596f, 400f);
        ToonUiKit.WoodPanel(stage);
        SectionTitle("Moeda em flipbook + brilho no socket", stage.X + 28f, stage.Y + 26f);

        var center = new Vector2(stage.X + (stage.Width / 2f), stage.Y + 226f);
        ToonShapes.DropShadow(center + new Vector2(0f, 118f), 78f, 10f);

        var scale = new Vector2(AtlasMirrored ? -AtlasDrawScale : AtlasDrawScale, AtlasDrawScale);
        var coin = _coinPlayer.Clip is null
            ? (_atlasLibrary?.Sprite(AtlasContext, CoinClipId + "_00", new Vector2(64f, 64f)) ?? ToonSprite.Placeholder(new Vector2(64f, 64f), "moeda"))
            : _coinPlayer.CurrentSprite;
        coin.Draw(center, scale, 0f, Color.White);

        if (coin.Atlas is { } atlas
            && !_glintPlayer.IsFinished
            && SocketRig.TryResolve(coin, atlas.SocketSlot(GlintSocketName), center, scale, 0f, out var pose))
        {
            _glintPlayer.CurrentSprite.Draw(pose.Position, AtlasDrawScale, pose.RotationDegrees, Color.White);
            Raylib.DrawCircleLinesV(pose.Position, 5f, ToonPalette.ActionTeal);
        }

        if (_atlasLoad is { IsLoaded: false } failed)
        {
            Text.DrawCentered("Atlas indisponível: usando o sprite de substituição.", new Vector2(center.X, stage.Y + 326f), 16f, Theme.Red, bold: true);
            Text.DrawCentered(failed.Reason, new Vector2(center.X, stage.Y + 350f), 14f, Theme.TextSoft);
        }
    }

    private void DrawAtlasStrips()
    {
        var panel = new Rectangle(652f, 96f, 596f, 236f);
        ToonUiKit.WoodPanel(panel);
        SectionTitle("Quadros dos clipes (o ativo fica destacado)", panel.X + 28f, panel.Y + 24f);
        DrawFrameStrip(_coinPlayer, new Vector2(panel.X + 34f, panel.Y + 56f), 58f, "moeda 12 qps");
        DrawFrameStrip(_glintPlayer, new Vector2(panel.X + 34f, panel.Y + 138f), 46f, "brilho 24 qps");
    }

    private static void DrawFrameStrip(FlipbookPlayer player, Vector2 origin, float cell, string label)
    {
        const float pitch = 66f;
        var clip = player.Clip;
        if (clip is not { IsAlive: true })
        {
            Text.Draw($"{label}: clipe não carregado", origin.X, origin.Y + (cell / 2f) - 8f, 16f, Theme.TextSoft);
            return;
        }

        for (var i = 0; i < clip.FrameCount; i++)
        {
            var slot = new Rectangle(origin.X + (i * pitch), origin.Y, cell, cell);
            var active = i == player.FrameIndex;
            Raylib.DrawRectangleRec(slot, active ? ToonPalette.GoldLight : ToonPalette.CreamPanel);
            var sprite = clip.SpriteAt(i);
            var fit = cell / MathF.Max(sprite.LogicalSize.X, 1f);
            sprite.Draw(new Vector2(slot.X, slot.Y) + (sprite.Pivot * fit), fit, 0f, Color.White);
            Raylib.DrawRectangleLinesEx(slot, active ? 3f : 1.5f, active ? ToonPalette.Ink : ToonPalette.WoodRim);
        }

        Text.Draw(label, origin.X, origin.Y + cell + 4f, 14f, Theme.TextSoft);
    }

    private void DrawAtlasInfo(ToonRenderProfile profile)
    {
        var panel = new Rectangle(652f, 346f, 596f, 150f);
        ToonUiKit.WoodPanel(panel);
        SectionTitle("Runtime do atlas", panel.X + 28f, panel.Y + 22f);
        var x = panel.X + 28f;
        var y = panel.Y + 48f;
        const float line = 20f;

        var library = _atlasLibrary;
        ToonAtlas? loaded = null;
        if (library is not null && _atlasLoad is { IsLoaded: true } && library.TryGetAtlas(AtlasContext, out var found))
            loaded = found;

        if (library is null || _atlasLoad is not { } load || loaded is not { } atlas)
        {
            Text.Draw("Contexto 'toon_lab' não carregado.", x, y, 16f, Theme.Text);
            Text.Draw($"Pasta: {library?.AtlasDirectory ?? AtlasDirectory}", x, y + line, 14f, Theme.TextSoft);
            Text.Draw($"Substituições desenhadas: {library?.PlaceholderCount ?? 0}", x, y + (2 * line), 16f, Theme.Text);
            return;
        }

        var scale = ToonAtlasNaming.ScaleText(atlas.Scale);
        var fallback = load.Status == ToonAtlasLoadStatus.FellBackToSmallerVariant ? " (menor que a desejada: orçamento)" : string.Empty;
        Text.Draw(string.Create(CultureInfo.InvariantCulture, $"Variante {scale}x{fallback} • {atlas.PageCount} pág. • {atlas.RegionCount} regiões • {atlas.ClipCount} clipes"), x, y, 16f, Theme.Text);
        Text.Draw(string.Create(CultureInfo.InvariantCulture, $"Memória: {library.ResidentBytes / MegaByte:0.00} MB de {library.BudgetBytes / MegaByte:0} MB (tier T{(int)profile.Tier})"), x, y + line, 16f, Theme.Text);
        Text.Draw(string.Create(CultureInfo.InvariantCulture, $"Moeda: quadro {_coinPlayer.FrameIndex + 1}/{_coinPlayer.Clip?.FrameCount ?? 0} • {_coinPlayer.EffectiveFps} qps efetivos"), x, y + (2 * line), 16f, Theme.Text);
        Text.Draw(string.Create(CultureInfo.InvariantCulture, $"Brilho: quadro {_glintPlayer.FrameIndex + 1}/{_glintPlayer.Clip?.FrameCount ?? 0} • {_glintPlayer.EffectiveFps} qps efetivos"), x, y + (3 * line), 16f, Theme.Text);
    }

    private void DrawAtlasControls(ToonRenderProfile profile)
    {
        var panel = new Rectangle(32f, 510f, 1216f, 168f);
        ToonUiKit.WoodPanel(panel);
        var amp = profile.MotionAmplitude;

        if (ToonUiKit.LabelButton(new Rectangle(panel.X + 40f, panel.Y + 36f, 250f, 96f), AtlasPaused ? "Retomar" : "Pausar", AtlasPaused ? ToonButtonStyle.ActionGreen : ToonButtonStyle.Wood, Time, motionAmplitude: amp))
        {
            Services.Sfx.Play(SfxId.Click);
            ToggleAtlasPause();
        }

        if (ToonUiKit.LabelButton(new Rectangle(panel.X + 310f, panel.Y + 36f, 250f, 96f), AtlasMirrored ? "Espelhado" : "Espelhar", AtlasMirrored ? ToonButtonStyle.ActionTeal : ToonButtonStyle.Wood, Time, motionAmplitude: amp))
        {
            Services.Sfx.Play(SfxId.Click);
            ToggleAtlasMirror();
        }

        if (ToonUiKit.LabelButton(new Rectangle(panel.X + 580f, panel.Y + 36f, 250f, 96f), "Recarregar", ToonButtonStyle.Wood, Time, motionAmplitude: amp))
        {
            Services.Sfx.Play(SfxId.Click);
            ReloadAtlas();
        }

        Text.Draw("O brilho segue o socket 'glint'", panel.X + 862f, panel.Y + 34f, 15f, Theme.Text);
        Text.Draw("da moeda, inclusive espelhado.", panel.X + 862f, panel.Y + 58f, 15f, Theme.Text);
        Text.Draw("'Recarregar' descarrega o atlas", panel.X + 862f, panel.Y + 82f, 15f, Theme.Text);
        Text.Draw("e o carrega de novo.", panel.X + 862f, panel.Y + 106f, 15f, Theme.Text);
    }
}

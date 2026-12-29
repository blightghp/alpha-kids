using System.Numerics;
using AlphaKids.Domain.Art;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;

namespace AlphaKids.Game.Art;

/// <summary>Debug art gallery (--scene gallery) showcasing all icons, stickers, avatars, mascot moods and worlds.</summary>
public sealed class GalleryScene(GameServices services) : Scene(services)
{
    private static readonly string[] StickerKeys = [.. StickerCatalog.All.Select(static s => s.Key)];
    private int _page;
    private int _worldIdx;

    public override void Enter()
    {
        Services.LexiconIcons.Prepare(Services.QualityManager.ActiveProfile);
        if (Services.LexiconIcons.IsAvailable)
            IconLibrary.ActiveLexicon = Services.LexiconIcons;
    }

    public override void Exit()
    {
        if (ReferenceEquals(IconLibrary.ActiveLexicon, Services.LexiconIcons))
            IconLibrary.ActiveLexicon = null;
        Services.LexiconIcons.Release();
    }

    protected override void OnUpdate(float dt)
    {
        if (KeyboardFocusNav.IsKeyboardMode)
            return;
        if (Input.KeyPressed(Raylib_cs.KeyboardKey.Right)) _page = (_page + 1) % 4;
        if (Input.KeyPressed(Raylib_cs.KeyboardKey.Left)) _page = (_page + 3) % 4;
    }

    protected override void OnDraw()
    {
        var themes = Enum.GetValues<WorldTheme>();
        WorldBackgrounds.Draw(themes[_worldIdx % themes.Length], Time);

        Shapes.DrawCard(new Raylib_cs.Rectangle(24, 16, 1232, 68), Theme.Panel.WithAlpha(0.95f), Theme.Primary, 0.25f);
        string[] titles = ["Palavras (52 ArtKeys)", "Figurinhas (48)", "Avatares & Mascote Lalá", "Fundos dos Mundos"];
        Text.DrawCentered($"Galeria de Arte — {titles[_page]} ({_page + 1}/4)", 640, 50, 28, Theme.Text, bold: true);

        if (Widgets.Button(new Raylib_cs.Rectangle(40, 26, 150, 48), "< Anterior", Theme.Primary, fontSize: 22))
            _page = (_page + 3) % 4;
        if (Widgets.Button(new Raylib_cs.Rectangle(1090, 26, 150, 48), "Próximo >", Theme.Primary, fontSize: 22))
            _page = (_page + 1) % 4;

        switch (_page)
        {
            case 0:
                DrawGrid(ArtKeys.Words, 13, 4);
                break;
            case 1:
                DrawGrid(StickerKeys, 8, 6);
                break;
            case 2:
                DrawAvatarsAndMascot();
                break;
            case 3:
                if (Widgets.Button(new Raylib_cs.Rectangle(490, 620, 300, 62), $"Trocar Mundo: {themes[_worldIdx % themes.Length]}", Theme.Orange, fontSize: 24))
                    _worldIdx = (_worldIdx + 1) % themes.Length;
                break;
        }
    }

    private void DrawGrid(IReadOnlyList<string> keys, int cols, int rows)
    {
        var cellW = 1220f / cols;
        var cellH = 580f / rows;
        for (var i = 0; i < keys.Count && i < cols * rows; i++)
        {
            var col = i % cols;
            var row = i / cols;
            var x = 30f + (col * cellW);
            var y = 104f + (row * cellH);
            Shapes.DrawCard(new Raylib_cs.Rectangle(x + 4, y + 4, cellW - 8, cellH - 8), Theme.Panel.WithAlpha(0.92f), Theme.Gray, 0.18f, 1.5f, shadow: false);
            var iconSize = MathF.Min(cellW, cellH) * 0.62f;
            IconLibrary.Draw(keys[i], new Vector2(x + (cellW / 2f), y + (cellH * 0.42f)), iconSize, Time);
            Text.DrawCentered(keys[i].Replace("fig_", ""), new Vector2(x + (cellW / 2f), y + (cellH * 0.84f)), 13, Theme.Text);
        }
    }

    private void DrawAvatarsAndMascot()
    {
        for (var i = 0; i < ArtKeys.Avatars.Count; i++)
        {
            var x = 90f + (i * 155f);
            Shapes.DrawCard(new Raylib_cs.Rectangle(x - 62, 120, 124, 150), Theme.Panel, Theme.Primary, 0.2f, 2f);
            IconLibrary.Draw(ArtKeys.Avatars[i], new Vector2(x, 180), 92, Time);
            Text.DrawCentered(ArtKeys.Avatars[i].Replace("avatar_", ""), new Vector2(x, 248), 16, Theme.Text);
        }

        var moods = Enum.GetValues<MascotMood>();
        for (var i = 0; i < moods.Length; i++)
        {
            var x = 125f + (i * 206f);
            Shapes.DrawCard(new Raylib_cs.Rectangle(x - 90, 320, 180, 320), Theme.Panel.WithAlpha(0.94f), Theme.Sea, 0.2f, 2f);
            MascotRenderer.Draw(new Vector2(x, 465), 1.05f, moods[i], Time);
            Text.DrawCentered(moods[i].ToString(), new Vector2(x, 608), 20, Theme.Text, bold: true);
        }
    }
}

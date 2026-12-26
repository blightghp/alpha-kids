using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Conferência visual dos rigs texturizados (<c>--scene toon_rigs</c>): cada personagem com arte local nas 6
/// expressões canônicas, com fala simulada em "Falando" e um alvo em "Incentivo". Ferramenta de QA e auditoria;
/// sem a arte local mostra o aviso no lugar do desenho. A tecla L alterna o visual "sem_oculos" da Bia (o padrão tem
/// óculos e marias-chiquinhas, DEC-11) nos rigs que o declaram.
/// </summary>
/// <param name="services">Serviços do jogo.</param>
/// <param name="look">Visual alternativo aplicado aos rigs que o declaram (<c>--scene toon_rigs_sem_oculos</c>).</param>
/// <param name="previewClip">
/// Clipe mostrado na coluna "Susto" pelos rigs que o têm, com as trocas de peças dele (<c>--scene toon_rigs_espirro</c>).
/// </param>
public sealed class ToonRigGalleryScene(GameServices services, string look = "", string previewClip = "") : Scene(services)
{
    private const string AlternateLook = "sem_oculos";

    private readonly string _previewClip = previewClip;
    private string _look = look;
    private const float FirstColumnX = 160f;
    private const float ColumnWidth = 196f;

    private static readonly (LalaExpression Expression, string Label)[] Columns =
    [
        (LalaExpression.Neutral, "Neutra"),
        (LalaExpression.Speaking, "Falando"),
        (LalaExpression.Encouraging, "Incentivo"),
        (LalaExpression.GentleDoubt, "Dúvida gentil"),
        (LalaExpression.Victory, "Vitória"),
        (LalaExpression.ComicStartle, "Susto"),
    ];

    private static readonly (string Id, string Name, float FeetY, float Height)[] Rows =
    [
        ("lala", "Lalá", 222f, 122f),
        ("lucas", "Lucas", 384f, 132f),
        ("bia", "Bia", 546f, 132f),
        ("tico", "Tico", 708f, 124f),
    ];

    private readonly CharacterRigActor?[] _actors = new CharacterRigActor?[Rows.Length * 6];
    private GraphicsQualityLevel? _titleLevel;
    private string _title = string.Empty;

    /// <summary>Atores criados nesta cena (um por personagem e expressão com arte local).</summary>
    internal IReadOnlyList<CharacterRigActor?> Actors => _actors;

    public override void Enter()
    {
        for (var row = 0; row < Rows.Length; row++)
        {
            for (var col = 0; col < Columns.Length; col++)
                _actors[(row * Columns.Length) + col] = CharacterRigActor.TryCreate(Services, Rows[row].Id);
        }

        ApplyLook();
    }

    private void ApplyLook()
    {
        foreach (var actor in _actors)
        {
            if (actor is not null && !actor.Rig.SetLook(_look))
                actor.Rig.SetLook(string.Empty);
        }
    }

    protected override void OnUpdate(float dt)
    {
        var profile = Services.QualityManager.ActiveProfile;
        var speech = 0.35f + (0.28f * MathF.Sin(Time * 20f));
        for (var row = 0; row < Rows.Length; row++)
        {
            for (var col = 0; col < Columns.Length; col++)
            {
                var expression = Columns[col].Expression;
                var feet = FeetOf(row, col);
                var actor = _actors[(row * Columns.Length) + col];
                RigClip? clip = null;
                if (actor is not null && expression == LalaExpression.ComicStartle && _previewClip.Length > 0
                    && actor.Rig.Document.TryGetClip(_previewClip, out var preview))
                {
                    clip = preview;
                }

                actor?.Update(
                    dt,
                    feet,
                    Rows[row].Height,
                    facing: 1,
                    clip?.Expression ?? expression,
                    expression == LalaExpression.Encouraging ? TargetOf(row, col) : null,
                    expression == LalaExpression.Speaking ? speech : 0f,
                    protectedZone: null,
                    profile,
                    clip);
            }
        }

        if (Input.KeyPressed(KeyboardKey.L))
        {
            _look = _look.Length == 0 ? AlternateLook : string.Empty;
            _titleLevel = null;
            ApplyLook();
        }

        if (Input.KeyPressed(KeyboardKey.Escape))
            Services.Scenes.Go(new SplashScene(Services));
    }

    protected override void OnDraw()
    {
        if (!Raylib.IsWindowReady())
            return;

        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, VirtualScreen.Height, ToonPalette.ReadBackground);
        var profile = Services.QualityManager.ActiveProfile;
        if (_titleLevel != profile.Level)
        {
            _titleLevel = profile.Level;
            _title = $"Rigs texturizados · {profile.DisplayNamePtBr}"
                + (_look.Length > 0 ? $" · visual {_look}" : string.Empty)
                + (_previewClip.Length > 0 ? $" · clipe {_previewClip}" : string.Empty);
        }

        Text.Draw(_title, 24f, 14f, 22f, Theme.Text, bold: true);

        for (var col = 0; col < Columns.Length; col++)
            Text.DrawCentered(Columns[col].Label, new Vector2(FirstColumnX + (col * ColumnWidth), 58f), 18f, Theme.TextSoft, bold: true);

        for (var row = 0; row < Rows.Length; row++)
        {
            var (_, name, feetY, _) = Rows[row];
            Raylib.DrawLineEx(new Vector2(24f, feetY), new Vector2(VirtualScreen.Width - 24f, feetY), 2f, ToonPalette.WoodRim);
            Text.Draw(name, 24f, feetY - 24f, 16f, Theme.Text, bold: true);

            for (var col = 0; col < Columns.Length; col++)
            {
                if (Columns[col].Expression == LalaExpression.Encouraging)
                    DrawTarget(TargetOf(row, col));

                var actor = _actors[(row * Columns.Length) + col];
                if (actor is { IsDrawable: true })
                    actor.Draw();
                else
                    Text.DrawCentered("sem arte local", new Vector2(FirstColumnX + (col * ColumnWidth), feetY - 60f), 14f, Theme.TextSoft);
            }
        }
    }

    private static Vector2 FeetOf(int row, int col) => new(FirstColumnX + (col * ColumnWidth), Rows[row].FeetY);

    private static Vector2 TargetOf(int row, int col) => FeetOf(row, col) + new Vector2(92f, -Rows[row].Height * 0.9f);

    private static void DrawTarget(Vector2 center)
    {
        var card = new Rectangle(center.X - 18f, center.Y - 14f, 36f, 28f);
        ToonShapes.InkRoundedRect(card, 0.3f, ToonPalette.CreamPanel, 2f);
        Text.DrawCentered("BA", center, 14f, ToonPalette.ReadText, bold: true);
    }
}

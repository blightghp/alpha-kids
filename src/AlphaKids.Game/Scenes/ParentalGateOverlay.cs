using System.Numerics;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Simple adult/educator gate overlay pushed via <see cref="SceneManager.Push"/>.
/// Asks a quick random arithmetic question before entering adult screens (Educator Panel / Settings).
/// Clicks are handled in <see cref="OnUpdate"/> so scenes drawn underneath cannot intercept input.
/// </summary>
public sealed class ParentalGateOverlay(GameServices services, Action onUnlocked) : Scene(services)
{
    private const float CardWidth = 580f;
    private const float CardHeight = 446f;
    private const float BtnW = 220f;
    private const float BtnH = 74f;
    private const float GapX = 28f;
    private const float GapY = 20f;

    private readonly Action _onUnlocked = onUnlocked;
    private string _question = "";
    private int _answer;
    private int[] _choices = [];
    private string[] _choiceLabels = [];
    private string _feedback = "Para continuar, responda:";
    private float _popProgress;

    internal int CurrentAnswerForTest => _answer;
    internal IReadOnlyList<int> CurrentChoicesForTest => _choices;
    internal string CurrentFeedbackForTest => _feedback;
    internal Vector2 GetChoiceCenterForTest(int index)
    {
        var r = GetChoiceRect(GetCardRect(), index);
        return new Vector2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
    }

    internal Vector2 GetCancelCenterForTest()
    {
        var r = GetCancelRect(GetCardRect());
        return new Vector2(r.X + (r.Width * 0.5f), r.Y + (r.Height * 0.5f));
    }

    public override void Enter()
    {
        _popProgress = 0f;
        Timeline.Tween(0.32f, t => _popProgress = t, Easing.OutBack);
        GenerateQuestion();
    }

    protected override void OnUpdate(float dt)
    {
        if (Input.KeyPressed(KeyboardKey.Escape))
        {
            Close();
            return;
        }

        if (_popProgress < 0.6f)
        {
            Input.ConsumeClick();
            return;
        }

        var card = GetCardRect();
        for (var i = 0; i < _choices.Length; i++)
        {
            if (Input.ClickedIn(GetChoiceRect(card, i)))
            {
                ActivateChoice(i);
                return;
            }
        }

        if (Input.ClickedIn(GetCancelRect(card)))
        {
            Close();
            return;
        }

        // Always consume clicks while overlay is open so underlying scenes never react
        Input.ConsumeClick();
    }

    protected override void OnDraw()
    {
        var card = GetCardRect();
        if (!Raylib.IsWindowReady())
        {
            if (_popProgress < 0.6f)
                return;

            var activated = -1;
            var cancelled = false;
            for (var i = 0; i < _choices.Length; i++)
            {
                if (KeyboardFocusNav.RegisterRect(GetChoiceRect(card, i), enabled: true, out _))
                    activated = i;
            }

            if (KeyboardFocusNav.RegisterRect(GetCancelRect(card), enabled: true, out _))
                cancelled = true;

            if (activated >= 0)
                ActivateChoice(activated);
            else if (cancelled)
                Close();
            return;
        }

        Widgets.DimBackdrop(0.55f);
        Shapes.DrawCard(card, Theme.Panel, Theme.Primary, 0.14f, 4f, shadow: true);

        if (_popProgress < 0.6f) return;

        // Title header strip
        var header = new Rectangle(card.X + 24, card.Y + 20, card.Width - 48, 56);
        Shapes.DrawCard(header, Theme.Primary.WithAlpha(0.12f), null, 0.35f, 0f, shadow: false);
        Text.DrawInRect("Área do Educador", header, 28f, Theme.PrimaryDark, bold: true);

        Text.DrawCentered(_feedback, 640f, card.Y + 104f, 22f, Theme.TextSoft);
        Text.DrawCentered(_question, 640f, card.Y + 158f, 42f, Theme.Text, bold: true);

        // 2×2 grid of numeric answer buttons (all 5 controls always rendered/registered before activating so Tab wrap never truncates)
        var activatedChoice = -1;
        for (var i = 0; i < _choices.Length; i++)
        {
            if (Widgets.Button(GetChoiceRect(card, i), _choiceLabels[i], Theme.Primary, Color.White, fontSize: 32f))
                activatedChoice = i;
        }

        var cancelActivated = Widgets.Button(GetCancelRect(card), "Cancelar", Theme.Gray.Lighten(0.35f), Theme.Text, fontSize: 22f);

        if (activatedChoice >= 0)
            ActivateChoice(activatedChoice);
        else if (cancelActivated)
            Close();
    }

    private void ActivateChoice(int index)
    {
        if (index < 0 || index >= _choices.Length)
            return;

        if (_choices[index] == _answer)
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Scenes.Pop();
            _onUnlocked();
            return;
        }

        Services.Sfx.Play(SfxId.TryAgain);
        _feedback = "Ops! Tente esta nova conta:";
        GenerateQuestion();
    }

    private Rectangle GetCardRect()
    {
        var scale = Math.Clamp(_popProgress, 0.25f, 1.04f);
        var w = CardWidth * scale;
        var h = CardHeight * scale;
        return new Rectangle(
            (VirtualScreen.Width - w) * 0.5f,
            (VirtualScreen.Height - h) * 0.5f,
            w,
            h);
    }

    private static Rectangle GetChoiceRect(Rectangle card, int index)
    {
        var col = index % 2;
        var row = index / 2;
        var startX = 640f - BtnW - (GapX * 0.5f);
        var startY = card.Y + 204f;
        return new Rectangle(
            startX + (col * (BtnW + GapX)),
            startY + (row * (BtnH + GapY)),
            BtnW,
            BtnH);
    }

    private static Rectangle GetCancelRect(Rectangle card) =>
        new(640f - 110f, card.Y + card.Height - 62f, 220f, 46f);

    private void Close()
    {
        Services.Sfx.Play(SfxId.Click);
        Services.Scenes.Pop();
    }

    private void GenerateQuestion()
    {
        var rng = Services.Random;
        var useMultiply = rng.Next(2) == 0;
        if (useMultiply)
        {
            var a = rng.Next(3, 8);
            var b = rng.Next(3, 7);
            _answer = a * b;
            _question = $"Quanto é {a} × {b}?";
        }
        else
        {
            var a = rng.Next(6, 15);
            var b = rng.Next(4, 13);
            _answer = a + b;
            _question = $"Quanto é {a} + {b}?";
        }

        var set = new HashSet<int> { _answer };
        int[] offsets = [-4, -3, -2, -1, 1, 2, 3, 4, 5];
        var guard = 0;
        while (set.Count < 4 && guard < 40)
        {
            guard++;
            var candidate = _answer + offsets[rng.Next(offsets.Length)];
            if (candidate > 0) set.Add(candidate);
        }

        _choices = set.OrderBy(_ => rng.Next()).ToArray();
        _choiceLabels = new string[_choices.Length];
        for (var i = 0; i < _choices.Length; i++)
            _choiceLabels[i] = _choices[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}

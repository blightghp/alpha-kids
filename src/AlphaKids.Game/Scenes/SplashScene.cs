using System.Numerics;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Scenes;

/// <summary>
/// Animated storybook tropical splash screen shown at startup.
/// Lalá bounces in, the ALPHA KIDS title pops in with golden sparkles, and the child clicks
/// "Vamos Jogar!" (or advances gently after 4.2 s) to reach <see cref="ProfileSelectScene"/>.
/// </summary>
public sealed class SplashScene(GameServices services) : Scene(services)
{
    private const float AutoAdvanceSeconds = 4.2f;

    private float _mascotProgress;
    private float _titleProgress;
    private float _subtitleProgress;
    private float _buttonProgress;
    private bool _navigated;

    public override void Enter()
    {
        _mascotProgress = 0f;
        _titleProgress = 0f;
        _subtitleProgress = 0f;
        _buttonProgress = 0f;
        _navigated = false;

        Timeline.Tween(0.85f, t => _mascotProgress = t, Easing.OutBack, delaySeconds: 0.05f);
        Timeline.Tween(0.75f, t => _titleProgress = t, Easing.OutBack, delaySeconds: 0.25f);
        Timeline.Tween(0.50f, t => _subtitleProgress = t, Easing.OutCubic, delaySeconds: 0.35f);
        Timeline.Tween(0.55f, t => _buttonProgress = t, Easing.OutBack, delaySeconds: 0.45f);

        Timeline.After(0.32f, () =>
        {
            Services.Sfx.Play(SfxId.Sparkle);
            Particles.BurstSparkles(new Vector2(445, 408), Theme.Yellow, 14, 150f);
            Particles.BurstSparkles(new Vector2(835, 408), Theme.Yellow, 14, 150f);
        });

        Timeline.After(0.95f, () => Particles.BurstSparkles(new Vector2(640, 240), Theme.Yellow, 18, 170f));

        Services.Speech.Speak("Olá! Bem-vindo ao Alpha Kids!", interrupt: true);
    }

    protected override void OnUpdate(float dt)
    {
        if (_navigated) return;

        if (Time >= AutoAdvanceSeconds
            || Input.KeyPressed(KeyboardKey.Enter)
            || Input.KeyPressed(KeyboardKey.Space))
        {
            GoToProfiles();
        }
    }

    protected override void OnDraw()
    {
        WorldBackgrounds.Draw(WorldTheme.Praia, Time);

        // Soft warm storybook glow behind Lalá and title
        Raylib.DrawCircleGradient(
            new Vector2(640, 270),
            260f,
            Theme.Panel.WithAlpha(0.55f),
            Theme.Panel.WithAlpha(0f));

        // Gentle floating decorative sparkles around the title
        for (var i = 0; i < 6; i++)
        {
            var angle = (Time * 0.45f) + (i * MathF.PI / 3f);
            var sx = 640f + (MathF.Cos(angle) * (275f + (18f * MathF.Sin((Time * 2f) + i))));
            var sy = 330f + (MathF.Sin(angle) * 125f);
            var twinkle = 7f + (5f * Easing.SmoothPulse(Time + (i * 0.6f), 4f));
            Shapes.DrawSparkle(new Vector2(sx, sy), twinkle, Theme.Yellow.WithAlpha(0.85f), Time * 45f);
        }

        // Lalá flying / bouncing in
        var mascotStart = new Vector2(460f, 520f);
        var mascotEnd = new Vector2(640f, 240f);
        var mascotPos = Vector2.Lerp(mascotStart, mascotEnd, _mascotProgress);
        var mascotScale = Math.Max(0.01f, 1.55f * Math.Clamp(_mascotProgress, 0f, 1.15f));
        var mood = Services.Speech.IsSpeaking ? MascotMood.Talking : MascotMood.Happy;
        MascotRenderer.Draw(mascotPos, mascotScale, mood, Time);

        // ALPHA KIDS title popping in
        if (_titleProgress > 0.01f)
        {
            var titleScale = Math.Max(0.05f, _titleProgress);
            var titleSize = 78f * titleScale;
            var titleCenter = new Vector2(640f, 408f);
            // Warm golden halo pill behind title for high legibility over beach sky
            var pillW = 600f * Math.Min(1f, titleScale);
            var pillH = 104f * Math.Min(1f, titleScale);
            Shapes.DrawCard(
                new Rectangle(640f - (pillW * 0.5f), 408f - (pillH * 0.5f), pillW, pillH),
                Theme.Panel.WithAlpha(0.92f),
                Theme.Yellow,
                0.45f,
                4f,
                shadow: true);
            Text.DrawShadowed("ALPHA KIDS", titleCenter, titleSize, Theme.Primary, bold: true, offset: 3f);
        }

        // Subtitle sliding in gently
        if (_subtitleProgress > 0.01f)
        {
            var subY = Easing.Lerp(515f, 494f, _subtitleProgress);
            Shapes.DrawCard(
                new Rectangle(410f, subY - 24f, 460f, 48f),
                Theme.Panel.WithAlpha(0.88f * _subtitleProgress),
                Theme.Sky.WithAlpha(0.6f * _subtitleProgress),
                0.5f,
                2f,
                shadow: false);
            Text.DrawCentered(
                "Aprender a ler brincando",
                640f,
                subY,
                30f,
                Theme.Text.WithAlpha(_subtitleProgress),
                bold: true);
        }

        // Top-right speaker button to replay welcome greeting
        if (Widgets.SpeakerButton(new Vector2(1214, 58), 32, Services.Speech.IsSpeaking, Time))
        {
            Services.Sfx.Play(SfxId.Click);
            Services.Speech.Speak("Olá! Bem-vindo ao Alpha Kids! Aprender a ler brincando.", interrupt: true);
        }

        // Big inviting "Vamos Jogar!" CTA button
        if (_buttonProgress > 0.15f)
        {
            var sc = Math.Clamp(_buttonProgress, 0.2f, 1.08f);
            var pulse = 1f + (0.025f * MathF.Sin(Time * 4.2f));
            var bw = 350f * sc * pulse;
            var bh = 86f * sc * pulse;
            var btnRect = new Rectangle(640f - (bw * 0.5f), 588f - (bh * 0.5f), bw, bh);
            if (Widgets.Button(btnRect, "Vamos Jogar!", Theme.Green, Color.White, fontSize: 34f * Math.Min(1f, sc)))
                GoToProfiles();
        }

        // Click anywhere after 1.2s advances smoothly
        if (!_navigated && Time >= 1.2f && Input.ConsumeClick())
            GoToProfiles();

        BrandFooter.Draw(lightText: false, rightAligned: false, y: 704f);
    }

    private void GoToProfiles()
    {
        if (_navigated) return;
        _navigated = true;
        Services.Sfx.Play(SfxId.Click);

        if (!Services.App.Onboarding.HasAcceptedCurrentTerms())
        {
            Services.Scenes.Go(new LegalTermsScene(Services));
            return;
        }

        if (Services.App.Profiles.ListProfiles().Count == 0)
        {
            Services.Scenes.Go(new WelcomeOnboardingScene(Services));
            return;
        }

        Services.Scenes.Go(new ProfileSelectScene(Services));
    }
}

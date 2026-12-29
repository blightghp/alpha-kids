using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.Art;

/// <summary>
/// Stage P-04 Visible Companion Guide Dispatcher (A-14, Doc 04 §7, Doc 09 §4):
/// Gives a real animated visible body to the active voice persona inside exercises and previews:
/// <list type="bullet">
///   <item><see cref="VoicePersona.LalaJovem"/> → <b>Lalá</b> (Arara-Azul Cartógrafa with brass compass, 2-Bone IK hint wing, gaze tracking &amp; real lip-sync).</item>
///   <item><see cref="VoicePersona.LucasJovem"/> → <b>Lucas</b> (Menino Explorador with grandpa's oversized explorer hat jumping on celebration, backpack, gaze tracking &amp; live lip-sync).</item>
///   <item><see cref="VoicePersona.BiaSuave"/> → <b>Bia</b> (Contadora do Caderno-Semente with glowing ink sprouts, gap-tooth smile, gaze tracking &amp; live lip-sync).</item>
/// </list>
/// </summary>
public static class CompanionRenderer
{
    // Instância reutilizável para previews estáticos (0 B/quadro)
    private static readonly LalaRigController SharedLalaPreviewRig = new();

    public static void DrawActiveGuide(
        VoicePersona persona,
        Vector2 center,
        float scale,
        MascotMood mood,
        float time,
        bool flipX = false,
        Vector2? pointTarget = null,
        float speechAmplitude = 0f)
    {
        switch (persona)
        {
            case VoicePersona.LucasJovem:
                DrawLucasGuide(center, scale, mood, time, pointTarget, speechAmplitude);
                break;

            case VoicePersona.BiaSuave:
                DrawBiaGuide(center, scale, mood, time, pointTarget, speechAmplitude);
                break;

            default:
                DrawLalaRigGuide(center, scale, mood, flipX, pointTarget, speechAmplitude);
                break;
        }
    }

    private static void DrawLalaRigGuide(
        Vector2 center,
        float scale,
        MascotMood mood,
        bool flipX,
        Vector2? pointTarget,
        float speechAmplitude)
    {
        var expr = LalaTutorStageView.MapPedagogicalExpression(
            mood,
            errorCount: mood == MascotMood.Thinking ? 1 : 0,
            hintActive: pointTarget.HasValue,
            isCompleting: mood == MascotMood.Celebrating,
            revealedAnswer: false,
            isSpeaking: speechAmplitude > 0.05f || mood == MascotMood.Talking,
            speechAmplitude: speechAmplitude);

        var dt = Math.Clamp(RenderClock.Delta, 1f / 240f, 1f / 20f);
        var rigScale = MathF.Max(0.4f, scale * 1.95f);
        var rootPos = center + new Vector2(0f, 24f * rigScale);
        var input = new LalaRigStepInput(
            RootPosition: rootPos,
            Velocity: Vector2.Zero,
            Scale: rigScale,
            FacingDir: flipX ? -1 : 1,
            Expression: expr,
            PoseMode: LalaPoseMode.IdlePerched,
            SpeechAmplitude: speechAmplitude,
            WingPointTargetWorld: pointTarget,
            ProtectedZoneA: null);

        SharedLalaPreviewRig.Step(dt, in input, GraphicsQualityRuntime.ActiveProfile);
        LalaRig2DRenderer.Draw(SharedLalaPreviewRig, drawGroundShadow: true, calm: GraphicsQualityRuntime.ActiveProfile.VisualComfortModeActive);
    }

    private static void DrawLucasGuide(Vector2 center, float scale, MascotMood mood, float time, Vector2? pointTarget, float speechAmp)
    {
        var expr = MapMoodToExpression(mood, speechAmp);
        var hop = mood switch
        {
            MascotMood.Celebrating => -MathF.Abs(MathF.Sin(time * 6.5f)) * 12f * scale,
            MascotMood.Happy => -MathF.Abs(MathF.Sin(time * 5.0f)) * 7f * scale,
            _ => 0f,
        };

        var pos = center + new Vector2(0f, hop);
        if (mood is MascotMood.Happy or MascotMood.Celebrating)
            Raylib.DrawCircleV(pos + new Vector2(0f, -8f * scale), 56f * scale, Theme.Yellow.WithAlpha(0.16f));

        CastRenderer.DrawLucasExplorador(pos, scale * 1.08f, time, silhouetteOnly: false, expression: expr, speechAmplitude: speechAmp, lookTarget: pointTarget ?? Input.Mouse);

        // Friendly magnifying-glass hint sparkle pointing toward active target!
        if (pointTarget is { } target)
        {
            var dir = Vector2.Normalize(target - pos);
            if (float.IsFinite(dir.X) && float.IsFinite(dir.Y))
                Shapes.DrawSparkle(pos + (dir * 52f * scale), 10f * scale, Theme.Yellow, time * 55f);
        }
    }

    private static void DrawBiaGuide(Vector2 center, float scale, MascotMood mood, float time, Vector2? pointTarget, float speechAmp)
    {
        var expr = MapMoodToExpression(mood, speechAmp);
        var hop = mood switch
        {
            MascotMood.Celebrating => -MathF.Abs(MathF.Sin(time * 6.2f)) * 11f * scale,
            MascotMood.Happy => -MathF.Abs(MathF.Sin(time * 4.8f)) * 6f * scale,
            _ => 0f,
        };

        var pos = center + new Vector2(0f, hop);
        if (mood is MascotMood.Happy or MascotMood.Celebrating)
            Raylib.DrawCircleV(pos + new Vector2(0f, -8f * scale), 56f * scale, Theme.Purple.WithAlpha(0.14f));

        CastRenderer.DrawBiaContadora(pos, scale * 1.08f, time, silhouetteOnly: false, expression: expr, speechAmplitude: speechAmp, lookTarget: pointTarget ?? Input.Mouse);

        if (pointTarget is { } target)
        {
            var dir = Vector2.Normalize(target - pos);
            if (float.IsFinite(dir.X) && float.IsFinite(dir.Y))
                Shapes.DrawSparkle(pos + (dir * 52f * scale), 10f * scale, Theme.Green, time * 55f);
        }
    }

    private static int MapMoodToExpression(MascotMood mood, float speechAmp)
    {
        if (speechAmp > 0.08f || mood == MascotMood.Talking)
            return 4; // Speaking
        return mood switch
        {
            MascotMood.Celebrating or MascotMood.Happy => 1,
            MascotMood.Thinking => 2,
            MascotMood.Encouraging => 3,
            _ => 0,
        };
    }
}

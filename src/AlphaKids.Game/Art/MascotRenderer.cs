using System.Numerics;
using AlphaKids.Domain.Simulation;
using AlphaKids.Game.Rendering;
using Raylib_cs;

namespace AlphaKids.Game.Art;

public enum MascotMood
{
    Idle,
    Talking,
    Happy,
    Thinking,
    Encouraging,
    Celebrating,
}

/// <summary>
/// Procedural animated renderer for Lalá, a arara-azul (hyacinth macaw mascot).
/// Owner: Squad Art (M3) — keep public signature unchanged.
/// </summary>
public static class MascotRenderer
{
    private static readonly Color CobaltDeep = Theme.Hex(0x114594);
    private static readonly Color CobaltMain = Theme.Primary;       // #1E6FD9
    private static readonly Color CobaltBright = Theme.Hex(0x4594F7);
    private static readonly Color CobaltBelly = Theme.Hex(0x6EB1FF);
    private static readonly Color GoldRing = Theme.Yellow;          // #FFC93C
    private static readonly Color GoldDeep = Theme.Hex(0xF2A91D);
    private static readonly Color BeakDark = Theme.Hex(0x282E3A);
    private static readonly Color BeakMid = Theme.Hex(0x3B4454);
    private static readonly Color BeakShine = Theme.Hex(0x748299);
    private static readonly Color MouthPink = Theme.Hex(0xF26D7D);
    private static readonly Color FootColor = Theme.Hex(0x434B59);
    private static readonly Color[] CelebrationConfetti = [Theme.Yellow, Theme.Pink, Theme.Green, Theme.Orange, Theme.Purple];

    // Stage 2 (Pillar 3.1 / ADR-0010): Critically damped spring inertialization channels for silky C1 mood transitions
    private sealed class InertialMascotPose
    {
        public MascotMood LastMood = MascotMood.Idle;
        public float LastTime = -1f;
        public float PrevBobY;
        public float PrevBodyTilt;
        public float PrevHeadTilt;
        public float PrevBeakOpen;
        public InertialSpring1D BobY = new(0.16f);
        public InertialSpring1D BodyTilt = new(0.15f);
        public InertialSpring1D HeadTilt = new(0.14f);
        public InertialSpring1D BeakOpen = new(0.10f);
    }

    private static readonly InertialMascotPose MainPose = new();

    /// <summary>
    /// Live speech audio amplitude [0..1] fed every frame from <c>ISpeechService.CurrentSpeechAmplitude</c>
    /// (Stage P-04 real lip-sync — zero heap allocations).
    /// </summary>
    public static float LiveSpeechAmplitude { get; set; }

    public static void Draw(Vector2 center, float scale, MascotMood mood, float time, bool flipX = false, Vector2? pointTarget = null)
    {
        if (!float.IsFinite(time)) time = 0f;
        var s = float.IsFinite(scale) ? MathF.Max(0.1f, scale) : 1f;
        var dir = flipX ? -1f : 1f;

        // Mood-driven target kinematics
        var breathe = MathF.Sin(time * 2.8f);
        var targetBobY = mood switch
        {
            MascotMood.Idle => breathe * 3.0f * s,
            MascotMood.Talking => MathF.Sin(time * 5.5f) * 3.2f * s,
            MascotMood.Happy => -MathF.Abs(MathF.Sin(time * 5.2f)) * 13.5f * s,
            MascotMood.Thinking => MathF.Sin(time * 2.0f) * 2.2f * s,
            MascotMood.Encouraging => MathF.Sin(time * 3.8f) * 4.0f * s,
            MascotMood.Celebrating => -MathF.Abs(MathF.Sin(time * 6.8f)) * 18.0f * s,
            _ => 0f,
        };

        var targetBodyTilt = mood switch
        {
            MascotMood.Happy => MathF.Sin(time * 5.2f) * 5.0f * dir,
            MascotMood.Thinking => -4.5f * dir,
            MascotMood.Encouraging => 4.5f * dir,
            MascotMood.Celebrating => MathF.Sin(time * 6.8f) * 9.5f * dir,
            _ => 0f,
        };

        var targetHeadTilt = mood switch
        {
            MascotMood.Idle => MathF.Sin(time * 1.4f) * 2.5f * dir,
            MascotMood.Talking => MathF.Sin(time * 6.5f) * 4.5f * dir,
            MascotMood.Happy => MathF.Sin(time * 5.2f) * 6.5f * dir,
            MascotMood.Thinking => -13.0f * dir,
            MascotMood.Encouraging => 6.0f * dir,
            MascotMood.Celebrating => MathF.Sin(time * 6.8f) * 11.0f * dir,
            _ => 0f,
        };

        var targetBeakOpen = mood switch
        {
            MascotMood.Talking => LiveSpeechAmplitude > 0.04f
                ? Math.Clamp(LiveSpeechAmplitude * 1.65f, 0.12f, 1.0f)
                : 0.25f + (0.75f * MathF.Abs(MathF.Sin(time * 11.5f))),
            MascotMood.Happy => MathF.Max(LiveSpeechAmplitude * 1.4f, 0.45f + (0.20f * MathF.Sin(time * 5.2f))),
            MascotMood.Celebrating => MathF.Max(LiveSpeechAmplitude * 1.4f, 0.72f + (0.22f * MathF.Abs(MathF.Sin(time * 9.0f)))),
            MascotMood.Encouraging => MathF.Max(LiveSpeechAmplitude * 1.4f, 0.28f),
            _ => LiveSpeechAmplitude > 0.04f ? Math.Clamp(LiveSpeechAmplitude * 1.55f, 0f, 0.95f) : 0f,
        };

        // Critically damped spring inertialization across mood transitions (C1 continuity in O(1)!)
        // When drawn multiple times on the exact same frame timestamp (e.g. GalleryScene showing all 6 moods),
        // render target kinematics directly without cross-contaminating the main scene mascot state.
        var pose = MainPose;
        float bobY;
        float bodyTilt;
        float headTilt;
        float beakOpen;

        if (MathF.Abs(time - pose.LastTime) < 1e-5f && pose.LastTime >= 0f)
        {
            bobY = targetBobY;
            bodyTilt = targetBodyTilt;
            headTilt = targetHeadTilt;
            beakOpen = Math.Clamp(targetBeakOpen, 0f, 1f);
        }
        else
        {
            var dt = pose.LastTime < 0f || time < pose.LastTime
                ? 1f / 60f
                : Math.Clamp(time - pose.LastTime, 0f, 1f / 20f);
            if (pose.LastTime >= 0f && mood != pose.LastMood)
            {
                pose.BobY.TriggerTransition(pose.PrevBobY, 0f, targetBobY, 0f, 0.16f);
                pose.BodyTilt.TriggerTransition(pose.PrevBodyTilt, 0f, targetBodyTilt, 0f, 0.15f);
                pose.HeadTilt.TriggerTransition(pose.PrevHeadTilt, 0f, targetHeadTilt, 0f, 0.14f);
                pose.BeakOpen.TriggerTransition(pose.PrevBeakOpen, 0f, targetBeakOpen, 0f, 0.09f);
            }

            if (dt > 0f)
            {
                pose.BobY.Advance(dt);
                pose.BodyTilt.Advance(dt);
                pose.HeadTilt.Advance(dt);
                pose.BeakOpen.Advance(dt);
            }

            bobY = pose.BobY.Evaluate(targetBobY);
            bodyTilt = pose.BodyTilt.Evaluate(targetBodyTilt);
            headTilt = pose.HeadTilt.Evaluate(targetHeadTilt);
            beakOpen = Math.Clamp(pose.BeakOpen.Evaluate(targetBeakOpen), 0f, 1f);

            pose.LastMood = mood;
            pose.LastTime = time;
            pose.PrevBobY = bobY;
            pose.PrevBodyTilt = bodyTilt;
            pose.PrevHeadTilt = headTilt;
            pose.PrevBeakOpen = beakOpen;
        }

        var blinking = mood is MascotMood.Idle or MascotMood.Thinking && (time % 3.6f) > 3.44f;
        var happyEyes = mood is MascotMood.Happy or MascotMood.Celebrating;

        var jumpLift = MathF.Max(0f, -bobY / s);
        var bodyPos = center + new Vector2(0f, (10f * s) + bobY);

        // Soft warm celebratory storybook halo behind Lalá when happy or celebrating
        if (mood is MascotMood.Happy or MascotMood.Celebrating)
        {
            var haloPulse = 0.88f + (0.12f * MathF.Sin(time * 5.5f));
            Raylib.DrawCircleV(bodyPos + new Vector2(0f, -14f * s), 68f * s * haloPulse, Theme.Yellow.WithAlpha(0.14f));
            Raylib.DrawCircleV(bodyPos + new Vector2(0f, -14f * s), 48f * s * haloPulse, Theme.Yellow.WithAlpha(0.16f));
        }

        // 1. Soft ground shadow (shrinks when jumping)
        var shadowScale = Math.Clamp(1f - (jumpLift * 0.015f), 0.62f, 1.05f);
        VectorArt.SoftShadow(
            center + new Vector2(-2f * dir * s, 69f * s),
            36f * s * shadowScale,
            9.5f * s * shadowScale,
            0.16f * shadowScale);

        // 2. Sweeping hyacinth tail feathers behind body
        DrawTail(bodyPos, s, dir, time, mood);

        // 3. Far-side wing (behind torso)
        DrawBackWing(bodyPos, s, dir, time, mood);

        // 4. Cute dark macaw feet
        DrawFeet(bodyPos, s, dir, jumpLift);

        // 5. Sculpted cobalt-blue torso with volume-preserving squash & stretch (det(S) = sx * sy = 1)
        var breathStretch = 1f + (breathe * 0.022f) + Math.Clamp(jumpLift * 0.006f, 0f, 0.10f);
        var invBreath = 1f / breathStretch;
        var bodyRx = 31f * s * invBreath;
        var bodyRy = 39f * s * breathStretch;

        // Deep cobalt outline / back contour
        VectorArt.RotatedEllipse(bodyPos + new Vector2(-3f * dir * s, 1f * s), bodyRx * 1.04f, bodyRy * 1.02f, bodyTilt - (6f * dir), CobaltDeep);
        // Main cobalt body
        VectorArt.RotatedEllipse(bodyPos, bodyRx, bodyRy, bodyTilt - (4f * dir), CobaltMain);
        // Soft sunlit chest highlight
        VectorArt.RotatedEllipse(bodyPos + new Vector2(7f * dir * s, 4f * s), bodyRx * 0.66f, bodyRy * 0.72f, bodyTilt - (2f * dir), CobaltBright);
        VectorArt.RotatedEllipse(bodyPos + new Vector2(9f * dir * s, 8f * s), bodyRx * 0.42f, bodyRy * 0.48f, bodyTilt, CobaltBelly.WithAlpha(0.55f));

        // Subtle scalloped breast feather texture
        var featherCol = CobaltMain.WithAlpha(0.32f);
        VectorArt.Arc(bodyPos + new Vector2(5f * dir * s, 2f * s), 7f * s, 25f, 155f, 2f * s, featherCol, 8);
        VectorArt.Arc(bodyPos + new Vector2(14f * dir * s, 8f * s), 6.5f * s, 25f, 155f, 2f * s, featherCol, 8);
        VectorArt.Arc(bodyPos + new Vector2(4f * dir * s, 16f * s), 6.5f * s, 25f, 155f, 2f * s, featherCol, 8);

        // Smooth neck bridge connecting torso and head
        var headPos = bodyPos + VectorArt.Rot(new Vector2(3f * dir * s, -44f * s), bodyTilt * 0.5f);
        VectorArt.Capsule(
            bodyPos + new Vector2(1f * dir * s, -22f * s),
            headPos + new Vector2(0f, 10f * s),
            20f * s,
            CobaltMain);

        // 6. Head, crest, golden eye-rings, expressive eyes (with Gaze Tracking!), hooked beak
        DrawHead(headPos, s, dir, headTilt, beakOpen, blinking, happyEyes, mood, time, pointTarget ?? Core.Input.Mouse);

        // 7. Near-side expressive wing (drawn over torso; solves 2-Bone IK toward hint target when pointing!)
        DrawFrontWing(bodyPos, headPos, s, dir, time, mood, pointTarget);

        // 8. Mood overlays (speech puffs, thought '?', heart/star, orbiting celebration stars & confetti)
        DrawMoodEffects(center, headPos, bodyPos, s, dir, mood, time);
    }

    private static void DrawTail(Vector2 bodyPos, float s, float dir, float time, MascotMood mood)
    {
        var swaySpeed = mood == MascotMood.Celebrating ? 8.5f : mood == MascotMood.Happy ? 6.0f : 2.4f;
        var swayAmp = mood is MascotMood.Celebrating or MascotMood.Happy ? 7.5f : 3.2f;
        var sway = MathF.Sin(time * swaySpeed) * swayAmp;
        var tailBase = bodyPos + new Vector2(-18f * dir * s, 20f * s);

        VectorArt.Petal(tailBase + new Vector2(2f * dir * s, -2f * s), 62f * s, 18f * s, MirrorAngle(126f + sway, dir), CobaltDeep);
        VectorArt.Petal(tailBase, 74f * s, 20f * s, MirrorAngle(118f + (sway * 0.85f), dir), CobaltMain);
        VectorArt.Petal(tailBase + new Vector2(5f * dir * s, 2f * s), 58f * s, 14f * s, MirrorAngle(110f + (sway * 0.7f), dir), CobaltBright);
    }

    private static void DrawBackWing(Vector2 bodyPos, float s, float dir, float time, MascotMood mood)
    {
        var shoulder = bodyPos + new Vector2(18f * dir * s, -12f * s);
        float angle;
        float len;
        switch (mood)
        {
            case MascotMood.Happy:
                angle = -34f + (MathF.Sin(time * 13f) * 16f);
                len = 46f * s;
                break;
            case MascotMood.Celebrating:
                angle = -48f + (MathF.Sin(time * 17f) * 24f);
                len = 50f * s;
                break;
            case MascotMood.Talking:
                angle = -8f + (MathF.Sin(time * 8f) * 10f);
                len = 36f * s;
                break;
            case MascotMood.Encouraging:
                angle = 12f + (MathF.Sin(time * 4f) * 5f);
                len = 34f * s;
                break;
            default:
                // Subtly tucked on far side
                angle = 55f + (MathF.Sin(time * 2.8f) * 3f);
                len = 28f * s;
                break;
        }

        VectorArt.Petal(shoulder, len, 21f * s, MirrorAngle(angle, dir), CobaltDeep);
        VectorArt.Petal(shoulder + new Vector2(-2f * dir * s, 3f * s), len * 0.84f, 16f * s, MirrorAngle(angle + 12f, dir), CobaltMain);
    }

    private static void DrawFeet(Vector2 bodyPos, float s, float dir, float jumpLift)
    {
        var liftOffset = Math.Clamp(jumpLift * 0.35f, 0f, 6f) * s;
        var leftFoot = bodyPos + new Vector2(-10f * dir * s, (42f * s) - liftOffset);
        var rightFoot = bodyPos + new Vector2(11f * dir * s, (42f * s) - liftOffset);

        DrawOneFoot(leftFoot, s, dir, hasBrassCompass: false);
        DrawOneFoot(rightFoot, s, dir, hasBrassCompass: true);
    }

    private static void DrawOneFoot(Vector2 ankle, float s, float dir, bool hasBrassCompass)
    {
        // Short feathered leg cuff
        VectorArt.Capsule(ankle + new Vector2(0f, -8f * s), ankle, 4.2f * s, CobaltDeep);
        // Lore signature: Grandma's brass ankle compass pointing toward lost rhymes!
        if (hasBrassCompass)
        {
            Raylib.DrawCircleV(ankle + new Vector2(1.5f * dir * s, -2.5f * s), 4.6f * s, Theme.Hex(0xB88224));
            Raylib.DrawCircleV(ankle + new Vector2(1.5f * dir * s, -2.5f * s), 3.3f * s, Theme.Yellow);
            Raylib.DrawCircleV(ankle + new Vector2(2.2f * dir * s, -3.2f * s), 1.3f * s, Theme.Red);
        }
        // Three rounded bird toes
        VectorArt.Capsule(ankle, ankle + new Vector2(-7f * dir * s, 7f * s), 3.3f * s, FootColor);
        VectorArt.Capsule(ankle, ankle + new Vector2(2f * dir * s, 8.5f * s), 3.5f * s, FootColor);
        VectorArt.Capsule(ankle, ankle + new Vector2(10f * dir * s, 6.5f * s), 3.3f * s, FootColor);
        // Tiny lighter highlights on toes
        Raylib.DrawCircleV(ankle + new Vector2(2f * dir * s, 7.5f * s), 1.4f * s, FootColor.Lighten(0.35f));
    }

    private static void DrawHead(
        Vector2 headPos,
        float s,
        float dir,
        float headTilt,
        float beakOpen,
        bool blinking,
        bool happyEyes,
        MascotMood mood,
        float time,
        Vector2? lookTarget = null)
    {
        Vector2 Hp(float dx, float dy) =>
            headPos + VectorArt.Rot(new Vector2(dx * dir * s, dy * s), headTilt);

        // Head crest feathers (3 buoyant hyacinth plumes that ruffle proudly like a feather duster on celebration!)
        var excite = mood is MascotMood.Celebrating or MascotMood.Happy ? 1.8f : 1.0f;
        var crestFlutter = MathF.Sin((time * (3.5f * excite)) + 0.5f) * (4f * excite);
        var crestBase = Hp(-4f, -21f);
        VectorArt.Petal(crestBase, (24f + (excite * 2f)) * s, 10.5f * s, MirrorAngle(-128f + crestFlutter, dir) + headTilt, CobaltDeep);
        VectorArt.Petal(crestBase + VectorArt.Rot(new Vector2(3f * dir * s, -1f * s), headTilt), (28f + (excite * 3f)) * s, 11.5f * s, MirrorAngle(-110f + (crestFlutter * 0.8f), dir) + headTilt, CobaltMain);
        VectorArt.Petal(crestBase + VectorArt.Rot(new Vector2(6f * dir * s, 0f), headTilt), (21f + (excite * 2f)) * s, 9.5f * s, MirrorAngle(-90f + (crestFlutter * 0.6f), dir) + headTilt, CobaltBright);

        // Main rounded head silhouette
        VectorArt.RotatedEllipse(Hp(-1f, 0f), 29f * s, 26.5f * s, headTilt, CobaltDeep);
        VectorArt.RotatedEllipse(Hp(0f, -0.5f), 27.5f * s, 25.5f * s, headTilt, CobaltMain);
        // Forehead shine
        VectorArt.RotatedEllipse(Hp(4f, -12f), 14f * s, 7.5f * s, headTilt + (12f * dir), CobaltBright.WithAlpha(0.65f));

        // Golden-yellow hyacinth macaw eye rings (signature feature!)
        var nearEyePos = Hp(-1f, -3f);
        var farEyePos = Hp(17.5f, -4.5f);

        VectorArt.RotatedEllipse(farEyePos, 8.8f * s, 8.6f * s, headTilt, GoldDeep);
        VectorArt.RotatedEllipse(farEyePos, 8.0f * s, 7.8f * s, headTilt, GoldRing);

        VectorArt.RotatedEllipse(nearEyePos, 11.2f * s, 10.4f * s, headTilt, GoldDeep);
        VectorArt.RotatedEllipse(nearEyePos, 10.2f * s, 9.5f * s, headTilt, GoldRing);

        // Eye look direction: smooth gaze tracking toward cursor / active hint target!
        var lookX = mood == MascotMood.Thinking ? 0.45f * dir : 0.35f * dir;
        var lookY = mood == MascotMood.Thinking ? -0.55f : -0.1f;
        if (lookTarget is { } lt && mood != MascotMood.Thinking && float.IsFinite(lt.X) && float.IsFinite(lt.Y))
        {
            var delta = lt - nearEyePos;
            var dist = delta.Length();
            if (dist > 8f)
            {
                lookX = Math.Clamp(delta.X / MathF.Max(dist, 90f), -0.55f, 0.55f);
                lookY = Math.Clamp(delta.Y / MathF.Max(dist, 90f), -0.45f, 0.45f);
            }
        }

        // Near eye
        VectorArt.CuteEye(nearEyePos, 7.2f * s, lookX, lookY, blinking, happyEyes, Theme.Hex(0x3B2A1E));
        // Far eye (warm friendly wink in Encouraging!)
        var farHappy = happyEyes || mood == MascotMood.Encouraging;
        VectorArt.CuteEye(farEyePos, 5.7f * s, lookX, lookY, blinking, farHappy, Theme.Hex(0x3B2A1E));

        // Rosy cheeks in joyful / warm moods
        if (mood is MascotMood.Happy or MascotMood.Celebrating or MascotMood.Encouraging)
            VectorArt.Cheek(Hp(-6f, 8.5f), 6.2f * s, 3.8f * s, 0.55f);

        // Golden-yellow lower beak chin patch (signature hyacinth macaw marking!)
        VectorArt.RotatedEllipse(Hp(14.5f, 13.5f), 11.5f * s, 6.2f * s, headTilt - (10f * dir), GoldDeep);
        VectorArt.RotatedEllipse(Hp(14.5f, 12.8f), 10.6f * s, 5.5f * s, headTilt - (10f * dir), GoldRing);

        // Hooked dark curved macaw beak (hinged lower mandible + inner mouth when open)
        var lowerDrop = beakOpen * 7.5f;
        if (beakOpen > 0.08f)
        {
            // Warm rosy mouth interior + cute tongue
            var mouthA = Hp(12f, 5f);
            var mouthB = Hp(32f, 7f);
            var mouthC = Hp(26f, 14f + lowerDrop);
            var mouthD = Hp(13f, 12f + (lowerDrop * 0.7f));
            VectorArt.Quad(mouthA, mouthB, mouthC, mouthD, MouthPink.Darken(0.18f));
            VectorArt.RotatedEllipse(Hp(21f, 11.5f + (lowerDrop * 0.55f)), 5.8f * s, 3.2f * s, headTilt, MouthPink.Lighten(0.12f));
        }

        // Lower mandible
        var lb0 = Hp(12f, 10.5f + (lowerDrop * 0.45f));
        var lb1 = Hp(29f, 9.5f + (lowerDrop * 0.9f));
        var lb2 = Hp(25f, 16.5f + lowerDrop);
        var lb3 = Hp(14f, 15.5f + (lowerDrop * 0.55f));
        VectorArt.Quad(lb0, lb1, lb2, lb3, BeakDark);

        // Upper hooked mandible (classic sculptural macaw profile)
        Span<Vector2> upperBeak =
        [
            Hp(9f, 0.5f),
            Hp(22f, -3.5f),
            Hp(34.5f, 0.5f),
            Hp(40.5f, 8.5f),
            Hp(36.5f, 18.0f),
            Hp(30.5f, 11.5f),
            Hp(20f, 10.5f),
            Hp(10f, 8.5f),
        ];
        VectorArt.Poly(upperBeak, BeakDark);

        // Subtle midtone & glossy highlight along upper beak ridge
        VectorArt.BezierCurve(Hp(14f, 0.5f), Hp(27f, -1.5f), Hp(36f, 7.5f), 3.6f * s, BeakMid, 10);
        VectorArt.BezierCurve(Hp(16f, -0.5f), Hp(26f, -1.8f), Hp(33f, 4.0f), 1.8f * s, BeakShine, 8);
    }

    private static void DrawFrontWing(Vector2 bodyPos, Vector2 headPos, float s, float dir, float time, MascotMood mood, Vector2? pointTarget)
    {
        var shoulder = bodyPos + new Vector2(-14f * dir * s, -10f * s);

        // Stage 3 (Pillar 3.2 / ADR-0010): Analytical 2-Bone IK aiming Lalá's wing physically toward the active hint!
        if (pointTarget is { } target && float.IsFinite(target.X) && float.IsFinite(target.Y))
        {
            var upperLen = 28f * s;
            var lowerLen = 30f * s;
            var toTarget = target - shoulder;
            var dist = toTarget.Length();
            var aimDir = dist > 1e-4f ? toTarget / dist : new Vector2(dir, -0.4f);
            var gentlePulse = MathF.Sin(time * 7f) * 3.5f * s;
            var reachPoint = shoulder + (aimDir * MathF.Min(dist, (upperLen + lowerLen) * 0.92f + gentlePulse));

            var ik = InverseKinematics2D.SolveTwoBone(shoulder, reachPoint, upperLen, lowerLen, bendClockwise: dir < 0f);
            var lowerDeg = ik.LowerAngleRad * (180f / MathF.PI);

            VectorArt.Capsule(ik.Root, ik.Elbow, 11.5f * s, CobaltDeep);
            VectorArt.Capsule(ik.Root, ik.Elbow, 9.5f * s, CobaltMain);
            VectorArt.Petal(ik.Elbow, lowerLen * 1.15f, 15f * s, lowerDeg, CobaltMain);
            VectorArt.Petal(ik.Elbow, lowerLen * 0.85f, 10f * s, lowerDeg, CobaltBright);
            // Friendly golden pointer sparkle at wingtip guiding the child's gaze toward the hint!
            Shapes.DrawSparkle(ik.EndEffector + (aimDir * 10f * s), 9.5f * s, Theme.Yellow, time * 55f);
            return;
        }

        if (mood == MascotMood.Thinking)
        {
            // Wing bent gently upward with feather tip resting near chin
            var elbow = bodyPos + new Vector2(-24f * dir * s, 8f * s);
            var chinTip = headPos + new Vector2(4f * dir * s, 21f * s);
            VectorArt.Capsule(shoulder, elbow, 11.5f * s, CobaltDeep);
            VectorArt.Capsule(elbow, chinTip, 9.2f * s, CobaltMain);
            VectorArt.Petal(elbow, 28f * s, 15f * s, MirrorAngle(-28f, dir), CobaltBright);
            return;
        }

        if (mood == MascotMood.Encouraging)
        {
            // Wing raised forward-up in a joyful wave / feathered thumbs-up!
            var wave = MathF.Sin(time * 7.5f) * 9f;
            var elbow = bodyPos + new Vector2(-26f * dir * s, -16f * s);
            var tipAngle = MirrorAngle(-132f + wave, dir);
            VectorArt.Petal(shoulder, 36f * s, 22f * s, MirrorAngle(-145f + (wave * 0.6f), dir), CobaltDeep);
            VectorArt.Petal(shoulder + new Vector2(2f * dir * s, 2f * s), 39f * s, 19f * s, tipAngle, CobaltMain);
            VectorArt.Petal(elbow, 22f * s, 11f * s, MirrorAngle(-102f + wave, dir), CobaltBright);
            // Cute raised "thumb" feather!
            VectorArt.Petal(elbow + new Vector2(4f * dir * s, -6f * s), 15f * s, 7.5f * s, MirrorAngle(-70f + wave, dir), CobaltBelly);
            return;
        }

        // Standard / animated flapping wing angles (in facing-right degrees; 110° = folded down-back, -145° = lifted high)
        float baseAngle;
        float wingLen;
        switch (mood)
        {
            case MascotMood.Talking:
                baseAngle = 148f + (MathF.Sin(time * 8.5f) * 18f);
                wingLen = 46f * s;
                break;
            case MascotMood.Happy:
                baseAngle = -148f + (MathF.Sin(time * 13f) * 18f);
                wingLen = 50f * s;
                break;
            case MascotMood.Celebrating:
                baseAngle = -132f + (MathF.Sin(time * 17f) * 26f);
                wingLen = 54f * s;
                break;
            default:
                baseAngle = 104f + (MathF.Sin(time * 2.8f) * 3.5f);
                wingLen = 44f * s;
                break;
        }

        // Three layered cobalt feathers for rich wing silhouette
        VectorArt.Petal(shoulder, wingLen * 1.04f, 25f * s, MirrorAngle(baseAngle - 8f, dir), CobaltDeep);
        VectorArt.Petal(shoulder + new Vector2(2f * dir * s, -1f * s), wingLen, 22f * s, MirrorAngle(baseAngle, dir), CobaltMain);
        VectorArt.Petal(shoulder + new Vector2(3f * dir * s, -3f * s), wingLen * 0.78f, 16f * s, MirrorAngle(baseAngle + 8f, dir), CobaltBright);
        VectorArt.Petal(shoulder + new Vector2(2f * dir * s, -4f * s), wingLen * 0.45f, 11f * s, MirrorAngle(baseAngle + 4f, dir), CobaltBelly.WithAlpha(0.55f));
    }

    private static void DrawMoodEffects(
        Vector2 center,
        Vector2 headPos,
        Vector2 bodyPos,
        float s,
        float dir,
        MascotMood mood,
        float time)
    {
        switch (mood)
        {
            case MascotMood.Talking:
            {
                // Gentle animated voice-wave arcs near the beak
                var origin = headPos + new Vector2(44f * dir * s, 4f * s);
                var startA = dir >= 0f ? -35f : 145f;
                var endA = dir >= 0f ? 35f : 215f;
                var pulse1 = 0.45f + (0.45f * MathF.Sin(time * 10f));
                var pulse2 = 0.35f + (0.45f * MathF.Sin((time * 10f) - 1.3f));
                VectorArt.Arc(origin, 11f * s, startA, endA, 2.5f * s, Theme.Yellow.WithAlpha(pulse1), 8);
                VectorArt.Arc(origin, 19f * s, startA, endA, 2.2f * s, Theme.Sky.WithAlpha(pulse2), 8);
                break;
            }

            case MascotMood.Happy:
            {
                // Joyful twinkling golden sparkles around head
                var sp1 = headPos + new Vector2(-34f * dir * s, -22f * s + (MathF.Sin(time * 4.5f) * 4f * s));
                var sp2 = headPos + new Vector2(38f * dir * s, -24f * s + (MathF.Cos(time * 4.5f) * 4f * s));
                Shapes.DrawSparkle(sp1, 9.5f * s, Theme.Yellow, time * 40f);
                Shapes.DrawSparkle(sp2, 8.0f * s, Theme.Pink, -time * 35f);
                break;
            }

            case MascotMood.Thinking:
            {
                // Floating thought orbs & golden question mark
                var floatY = MathF.Sin(time * 3.0f) * 4f * s;
                var baseOrb = headPos + new Vector2(22f * dir * s, -30f * s);
                Raylib.DrawCircleV(baseOrb, 3.5f * s, Theme.Yellow.WithAlpha(0.8f));
                Raylib.DrawCircleV(baseOrb + new Vector2(8f * dir * s, -10f * s), 5.0f * s, Theme.Yellow.WithAlpha(0.9f));
                var qCenter = baseOrb + new Vector2(18f * dir * s, (-27f * s) + floatY);
                Raylib.DrawCircleV(qCenter, 13.5f * s, Theme.Panel.WithAlpha(0.95f));
                Raylib.DrawCircleLinesV(qCenter, 13.5f * s, Theme.Yellow);
                Text.DrawCentered("?", qCenter + new Vector2(0f, -0.5f * s), 19f * s, Theme.Primary, bold: true);
                break;
            }

            case MascotMood.Encouraging:
            {
                // Warm floating coral heart + golden sparkle near raised wing
                var bob = MathF.Sin(time * 4.2f) * 4.5f * s;
                var heartPos = bodyPos + new Vector2(-50f * dir * s, (-36f * s) + bob);
                VectorArt.Heart(heartPos, 22f * s, Theme.Pink);
                VectorArt.Gloss(heartPos + new Vector2(-3f * s, -3f * s), 2.5f * s, 1.4f * s, -30f, 0.55f);
                Shapes.DrawSparkle(headPos + new Vector2(34f * dir * s, -26f * s - bob), 9f * s, Theme.Yellow, time * 30f);
                break;
            }

            case MascotMood.Celebrating:
            {
                // Spinning golden stars & colorful confetti orbiting joyfully around Lalá!
                for (var i = 0; i < 5; i++)
                {
                    var ang = (time * 2.4f) + (i * MathF.PI * 2f / 5f);
                    var orbitPos = center + new Vector2(MathF.Cos(ang) * 66f * s, (MathF.Sin(ang) * 58f * s) - (12f * s));
                    if (i % 2 == 0)
                    {
                        Shapes.DrawStar(orbitPos, (9.5f + (2f * MathF.Sin((time * 6f) + i))) * s, Theme.Yellow, (time * 120f) + (i * 45f));
                    }
                    else
                    {
                        VectorArt.RotatedRect(orbitPos, 8.5f * s, 5.0f * s, (time * 180f) + (i * 60f), CelebrationConfetti[i]);
                    }
                }

                // Extra crown sparkle above head
                Shapes.DrawSparkle(headPos + new Vector2(0f, -42f * s), 11f * s, Theme.Yellow.Lighten(0.15f), time * 55f);
                break;
            }
        }
    }

    /// <summary>
    /// Stage P-04 Expressive Macaw Flight Renderer (A-09 / Doc 04 §5.1):
    /// replaces stick-leg walking with 10-pose articulated wingbeats, smooth gliding, Lie-group banking tilt,
    /// trailing hyacinth tail feathers, brass ankle compass, and dynamic altitude-scaled ground shadow!
    /// </summary>
    public static void DrawFlying(
        Vector2 screenCenter,
        Vector2 groundShadowPos,
        float scale,
        in LalaFlightPose pose,
        float time,
        bool isSpeaking = false)
    {
        var s = MathF.Max(0.15f, scale);
        var dir = pose.FacingDir < 0f ? -1f : 1f;

        // 1. Dynamic ground shadow strictly proportional to altitude h(s)
        VectorArt.SoftShadow(
            groundShadowPos,
            34f * s * pose.ShadowScale,
            10f * s * pose.ShadowScale,
            pose.ShadowAlpha);

        // When perched cleanly (or during crouch/touchdown squash), draw grounded macaw with volume-preserving squash!
        if (pose.State is LalaFlightState.IdlePerched or LalaFlightState.AnticipationCrouch or LalaFlightState.TouchdownSquash)
        {
            var squashY = pose.ScaleY;
            var perchedPos = screenCenter + new Vector2(0f, (1f - squashY) * 26f * s);
            var mood = isSpeaking
                ? MascotMood.Talking
                : pose.State == LalaFlightState.TouchdownSquash
                    ? MascotMood.Happy
                    : MascotMood.Idle;
            Draw(perchedPos, s * (0.5f * (pose.ScaleX + pose.ScaleY)), mood, time, flipX: dir < 0f);
            return;
        }

        // 2. Airborne soaring macaw pose with 10-pose wingbeat cycle & Lie-group banking!
        var bank = pose.BankAngleDeg;
        var bodyTilt = (14f * dir) + (bank * 0.45f);
        var bodyPos = screenCenter;
        var wingNorm = pose.WingFlapNormalized;

        // Far-side soaring wing (behind torso)
        var farShoulder = bodyPos + VectorArt.Rot(new Vector2(12f * dir * s, -8f * s), bodyTilt);
        var farWingDeg = MirrorAngle((-55f * wingNorm) - 18f, dir) + (bank * 0.35f);
        var farWingLen = (pose.IsGliding ? 56f : 50f + (MathF.Abs(wingNorm) * 8f)) * s;
        VectorArt.Petal(farShoulder, farWingLen, 19f * s, farWingDeg, CobaltDeep);
        VectorArt.Petal(farShoulder + new Vector2(2f * dir * s, -2f * s), farWingLen * 0.82f, 14f * s, farWingDeg + (6f * dir), CobaltMain);

        // Sweeping hyacinth tail feathers trailing behind velocity vector with secondary lag
        var tailBase = bodyPos + VectorArt.Rot(new Vector2(-22f * dir * s, 10f * s), bodyTilt);
        var tailAngle = MirrorAngle(152f + pose.TailLagDeg, dir);
        VectorArt.Petal(tailBase, 68f * s, 17f * s, tailAngle + 5f, CobaltDeep);
        VectorArt.Petal(tailBase, 78f * s, 19f * s, tailAngle, CobaltMain);
        VectorArt.Petal(tailBase, 58f * s, 13f * s, tailAngle - 6f, CobaltBright);

        // Tucked feet + glinting brass ankle compass
        var tuckFoot = bodyPos + new Vector2(-6f * dir * s, 26f * s);
        Raylib.DrawCircleV(tuckFoot, 4.5f * s, FootColor);
        Raylib.DrawCircleV(tuckFoot + new Vector2(4f * dir * s, 2f * s), 3.6f * s, Theme.Yellow);

        // Streamlined flying torso (tilted forward in flight)
        var rx = 34f * s * pose.ScaleX;
        var ry = 26f * s * pose.ScaleY;
        VectorArt.RotatedEllipse(bodyPos + new Vector2(-2f * dir * s, 2f * s), rx * 1.05f, ry * 1.05f, bodyTilt, CobaltDeep);
        VectorArt.RotatedEllipse(bodyPos, rx, ry, bodyTilt, CobaltMain);
        VectorArt.RotatedEllipse(bodyPos + new Vector2(6f * dir * s, 2f * s), rx * 0.65f, ry * 0.65f, bodyTilt, CobaltBright);

        // Head leaning forward enthusiastically into flight
        var headPos = bodyPos + VectorArt.Rot(new Vector2(24f * dir * s, -20f * s), bodyTilt * 0.55f);
        var beakOpen = isSpeaking ? Math.Clamp(MathF.Max(LiveSpeechAmplitude * 1.5f, 0.35f), 0f, 1f) : 0.25f;
        DrawHead(headPos, s * 0.94f, dir, headTilt: bodyTilt * 0.4f, beakOpen, blinking: false, happyEyes: true, MascotMood.Happy, time);

        // Near-side articulated primary wing (10-pose downstroke/pass/upstroke/glide with feathered tip flex!)
        var nearShoulder = bodyPos + VectorArt.Rot(new Vector2(-4f * dir * s, -4f * s), bodyTilt);
        var nearWingDeg = MirrorAngle((-62f * wingNorm) - 10f, dir) + (bank * 0.55f);
        var nearWingLen = (pose.IsGliding ? 66f : 56f + (MathF.Abs(wingNorm) * 12f)) * s;
        var tipFlex = wingNorm < 0f ? 14f * dir : -10f * dir;

        VectorArt.Petal(nearShoulder, nearWingLen * 1.05f, 24f * s, nearWingDeg - (5f * dir), CobaltDeep);
        VectorArt.Petal(nearShoulder, nearWingLen, 21f * s, nearWingDeg, CobaltMain);
        VectorArt.Petal(nearShoulder + VectorArt.Rot(new Vector2(4f * dir * s, -2f * s), nearWingDeg), nearWingLen * 0.78f, 15f * s, nearWingDeg + tipFlex, CobaltBright);
        VectorArt.Petal(nearShoulder + VectorArt.Rot(new Vector2(8f * dir * s, -2f * s), nearWingDeg), nearWingLen * 0.45f, 10f * s, nearWingDeg + (tipFlex * 1.2f), CobaltBelly.WithAlpha(0.7f));
    }

    private static float MirrorAngle(float deg, float dir) => dir >= 0f ? deg : 180f - deg;
}

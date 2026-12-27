using AlphaKids.Domain.Literacy;
using AlphaKids.Domain.Simulation;

namespace AlphaKids.Domain.Tests;

public sealed class Stage6GoldenReplayAndAccessibilityTests
{
    [Fact]
    public void DeterministicReplayRunner_ProducesBitExactIdenticalSha256AcrossRepeatedRuns()
    {
        var run1 = DeterministicReplayRunner.RunCanonical(seed: 42, frames: 180);
        var run2 = DeterministicReplayRunner.RunCanonical(seed: 42, frames: 180);
        var otherSeed = DeterministicReplayRunner.RunCanonical(seed: 99, frames: 180);

        Assert.Equal(64, run1.FinalChecksumHex.Length);
        Assert.Equal(16, run1.ExercisesExecuted);
        Assert.Equal(180, run1.TotalFrames);
        Assert.True(run1.TotalParticlesStepped > 0);

        // Bit-for-bit identical across independent runs
        Assert.Equal(run1.FinalChecksumHex, run2.FinalChecksumHex);
        Assert.Equal(run1.FinalTrajectoryX.Raw, run2.FinalTrajectoryX.Raw);
        Assert.Equal(run1.FinalTrajectoryY.Raw, run2.FinalTrajectoryY.Raw);
        Assert.Equal(run1.FinalCognitiveState, run2.FinalCognitiveState);
        Assert.Equal(run1.FinalChildTheta, run2.FinalChildTheta, 12);

        // Different seed produces distinct golden digest
        Assert.NotEqual(run1.FinalChecksumHex, otherSeed.FinalChecksumHex);
    }

    [Fact]
    public void AccessibilityContrastAudit_CoreDyslexiaPaletteMeetsWcagAaaAndBdaSoftBackgrounds()
    {
        const uint bgCream = 0xFBF5E6;
        const uint panelCream = 0xFFFDF7;
        const uint textDark = 0x2B2B2B;
        const uint primaryDark = 0x1553A6;
        const uint syllableBlue = 0x1A66CC; // Deepened from #1E6FD9 (4.46:1 on #FBF5E6) to #1A66CC (5.06:1 WCAG AA+)
        const uint syllableRed = 0xC62828; // Deepened from #D93B3B (4.45:1) to #C62828 (~5.5:1 WCAG AA+)

        // BDA Style Guide: soft cream reading surfaces instead of pure white glare
        Assert.True(AccessibilityContrastAudit.IsDyslexiaSoftBackground(bgCream));
        Assert.True(AccessibilityContrastAudit.IsDyslexiaSoftBackground(panelCream));
        Assert.False(AccessibilityContrastAudit.IsDyslexiaSoftBackground(0xFFFFFF));

        // WCAG AAA (>= 7.0:1) for primary reading typography & headings
        var textOnBg = AccessibilityContrastAudit.ContrastRatio(textDark, bgCream);
        var textOnPanel = AccessibilityContrastAudit.ContrastRatio(textDark, panelCream);
        var headingOnPanel = AccessibilityContrastAudit.ContrastRatio(primaryDark, panelCream);

        Assert.True(textOnBg >= AccessibilityContrastAudit.WcagAaaNormalTextMin, $"Expected AAA >= 7.0:1, got {textOnBg:0.00}:1");
        Assert.True(textOnPanel >= AccessibilityContrastAudit.WcagAaaNormalTextMin, $"Expected AAA >= 7.0:1, got {textOnPanel:0.00}:1");
        Assert.True(headingOnPanel >= AccessibilityContrastAudit.WcagAaaNormalTextMin, $"Expected AAA >= 7.0:1, got {headingOnPanel:0.00}:1");

        // WCAG AA (>= 4.5:1) for alternating dyslexia syllable highlight colors
        var sylAOnPanel = AccessibilityContrastAudit.ContrastRatio(syllableBlue, panelCream);
        var sylBOnPanel = AccessibilityContrastAudit.ContrastRatio(syllableRed, panelCream);
        Assert.True(sylAOnPanel >= AccessibilityContrastAudit.WcagAaNormalTextMin, $"Expected SyllableA >= 4.5:1, got {sylAOnPanel:0.00}:1");
        Assert.True(sylBOnPanel >= AccessibilityContrastAudit.WcagAaNormalTextMin, $"Expected SyllableB >= 4.5:1, got {sylBOnPanel:0.00}:1");
    }
}

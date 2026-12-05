using AlphaKids.Domain.Progress;
using AlphaKids.Infrastructure.Speech;

namespace AlphaKids.Infrastructure.Tests;

public sealed class SpeechServiceTests
{
    [Fact]
    public void SilentSpeechService_ReportsUnavailableAndNeverThrows()
    {
        using var speech = new SilentSpeechService();

        Assert.False(speech.IsAvailable);
        Assert.False(speech.IsSpeaking);
        Assert.False(string.IsNullOrWhiteSpace(speech.VoiceName));

        speech.Speak("Olá, vamos brincar com as letras!");
        speech.Speak("Segunda frase na fila.", interrupt: false);
        speech.Speak("");
        speech.Speak("   ");
        speech.Stop();
        speech.Dispose();
        speech.Dispose();

        Assert.False(speech.IsSpeaking);
    }

    [Fact]
    public void SilentSpeechService_ClampsVolumeAndStoresSpeechSpeed()
    {
        using var speech = new SilentSpeechService();

        speech.Speed = SpeechSpeed.Slow;
        Assert.Equal(SpeechSpeed.Slow, speech.Speed);

        speech.Speed = SpeechSpeed.Fast;
        Assert.Equal(SpeechSpeed.Fast, speech.Speed);

        speech.Volume = -0.5f;
        Assert.Equal(0f, speech.Volume);

        speech.Volume = 1.8f;
        Assert.Equal(1f, speech.Volume);

        speech.Volume = 0.65f;
        Assert.Equal(0.65f, speech.Volume, 4);
    }

    [Fact]
    public void WindowsSpeechService_InitializesSafelyAndExposesVoiceMetadata()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var speech = new WindowsSpeechService();

        Assert.False(string.IsNullOrWhiteSpace(speech.VoiceName));
        Assert.Equal(SpeechSpeed.Normal, speech.Speed);
        Assert.Equal(1f, speech.Volume, 4);
        Assert.False(speech.IsSpeaking);
    }

    [Fact]
    public void WindowsSpeechService_HandlesEmptyTextSpeedVolumeAndStopSafely()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var speech = new WindowsSpeechService();

        speech.Speed = SpeechSpeed.Slow;
        Assert.Equal(SpeechSpeed.Slow, speech.Speed);

        speech.Speed = SpeechSpeed.Normal;
        Assert.Equal(SpeechSpeed.Normal, speech.Speed);

        speech.Speed = SpeechSpeed.Fast;
        Assert.Equal(SpeechSpeed.Fast, speech.Speed);

        speech.Volume = -2f;
        Assert.Equal(0f, speech.Volume);

        speech.Volume = 2.5f;
        Assert.Equal(1f, speech.Volume);

        speech.Volume = 0f;
        Assert.Equal(0f, speech.Volume);

        speech.Speak("");
        speech.Speak("   \t\r\n  ");
        speech.Stop();

        Assert.False(speech.IsSpeaking);
    }

    [Fact]
    public void WindowsSpeechService_SpeaksAndStopsWithoutThrowing()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var speech = new WindowsSpeechService();
        speech.Volume = 0f; // Keep unit tests silent on developer machines.

        speech.Speak("BOLA", interrupt: true);
        speech.Speak("Toque na letra B!", interrupt: false);
        speech.Speak("Muito bem!", interrupt: true);
        speech.Stop();
        speech.Dispose();

        Assert.False(speech.IsSpeaking);
    }

    [Fact]
    public void WindowsSpeechService_RemainsSafeAfterMultipleDisposals()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var speech = new WindowsSpeechService();
        speech.Volume = 0f;

        speech.Dispose();
        speech.Dispose();

        speech.Speed = SpeechSpeed.Slow;
        speech.Volume = 0.5f;
        speech.Speak("Teste após descarte");
        speech.Stop();

        Assert.False(speech.IsSpeaking);
    }
}

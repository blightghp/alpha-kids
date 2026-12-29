using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Core;
using AlphaKids.Game.MiniGames;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.Debug;

/// <summary>
/// Standalone test harness for any minigame: <c>--minigame WordBuild --difficulty 3</c>.
/// Cycles difficulty or reloads exercises with one click.
/// </summary>
public sealed class MiniGameHarnessScene(GameServices services, ExerciseType initialType, int difficulty) : Scene(services)
{
    private ExerciseType _type = initialType;
    private int _difficulty = Math.Clamp(difficulty, 1, 5);
    private IMiniGame _current = null!;
    private string _status = "";

    public override SubtitleDockMode SubtitleDock => SubtitleDockMode.MinigameSafe;

    public override void Enter()
    {
        LoadCurrent();
    }

    public override void Exit()
    {
        Services.Speech.Stop();
        Toon.MiniGameStageArt.Release(Services.ToonAtlases);
        if (ReferenceEquals(Art.IconLibrary.ActiveLexicon, Services.LexiconIcons))
            Art.IconLibrary.ActiveLexicon = null;
        Services.LexiconIcons.Release();
    }

    protected override void OnUpdate(float dt)
    {
        _current.Update(dt);
        if (_current.IsFinished && _current.Result is { } res)
        {
            _status = $"Concluído: erros={res.Errors}, primeira={res.FirstTryCorrect}, dica={res.HintUsed}, {res.Duration.TotalSeconds:0.0}s";
            LoadCurrent();
        }
    }

    protected override void OnDraw()
    {
        _current.Draw();

        // Compact dev bar at the very top
        Raylib.DrawRectangle(0, 0, VirtualScreen.Width, 62, new Color(30, 32, 46, 225));
        Text.Draw($"Harness: {_type} (Dif {_difficulty})  {_status}", 20, 18, 20, Color.White, bold: true);

        if (Widgets.Button(new Rectangle(820, 8, 130, 46), "Dif +", Theme.Orange, fontSize: 18))
        {
            _difficulty = (_difficulty % 5) + 1;
            LoadCurrent();
        }

        if (Widgets.Button(new Rectangle(962, 8, 150, 46), "Próx. Jogo", Theme.Primary, fontSize: 18))
        {
            var all = Enum.GetValues<ExerciseType>();
            _type = all[(Array.IndexOf(all, _type) + 1) % all.Length];
            LoadCurrent();
        }

        if (Widgets.Button(new Rectangle(1124, 8, 136, 46), "Recarregar", Theme.Green, fontSize: 18))
            LoadCurrent();
    }

    private void LoadCurrent()
    {
        var ex = DevAppServices.SampleExercise(_type, _difficulty);
        var theme = _type switch
        {
            ExerciseType.LetterSound or ExerciseType.Rhyme or ExerciseType.LetterTrace or ExerciseType.PhonemeBlend => WorldTheme.Praia,
            ExerciseType.SyllableHunt or ExerciseType.SyllableCount or ExerciseType.SyllableCloze or ExerciseType.MemoryMatch => WorldTheme.Floresta,
            ExerciseType.WordBuild or ExerciseType.WordListen or ExerciseType.MirrorLetters or ExerciseType.WordLadder => WorldTheme.Arraial,
            ExerciseType.WordRead => WorldTheme.Rio,
            ExerciseType.SentenceRead or ExerciseType.RiddleRead or ExerciseType.SentenceBuild => WorldTheme.Folclore,
            _ => WorldTheme.Praia,
        };
        Services.Sfx.SetMusicTheme(theme);
        _current = MiniGameRegistry.Create(_type);
        _current.Start(ex, new MiniGameContext(Services, theme));
    }
}

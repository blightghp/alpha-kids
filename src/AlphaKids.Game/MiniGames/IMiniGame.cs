using System.Numerics;
using System.Reflection;
using AlphaKids.Application.Abstractions;
using AlphaKids.Domain.Adaptive;
using AlphaKids.Domain.Exercises;
using AlphaKids.Domain.Toon.Lala;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Animation;
using AlphaKids.Game.Art;
using AlphaKids.Game.Audio;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using AlphaKids.Game.UI;
using Raylib_cs;

namespace AlphaKids.Game.MiniGames;

/// <summary>Declares which <see cref="ExerciseType"/>(s) a minigame handles. Discovered automatically by reflection.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class MiniGameAttribute(ExerciseType type) : Attribute
{
    public ExerciseType Type { get; } = type;
}

/// <summary>Context handed to a minigame when an exercise starts.</summary>
public sealed record MiniGameContext(
    GameServices Services,
    WorldTheme WorldTheme,
    bool IsPlacement = false);

/// <summary>Contract for every minigame.</summary>
public interface IMiniGame
{
    bool IsFinished { get; }
    ExerciseResult? Result { get; }

    void Start(Exercise exercise, MiniGameContext context);
    void Update(float dt);
    void Draw();
}

/// <summary>
/// Shared base class for minigames implementing the dyslexia-friendly scaffolding policy (docs/PEDAGOGY.md §5):
/// 1st error fades wrong option &amp; replays audio; 2nd error activates glowing hint &amp; syllable colours;
/// 3rd error gently reveals the answer so the child always finishes with encouragement.
/// </summary>
public abstract class MiniGameBase : IMiniGame
{
    private static readonly string[] PraiseLines =
    [
        "Muito bem!",
        "Isso aí!",
        "Você conseguiu!",
        "Que leitura linda!",
        "Mandou muito bem!",
        "Você brilhou!",
    ];

    private static readonly string[] TryAgainLines =
    [
        "Quase! Vamos tentar de novo?",
        "Boa tentativa! Ouça com atenção.",
        "Tudo bem errar, vamos tentar outra vez!",
    ];

    private static readonly string[] LucasTryAgainLines =
    [
        "Opa, essa pista enganou a gente! Vamos olhar de perto de novo!",
        "Quase lá, explorador! Vamos ouvir a pista outra vez!",
        "Essa letra quis se esconder! Vamos tentar de novo juntos!",
    ];

    private static readonly string[] BiaTryAgainLines =
    [
        "Calma, toda história tem uma segunda chance! Vamos tentar de novo?",
        "Que boa tentativa! Vamos ouvir esse som com carinho?",
        "Tudo bem errar, cada tentativa faz a leitura florescer!",
    ];

    protected Exercise Exercise { get; private set; } = null!;
    protected MiniGameContext Context { get; private set; } = null!;
    protected GameServices Services => Context.Services;
    protected Timeline Timeline { get; } = new();
    protected ParticleSystem Particles { get; } = new();
    protected AmbientFaunaLayer AmbientFauna { get; } = new();

    /// <summary>Relógio das animações. Durante o desenho no modo Conforto fica parado em zero.</summary>
    protected float Time { get; private set; }

    /// <summary>Relógio do exercício que nunca para: entrada de cena, ritmo da dica e piscada.</summary>
    protected float RealTime => _clock;

    /// <summary>Relógio usado no desenho: parado em zero no modo de conforto visual.</summary>
    internal float DrawClock => Motion == 0f ? 0f : _clock;

    private float _clock;
    protected int Errors { get; private set; }
    protected bool HintActive { get; set; }
    protected bool HintUsed { get; set; }
    protected bool RevealedAnswer { get; private set; }
    protected bool IsCompleting { get; private set; }
    protected HashSet<string> EliminatedOptionIds { get; } = [];
    protected List<string> WrongResponses { get; } = [];

    protected MascotMood MascotMood { get; set; } = MascotMood.Idle;
    protected string? FeedbackBanner { get; set; }
    protected Color FeedbackColor { get; set; } = Theme.Primary;

    private readonly LalaTutorStageView _tutorView = new();
    private MiniGameStageArt? _stageArt;
    private float _elapsedPlaySeconds;
    private float _nextTutorEvalSeconds = 7.5f;
    private bool _aiForcedSyllableColors;

    public bool IsFinished { get; private set; }
    public ExerciseResult? Result { get; private set; }

    /// <summary>Palco de tutoria da Lalá Rig 2D pousada na placa/galho lateral (Micro-Fase B.3).</summary>
    public LalaTutorStageView TutorView => _tutorView;

    /// <summary>True when syllables should be colour-coded (exercise setting, hint active, Utility AI intervention, or educator setting).</summary>
    protected bool ShowSyllableColors =>
        Exercise.ShowSyllableColors || HintActive || _aiForcedSyllableColors || Text.AlwaysColorSyllables;

    /// <summary>When true, the speaker button speaks Instruction + PromptSpeech. Set false for reading-only exercises until hint.</summary>
    protected virtual bool AutoSpeakPrompt =>
        Exercise.Type is not (ExerciseType.WordRead or ExerciseType.SentenceRead or ExerciseType.RiddleRead or ExerciseType.MemoryMatch);

    /// <summary>Número do minijogo (1 a 15) com peças em <c>mg_NN</c>; zero quando não usa peças próprias.</summary>
    protected virtual int StageArtNumber => 0;

    /// <summary>Fundo pintado do palco: o parallax da ilha, salvo quando o jogo pede outro.</summary>
    protected virtual string StageBackdrop => MiniGameStageArt.BackdropFor(Context.WorldTheme);

    /// <summary>Arte ilustrada carregada no início da fase; nula quando não há arte local.</summary>
    protected MiniGameStageArt? StageArt => _stageArt;

    /// <summary>
    /// Verdadeiro quando o guia texturizado (<see cref="LalaTutorStageView.TexturedGuide"/>) já está presente
    /// no poleiro da lição, evitando duplicidade dissonante com os recortes estáticos de Lalá das pranchas
    /// <c>mg_NN</c> (Decisão 7).
    /// </summary>
    protected internal bool SuppressStaticLalaHost => _tutorView.TexturedGuide is not null;

    public void Start(Exercise exercise, MiniGameContext context)
    {
        Exercise = exercise;
        Context = context;
        // A arte do palco entra antes do guia: a ativação do contexto pode despejar os demais atlas
        _stageArt = MiniGameStageArt.TryLoad(
            context.Services,
            StageArtNumber > 0 ? MiniGameStageArt.ContextFor(StageArtNumber) : null,
            StageBackdrop,
            context.Services.QualityManager.ActiveProfile);
        ApplyStageArt();
        context.Services.LexiconIcons.Prepare(context.Services.QualityManager.ActiveProfile);
        Art.IconLibrary.ActiveLexicon = context.Services.LexiconIcons;
        _tutorView.UseTexturedGuides(context.Services);
        // Aquece o guia texturizado já no quadro 0 (Start), evitando flash de 1 quadro do recorte estático (Decisão 7)
        _tutorView.Update(
            0f,
            perchAnchor: new Vector2(82f, 660f),
            scale: 1.48f,
            theme: context.WorldTheme,
            expression: LalaExpression.Speaking,
            speechAmplitude: 0f,
            profile: context.Services.QualityManager.ActiveProfile,
            pointTargetWorld: null,
            protectedZoneA: GetProtectedZoneARect(),
            plaqueLabel: LalaTutorStageView.ResolvePlaqueLabel(exercise.Type),
            persona: context.Services.Speech.Persona);
        _clock = 0f;
        Time = 0f;
        _elapsedPlaySeconds = 0f;
        _nextTutorEvalSeconds = 7.5f;
        _aiForcedSyllableColors = false;
        Errors = 0;
        HintActive = false;
        HintUsed = false;
        RevealedAnswer = false;
        IsCompleting = false;
        IsFinished = false;
        Result = null;
        EliminatedOptionIds.Clear();
        _cardIds.Clear();
        WrongResponses.Clear();
        Timeline.Clear();
        Particles.Clear();
        MascotMood = MascotMood.Talking;
        FeedbackBanner = null;

        // Dyslexia-safe Flow Field exclusion zones: fauna steers smoothly around instruction bar & central reading area!
        Span<Rectangle> readingSafeZones =
        [
            new(90f, 70f, 1100f, 108f),   // Instruction bar
            new(210f, 188f, 860f, 412f),  // Central play & reading card area
            new(20f, 570f, 780f, 140f),   // Mascot & speech banner
        ];
        AmbientFauna.ConfigureForTheme(context.WorldTheme, readingSafeZones, seed: (int)exercise.Type * 31 + 17);

        OnStart();
        SpeakInitial();
    }

    public void Update(float dt)
    {
        _clock += dt;
        Time = _clock;
        var activeProfile = Services.QualityManager.ActiveProfile;
        if (_stageArt is not null)
        {
            _stageArt.EnsureResident(Services, activeProfile);
            ApplyStageArt();
        }

        if (!Services.LexiconIcons.IsAvailable)
            Services.LexiconIcons.Prepare(activeProfile);
        Art.IconLibrary.ActiveLexicon = Services.LexiconIcons;

        if (!IsCompleting)
        {
            _elapsedPlaySeconds += dt;
            if (_elapsedPlaySeconds >= _nextTutorEvalSeconds)
            {
                _nextTutorEvalSeconds += 6.5f;
                EvaluateAutonomousTutor(wrongText: null, isStallCheck: true);
            }
        }
        Timeline.Update(dt);
        Particles.Update(dt);
        AmbientFauna.Update(dt * Motion, Time); // no Conforto os bichinhos ficam parados

        if (!IsCompleting && MascotMood == MascotMood.Talking && !Services.Speech.IsSpeaking)
            MascotMood = MascotMood.Idle;

        OnUpdate(dt);

        // Atualiza a Lalá Rig 2D pousada na placa/galho lateral sincronizada com os 3 níveis de dica e lip-sync TTS
        var expr = LalaTutorStageView.MapPedagogicalExpression(
            MascotMood,
            Errors,
            HintActive,
            IsCompleting,
            RevealedAnswer,
            Services.Speech.IsSpeaking,
            Services.Speech.CurrentSpeechAmplitude);
        var hintTarget = (HintActive || Errors >= 2) && !IsCompleting ? GetHintTargetPosition() : null;
        _tutorView.Update(
            dt,
            perchAnchor: new Vector2(82f, 660f),
            scale: 1.48f,
            theme: Context.WorldTheme,
            expression: expr,
            speechAmplitude: Services.Speech.CurrentSpeechAmplitude,
            profile: activeProfile,
            pointTargetWorld: hintTarget,
            protectedZoneA: GetProtectedZoneARect(),
            plaqueLabel: LalaTutorStageView.ResolvePlaqueLabel(Exercise.Type),
            persona: Services.Speech.Persona);
    }

    public void Draw()
    {
        if (!Raylib.IsWindowReady())
            return;

        // Modo Conforto: desenha com o relógio parado, então nenhum pulso, balanço ou giro decorativo
        // continua. O relógio real volta logo depois do desenho
        Time = DrawClock;

        DrawBackground();
        AmbientFauna.Draw(Time);
        OnDraw();
        DrawMascotAndBanner();
        Particles.Draw();
        Time = _clock;
    }

    // Ids de cartão montados uma vez por exercício: interpolar a cada quadro alocaria no laço de desenho
    private readonly Dictionary<string, string> _cardIds = new(StringComparer.Ordinal);

    /// <summary>Id estável do cartão de uma opção no <see cref="CardDeckRenderer"/>.</summary>
    protected string CardId(string prefix, string optionId)
    {
        if (!_cardIds.TryGetValue(optionId, out var id))
            _cardIds.Add(optionId, id = $"{prefix}_{Exercise.Id}_{optionId}");
        return id;
    }

    /// <summary>Fator do movimento decorativo: zero no modo de conforto visual.</summary>
    protected float Motion => Services.QualityManager.ActiveProfile.VisualComfortModeActive ? 0f : 1f;

    /// <summary>Optional screen-space position of the active hint target so Lalá points toward it via 2-Bone IK.</summary>
    protected virtual Vector2? GetHintTargetPosition() => null;

    /// <summary>Retângulo de proteção da Zona A (leitura) que a ponta da asa IK da Lalá jamais pode invadir.</summary>
    protected virtual LalaRect2D? GetProtectedZoneARect() => LalaTutorStageView.DefaultReadingZoneA;

    protected virtual void OnStart()
    {
    }

    protected abstract void OnUpdate(float dt);

    protected abstract void OnDraw();

    protected virtual void DrawBackground()
    {
        if (_stageArt is { HasBackdrop: true } art)
        {
            art.DrawBackdrop();
            art.DrawAmbient(Context.WorldTheme, Time, Motion, Services.QualityManager.ActiveProfile);
            return;
        }

        WorldBackgrounds.Draw(Context.WorldTheme, Time * Motion);
        LessonHudKit.DrawMinigameStageProps(Context.WorldTheme);
    }

    // Partículas e superfícies de leitura usam a arte quando ela existe
    private void ApplyStageArt()
    {
        Particles.Sprites = _stageArt?.Vfx ?? default;
        LessonHudKit.ReadingCardSkin = _stageArt?.ReadingCard;
    }

    /// <summary>Speaks the exercise instruction and cue at the start of the exercise.</summary>
    protected virtual void SpeakInitial()
    {
        if (AutoSpeakPrompt && !string.IsNullOrWhiteSpace(Exercise.PromptSpeech))
        {
            Services.Speech.Speak($"{Exercise.Instruction} {Exercise.PromptSpeech}", interrupt: true);
        }
        else if (Exercise.Type == ExerciseType.SentenceRead && !string.IsNullOrWhiteSpace(Exercise.Question))
        {
            Services.Speech.Speak($"{Exercise.Instruction} {Exercise.Question}", interrupt: true);
        }
        else
        {
            Services.Speech.Speak(Exercise.Instruction, interrupt: true);
        }
    }

    /// <summary>Replays the audio cue when the child clicks the speaker button.</summary>
    protected virtual void ReplayAudio()
    {
        Services.Sfx.Play(SfxId.Click);
        MascotMood = MascotMood.Talking;
        if (AutoSpeakPrompt && !string.IsNullOrWhiteSpace(Exercise.PromptSpeech))
            Services.Speech.Speak(Exercise.PromptSpeech, interrupt: true);
        else if (HintActive && !string.IsNullOrWhiteSpace(Exercise.PromptSpeech))
            Services.Speech.Speak(Exercise.PromptSpeech, interrupt: true);
        else if (Exercise.Type == ExerciseType.SentenceRead && !string.IsNullOrWhiteSpace(Exercise.Question))
            Services.Speech.Speak(Exercise.Question, interrupt: true);
        else
            Services.Speech.Speak(Exercise.Instruction, interrupt: true);
    }

    /// <summary>Draws the top instruction banner in Toon 2D Zona A (#FBF5E6 / #2B2B2B) + replay speaker + optional hint button.</summary>
    protected void DrawInstructionBar(string? customText = null, bool showHintButton = true)
    {
        var motionAmp = Services.QualityManager.ActiveProfile.DecorativeMotionAmplitude;
        var muted = !Services.Speech.Enabled;
        var text = customText ?? Exercise.Instruction;

        var actions = LessonHudKit.DrawInstructionBar(
            instructionText: text,
            isSpeaking: Services.Speech.IsSpeaking,
            speechMuted: muted,
            showHintButton: showHintButton,
            hintActive: HintActive,
            interactive: !IsCompleting,
            time: Time,
            motionAmplitude: motionAmp);

        var helpKey = !IsCompleting && UI.KeyboardFocusNav.ConsumeHelpKey();
        // F1 sempre repete o áudio de apoio com segurança (sem penalizar HintUsed nem interromper celebração)
        if (actions.SpeakerClicked || helpKey)
        {
            if (muted)
                Services.ToggleNarration();
            ReplayAudio();
        }

        if (actions.HintClicked)
            ActivateHint();
    }

    /// <summary>Activates the visual/audio hint (counts as HintUsed).</summary>
    protected virtual void ActivateHint()
    {
        if (IsCompleting) return;
        HintActive = true;
        HintUsed = true;
        Services.Sfx.Play(SfxId.Sparkle);
        MascotMood = MascotMood.Encouraging;
        FeedbackBanner = "Olhe a dica brilhando!";
        FeedbackColor = Theme.Orange;

        if (Exercise.Type == ExerciseType.PhonemeBlend && !string.IsNullOrWhiteSpace(Exercise.PromptSpeech))
        {
            Services.Speech.Speak($"{Exercise.PromptSpeech}... {Exercise.Focus.ToLowerInvariant()}", interrupt: true);
        }
        else if (!string.IsNullOrWhiteSpace(Exercise.PromptSpeech))
        {
            Services.Speech.Speak(Exercise.PromptSpeech, interrupt: true);
        }
    }

    /// <summary>Builds an accurate, warm 3rd-error reveal banner and speech tailored to the exercise type.</summary>
    protected virtual (string Banner, string Speech) BuildRevealMessage()
    {
        var correctOption = Exercise.Options.FirstOrDefault(o => o.IsCorrect);
        return Exercise.Type switch
        {
            ExerciseType.SyllableCount =>
                ($"{Text.FormatReading(Exercise.Focus)} tem {correctOption?.Text ?? "?"} sílabas!",
                 $"Olhe só, {Exercise.Focus.ToLowerInvariant()} tem {correctOption?.Text ?? ""} sílabas. Muito bem por tentar!"),
            ExerciseType.Rhyme =>
                ($"Rima com {Text.FormatReading(Exercise.Focus)}: {Text.FormatReading(correctOption?.Text ?? Exercise.Focus)}!",
                 $"Olhe só, {correctOption?.Text.ToLowerInvariant() ?? Exercise.Focus.ToLowerInvariant()} rima com {Exercise.Focus.ToLowerInvariant()}. Muito bem por tentar!"),
            ExerciseType.SyllableCloze =>
                ($"A sílaba é {Text.FormatReading(correctOption?.Text ?? "")} ({Text.FormatReading(Exercise.Focus)})!",
                 $"Olhe só, a sílaba é {correctOption?.Speech ?? correctOption?.Text.ToLowerInvariant()}, formando {Exercise.Focus.ToLowerInvariant()}. Muito bem por tentar!"),
            ExerciseType.SentenceBuild =>
                ("Veja a frase montada! Vamos ler juntos!",
                 $"Olhe só a frase completa: {Exercise.PromptText}. Muito bem por tentar!"),
            ExerciseType.MemoryMatch =>
                ("Veja todos os pares abertos! Muito bem por tentar!",
                 "Olhe todos os pares combinados! Muito bem por tentar!"),
            ExerciseType.WordLadder =>
                ($"A letra é {Text.FormatReading(correctOption?.Text ?? "")} ({Text.FormatReading(Exercise.Focus)})!",
                 $"Olhe só, trocando pela letra {correctOption?.Speech ?? correctOption?.Text}, formamos {Exercise.Focus.ToLowerInvariant()}. Muito bem por tentar!"),
            ExerciseType.RiddleRead =>
                ($"A resposta da adivinha é: {Text.FormatReading(Exercise.Focus)}!",
                 $"Olhe só, a resposta da adivinha é {Exercise.Focus.ToLowerInvariant()}. Muito bem por tentar!"),
            ExerciseType.PhonemeBlend =>
                ($"Os sons formam: {Text.FormatReading(Exercise.Focus)}!",
                 $"Juntando os sons, formamos {Exercise.Focus.ToLowerInvariant()}. Muito bem por tentar!"),
            _ =>
                ($"A resposta é: {Text.FormatReading(Exercise.Focus)}! Vamos juntos!",
                 $"Olhe só, a resposta é {Exercise.PromptSpeech ?? Exercise.Focus}. Muito bem por tentar!"),
        };
    }

    /// <summary>
    /// Handles a wrong answer following PEDAGOGY §5 scaffolding:
    /// 1st error = gentle retry + fade wrong option; 2nd = hint; 3rd = gentle reveal &amp; finish.
    /// Returns true if the 3rd error triggered reveal (so the minigame should stop accepting input).
    /// </summary>
    protected bool RecordWrong(string responseText, string? optionIdToFade = null, string? revealSpeech = null)
    {
        if (IsCompleting) return true;

        Errors++;
        if (!string.IsNullOrWhiteSpace(responseText))
            WrongResponses.Add(responseText);
        if (!string.IsNullOrWhiteSpace(optionIdToFade))
            EliminatedOptionIds.Add(optionIdToFade);

        Services.Sfx.Play(SfxId.TryAgain);
        // 1º erro -> Dúvida Gentil (sem punição, com bússola aberta); 2º/3º erro -> Incentivo com apontamento IK!
        MascotMood = Errors == 1 ? MascotMood.Thinking : MascotMood.Encouraging;

        if (Errors == 1)
        {
            var decision = EvaluateAutonomousTutor(responseText, isStallCheck: false);
            var pool = Services.Speech.Persona switch
            {
                Domain.Progress.VoicePersona.LucasJovem => LucasTryAgainLines,
                Domain.Progress.VoicePersona.BiaSuave => BiaTryAgainLines,
                _ => TryAgainLines,
            };
            var msg = BuildTutorSpeech(responseText, decision) ?? pool[Services.Random.Next(pool.Length)];
            FeedbackBanner = msg;
            FeedbackColor = Theme.Orange;
            if (AutoSpeakPrompt && !string.IsNullOrWhiteSpace(Exercise.PromptSpeech))
                Services.Speech.Speak($"{msg} {Exercise.PromptSpeech}", interrupt: true);
            else
                Services.Speech.Speak(msg, interrupt: true);
            return false;
        }

        if (Errors == 2)
        {
            HintActive = true;
            HintUsed = true;
            var decision = EvaluateAutonomousTutor(responseText, isStallCheck: false);
            var msg = BuildTutorSpeech(responseText, decision) ?? "Olhe a dica! Vamos tentar juntos!";
            FeedbackBanner = msg;
            FeedbackColor = Theme.Orange;
            Services.Sfx.Play(SfxId.Sparkle);
            if (!string.IsNullOrWhiteSpace(Exercise.PromptSpeech))
                Services.Speech.Speak($"{msg} {Exercise.PromptSpeech}", interrupt: true);
            else
                Services.Speech.Speak(msg, interrupt: true);
            return false;
        }

        // 3rd error: gentle reveal so child always ends positively
        RevealedAnswer = true;
        HintActive = true;
        IsCompleting = true;
        var (revealBanner, defaultRevealSpeech) = BuildRevealMessage();
        FeedbackBanner = revealBanner;
        FeedbackColor = Theme.Primary;
        var speech = revealSpeech ?? defaultRevealSpeech;
        Services.Speech.Speak(speech, interrupt: true);
        OnRevealAnswer();
        Timeline.After(1.9f, FinishNow);
        return true;
    }

    /// <summary>Called on 3rd error so a minigame can highlight/animate the revealed answer.</summary>
    protected virtual void OnRevealAnswer()
    {
    }

    /// <summary>Celebrates a correct answer and finishes the exercise after a short celebration.</summary>
    protected void RecordCorrect(Vector2 celebrationOrigin, string? customPraise = null)
    {
        if (IsCompleting) return;
        IsCompleting = true;
        Services.Sfx.Play(SfxId.Correct);
        Particles.BurstCelebration(celebrationOrigin, 40);
        MascotMood = MascotMood.Celebrating;

        var praise = customPraise ?? PraiseLines[Services.Random.Next(PraiseLines.Length)];
        FeedbackBanner = praise;
        FeedbackColor = Theme.Green;
        Services.Speech.Speak(praise, interrupt: true);

        Timeline.After(1.35f, FinishNow);
    }

    private TutorDecision EvaluateAutonomousTutor(string? wrongText, bool isStallCheck)
    {
        var cogState = Services.CurrentProfile?.LastCognitiveState ?? CognitiveState.IdealFlow;
        if (!isStallCheck && _elapsedPlaySeconds < 0.95f && Errors > 0)
            cogState = CognitiveState.ImpulsiveGuessing;
        else if (isStallCheck && _elapsedPlaySeconds >= 10f && Errors == 0)
            cogState = CognitiveState.AuditoryHesitation;

        var ctx = new TutorWorldContext(
            CognitiveState: cogState,
            ErrorsOnCurrentItem: Errors,
            SecondsOnCurrentItem: _elapsedPlaySeconds,
            HintAlreadyActive: HintActive,
            SyllableColorsAlreadyOn: ShowSyllableColors,
            ConsecutiveFirstTryCorrect: 0,
            SessionMinutes: Math.Clamp(RealTime / 60f, 0f, 30f),
            IsReadingExercise: !AutoSpeakPrompt);

        var decision = Services.TutorBrain.Evaluate(in ctx);

        if (decision.ShouldActivateSyllableColors && !ShowSyllableColors)
        {
            _aiForcedSyllableColors = true;
            if (isStallCheck)
            {
                var stallMsg = decision.GentleBannerPtBr ?? "Ativei as sílabas coloridas para ajudar!";
                FeedbackBanner = stallMsg;
                FeedbackColor = Theme.Primary;
                if (!Services.Speech.IsSpeaking)
                {
                    MascotMood = MascotMood.Talking;
                    Services.Speech.Speak(stallMsg, interrupt: false);
                }
            }
        }

        if (decision.ShouldTriggerIkHint && !HintActive && (Errors >= 2 || (isStallCheck && _elapsedPlaySeconds >= 13f)))
        {
            HintActive = true;
            HintUsed = true;
            Services.Sfx.Play(SfxId.Sparkle);
            var ikMsg = decision.GentleBannerPtBr ?? "Olhe a dica da minha asinha!";
            FeedbackBanner = ikMsg;
            FeedbackColor = Theme.Orange;
            if (isStallCheck && !Services.Speech.IsSpeaking)
            {
                MascotMood = MascotMood.Encouraging;
                Services.Speech.Speak(ikMsg, interrupt: false);
            }
        }
        else if (isStallCheck && decision.ShouldReplayAudio && !Services.Speech.IsSpeaking && !string.IsNullOrWhiteSpace(Exercise.PromptSpeech))
        {
            MascotMood = MascotMood.Talking;
            FeedbackBanner = decision.GentleBannerPtBr ?? "Vou repetir bem devagarinho!";
            FeedbackColor = Theme.Primary;
            Services.Speech.Speak(Exercise.PromptSpeech, interrupt: false);
        }

        _ = wrongText;
        return decision;
    }

    private string? BuildTutorSpeech(string wrongText, TutorDecision decision)
    {
        if (decision.Action == TutorAction.QuietFlowSupport && Errors < 2)
            return null;

        var profile = Services.CurrentProfile;
        var cogState = profile?.LastCognitiveState ?? CognitiveState.IdealFlow;
        if (_elapsedPlaySeconds < 0.95f && Errors > 0)
            cogState = CognitiveState.ImpulsiveGuessing;

        string? pattern = null;
        if (profile is not null)
        {
            var patterns = ErrorPatternAnalyzer.Analyze(profile);
            if (patterns.Count > 0)
                pattern = patterns[0].Pattern;
        }

        var generated = Services.GenerativeAi.BuildTutorMicroFeedback(new TutorFeedbackRequest(
            ChildName: profile?.Name ?? "amiguinho",
            TargetWord: Exercise.Focus,
            ChosenWrongText: wrongText,
            ErrorPattern: pattern,
            CognitiveState: cogState,
            Action: decision.Action,
            Difficulty: Exercise.Difficulty));

        return generated.PassedSafetyGate ? generated.Text : decision.GentleBannerPtBr;
    }

    private void FinishNow()
    {
        Result = new ExerciseResult(
            Exercise,
            Errors,
            RevealedAnswer,
            HintUsed,
            WrongResponses.AsReadOnly(),
            TimeSpan.FromSeconds(Math.Max(0.2, _elapsedPlaySeconds)));
        IsFinished = true;
    }

    private void DrawMascotAndBanner()
    {
        Services.ActiveMinigameBannerText = FeedbackBanner;

        // Lalá Rig 2D pousada na placa/galho lateral (PR-RIG-LALA) + balão de retorno em ToonZoneA (#FBF5E6 / #2B2B2B)
        _tutorView.Draw(
            Services.Speech.Persona,
            MascotMood,
            Time,
            Services.Speech.CurrentSpeechAmplitude,
            FeedbackBanner,
            highlightBanner: HintActive && !IsCompleting);
    }
}

/// <summary>Discovers all <see cref="IMiniGame"/> implementations via <see cref="MiniGameAttribute"/>.</summary>
public static class MiniGameRegistry
{
    private static readonly Lazy<Dictionary<ExerciseType, Type>> Map = new(Discover);

    public static IMiniGame Create(ExerciseType type)
    {
        if (Map.Value.TryGetValue(type, out var impl) && Activator.CreateInstance(impl) is IMiniGame game)
            return game;
        return new PlaceholderMiniGame();
    }

    public static bool HasRealImplementation(ExerciseType type) => Map.Value.ContainsKey(type);

    private static Dictionary<ExerciseType, Type> Discover()
    {
        var dict = new Dictionary<ExerciseType, Type>();
        var asm = typeof(MiniGameRegistry).Assembly;
        foreach (var t in asm.GetTypes())
        {
            if (t.IsAbstract || !typeof(IMiniGame).IsAssignableFrom(t)) continue;
            foreach (var attr in t.GetCustomAttributes<MiniGameAttribute>())
                dict[attr.Type] = t;
        }

        return dict;
    }
}

/// <summary>Fallback playable minigame used only if a specific ExerciseType has not been implemented yet.</summary>
internal sealed class PlaceholderMiniGame : MiniGameBase
{
    private readonly List<Rectangle> _rects = [];

    protected override void OnStart()
    {
        _rects.Clear();
        var count = Math.Max(1, Exercise.Options.Count);
        var cols = Math.Min(count, 4);
        var w = 220f;
        var h = 110f;
        var gap = 24f;
        var totalW = (cols * w) + ((cols - 1) * gap);
        var startX = (VirtualScreen.Width - totalW) / 2f;
        for (var i = 0; i < count; i++)
        {
            var col = i % cols;
            var row = i / cols;
            _rects.Add(new Rectangle(startX + (col * (w + gap)), 340 + (row * (h + gap)), w, h));
        }
    }

    protected override void OnUpdate(float dt)
    {
        if (IsCompleting) return;
        if (Exercise.Options.Count == 0)
        {
            if (Input.ClickedIn(new Rectangle(490, 420, 300, 96)))
                RecordCorrect(new Vector2(640, 468));
            return;
        }

        for (var i = 0; i < Exercise.Options.Count; i++)
        {
            var opt = Exercise.Options[i];
            if (EliminatedOptionIds.Contains(opt.Id)) continue;
            if (Input.ClickedIn(_rects[i]))
            {
                if (opt.IsCorrect)
                    RecordCorrect(new Vector2(_rects[i].X + (_rects[i].Width / 2f), _rects[i].Y + (_rects[i].Height / 2f)));
                else
                    RecordWrong(opt.Text, opt.Id);
            }
        }
    }

    protected override void OnDraw()
    {
        DrawInstructionBar();

        if (!string.IsNullOrEmpty(Exercise.PromptText))
        {
            if (Exercise.PromptSyllables.Count > 0)
                Text.DrawSyllablesCentered(Exercise.PromptSyllables, new Vector2(640, 240), 64, ShowSyllableColors, Theme.Text);
            else
                Text.DrawCentered(Text.FormatReading(Exercise.PromptText), 640, 240, 56, Theme.Text, bold: true);
        }

        if (Exercise.Options.Count == 0)
        {
            Widgets.Button(new Rectangle(490, 420, 300, 96), $"Concluir ({Exercise.Focus})", Theme.Green, fontSize: 28);
            return;
        }

        for (var i = 0; i < Exercise.Options.Count; i++)
        {
            var opt = Exercise.Options[i];
            if (EliminatedOptionIds.Contains(opt.Id)) continue;
            var highlight = HintActive && opt.IsCorrect;
            var col = highlight ? Theme.Yellow : Theme.Playful[i % Theme.Playful.Length];
            Widgets.Button(_rects[i], Text.FormatReading(opt.Text), col, fontSize: 36);
        }
    }
}

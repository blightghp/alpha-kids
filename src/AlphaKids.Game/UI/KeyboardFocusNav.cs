using System.Numerics;
using AlphaKids.Game.Core;
using AlphaKids.Game.Rendering;
using AlphaKids.Game.Toon;
using Raylib_cs;

namespace AlphaKids.Game.UI;

/// <summary>
/// Navegação acessível por teclado (<c>Tab</c>, <c>Shift+Tab</c>, <c>Setas</c>, <c>Enter</c>, <c>Espaço</c>, <c>F1</c>)
/// com anel de foco estático de alto contraste (&ge; 10:1 contra seu halo sépia, 0 Hz — 100 % seguro para
/// fotossensibilidade e Modo de Conforto Visual) e alocação estritamente <b>0 B/quadro</b> (TA-24).
/// </summary>
public static class KeyboardFocusNav
{
    /// <summary>Largura máxima de controles focalizáveis por quadro sem alocação no heap.</summary>
    public const int MaxControlsPerFrame = 64;

    /// <summary>Cor do anel interno de foco de alto contraste (dourado vivo sobre halo sépia #2B2B2B).</summary>
    public static readonly Color FocusRingOuterInk = ToonPalette.Ink;

    /// <summary>Cor luminosa principal do anel de foco (&ge; 10,8:1 sobre #2B2B2B e distinto sob CVD).</summary>
    public static readonly Color FocusRingGold = new(255, 204, 0, 255);

    /// <summary>Acento azul-royal complementar do anel de foco (#1A66CC) para dupla codificação cromática/luminância.</summary>
    public static readonly Color FocusRingAccentBlue = new(26, 102, 204, 255);

    private static int _lastSyncedFrame = -1;
    private static int _prevCount;
    private static int _currentCount;
    private static int _focusedIndex = -1;
    private static bool _keyboardMode;
    private static bool _focusLastNextFrame;
    private static bool _activateRequested;
    private static bool _activateConsumed;
    private static bool _helpConsumed;
    private static bool _textInputActivePrevFrame;
    private static bool _textInputActiveThisFrame;
    private static int _tabConsumedFrame = -1;
    private static bool _focusNextRequested;

    // Quais lugares estão habilitados. O desabilitado também ocupa lugar: assim os índices não andam quando um botão
    // liga ou desliga (virada de página, "Apagar" com o nome vazio).
    private static readonly bool[] EnabledNow = new bool[MaxControlsPerFrame];
    private static readonly bool[] EnabledPrev = new bool[MaxControlsPerFrame];

    // Anel de foco diferido desenhado no topo do quadro (zero oclusão de Z-order por botões/sombras e 0 B/quadro)
    private static bool _hasPendingRing;
    private static bool _pendingIsCircle;
    private static Rectangle _pendingRect;
    private static Vector2 _pendingCenter;
    private static float _pendingRadius;

    /// <summary>Verdadeiro quando o usuário está navegando via teclado (exibe anel de foco de alto contraste).</summary>
    public static bool IsKeyboardMode => _keyboardMode;

    /// <summary>Índice focalizado no quadro atual (<c>-1</c> quando nenhum controle está focado por teclado).</summary>
    public static int FocusedIndex => _keyboardMode ? _focusedIndex : -1;

    /// <summary>Total de controles registrados no quadro anterior (os desabilitados também ocupam lugar).</summary>
    public static int LastFrameControlCount => _prevCount;

    /// <summary>Total de controles focalizáveis já registrados no quadro em curso.</summary>
    public static int CurrentFrameControlCount => _currentCount;

    /// <summary>Marca que há um campo de texto ativo neste quadro (evita capturar <c>Espaço</c>, setas e <c>Enter</c> durante digitação).</summary>
    public static void MarkTextInputActive()
    {
        if (Input.InteractionEnabled)
            _textInputActiveThisFrame = true;
    }

    /// <summary>
    /// A cena já usou o <c>Tab</c> deste quadro (formulário que alterna campos): ele não liga o modo teclado, senão o
    /// campo seguinte deixaria de receber digitação.
    /// </summary>
    public static void ConsumeTabThisFrame() => _tabConsumedFrame = Input.Frame;

    /// <summary>
    /// O próximo controle habilitado que se registrar recebe o foco e liga o modo teclado (formulário que sai do último
    /// campo de texto por um <c>Tab</c> já marcado com <see cref="ConsumeTabThisFrame"/>).
    /// </summary>
    public static void FocusNextRegistered()
    {
        if (!Input.InteractionEnabled)
            return;
        _focusNextRequested = true;
        _textInputActiveThisFrame = false; // o foco saiu do campo: setas e Enter já valem no quadro seguinte
    }

    /// <summary>Limpa o estado de foco ao trocar de cena ou ao reiniciar testes headless.</summary>
    public static void ResetOnSceneChange()
    {
        _prevCount = 0;
        _currentCount = 0;
        _focusedIndex = -1;
        _keyboardMode = false;
        _focusLastNextFrame = false;
        _activateRequested = false;
        _activateConsumed = false;
        _helpConsumed = false;
        _textInputActivePrevFrame = false;
        _textInputActiveThisFrame = false;
        _tabConsumedFrame = -1;
        _focusNextRequested = false;
        Array.Clear(EnabledNow);
        Array.Clear(EnabledPrev);
        _hasPendingRing = false;
        _lastSyncedFrame = -1;
    }

    /// <summary>Consome a tecla <c>F1</c> (repetir áudio / dica) uma única vez por quadro.</summary>
    public static bool ConsumeHelpKey()
    {
        if (!Input.InteractionEnabled)
            return false;
        SyncFrame();
        if (_helpConsumed || !Input.KeyPressed(KeyboardKey.F1))
            return false;
        _helpConsumed = true;
        return true;
    }

    /// <summary>
    /// Registra um controle retangular focalizável no quadro atual, agenda o anel de foco no topo do quadro
    /// e retorna <c>true</c> caso tenha sido acionado por <c>Enter</c> ou <c>Espaço</c>.
    /// </summary>
    public static bool RegisterRect(Rectangle visual, bool enabled, out bool isFocused)
    {
        isFocused = false;
        if (!Input.InteractionEnabled)
            return false;
        SyncFrame();
        if (!TakeSlot(enabled))
            return false;

        isFocused = true;
        _hasPendingRing = true;
        _pendingIsCircle = false;
        _pendingRect = visual;
        return TryActivate();
    }

    /// <summary>
    /// Registra um controle circular focalizável no quadro atual, agenda o anel de foco circular no topo do quadro
    /// e retorna <c>true</c> caso tenha sido acionado por <c>Enter</c> ou <c>Espaço</c>.
    /// </summary>
    public static bool RegisterCircle(Vector2 center, float visualRadius, bool enabled, out bool isFocused)
    {
        isFocused = false;
        if (!Input.InteractionEnabled)
            return false;
        SyncFrame();
        if (!TakeSlot(enabled))
            return false;

        isFocused = true;
        _hasPendingRing = true;
        _pendingIsCircle = true;
        _pendingCenter = center;
        _pendingRadius = visualRadius;
        return TryActivate();
    }

    /// <summary>
    /// Desenha o anel de foco diferido por cima de todos os botões/sombras da cena ativa e finaliza a contagem do quadro
    /// (chamado por <see cref="SceneManager.Draw(float)"/> após desenhar a cena no topo).
    /// </summary>
    public static void DrawPendingFocusOverlayAndEndFrame()
    {
        if (_hasPendingRing)
        {
            if (_pendingIsCircle)
                DrawFocusRingCircle(_pendingCenter, _pendingRadius);
            else
                DrawFocusRing(_pendingRect);
            _hasPendingRing = false;
        }

        _focusNextRequested = false;

        // Fecha a contagem real do quadro (inclusive 0 quando em introdução/modal sem controles)
        if (_lastSyncedFrame == Input.Frame)
        {
            CommitFrame();
            if (_focusLastNextFrame && _currentCount > 0)
            {
                _focusedIndex = NextEnabled(0, -1);
                _focusLastNextFrame = false;
            }
            else if (_keyboardMode && _currentCount > 0)
            {
                SettleFocus();
            }
        }
    }

    /// <summary>Anel de foco retangular estático (0 Hz) de alto contraste (sépia + dourado + azul royal).</summary>
    public static void DrawFocusRing(Rectangle rect)
    {
        if (!Raylib.IsWindowReady())
            return;

        var pad = 4f;
        var outer = new Rectangle(rect.X - pad, rect.Y - pad, rect.Width + (pad * 2f), rect.Height + (pad * 2f));
        var roundness = Math.Clamp(16f / MathF.Max(24f, MathF.Min(outer.Width, outer.Height)), 0.12f, 0.48f);
        Raylib.DrawRectangleRoundedLinesEx(outer, roundness, 12, 6f, FocusRingOuterInk);
        Raylib.DrawRectangleRoundedLinesEx(
            new Rectangle(outer.X + 1.5f, outer.Y + 1.5f, outer.Width - 3f, outer.Height - 3f),
            roundness,
            12,
            3f,
            FocusRingGold);
        Raylib.DrawRectangleRoundedLinesEx(
            new Rectangle(outer.X + 3.2f, outer.Y + 3.2f, outer.Width - 6.4f, outer.Height - 6.4f),
            roundness,
            12,
            1.4f,
            FocusRingAccentBlue);
    }

    /// <summary>Anel de foco circular estático (0 Hz) de alto contraste para botões redondos.</summary>
    public static void DrawFocusRingCircle(Vector2 center, float visualRadius)
    {
        if (!Raylib.IsWindowReady())
            return;

        var r = visualRadius + 5f;
        Raylib.DrawRing(center, r - 2.5f, r + 3.5f, 0f, 360f, 48, FocusRingOuterInk);
        Raylib.DrawRing(center, r - 1f, r + 2f, 0f, 360f, 48, FocusRingGold);
        Raylib.DrawRing(center, r - 2.4f, r - 1.1f, 0f, 360f, 48, FocusRingAccentBlue);
    }

    // Reserva o lugar do controle (habilitado ou não) e diz se é ele que está com o foco
    private static bool TakeSlot(bool enabled)
    {
        if (_currentCount >= MaxControlsPerFrame)
            return false;

        var slot = _currentCount++;
        EnabledNow[slot] = enabled;
        if (!enabled)
            return false;

        if (_focusNextRequested)
        {
            _focusNextRequested = false;
            _keyboardMode = true;
            _focusedIndex = slot;
        }

        return _keyboardMode && _focusedIndex == slot;
    }

    private static bool TryActivate()
    {
        if (!_activateRequested || _activateConsumed)
            return false;
        _activateConsumed = true;
        return true;
    }

    private static void CommitFrame()
    {
        _prevCount = _currentCount;
        Array.Copy(EnabledNow, EnabledPrev, _currentCount);
    }

    // Próximo controle habilitado (pelo quadro fechado) depois de "from" no sentido "step", dando a volta
    private static int NextEnabled(int from, int step)
    {
        for (var i = 1; i <= _prevCount; i++)
        {
            var index = (((from + (step * i)) % _prevCount) + _prevCount) % _prevCount;
            if (EnabledPrev[index])
                return index;
        }

        return Math.Max(0, from);
    }

    // A tela mudou sob o foco. Sem o lugar antigo, ele vai para o último controle (o primeiro costuma ser "Voltar");
    // se tudo até ali apagou (janela por cima), vai para o primeiro que restou.
    private static void SettleFocus()
    {
        if (_focusedIndex < 0 || _focusedIndex >= _prevCount)
        {
            _focusedIndex = NextEnabled(0, -1);
            return;
        }

        for (var i = 0; i <= _focusedIndex; i++)
        {
            if (EnabledPrev[i])
                return; // só o focalizado desligou: o foco espera ali, sem ativar nada
        }

        _focusedIndex = NextEnabled(_focusedIndex, 1);
    }

    private static void SyncFrame()
    {
        var frame = Input.Frame;
        if (frame == _lastSyncedFrame)
            return;

        _lastSyncedFrame = frame;
        if (_currentCount > 0)
            CommitFrame();
        _currentCount = 0;
        _hasPendingRing = false;
        _textInputActivePrevFrame = _textInputActiveThisFrame;
        _textInputActiveThisFrame = false;
        _activateRequested = false;
        _activateConsumed = false;
        _helpConsumed = false;

        if (!Input.InteractionEnabled)
            return;

        // Movimento real do ponteiro ou clique desativa o destaque de teclado para não poluir usuários touch/mouse
        if (Input.Pressed || Input.MouseDelta.LengthSquared() > 4f)
        {
            _keyboardMode = false;
            _focusLastNextFrame = false;
        }

        var tab = _tabConsumedFrame != frame && Input.KeyPressed(KeyboardKey.Tab);
        var shift = Input.IsShiftDown();
        var nextArrow = !_textInputActivePrevFrame && _keyboardMode && (Input.KeyPressed(KeyboardKey.Down) || Input.KeyPressed(KeyboardKey.Right));
        var prevArrow = !_textInputActivePrevFrame && _keyboardMode && (Input.KeyPressed(KeyboardKey.Up) || Input.KeyPressed(KeyboardKey.Left));

        if (tab)
        {
            if (!_keyboardMode)
            {
                _keyboardMode = true;
                if (shift && _prevCount == 0)
                {
                    _focusedIndex = 0;
                    _focusLastNextFrame = true;
                }
                else
                {
                    _focusedIndex = shift ? NextEnabled(0, -1) : NextEnabled(-1, 1);
                    _focusLastNextFrame = false;
                }
            }
            else
            {
                _focusLastNextFrame = false;
                _focusedIndex = NextEnabled(_focusedIndex, shift ? -1 : 1);
            }
        }
        else if (nextArrow)
        {
            _focusLastNextFrame = false;
            _focusedIndex = NextEnabled(_focusedIndex, 1);
        }
        else if (prevArrow)
        {
            _focusLastNextFrame = false;
            _focusedIndex = NextEnabled(_focusedIndex, -1);
        }

        if (_keyboardMode && _prevCount > 0)
        {
            SettleFocus();

            var enter = !_textInputActivePrevFrame && (Input.KeyPressed(KeyboardKey.Enter) || Input.KeyPressed(KeyboardKey.KpEnter));
            var space = !_textInputActivePrevFrame && Input.KeyPressed(KeyboardKey.Space);
            _activateRequested = enter || space;
        }
    }
}

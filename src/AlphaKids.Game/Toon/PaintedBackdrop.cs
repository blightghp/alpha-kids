using System.Numerics;
using AlphaKids.Domain.Graphics;
using AlphaKids.Domain.Worlds;
using AlphaKids.Game.Art;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Telas que desenham o fundo pintado: ele continua residente ao passar de uma para outra.</summary>
public interface IPaintedBackdropScene
{
}

/// <summary>
/// Fundo pintado das telas de menu, transição e resultado: as camadas paradas da tela inicial da ilha do tema
/// (<c>splash_ilhaN</c>, as mesmas do palco dos minijogos). Sem a arte local cai no diorama vetorial. Carrega uma vez
/// por tema e só tenta de novo depois de despejo ou troca de perfil: 0 B por quadro em regime.
/// </summary>
public sealed class PaintedBackdrop(ToonAtlasLibrary library)
{
    private readonly ToonAtlasLibrary _library = library ?? throw new ArgumentNullException(nameof(library));

    private string? _context;
    private ToonAtlas? _atlas;
    private ToonSprite[] _layers = [];
    private Vector2[] _positions = [];
    private float[] _scales = [];
    private GraphicsQualityLevel _level;
    private bool _tried;

    /// <summary>Desenha o fundo do tema (pintado, ou o vetorial quando não houver a arte).</summary>
    /// <param name="time">Relógio do diorama vetorial (o pintado é parado).</param>
    public void Draw(WorldTheme theme, GraphicsQualityProfile profile, float time)
    {
        if (!TryDraw(theme, profile))
            WorldBackgrounds.Draw(theme, time);
    }

    /// <summary>Desenha só o fundo pintado; falso quando ele não está disponível.</summary>
    public bool TryDraw(WorldTheme theme, GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!Raylib.IsWindowReady() || !Prepare(MiniGameStageArt.BackdropFor(theme), profile))
            return false;

        for (var i = 0; i < _layers.Length; i++)
            _layers[i].Draw(_positions[i], _scales[i], 0f, Color.White);

        return true;
    }

    /// <summary>Devolve a memória de vídeo quando a próxima tela não usa o fundo.</summary>
    public void Release()
    {
        if (_context is not null)
            _library.Unload(_context);

        _context = null;
        _atlas = null;
        _layers = [];
        _tried = false;
    }

    /// <summary>Atlas em uso (testes: troca de variante com o perfil).</summary>
    internal ToonAtlas? BoundAtlas => _atlas;

    internal bool Prepare(string context, GraphicsQualityProfile profile)
    {
        if (!string.Equals(context, _context, StringComparison.Ordinal))
        {
            Release();
            _context = context;
        }

        var resident = _library.TryGetAtlas(context, out var atlas);
        var evicted = _atlas is not null && !resident;
        var levelChanged = _tried && profile.Level != _level;

        // Troca de perfil recarrega mesmo com o contexto residente: a biblioteca só troca a textura se a variante mudar
        if (levelChanged || (!resident && (!_tried || evicted)))
        {
            _tried = true;
            _level = profile.Level;
            resident = _library.Load(context, profile.ToToonRenderProfile(), profile.WorldRenderScale).IsLoaded
                && _library.TryGetAtlas(context, out atlas);
        }
        else if (!_tried)
        {
            // Já carregado por outra tela: anota o perfil para perceber a próxima troca
            _tried = true;
            _level = profile.Level;
        }

        if (!resident)
        {
            _atlas = null;
            _layers = [];
            return false;
        }

        if (!ReferenceEquals(atlas, _atlas))
        {
            _atlas = atlas;
            var layout = ToonSceneLayout.TryRead(_library.AtlasDirectory, context);
            if (!MiniGameStageArt.TryBindLayers(atlas, context, layout, out _layers, out _positions, out _scales))
                _layers = [];
        }

        return _layers.Length > 0;
    }
}

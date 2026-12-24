namespace AlphaKids.Game.Core;

/// <summary>Texto montado que só é refeito quando a chave muda, para telas estáveis não alocarem a cada quadro.</summary>
/// <remarks>O formatador deve ser uma lambda <c>static</c>; tudo o que ele usa entra na chave.</remarks>
internal sealed class CachedText<TKey>(Func<TKey, string> format)
    where TKey : IEquatable<TKey>
{
    private TKey _key = default!;
    private string? _value;

    public string For(TKey key)
    {
        if (_value is null || !key.Equals(_key))
        {
            _key = key;
            _value = format(key);
        }

        return _value;
    }
}

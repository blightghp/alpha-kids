namespace AlphaKids.Domain.Imaging;

/// <summary>
/// CRC-32 (polinômio refletido <c>0xEDB88320</c>) dos chunks PNG, implementado aqui — o programa não usa nenhum pacote externo
/// (G7). Uso: <c>Finish(Update(Initial, dados))</c> ou <see cref="Compute"/>.
/// </summary>
internal static class Crc32
{
    /// <summary>Valor inicial do acumulador.</summary>
    public const uint Initial = 0xFFFFFFFFu;

    private static readonly uint[] Table = BuildTable();

    /// <summary>CRC-32 de um bloco único (ex.: <c>"123456789"</c> → <c>0xCBF43926</c>).</summary>
    public static uint Compute(ReadOnlySpan<byte> data) => Finish(Update(Initial, data));

    /// <summary>Acumula mais bytes no estado.</summary>
    public static uint Update(uint state, ReadOnlySpan<byte> data)
    {
        var table = Table;
        foreach (var b in data)
            state = table[(state ^ b) & 0xFF] ^ (state >> 8);

        return state;
    }

    /// <summary>Converte o estado acumulado no CRC final.</summary>
    public static uint Finish(uint state) => state ^ 0xFFFFFFFFu;

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;

            table[n] = c;
        }

        return table;
    }
}

/// <summary>
/// Adler-32 (RFC 1950), o somatório de verificação do fim do fluxo zlib. O <c>ZLibStream</c> do .NET aceita um fluxo sem o
/// rodapé ou com bytes sobrando; por isso o decodificador PNG confere o Adler-32 por conta própria.
/// </summary>
internal static class Adler32
{
    /// <summary>Valor inicial do acumulador.</summary>
    public const uint Initial = 1;

    private const uint Modulus = 65521;

    // Maior bloco para o qual os acumuladores de 32 bits ainda não estouram antes do módulo.
    private const int BlockSize = 5552;

    /// <summary>Acumula mais bytes (ex.: <c>"Wikipedia"</c> → <c>0x11E60398</c>).</summary>
    public static uint Update(uint adler, ReadOnlySpan<byte> data)
    {
        var a = adler & 0xFFFF;
        var b = adler >> 16;
        while (!data.IsEmpty)
        {
            var n = Math.Min(data.Length, BlockSize);
            for (var i = 0; i < n; i++)
            {
                a += data[i];
                b += a;
            }

            a %= Modulus;
            b %= Modulus;
            data = data[n..];
        }

        return (b << 16) | a;
    }
}

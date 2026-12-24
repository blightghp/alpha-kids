namespace AlphaKids.Game.Core;

/// <summary>
/// Relógio das animações feitas durante o desenho. Segue o tempo real no jogo e anda em passo fixo na
/// captura de tela, para a mesma cena sair sempre com os mesmos pixels.
/// </summary>
internal static class RenderClock
{
    public static float Delta { get; private set; } = 1f / 60f;

    public static float Time { get; private set; }

    public static void Advance(float delta)
    {
        Delta = delta;
        Time += delta;
    }
}

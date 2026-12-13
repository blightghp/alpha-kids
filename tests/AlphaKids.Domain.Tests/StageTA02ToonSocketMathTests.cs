using System.Numerics;
using AlphaKids.Domain.Toon;

namespace AlphaKids.Domain.Tests;

/// <summary>
/// Pacote TA-02 — matemática de sockets, com a mesma convenção do <c>DrawTexturePro</c> (escala, depois rotação em torno do
/// pivô; rotação positiva = sentido horário na tela, eixo Y para baixo): identidade, escala uniforme e anisotrópica, múltiplos
/// de 90° exatos, espelhamento, combinações, segurança contra NaN/∞ e zero alocação.
/// </summary>
public sealed class StageTA02ToonSocketMathTests
{
    private static readonly Vector2 One = Vector2.One;

    private static Vector2 Position(Vector2 pivotWorld, Vector2 pivot, Vector2 socket, Vector2 scale, float degrees) =>
        ToonSocketMath.SocketPosition(pivotWorld, pivot, socket, scale, degrees);

    private static void AssertNear(Vector2 expected, Vector2 actual, float tolerance = 1e-3f)
    {
        var limitX = tolerance * (1f + Math.Max(Math.Abs(expected.X), Math.Abs(actual.X)));
        var limitY = tolerance * (1f + Math.Max(Math.Abs(expected.Y), Math.Abs(actual.Y)));
        if (!(Math.Abs(expected.X - actual.X) <= limitX && Math.Abs(expected.Y - actual.Y) <= limitY))
            Assert.Fail($"esperado {expected}, obtido {actual}");
    }

    // ───────────────────────────── SocketPosition ─────────────────────────────

    [Fact]
    public void SocketPosition_IdentityIsPivotWorldPlusTheOffsetFromThePivot()
    {
        // glint do desenho de exemplo: pivô (32, 32), socket (20,5; 14) → deslocamento (-11,5; -18)
        var world = Position(new Vector2(100f, 200f), new Vector2(32f, 32f), new Vector2(20.5f, 14f), One, 0f);

        Assert.Equal(new Vector2(88.5f, 182f), world);
    }

    [Fact]
    public void SocketPosition_ASocketOnThePivotStaysOnThePivotWorldForAnyScaleAndRotation()
    {
        var pivotWorld = new Vector2(640f, 360f);
        var pivot = new Vector2(32f, 40f);
        foreach (var degrees in new[] { 0f, 30f, 90f, -77.7f, 180f, 1234.5f })
        {
            foreach (var scale in new[] { One, new Vector2(2f, 2f), new Vector2(-1f, 1f), new Vector2(1f, -1f), new Vector2(-3f, -0.5f), new Vector2(0f, 4f) })
                Assert.Equal(pivotWorld, Position(pivotWorld, pivot, pivot, scale, degrees));
        }
    }

    [Fact]
    public void SocketPosition_UniformScaleScalesTheOffsetAroundThePivot()
    {
        var pivotWorld = new Vector2(100f, 200f);
        var pivot = new Vector2(32f, 32f);
        var socket = new Vector2(20.5f, 14f);

        Assert.Equal(new Vector2(77f, 164f), Position(pivotWorld, pivot, socket, new Vector2(2f, 2f), 0f));
        Assert.Equal(new Vector2(94.25f, 191f), Position(pivotWorld, pivot, socket, new Vector2(0.5f, 0.5f), 0f));
        Assert.Equal(pivotWorld, Position(pivotWorld, pivot, socket, Vector2.Zero, 0f)); // escala zero colapsa no pivô
    }

    [Fact]
    public void SocketPosition_NonUniformScaleSquashesAndStretchesEachAxisIndependently()
    {
        var pivotWorld = new Vector2(100f, 200f);
        var pivot = new Vector2(32f, 32f);
        var socket = new Vector2(20.5f, 14f); // deslocamento (-11,5; -18)

        Assert.Equal(new Vector2(85.625f, 191f), Position(pivotWorld, pivot, socket, new Vector2(1.25f, 0.5f), 0f));

        // o squash-and-stretch do projeto (volume constante): x = 1 / (1 + s), y = 1 + s
        var squash = CartoonMotion.SquashStretch(0.25f);
        AssertNear(new Vector2(100f - (11.5f * squash.X), 200f - (18f * squash.Y)), Position(pivotWorld, pivot, socket, squash, 0f));
    }

    [Theory]
    [InlineData(0f, 10f, 0f)] // origem: deslocamento (10, 0) fica (10, 0)
    [InlineData(90f, 0f, 10f)] // +X vira +Y (para baixo na tela = sentido horário)
    [InlineData(180f, -10f, 0f)]
    [InlineData(270f, 0f, -10f)]
    [InlineData(360f, 10f, 0f)]
    [InlineData(450f, 0f, 10f)]
    [InlineData(720f, 10f, 0f)]
    [InlineData(-90f, 0f, -10f)]
    [InlineData(-180f, -10f, 0f)]
    [InlineData(-270f, 0f, 10f)]
    [InlineData(-450f, 0f, -10f)]
    public void SocketPosition_RightAnglesAreExactClockwiseOnScreen(float degrees, float expectedX, float expectedY)
    {
        var pivotWorld = new Vector2(100f, 200f);
        var world = Position(pivotWorld, new Vector2(32f, 32f), new Vector2(42f, 32f), One, degrees);

        Assert.Equal(new Vector2(100f + expectedX, 200f + expectedY), world);
    }

    [Fact]
    public void SocketPosition_RightAnglesRotateAVerticalOffsetExactly()
    {
        var pivotWorld = new Vector2(100f, 200f);
        var pivot = new Vector2(32f, 32f);
        var below = new Vector2(32f, 42f); // 10 px abaixo do pivô

        Assert.Equal(new Vector2(90f, 200f), Position(pivotWorld, pivot, below, One, 90f)); // abaixo → esquerda (horário)
        Assert.Equal(new Vector2(100f, 190f), Position(pivotWorld, pivot, below, One, 180f));
        Assert.Equal(new Vector2(110f, 200f), Position(pivotWorld, pivot, below, One, 270f));
    }

    [Fact]
    public void SocketPosition_MirrorFlipsTheOffsetAroundThePivotWithoutMovingThePivot()
    {
        var pivotWorld = new Vector2(100f, 200f);
        var pivot = new Vector2(32f, 32f);
        var socket = new Vector2(42f, 37f); // deslocamento (10, 5)

        Assert.Equal(new Vector2(110f, 205f), Position(pivotWorld, pivot, socket, new Vector2(1f, 1f), 0f));
        Assert.Equal(new Vector2(90f, 205f), Position(pivotWorld, pivot, socket, new Vector2(-1f, 1f), 0f)); // espelho em X
        Assert.Equal(new Vector2(110f, 195f), Position(pivotWorld, pivot, socket, new Vector2(1f, -1f), 0f)); // espelho em Y
        Assert.Equal(new Vector2(90f, 195f), Position(pivotWorld, pivot, socket, new Vector2(-1f, -1f), 0f)); // nos dois eixos
    }

    [Fact]
    public void SocketPosition_ScaleIsAppliedBeforeTheRotationAboutThePivot()
    {
        var pivotWorld = new Vector2(100f, 200f);
        var pivot = new Vector2(32f, 32f);

        // deslocamento (4, 6); escala (-2; 0,5) → (-8; 3); girar 90° horário → (-3; -8)
        Assert.Equal(new Vector2(97f, 192f), Position(pivotWorld, pivot, new Vector2(36f, 38f), new Vector2(-2f, 0.5f), 90f));

        // deslocamento (3, 4); escala (2; -1) → (6; -4); girar 180° → (-6; 4)
        Assert.Equal(new Vector2(94f, 204f), Position(pivotWorld, pivot, new Vector2(35f, 36f), new Vector2(2f, -1f), 180f));

        // a ordem importa: girar depois escalar daria outro ponto (aqui, o oposto em Y)
        var rotatedFirst = new Vector2(100f + (4f * 2f * 0f) - (6f * 0.5f * 1f), 200f + (4f * 2f * 1f) + (6f * 0.5f * 0f));
        Assert.NotEqual(rotatedFirst, Position(pivotWorld, pivot, new Vector2(36f, 38f), new Vector2(2f, 0.5f), 90f) with { X = 0f, Y = 0f });
    }

    [Fact]
    public void SocketPosition_MatchesTheDrawTextureProMatrixChainOnRandomInputs()
    {
        var rng = new Lcg(31337);
        for (var i = 0; i < 5000; i++)
        {
            var pivotWorld = new Vector2((rng.NextFloat() * 2000f) - 500f, (rng.NextFloat() * 1200f) - 300f);
            var pivot = new Vector2(rng.NextFloat() * 300f, rng.NextFloat() * 300f);
            var socket = new Vector2((rng.NextFloat() * 700f) - 200f, (rng.NextFloat() * 700f) - 200f);
            var scale = new Vector2((rng.NextFloat() * 6f) - 3f, (rng.NextFloat() * 6f) - 3f);
            var degrees = (rng.NextFloat() * 1440f) - 720f;

            // oracle independente: T(-pivô) · S(escala) · R(rotação) · T(pivô de mundo), vetores-linha (mesma ordem do DrawTexturePro)
            var chain = Matrix3x2.CreateTranslation(-pivot)
                * Matrix3x2.CreateScale(scale)
                * Matrix3x2.CreateRotation(degrees * MathF.PI / 180f)
                * Matrix3x2.CreateTranslation(pivotWorld);

            AssertNear(Vector2.Transform(socket, chain), Position(pivotWorld, pivot, socket, scale, degrees), 2e-3f);
        }
    }

    [Fact]
    public void SocketPosition_RotationPreservesTheDistanceToThePivotAndIsInvertible()
    {
        var rng = new Lcg(5);
        for (var i = 0; i < 2000; i++)
        {
            var pivotWorld = new Vector2((rng.NextFloat() * 800f) - 400f, (rng.NextFloat() * 800f) - 400f);
            var pivot = new Vector2(rng.NextFloat() * 100f, rng.NextFloat() * 100f);
            var socket = new Vector2((rng.NextFloat() * 300f) - 100f, (rng.NextFloat() * 300f) - 100f);
            var scale = new Vector2(0.25f + (rng.NextFloat() * 3f), 0.25f + (rng.NextFloat() * 3f));
            var degrees = (rng.NextFloat() * 720f) - 360f;

            var unrotated = Position(pivotWorld, pivot, socket, scale, 0f);
            var rotated = Position(pivotWorld, pivot, socket, scale, degrees);
            Assert.Equal(Vector2.Distance(pivotWorld, unrotated), Vector2.Distance(pivotWorld, rotated), 0.05f);

            // desfazer: girar o ponto girado por -θ em torno do pivô de mundo devolve o ponto sem rotação
            var back = Position(pivotWorld, pivotWorld, rotated, One, -degrees);
            AssertNear(unrotated, back, 2e-3f);
        }
    }

    [Fact]
    public void SocketPosition_PositiveAngleIsClockwiseOnAYDownScreen()
    {
        // um socket à direita do pivô, girado 90° positivos, deve ficar ABAIXO do pivô (Y maior), como DrawTexturePro
        var world = Position(new Vector2(500f, 300f), Vector2.Zero, new Vector2(50f, 0f), One, 90f);

        Assert.True(world.Y > 300f);
        Assert.Equal(500f, world.X);
    }

    // ───────────────────────────── SocketPosition: entradas inválidas ─────────────────────────────

    [Theory]
    [InlineData(float.NaN, 0f)]
    [InlineData(0f, float.NaN)]
    [InlineData(float.PositiveInfinity, 0f)]
    [InlineData(0f, float.NegativeInfinity)]
    public void SocketPosition_NonFiniteInputsReturnTheFinitePivotWorld(float bad, float good)
    {
        var pivotWorld = new Vector2(100f, 200f);
        var pivot = new Vector2(32f, 32f);
        var socket = new Vector2(20.5f, 14f);
        var badVector = new Vector2(bad, good);

        Assert.Equal(pivotWorld, Position(pivotWorld, badVector, socket, One, 10f)); // pivô lógico
        Assert.Equal(pivotWorld, Position(pivotWorld, pivot, badVector, One, 10f)); // socket
        Assert.Equal(pivotWorld, Position(pivotWorld, pivot, socket, badVector, 10f)); // escala

        // rotação: usa o componente que NÃO é finito do par (o outro vale 0 ou ±∞/NaN e, sozinho, seria uma rotação válida)
        var nonFiniteAngle = float.IsFinite(bad) ? good : bad;
        Assert.Equal(pivotWorld, Position(pivotWorld, pivot, socket, One, nonFiniteAngle));
    }

    [Fact]
    public void SocketPosition_NonFinitePivotWorldComponentsBecomeZeroAndTheRestStillApplies()
    {
        var world = Position(new Vector2(float.NaN, 5f), Vector2.Zero, new Vector2(1f, 2f), One, 0f);
        Assert.Equal(new Vector2(1f, 7f), world);

        var worldInfinity = Position(new Vector2(float.PositiveInfinity, float.NegativeInfinity), Vector2.Zero, new Vector2(1f, 2f), One, 0f);
        Assert.Equal(new Vector2(1f, 2f), worldInfinity);

        Assert.Equal(Vector2.Zero, Position(new Vector2(float.NaN, float.NaN), Vector2.Zero, new Vector2(float.NaN, 0f), One, 0f));
    }

    [Fact]
    public void SocketPosition_OverflowFallsBackToThePivotWorldInsteadOfInfinityOrNaN()
    {
        var pivotWorld = new Vector2(10f, 20f);

        // diferença (3e38 - (-3e38)) estoura float → ∞
        Assert.Equal(pivotWorld, Position(pivotWorld, new Vector2(-3e38f, 0f), new Vector2(3e38f, 0f), One, 0f));

        // ∞ × 0 → NaN
        Assert.Equal(pivotWorld, Position(pivotWorld, new Vector2(-3e38f, 0f), new Vector2(3e38f, 0f), new Vector2(0f, 1f), 0f));

        // deslocamento grande × escala enorme → ∞
        Assert.Equal(pivotWorld, Position(pivotWorld, Vector2.Zero, new Vector2(1e10f, 0f), new Vector2(1e30f, 1f), 33f));

        // resultado finito mas pivô de mundo no limite: soma estoura → volta ao pivô
        Assert.Equal(new Vector2(float.MaxValue, 0f), Position(new Vector2(float.MaxValue, 0f), Vector2.Zero, new Vector2(float.MaxValue, 0f), One, 0f));
    }

    [Fact]
    public void SocketPosition_HugeButFiniteRotationsStayFiniteAndOnTheCircle()
    {
        foreach (var degrees in new[] { 1e10f, -1e10f, 1e30f, float.MaxValue, float.MinValue, 123456.789f })
        {
            var world = Position(Vector2.Zero, Vector2.Zero, new Vector2(10f, 0f), One, degrees);

            Assert.True(float.IsFinite(world.X) && float.IsFinite(world.Y));
            Assert.Equal(10f, world.Length(), 0.01f);
        }
    }

    // ───────────────────────────── SocketRotation ─────────────────────────────

    [Theory]
    [InlineData(30f, 1f, 1f, 0f, 30f)]
    [InlineData(30f, 1f, 1f, 45f, 75f)]
    [InlineData(-30f, 1f, 1f, 10f, -20f)]
    [InlineData(0f, 1f, 1f, 0f, 0f)]
    [InlineData(30f, -1f, 1f, 0f, 150f)] // espelho em X: 180 - θ
    [InlineData(30f, -1f, 1f, 10f, 160f)]
    [InlineData(30f, 1f, -1f, 0f, -30f)] // espelho em Y: -θ
    [InlineData(30f, 1f, -1f, 10f, -20f)]
    [InlineData(30f, -1f, -1f, 0f, 210f)] // nos dois eixos: θ + 180
    [InlineData(30f, -1f, -1f, 10f, 220f)]
    [InlineData(0f, -1f, 1f, 0f, 180f)] // socket "para a direita" espelhado em X aponta para a esquerda
    [InlineData(90f, 1f, -1f, 0f, -90f)] // socket "para baixo" espelhado em Y aponta para cima
    public void SocketRotation_AddsTheParentAndMirrorsTheSocketAngle(float socket, float scaleX, float scaleY, float parent, float expected)
    {
        Assert.Equal(expected, ToonSocketMath.SocketRotation(socket, new Vector2(scaleX, scaleY), parent));
    }

    [Fact]
    public void SocketRotation_OnlyTheSignOfTheScaleMatters()
    {
        foreach (var degrees in new[] { -135f, -10f, 0f, 15f, 90f, 270f })
        {
            Assert.Equal(
                ToonSocketMath.SocketRotation(degrees, new Vector2(-1f, 1f), 20f),
                ToonSocketMath.SocketRotation(degrees, new Vector2(-7.5f, 0.25f), 20f));
            Assert.Equal(
                ToonSocketMath.SocketRotation(degrees, new Vector2(1f, 1f), 20f),
                ToonSocketMath.SocketRotation(degrees, new Vector2(0.01f, 500f), 20f));
        }
    }

    [Fact]
    public void SocketRotation_ZeroNegativeZeroAndNaNScalesAreNotMirrors()
    {
        Assert.Equal(30f, ToonSocketMath.SocketRotation(30f, new Vector2(0f, 0f), 0f));
        Assert.Equal(30f, ToonSocketMath.SocketRotation(30f, new Vector2(-0f, -0f), 0f));
        Assert.Equal(30f, ToonSocketMath.SocketRotation(30f, new Vector2(float.NaN, float.NaN), 0f));
        Assert.Equal(150f, ToonSocketMath.SocketRotation(30f, new Vector2(float.NegativeInfinity, 1f), 0f)); // -∞ < 0: é espelho
    }

    [Fact]
    public void SocketRotation_NonFiniteAnglesCountAsZero()
    {
        Assert.Equal(10f, ToonSocketMath.SocketRotation(float.NaN, One, 10f));
        Assert.Equal(30f, ToonSocketMath.SocketRotation(30f, One, float.NaN));
        Assert.Equal(0f, ToonSocketMath.SocketRotation(float.PositiveInfinity, One, float.NegativeInfinity));
        Assert.Equal(185f, ToonSocketMath.SocketRotation(float.PositiveInfinity, new Vector2(-1f, 1f), 5f)); // 180 - 0 + 5
        Assert.Equal(180f, ToonSocketMath.SocketRotation(float.NaN, new Vector2(-1f, 1f), float.NaN));
    }

    [Fact]
    public void SocketRotation_OverflowKeepsTheParentRotation()
    {
        Assert.Equal(float.MaxValue, ToonSocketMath.SocketRotation(float.MaxValue, One, float.MaxValue));
        Assert.Equal(float.MinValue, ToonSocketMath.SocketRotation(float.MinValue, One, float.MinValue));
    }

    [Fact]
    public void SocketRotation_MatchesTheMirroredDirectionVectorOnRandomInputs()
    {
        // oracle independente: o vetor de direção do socket (cos θ, sin θ) é espelhado pelo sinal da escala e girado pelo pai
        var rng = new Lcg(8128);
        for (var i = 0; i < 5000; i++)
        {
            var socket = (rng.NextFloat() * 720f) - 360f;
            var parent = (rng.NextFloat() * 720f) - 360f;
            var signX = rng.Next(0, 2) == 0 ? 1f : -1f;
            var signY = rng.Next(0, 2) == 0 ? 1f : -1f;
            var scale = new Vector2(signX * (0.1f + (rng.NextFloat() * 4f)), signY * (0.1f + (rng.NextFloat() * 4f)));

            var rad = socket * MathF.PI / 180f;
            var direction = new Vector2(signX * MathF.Cos(rad), signY * MathF.Sin(rad));
            var parentRad = parent * MathF.PI / 180f;
            var rotated = new Vector2(
                (direction.X * MathF.Cos(parentRad)) - (direction.Y * MathF.Sin(parentRad)),
                (direction.X * MathF.Sin(parentRad)) + (direction.Y * MathF.Cos(parentRad)));
            var expected = MathF.Atan2(rotated.Y, rotated.X) * 180f / MathF.PI;

            var actual = ToonSocketMath.SocketRotation(socket, scale, parent);
            var difference = Math.Abs(ToonSocketMath.NormalizeDegrees(actual - expected));
            if (difference > 0.01f)
                Assert.Fail($"θ={socket} pai={parent} escala={scale}: esperado {expected}, obtido {actual}");
        }
    }

    // ───────────────────────────── SinCosDegrees e NormalizeDegrees ─────────────────────────────

    [Fact]
    public void SinCosDegrees_IsExactOnEveryMultipleOfNinety()
    {
        (float Sin, float Cos)[] byQuarter = [(0f, 1f), (1f, 0f), (0f, -1f), (-1f, 0f)];
        for (var k = -400; k <= 400; k++)
        {
            var expected = byQuarter[((k % 4) + 4) % 4];
            var actual = ToonSocketMath.SinCosDegrees(90f * k);

            Assert.Equal(expected.Sin, actual.Sin);
            Assert.Equal(expected.Cos, actual.Cos);
        }
    }

    [Fact]
    public void SinCosDegrees_AgreesWithDoublePrecisionAndStaysOnTheUnitCircle()
    {
        var rng = new Lcg(2718);
        for (var i = 0; i < 5000; i++)
        {
            var degrees = (rng.NextFloat() * 2_000_000f) - 1_000_000f;
            var (sin, cos) = ToonSocketMath.SinCosDegrees(degrees);

            var wrapped = (double)degrees % 360.0;
            Assert.Equal(Math.Sin(wrapped * Math.PI / 180.0), sin, 1e-4);
            Assert.Equal(Math.Cos(wrapped * Math.PI / 180.0), cos, 1e-4);
            Assert.Equal(1f, (sin * sin) + (cos * cos), 1e-4f);
        }
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void SinCosDegrees_NonFiniteAnglesCountAsZeroDegrees(float degrees)
    {
        Assert.Equal((0f, 1f), ToonSocketMath.SinCosDegrees(degrees));
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1e-10f)] // -1e-10 + 360 arredonda para 360: não pode virar "360°" fora da tabela
    [InlineData(360f)]
    [InlineData(-360f)]
    [InlineData(720f)]
    public void SinCosDegrees_TinyAndFullTurnAnglesAreExactlyZeroDegrees(float degrees)
    {
        var (sin, cos) = ToonSocketMath.SinCosDegrees(degrees);

        Assert.True(Math.Abs(sin) <= 1e-8f);
        Assert.Equal(1f, cos, 1e-6f);
    }

    [Fact]
    public void SinCosDegrees_NegativeZeroIsExactlyZeroDegrees()
    {
        // xUnit trata -0f e 0f como dados duplicados; o zero negativo é exercitado aqui.
        SinCosDegrees_TinyAndFullTurnAnglesAreExactlyZeroDegrees(-0f);
    }

    [Fact]
    public void SinCosDegrees_HugeFiniteAnglesStayFinite()
    {
        foreach (var degrees in new[] { float.MaxValue, float.MinValue, 1e30f, -1e30f, 1e10f })
        {
            var (sin, cos) = ToonSocketMath.SinCosDegrees(degrees);

            Assert.True(float.IsFinite(sin) && float.IsFinite(cos));
            Assert.Equal(1f, (sin * sin) + (cos * cos), 1e-4f);
        }
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(180f, 180f)]
    [InlineData(-180f, 180f)]
    [InlineData(181f, -179f)]
    [InlineData(-181f, 179f)]
    [InlineData(360f, 0f)]
    [InlineData(-360f, 0f)]
    [InlineData(540f, 180f)]
    [InlineData(-540f, 180f)]
    [InlineData(720.5f, 0.5f)]
    [InlineData(359f, -1f)]
    [InlineData(-359f, 1f)]
    [InlineData(90f, 90f)]
    [InlineData(-90f, -90f)]
    [InlineData(float.NaN, 0f)]
    [InlineData(float.PositiveInfinity, 0f)]
    [InlineData(float.NegativeInfinity, 0f)]
    public void NormalizeDegrees_MapsToTheHalfOpenRangeMinus180To180(float degrees, float expected)
    {
        Assert.Equal(expected, ToonSocketMath.NormalizeDegrees(degrees));
    }

    [Fact]
    public void NormalizeDegrees_IsIdempotentAndAlwaysInRange()
    {
        var rng = new Lcg(1);
        for (var i = 0; i < 5000; i++)
        {
            var degrees = (rng.NextFloat() * 20_000f) - 10_000f;
            var once = ToonSocketMath.NormalizeDegrees(degrees);

            Assert.True(once > -180f && once <= 180f, $"{degrees} → {once}");
            Assert.Equal(once, ToonSocketMath.NormalizeDegrees(once));
        }

        foreach (var huge in new[] { float.MaxValue, float.MinValue, 1e30f })
        {
            var normalized = ToonSocketMath.NormalizeDegrees(huge);
            Assert.True(normalized > -180f && normalized <= 180f);
        }
    }

    // ───────────────────────────── Integração com o documento ─────────────────────────────

    [Fact]
    public void Sockets_OfTheSampleDocumentFollowTheDrawingThroughScaleRotationAndMirror()
    {
        var doc = ToonAtlasTestKit.ValidJob();
        Assert.True(doc.TryGetDrawing("prop_star_coin_01", out var coin));
        Assert.NotNull(coin);
        Assert.True(coin.TryGetSocket("glint", out var glint));
        Assert.NotNull(glint);

        var pivot = new Vector2(coin.PivotX, coin.PivotY);
        var socket = new Vector2(glint.X, glint.Y);
        var world = new Vector2(640f, 360f);

        // sem transformação: 640 + (40 - 32), 360 + (14 - 32)
        Assert.Equal(new Vector2(648f, 342f), Position(world, pivot, socket, One, 0f));

        // desenhado a 2x e espelhado em X: o brilho vai para o outro lado do pivô
        Assert.Equal(new Vector2(624f, 324f), Position(world, pivot, socket, new Vector2(-2f, 2f), 0f));

        // o ângulo do socket (15°) acompanha o espelho e a rotação do desenho: 180 - 15 + 30
        Assert.Equal(195f, ToonSocketMath.SocketRotation(glint.Rotation, new Vector2(-2f, 2f), 30f));
        Assert.Equal(45f, ToonSocketMath.SocketRotation(glint.Rotation, One, 30f));
    }

    // ───────────────────────────── Sem alocação ─────────────────────────────

    [Fact]
    public void SocketMath_HotPathsAllocateZeroBytes()
    {
        var pivotWorld = new Vector2(640f, 360f);
        var pivot = new Vector2(32f, 32f);
        var socket = new Vector2(20.5f, 14f);
        var sink = 0f;

        // aquecimento
        sink += Position(pivotWorld, pivot, socket, new Vector2(1.2f, 0.9f), 33f).X;
        sink += ToonSocketMath.SocketRotation(15f, new Vector2(-1f, 1f), 30f);
        sink += ToonSocketMath.SinCosDegrees(45f).Sin + ToonSocketMath.NormalizeDegrees(400f);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100_000; i++)
        {
            var degrees = (i % 720) - 360f;
            var scale = new Vector2(i % 2 == 0 ? 1.5f : -1.5f, 0.75f);
            var p = Position(pivotWorld, pivot, socket, scale, degrees);
            sink += p.X + p.Y;
            sink += ToonSocketMath.SocketRotation(15f, scale, degrees);
            sink += ToonSocketMath.NormalizeDegrees(degrees * 3f);
        }

        var after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0L, after - before);
        Assert.False(float.IsNaN(sink)); // o resultado é consumido: o laço não pode ser eliminado pelo compilador
    }
}

using System.Numerics;
using AlphaKids.ArtBake.Mesh;
using AlphaKids.ArtBake.Raster;
using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake.Tests;

/// <summary>Turntable cartum: tinta, franjas, pose idêntica entre escalas, laço perfeito, socket e determinismo (malhas sintéticas).</summary>
public class SpinRendererTests
{
    private static readonly float[] Scales = [1f, 1.5f, 2f, 3f];

    private static (ToonMeshData Mesh, SpinLayout Layout) Coin(int size = 40, int frames = 8)
    {
        var mesh = SpinBaker.Prepare(ArtBakeTestKit.SyntheticCoin());
        return (mesh, new SpinLayout(mesh, new SpinSettings(size, frames)));
    }

    // ───────────────────────────── Tinta e franjas ─────────────────────────────

    [Fact]
    public void RenderFrame_Coin_HasAThickInkOutlineAroundTheSilhouette()
    {
        var (mesh, layout) = Coin(64);
        var image = SpinRenderer.RenderFrame(mesh, layout, 0, 1f).Image;

        var ink = 0;
        var opaque = 0;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var p = image.GetPixel(x, y);
                if (p.A == 255)
                {
                    opaque++;
                    if (ArtBakeTestKit.IsColor(p, ToonLook.Ink, 2))
                        ink++;
                }

                // Todo pixel opaco encostado num vazio é tinta: o contorno externo é contínuo.
                if (p.A == 255 && HasTransparentNeighbor(image, x, y))
                    Assert.True(ArtBakeTestKit.IsColor(p, ToonLook.Ink, 2), $"Pixel ({x}, {y}) da borda não é tinta: {p}.");
            }
        }

        Assert.True(opaque > 800, $"A moeda deveria ocupar boa parte do quadro (opacos: {opaque}).");
        Assert.True(ink > opaque / 10, $"Tinta insuficiente: {ink} de {opaque} pixels.");
    }

    private static bool HasTransparentNeighbor(PngImage image, int x, int y) =>
        (x > 0 && image.GetPixel(x - 1, y).A == 0)
        || (x + 1 < image.Width && image.GetPixel(x + 1, y).A == 0)
        || (y > 0 && image.GetPixel(x, y - 1).A == 0)
        || (y + 1 < image.Height && image.GetPixel(x, y + 1).A == 0);

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(2f)]
    [InlineData(3f)]
    public void RenderFrame_PartiallyTransparentEdgePixels_KeepTheInkColor_NoDarkFringe(float scale)
    {
        var (mesh, layout) = Coin(40);
        for (var frame = 0; frame < 8; frame += 3)
        {
            var image = SpinRenderer.RenderFrame(mesh, layout, frame, scale).Image;
            var partial = 0;
            foreach (var (x, y) in Coordinates(image))
            {
                var p = image.GetPixel(x, y);
                if (p.A is > 0 and < 255)
                {
                    partial++;
                    Assert.True(ArtBakeTestKit.IsColor(p, ToonLook.Ink, 3), $"Franja em ({x}, {y}) do quadro {frame} a {scale}x: {p}.");
                }

                if (p.A == 0)
                    Assert.Equal(default, p); // alfa 0 sai como (0, 0, 0, 0): nada de cor "vazando" na borda
            }

            Assert.True(partial > 10, "A borda deveria ter pixels antisserrilhados.");
        }
    }

    private static IEnumerable<(int X, int Y)> Coordinates(PngImage image)
    {
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
                yield return (x, y);
        }
    }

    [Fact]
    public void RenderFrame_OutlineThickness_IsTheSameInLogicalPixelsInEveryScale()
    {
        var (mesh, layout) = Coin(64);
        var inkMiddle = (ToonLook.Ink.R + ToonLook.GoldBase.R) / 2;
        var thickness = new List<float>();
        foreach (var scale in Scales)
        {
            var image = SpinRenderer.RenderFrame(mesh, layout, 0, scale).Image;
            var row = image.Height / 2;
            var dark = 0;
            for (var x = 0; x < image.Width; x++)
            {
                var p = image.GetPixel(x, row);
                if (p.A == 0)
                    continue;

                // Do primeiro pixel visível, a faixa escura contígua é o contorno; o primeiro pixel claro encerra a medida.
                if (p.R >= inkMiddle)
                    break;

                dark++;
            }

            thickness.Add(dark / scale);
        }

        // Espessura lógica = InkWidth(64) = 3,84 px, a menos da quantização do pixel real (±1 px na grade de 1x).
        Assert.All(thickness, t => Assert.True(t is >= 2.6f and <= 5f, $"Espessuras lógicas: {string.Join(", ", thickness)}."));
        Assert.True(thickness.Max() - thickness.Min() <= 1.3f, $"Espessuras lógicas: {string.Join(", ", thickness)}.");
    }

    [Theory]
    [InlineData(10f, 2.5f)]
    [InlineData(64f, 3.84f)]
    [InlineData(200f, 6f)]
    public void ToonLook_InkWidth_FollowsTheToonShapesRule(float size, float expected)
    {
        Assert.Equal(expected, ToonLook.InkWidth(size), 3);
        Assert.Equal(0.6f, ToonLook.InnerInkRatio, 3);
    }

    [Fact]
    public void ToonLook_Palette_ComesFromTheTokensAndKeepsTheThreeToneOrder()
    {
        Assert.Equal(0x2B1608u, ToonPaletteTokens.Ink.Rgb);
        Assert.Equal(new Rgba8(0x2B, 0x16, 0x08, 255), ToonLook.Ink);
        Assert.Equal(new Rgba8(0xFC, 0xCC, 0x32, 255), ToonLook.GoldBase);

        static int Luma(Rgba8 c) => (299 * c.R) + (587 * c.G) + (114 * c.B);
        Assert.True(Luma(ToonLook.GoldLight) > Luma(ToonLook.GoldBase));
        Assert.True(Luma(ToonLook.GoldBase) > Luma(ToonLook.GoldShade));
        Assert.True(Luma(ToonLook.GoldShade) > Luma(ToonLook.Ink));

        // A sombra puxa para o quente/arroxeado: menos verde em relação ao vermelho do que o tom base.
        Assert.True(ToonLook.GoldShade.G / (float)ToonLook.GoldShade.R < ToonLook.GoldBase.G / (float)ToonLook.GoldBase.R);
        Assert.True(Math.Abs(ToonLook.LightDirection.Length() - 1f) < 1e-5f);
        Assert.True(ToonLook.LightDirection.X < 0f && ToonLook.LightDirection.Y > 0f, "A luz vem do alto à esquerda.");
    }

    [Fact]
    public void RenderFrame_CoinFace_ShowsTheStarEmblemWithItsOwnInkLine()
    {
        var (mesh, layout) = Coin(64);
        Assert.True(layout.HasFace);
        Assert.NotNull(layout.Emblem);

        var image = SpinRenderer.RenderFrame(mesh, layout, 0, 3f).Image;
        var center = image.Width / 2;
        var radius = (int)(image.Width * 0.30f);
        var ink = 0;
        var light = 0;
        for (var y = center - radius; y <= center + radius; y++)
        {
            for (var x = center - radius; x <= center + radius; x++)
            {
                var p = image.GetPixel(x, y);
                if (p.A != 255)
                    continue;

                ink += ArtBakeTestKit.IsColor(p, ToonLook.Ink, 2) ? 1 : 0;
                light += ArtBakeTestKit.IsColor(p, ToonLook.GoldLight, 2) ? 1 : 0;
            }
        }

        Assert.True(ink > 150, $"O contorno da estrela e a parede do vão deveriam aparecer no miolo (tinta: {ink}).");
        Assert.True(light > 300, $"A estrela deveria ter uma banda de luz (pixels de luz: {light}).");
    }

    [Fact]
    public void RenderFrame_MeshWithoutCoinProfile_StillRendersWithInkAndNoEmblem()
    {
        var cube = ArtBakeTestKit.SyntheticCube();
        var layout = new SpinLayout(cube, new SpinSettings(32, 4));

        var image = SpinRenderer.RenderFrame(cube, layout, 1, 1f).Image;

        Assert.False(layout.HasFace);
        Assert.Null(layout.Emblem);
        Assert.True(ArtBakeTestKit.CountOpaque(image) > 300);
        Assert.True(ArtBakeTestKit.TryAlphaBounds(image, out var minX, out var minY, out var maxX, out var maxY));
        Assert.InRange(((minX + maxX + 1) / 2f) - 16f, -1f, 1f);
        Assert.InRange(((minY + maxY + 1) / 2f) - 16f, -1f, 1f);
    }

    // ───────────────────────────── Pose idêntica entre escalas ─────────────────────────────

    [Fact]
    public void RenderFrame_PoseCenterAndSize_AreTheSameInEveryScale()
    {
        const int Size = 40;
        var (mesh, layout) = Coin(Size);
        var perScale = new List<(float Scale, float Factor, List<(float Cx, float Cy, float W, float H, float Mx, float My)> Frames)>();
        foreach (var scale in Scales)
        {
            var pixels = SpinRenderer.PixelSize(layout, scale);
            var factor = (float)pixels / Size;
            var frames = new List<(float, float, float, float, float, float)>();
            for (var frame = 0; frame < 8; frame++)
            {
                var image = SpinRenderer.RenderFrame(mesh, layout, frame, scale).Image;
                Assert.Equal(pixels, image.Width);
                Assert.Equal(pixels, image.Height);
                Assert.True(ArtBakeTestKit.TryAlphaBounds(image, out var minX, out var minY, out var maxX, out var maxY, 128));
                var (mx, my) = Centroid(image);
                frames.Add((((minX + maxX + 1) / 2f) / factor, ((minY + maxY + 1) / 2f) / factor, (maxX - minX + 1) / factor, (maxY - minY + 1) / factor, mx / factor, my / factor));
            }

            perScale.Add((scale, factor, frames));
        }

        var reference = perScale[0].Frames;
        foreach (var (scale, _, frames) in perScale)
        {
            // Cada borda da caixa quantiza em ±0,5 px reais: 1,0 px na grade de 1x mais 1/escala na grade da escala testada.
            var tolerance = 1.05f + (1f / scale);
            for (var frame = 0; frame < 8; frame++)
            {
                // Caixa alfa: a grade do 1× quantiza em ±0,5 px, a da escala maior em ±0,5/escala.
                Assert.True(Math.Abs(frames[frame].Cx - reference[frame].Cx) <= 0.6f + (0.5f / scale), $"Centro X do quadro {frame} a {scale}x.");
                Assert.True(Math.Abs(frames[frame].Cy - reference[frame].Cy) <= 0.6f + (0.5f / scale), $"Centro Y do quadro {frame} a {scale}x.");
                Assert.True(Math.Abs(frames[frame].W - reference[frame].W) <= tolerance, $"Largura do quadro {frame} a {scale}x: {frames[frame].W} contra {reference[frame].W}.");
                Assert.True(Math.Abs(frames[frame].H - reference[frame].H) <= tolerance, $"Altura do quadro {frame} a {scale}x: {frames[frame].H} contra {reference[frame].H}.");

                // Centroide da massa de alfa (sem quantização): praticamente igual em qualquer escala.
                Assert.True(Math.Abs(frames[frame].Mx - reference[frame].Mx) <= 0.2f, $"Centroide X do quadro {frame} a {scale}x.");
                Assert.True(Math.Abs(frames[frame].My - reference[frame].My) <= 0.2f, $"Centroide Y do quadro {frame} a {scale}x.");
            }
        }
    }

    [Fact]
    public void RenderFrame_UnionOfAllFrames_IsCenteredInTheDrawingInEveryScale()
    {
        const int Size = 40;
        var (mesh, layout) = Coin(Size);
        foreach (var scale in Scales)
        {
            int minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            var pixels = SpinRenderer.PixelSize(layout, scale);
            for (var frame = 0; frame < 8; frame++)
            {
                var image = SpinRenderer.RenderFrame(mesh, layout, frame, scale).Image;
                Assert.True(ArtBakeTestKit.TryAlphaBounds(image, out var a, out var b, out var c, out var d));
                minX = Math.Min(minX, a);
                minY = Math.Min(minY, b);
                maxX = Math.Max(maxX, c);
                maxY = Math.Max(maxY, d);
            }

            // Centro esperado = metade do desenho (o pivô é o centro): a caixa da união cabe e está centrada em ±0,5 px reais.
            Assert.InRange(((minX + maxX + 1) / 2f) - (pixels / 2f), -0.5f, 0.5f);
            Assert.InRange(((minY + maxY + 1) / 2f) - (pixels / 2f), -0.5f, 0.5f);
            Assert.True(minX >= 0 && minY >= 0 && maxX < pixels && maxY < pixels);
        }
    }

    [Fact]
    public void PixelSize_UsesScaledSizeRounding_AndTheCenterStaysAtHalfTheRealSize()
    {
        var (mesh, layout) = Coin(33);

        Assert.Equal(33, SpinRenderer.PixelSize(layout, 1f));
        Assert.Equal(50, SpinRenderer.PixelSize(layout, 1.5f)); // 49,5 → 50 (afastando do zero)
        Assert.Equal(66, SpinRenderer.PixelSize(layout, 2f));
        Assert.Equal(99, SpinRenderer.PixelSize(layout, 3f));

        var image = SpinRenderer.RenderFrame(mesh, layout, 0, 1.5f).Image;
        Assert.Equal(50, image.Width);
        Assert.True(ArtBakeTestKit.TryAlphaBounds(image, out var minX, out _, out var maxX, out _));
        Assert.InRange(((minX + maxX + 1) / 2f) - 25f, -1f, 1f);
    }

    private static (float X, float Y) Centroid(PngImage image)
    {
        double sx = 0, sy = 0, sa = 0;
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var a = image.GetPixel(x, y).A / 255.0;
                sx += (x + 0.5) * a;
                sy += (y + 0.5) * a;
                sa += a;
            }
        }

        return ((float)(sx / sa), (float)(sy / sa));
    }

    // ───────────────────────────── Laço perfeito ─────────────────────────────

    [Fact]
    public void RenderAngle_FullTurn_IsPixelIdenticalToFrameZero_AndNegativeAngleToTheLastFrame()
    {
        var (mesh, layout) = Coin();

        var first = SpinRenderer.RenderFrame(mesh, layout, 0, 1f).Image;
        var turn = SpinRenderer.RenderAngle(mesh, layout, 360f, 1f).Image;
        var last = SpinRenderer.RenderFrame(mesh, layout, 7, 1f).Image;
        var before = SpinRenderer.RenderAngle(mesh, layout, -45f, 1f).Image;

        Assert.True(first.PixelsEqual(turn));
        Assert.True(last.PixelsEqual(before));
        Assert.Equal(0f, SpinLayout.NormalizeAngle(360f));
        Assert.Equal(315f, SpinLayout.NormalizeAngle(-45f));
        Assert.Equal(45f, SpinLayout.NormalizeAngle(765f));
    }

    [Fact]
    public void RenderFrame_LoopSeam_IsNoBiggerJumpThanAnyOtherStep()
    {
        var (mesh, layout) = Coin(48);
        var frames = Enumerable.Range(0, 8).Select(f => SpinRenderer.RenderFrame(mesh, layout, f, 1f).Image).ToArray();

        var steps = new int[8];
        for (var k = 0; k < 8; k++)
            steps[k] = Difference(frames[k], frames[(k + 1) % 8]);

        var seam = steps[7]; // último → primeiro
        var others = steps.Take(7).ToArray();
        Assert.True(seam > 0, "Quadros consecutivos têm de ser diferentes (a moeda gira).");
        Assert.True(seam <= (others.Max() * 1.5) + 1, $"A emenda do laço ({seam}) é um salto maior que os outros passos (máx. {others.Max()}).");
        Assert.True(others.Min() > 0);
    }

    private static int Difference(PngImage a, PngImage b)
    {
        var count = 0;
        for (var i = 0; i < a.Pixels.Length; i += 4)
        {
            if (Math.Abs(a.Pixels[i + 3] - b.Pixels[i + 3]) > 40
                || (a.Pixels[i + 3] == 255 && b.Pixels[i + 3] == 255 && Math.Abs(a.Pixels[i] - b.Pixels[i]) > 40))
            {
                count++;
            }
        }

        return count;
    }

    [Fact]
    public void RenderFrame_CoinRotates_FrontFaceThenEdgeThenBack()
    {
        var (mesh, layout) = Coin(48);
        var widths = new List<int>();
        for (var frame = 0; frame < 8; frame++)
        {
            var image = SpinRenderer.RenderFrame(mesh, layout, frame, 1f).Image;
            Assert.True(ArtBakeTestKit.TryAlphaBounds(image, out var minX, out _, out var maxX, out _));
            widths.Add(maxX - minX + 1);
        }

        // De frente (0°) e de costas (180°) a moeda é larga; de perfil (90° e 270°) é estreita.
        Assert.True(widths[0] > widths[2] + 8);
        Assert.True(widths[4] > widths[6] + 8);
        Assert.InRange(Math.Abs(widths[0] - widths[4]), 0, 2);
        Assert.InRange(Math.Abs(widths[2] - widths[6]), 0, 2);
    }

    // ───────────────────────────── Socket e determinismo ─────────────────────────────

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void RenderFrame_GlintPoint_SitsOnTheUpperLeftOfTheFaceTowardTheCamera(int frame)
    {
        var (mesh, layout) = Coin(64);

        var point = SpinRenderer.RenderFrame(mesh, layout, frame, 1f).GlintLogical;

        Assert.InRange(point.X, 0f, 32f);
        Assert.InRange(point.Y, 0f, 32f);
        Assert.True(float.IsFinite(point.X) && float.IsFinite(point.Y));
    }

    [Fact]
    public void RenderFrame_GlintPoint_IsIndependentOfTheScale()
    {
        var (mesh, layout) = Coin(40);
        for (var frame = 0; frame < 8; frame++)
        {
            var reference = SpinRenderer.RenderFrame(mesh, layout, frame, 1f).GlintLogical;
            foreach (var scale in Scales.Skip(1))
                Assert.Equal(reference, SpinRenderer.RenderFrame(mesh, layout, frame, scale).GlintLogical);
        }
    }

    [Fact]
    public void RenderFrame_Glint_FollowsTheFaceAsTheCoinTurns()
    {
        var (mesh, layout) = Coin(64);
        var xs = Enumerable.Range(0, 8).Select(f => SpinRenderer.RenderFrame(mesh, layout, f, 1f).GlintLogical.X).ToArray();

        // De frente (0°) o ponto está bem à esquerda do centro; de perfil (90°) ele se aproxima do centro (a face some de lado).
        Assert.True(xs[0] < 32f - 4f);
        Assert.True(Math.Abs(xs[2] - 32f) < Math.Abs(xs[0] - 32f));
    }

    [Fact]
    public void RenderFrame_SameInputs_AreByteIdentical()
    {
        var (mesh, layout) = Coin(40);
        foreach (var scale in new[] { 1f, 2f })
        {
            var a = SpinRenderer.RenderFrame(mesh, layout, 3, scale);
            var b = SpinRenderer.RenderFrame(SpinBaker.Prepare(ArtBakeTestKit.SyntheticCoin()), new SpinLayout(mesh, new SpinSettings(40, 8)), 3, scale);
            Assert.True(a.Image.PixelsEqual(b.Image));
            Assert.Equal(a.GlintLogical, b.GlintLogical);
        }
    }

    [Fact]
    public void RenderFrame_InvalidArguments_Throw()
    {
        var (mesh, layout) = Coin();

        Assert.Throws<ArgumentOutOfRangeException>(() => SpinRenderer.RenderFrame(mesh, layout, 0, 0f));
        Assert.Throws<ArgumentOutOfRangeException>(() => SpinRenderer.RenderFrame(mesh, layout, 0, float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpinLayout(mesh, new SpinSettings(4, 8)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpinLayout(mesh, new SpinSettings(32, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpinLayout(mesh, new SpinSettings(32, 8, 12f, 9)));
    }

    // ───────────────────────────── Rotação de vista e malha ─────────────────────────────

    [Fact]
    public void ViewRotation_InverseUndoesTheRotation_AndYawTurnsAboutTheVerticalAxis()
    {
        var rotation = new ViewRotation(37f, 12f);
        var p = new Vector3(0.3f, -0.2f, 0.45f);

        var back = rotation.ApplyInverse(rotation.Apply(p));
        Assert.True(Vector3.Distance(p, back) < 1e-5f);

        var quarter = new ViewRotation(90f, 0f).Apply(Vector3.UnitX);
        Assert.True(Vector3.Distance(quarter, -Vector3.UnitZ) < 1e-5f);
        Assert.Equal(Vector3.UnitY, new ViewRotation(90f, 0f).Apply(Vector3.UnitY));
    }

    [Fact]
    public void ToonMeshData_SyntheticCoin_MeasuresTheFaceAndFlatteningWithoutReliefChangesNothing()
    {
        var coin = ArtBakeTestKit.SyntheticCoin();

        Assert.True(coin.TryMeasureFace(out var face));
        Assert.Equal(0.075f, face.FloorZ, 4);
        Assert.Equal(0.23f, face.RecessRadius, 4);
        Assert.Equal(0.15f, face.HalfDepth, 4);

        var flat = coin.FlattenCenterRelief(0.127f);
        Assert.Equal(coin.Positions, flat.Positions);
        Assert.False(ArtBakeTestKit.SyntheticCube().TryMeasureFace(out _));
    }

    [Fact]
    public void ToonMeshData_FlattenCenterRelief_PushesACentralBumpDownToTheFloor()
    {
        var coin = ArtBakeTestKit.SyntheticCoin();
        var positions = (Vector3[])coin.Positions.Clone();
        var normals = (Vector3[])coin.Normals.Clone();

        // Eleva o vértice central da frente (piso em z = 0,075) para 0,128 e entorta a normal, como a barrinha da malha real.
        var index = Array.FindIndex(positions, static p => MathF.Abs(p.X) < 1e-6f && MathF.Abs(p.Y - 0.375f) < 1e-6f && p.Z > 0f);
        Assert.True(index >= 0);
        positions[index] = new Vector3(0f, 0.375f, 0.128f);
        normals[index] = Vector3.Normalize(new Vector3(0.5f, 0.2f, 0.8f));
        var bumped = new ToonMeshData("bumped", positions, normals, coin.Indices);

        var flat = bumped.FlattenCenterRelief(0.127f);

        Assert.Equal(0.075f, flat.Positions[index].Z, 4);
        Assert.Equal(Vector3.UnitZ, flat.Normals[index]);
        Assert.Equal(0.128f, bumped.Positions[index].Z, 4); // a malha original não é alterada
    }

    [Fact]
    public void ToonMeshData_Constructor_RejectsBrokenMeshes()
    {
        var one = new[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitY };
        Assert.Throws<ArgumentException>(() => new ToonMeshData("x", one, one, [0, 1]));
        Assert.Throws<ArgumentException>(() => new ToonMeshData("x", one, one, [0, 1, 7]));
        Assert.Throws<ArgumentException>(() => new ToonMeshData("x", one, [Vector3.UnitZ], [0, 1, 2]));
        Assert.Throws<ArgumentException>(() => new ToonMeshData("x", [], [], [0, 1, 2]));
        Assert.Equal(1, new ToonMeshData("x", one, one, [0, 1, 2]).TriangleCount);
    }
}

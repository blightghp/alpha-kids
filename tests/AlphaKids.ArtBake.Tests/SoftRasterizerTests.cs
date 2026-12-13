using System.Numerics;
using AlphaKids.ArtBake.Raster;

namespace AlphaKids.ArtBake.Tests;

/// <summary>Rasterizador em software: cobertura, regra de arestas, z-buffer, recorte de costas e interpolação.</summary>
public class SoftRasterizerTests
{
    private static ScreenVertex V(float x, float y, float z = 0f, Vector3 attribute = default) => new(x, y, z, attribute);

    [Fact]
    public void DrawTriangle_RightTriangle_CoversExactlyThePixelsWhoseCentersAreInside()
    {
        var target = new RasterTarget(4, 4);

        // Anti-horário na tela (Y para baixo): (0,0) → (0,4) → (4,0). Centros com x+y ≤ 2 estão dentro; x+y = 3 cai na hipotenusa.
        var written = SoftRasterizer.DrawTriangle(target, V(0, 0), V(0, 4), V(4, 0), CullMode.Back);

        Assert.Equal(6, written);
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 4; x++)
                Assert.Equal(x + y <= 2, target.IsCovered(x, y));
        }

        Assert.Equal(6, target.CoveredCount());
    }

    [Fact]
    public void DrawTriangle_TwoTrianglesSharingAnEdge_CoverEveryPixelExactlyOnce()
    {
        var target = new RasterTarget(4, 4);

        // Um quadrado 4×4 cortado pela diagonal: os centros em cima da diagonal pertencem a um só triângulo (topo-esquerda).
        var first = SoftRasterizer.DrawTriangle(target, V(0, 0), V(0, 4), V(4, 4), CullMode.None);
        var second = SoftRasterizer.DrawTriangle(target, V(0, 0), V(4, 4), V(4, 0), CullMode.None);

        Assert.Equal(16, first + second);
        Assert.Equal(16, target.CoveredCount());
    }

    [Fact]
    public void DrawTriangle_SubPixelTriangleNotCoveringAnyCenter_WritesNothing()
    {
        var target = new RasterTarget(4, 4);

        var written = SoftRasterizer.DrawTriangle(target, V(1.6f, 1.6f), V(1.6f, 1.9f), V(1.9f, 1.6f), CullMode.None);

        Assert.Equal(0, written);
        Assert.Equal(0, target.CoveredCount());
    }

    [Fact]
    public void DrawTriangle_BackFacing_IsCulledOnlyWhenRequested()
    {
        var clockwise = new[] { V(0, 0), V(4, 0), V(0, 4) };

        var culled = new RasterTarget(4, 4);
        Assert.Equal(0, SoftRasterizer.DrawTriangle(culled, clockwise[0], clockwise[1], clockwise[2], CullMode.Back));
        Assert.Equal(0, culled.CoveredCount());

        var both = new RasterTarget(4, 4);
        Assert.Equal(6, SoftRasterizer.DrawTriangle(both, clockwise[0], clockwise[1], clockwise[2], CullMode.None));
    }

    [Fact]
    public void DrawTriangle_DegenerateOrNonFinite_WritesNothing()
    {
        var target = new RasterTarget(4, 4);

        Assert.Equal(0, SoftRasterizer.DrawTriangle(target, V(0, 0), V(2, 2), V(4, 4), CullMode.None));
        Assert.Equal(0, SoftRasterizer.DrawTriangle(target, V(1, 1), V(1, 1), V(1, 1), CullMode.None));
        Assert.Equal(0, SoftRasterizer.DrawTriangle(target, V(0, 0), V(float.NaN, 4), V(4, 0), CullMode.None));
        Assert.Equal(0, target.CoveredCount());
    }

    [Fact]
    public void DrawTriangle_PartiallyOutsideTheTarget_IsClippedWithoutError()
    {
        var target = new RasterTarget(4, 4);

        var written = SoftRasterizer.DrawTriangle(target, V(-10, -10), V(-10, 20), V(20, -10), CullMode.Back);

        Assert.Equal(16, written); // a hipotenusa (x + y = 10) deixa o alvo 4x4 inteiro dentro do triângulo
        Assert.Equal(written, target.CoveredCount());
        Assert.Equal(0, SoftRasterizer.DrawTriangle(target, V(100, 100), V(100, 110), V(110, 100), CullMode.None));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DrawTriangle_ZBuffer_NearerTriangleWinsInAnyDrawOrder(bool nearFirst)
    {
        var target = new RasterTarget(4, 4);
        var far = (V(0, 0, 0f, Vector3.UnitX), V(0, 4, 0f, Vector3.UnitX), V(4, 0, 0f, Vector3.UnitX));
        var near = (V(0, 0, 1f, Vector3.UnitY), V(0, 4, 1f, Vector3.UnitY), V(4, 0, 1f, Vector3.UnitY));

        if (nearFirst)
        {
            SoftRasterizer.DrawTriangle(target, near.Item1, near.Item2, near.Item3, CullMode.Back);
            SoftRasterizer.DrawTriangle(target, far.Item1, far.Item2, far.Item3, CullMode.Back);
        }
        else
        {
            SoftRasterizer.DrawTriangle(target, far.Item1, far.Item2, far.Item3, CullMode.Back);
            SoftRasterizer.DrawTriangle(target, near.Item1, near.Item2, near.Item3, CullMode.Back);
        }

        Assert.Equal(Vector3.UnitY, target.Attribute[0]);
        Assert.Equal(1f, target.Depth[0], 4);
        Assert.Equal(6, target.CoveredCount());
    }

    [Fact]
    public void DrawTriangle_EqualDepth_KeepsTheFirstTriangleDrawn()
    {
        var target = new RasterTarget(4, 4);
        SoftRasterizer.DrawTriangle(target, V(0, 0, 0.5f, Vector3.UnitX), V(0, 4, 0.5f, Vector3.UnitX), V(4, 0, 0.5f, Vector3.UnitX), CullMode.Back, faceId: 7);
        var second = SoftRasterizer.DrawTriangle(target, V(0, 0, 0.5f, Vector3.UnitY), V(0, 4, 0.5f, Vector3.UnitY), V(4, 0, 0.5f, Vector3.UnitY), CullMode.Back, faceId: 9);

        Assert.Equal(0, second);
        Assert.Equal(Vector3.UnitX, target.Attribute[0]);
        Assert.Equal(7, target.Face[0]);
    }

    [Fact]
    public void DrawTriangle_WritesTheFaceIdOnlyWhereItWins()
    {
        var target = new RasterTarget(4, 4);
        SoftRasterizer.DrawTriangle(target, V(0, 0, 0f), V(0, 4, 0f), V(4, 0, 0f), CullMode.Back, faceId: 3);

        Assert.Equal(3, target.Face[0]);
        Assert.Equal(-1, target.Face[(3 * 4) + 3]);
    }

    [Fact]
    public void DrawTriangle_AttributeAndDepth_InterpolateLinearlyAcrossTheTriangle()
    {
        var target = new RasterTarget(8, 8);
        SoftRasterizer.DrawTriangle(
            target,
            V(0, 0, 0f, new Vector3(1, 0, 0)),
            V(0, 8, 8f, new Vector3(0, 1, 0)),
            V(8, 0, 8f, new Vector3(0, 0, 1)),
            CullMode.Back);

        // Pixel (2, 1): centro (2,5; 1,5) → λb = 1,5/8, λc = 2,5/8, λa = 1 − 4/8.
        var index = (1 * 8) + 2;
        var expectedB = 1.5f / 8f;
        var expectedC = 2.5f / 8f;
        var expectedA = 1f - expectedB - expectedC;
        Assert.Equal(expectedA, target.Attribute[index].X, 4);
        Assert.Equal(expectedB, target.Attribute[index].Y, 4);
        Assert.Equal(expectedC, target.Attribute[index].Z, 4);
        Assert.Equal(8f * (expectedB + expectedC), target.Depth[index], 3);
    }

    [Fact]
    public void RasterTarget_ClearAndConstruction_StartEmpty()
    {
        var target = new RasterTarget(3, 2);
        Assert.Equal(0, target.CoveredCount());

        SoftRasterizer.DrawTriangle(target, V(0, 0), V(0, 4), V(4, 0), CullMode.Back);
        Assert.True(target.CoveredCount() > 0);

        target.Clear();
        Assert.Equal(0, target.CoveredCount());
        Assert.All(target.Face, static f => Assert.Equal(-1, f));
        Assert.Throws<ArgumentOutOfRangeException>(static () => new RasterTarget(0, 4));
        Assert.Throws<ArgumentOutOfRangeException>(static () => new RasterTarget(4, 0));
    }

    [Fact]
    public void DrawTriangle_SameInputTwice_IsDeterministic()
    {
        var a = new RasterTarget(16, 16);
        var b = new RasterTarget(16, 16);
        foreach (var target in new[] { a, b })
        {
            SoftRasterizer.DrawTriangle(target, V(1.3f, 0.2f, 0.1f, Vector3.UnitX), V(14.8f, 3.1f, 0.4f, Vector3.UnitY), V(6.2f, 15.1f, 0.9f, Vector3.UnitZ), CullMode.None, 1);
        }

        Assert.Equal(a.Depth, b.Depth);
        Assert.Equal(a.Attribute, b.Attribute);
        Assert.Equal(a.Face, b.Face);
    }
}

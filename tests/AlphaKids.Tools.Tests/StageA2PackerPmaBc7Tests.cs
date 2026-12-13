using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.Tools.Tests;

/// <summary>
/// Micro-Fase A.2 (T-GDD §2.2): prova de ausência de dark fringing em contornos #2B1608 rotacionados
/// com Voronoi color-bleed de 4 px + Lanczos-3 PMA, suporte à escala 0,5× (LOW) e compressão GPU BC7
/// Modo 6 em contêiner DDS DX10 (4:1 VRAM) com validação profunda.
/// </summary>
public sealed class StageA2PackerPmaBc7Tests
{
    private static readonly Rgba8 WarmInk = new(0x2B, 0x16, 0x08, 0xFF);   // #2B1608 (traço cartum canônico)
    private static readonly Rgba8 ZoneACream = new(0xFB, 0xF5, 0xE6, 0xFF); // #FBF5E6 (fundo creme suave)

    [Fact]
    public void VoronoiBleed4PxAndLanczosPma_EliminateDarkFringingOnRotatedWarmInkStroke()
    {
        // Desenha um traço diagonal (rotacionado a 45°) na cor de tinta sépia quente #2B1608 sobre fundo transparente (0,0,0,0).
        const int size = 64;
        var source = PngImage.CreateTransparent(size, size);
        for (var y = 8; y < size - 8; y++)
        {
            for (var x = 8; x < size - 8; x++)
            {
                if (Math.Abs(x - y) <= 3)
                    source.SetPixel(x, y, WarmInk);
            }
        }

        // Sem color-bleed, amostragem bilinear na borda do traço puxaria RGB=(0,0,0) dos vizinhos transparentes (halo escuro!).
        Assert.Equal(4, AtlasJobPacker.BleedRadius);
        var bled = ImageOps.BleedTransparent(source, AtlasJobPacker.BleedRadius);
        var extruded = ImageOps.ExtrudeEdges(bled, AtlasJobPacker.ExtrusionPixels);

        // Todos os pixels transparentes a até 4 px do traço rotacionado devem carregar exatamente a cor da tinta #2B1608 (A continua 0).
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var px = bled.GetPixel(x, y);
                if (px.A != 0)
                    continue;

                // Amostragem bilinear no ponto médio entre qualquer pixel opaco e seus vizinhos imediatos nunca escurece.
                if (HasOpaqueNeighbor(source, x, y, radius: 4))
                {
                    Assert.Equal(WarmInk.R, px.R);
                    Assert.Equal(WarmInk.G, px.G);
                    Assert.Equal(WarmInk.B, px.B);
                    Assert.Equal(0, px.A);
                }
            }
        }

        // Simula amostragem bilinear subpixel (0.25, 0.5, 0.75) ao longo de toda a borda da tinta: nenhum canal escurece abaixo da tinta!
        float[] subOffsets = [0.25f, 0.5f, 0.75f];
        for (var y = 1; y < extruded.Height - 2; y++)
        {
            for (var x = 1; x < extruded.Width - 2; x++)
            {
                var p00 = extruded.GetPixel(x, y);
                var p10 = extruded.GetPixel(x + 1, y);
                var p01 = extruded.GetPixel(x, y + 1);
                var p11 = extruded.GetPixel(x + 1, y + 1);

                // Apenas células na fronteira da silhueta (pelo menos 1 opaco e 1 transparente)
                var hasOpaque = p00.A > 0 || p10.A > 0 || p01.A > 0 || p11.A > 0;
                var hasTransp = p00.A == 0 || p10.A == 0 || p01.A == 0 || p11.A == 0;
                if (!hasOpaque || !hasTransp)
                    continue;

                foreach (var fx in subOffsets)
                {
                    foreach (var fy in subOffsets)
                    {
                        var r = Bilinear(p00.R, p10.R, p01.R, p11.R, fx, fy);
                        var g = Bilinear(p00.G, p10.G, p01.G, p11.G, fx, fy);
                        var b = Bilinear(p00.B, p10.B, p01.B, p11.B, fx, fy);

                        // Zero escurecimento (dark fringing): cor interpolada preserva exatamente o matiz quente #2B1608!
                        Assert.InRange(r, WarmInk.R - 0.5f, WarmInk.R + 0.5f);
                        Assert.InRange(g, WarmInk.G - 0.5f, WarmInk.G + 0.5f);
                        Assert.InRange(b, WarmInk.B - 0.5f, WarmInk.B + 0.5f);
                    }
                }
            }
        }

        // Redução Lanczos-3 em alfa pré-multiplicado (1× -> 0.5×) também não introduz pixels mais escuros que a tinta quente.
        var half = ImageOps.Resize(source, size / 2, size / 2, ResizeFilter.Lanczos3);
        for (var y = 0; y < half.Height; y++)
        {
            for (var x = 0; x < half.Width; x++)
            {
                var px = half.GetPixel(x, y);
                if (px.A >= 16)
                {
                    Assert.InRange(px.R, WarmInk.R - 2, WarmInk.R + 2);
                    Assert.InRange(px.G, WarmInk.G - 2, WarmInk.G + 2);
                    Assert.InRange(px.B, WarmInk.B - 2, WarmInk.B + 2);
                }
            }
        }
    }

    [Fact]
    public void Bc7Codec_RoundTripsCartoonStrokeAndCreamWithExact4To1RatioAndHighPsnr()
    {
        const int w = 32;
        const int h = 24;
        var image = PngImage.CreateTransparent(w, h);

        // Metade esquerda: cartão creme com traço sépia #2B1608; metade direita: gradiente alfa suave sobre ouro.
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                if (x < 16)
                {
                    var isBorder = x is 0 or 1 or 14 or 15 || y is 0 or 1 || y == h - 1 || Math.Abs(x - y) <= 1;
                    image.SetPixel(x, y, isBorder ? WarmInk : ZoneACream);
                }
                else
                {
                    var alpha = (byte)(x >= 28 ? 0 : Math.Clamp((28 - x) * 22, 0, 255));
                    image.SetPixel(x, y, new Rgba8(0xE8, 0xB8, 0x4B, alpha));
                }
            }
        }

        var dds1 = Bc7Codec.EncodeDds(image, srgb: true);
        var dds2 = Bc7Codec.EncodeDds(image, srgb: true);

        // Determinístico byte a byte
        Assert.Equal(dds1, dds2);

        // Cabeçalho 148 bytes + compressão exata 4:1 sobre RGBA8 (32*24*4 = 3072 -> 32*24*1 = 768 bytes de payload)
        var header = Bc7Codec.ReadDdsHeader(dds1);
        Assert.Equal(w, header.Width);
        Assert.Equal(h, header.Height);
        Assert.Equal(Bc7Codec.DxgiFormatBc7UnormSrgb, header.DxgiFormat);
        Assert.Equal((w * h * 4) / 4, header.PayloadBytes);
        Assert.Equal(Bc7Codec.DdsHeaderBytes + header.PayloadBytes, dds1.Length);
        Assert.Equal(header.PayloadBytes, ToonAtlasScalePolicy.PageBytes(w, h, compressedBc7: true));

        // Round-trip via decodificador BC7 Modo 6: alta fidelidade (PSNR >= 40 dB) e alfa preservado nos extremos.
        var decoded = Bc7Codec.DecodeDds(dds1);
        Assert.Equal(w, decoded.Width);
        Assert.Equal(h, decoded.Height);

        double mseSum = 0;
        for (var i = 0; i < image.Pixels.Length; i++)
        {
            var diff = image.Pixels[i] - decoded.Pixels[i];
            mseSum += diff * diff;
        }

        var mse = mseSum / image.Pixels.Length;
        var psnr = mse <= 1e-9 ? 99.0 : 10.0 * Math.Log10((255.0 * 255.0) / mse);
        Assert.True(psnr >= 40.0, $"PSNR BC7 abaixo de 40 dB: {psnr:F2} dB (MSE={mse:F3}).");

        // Pixels totalmente transparentes (x >= 28) permanecem com alfa 0; opacos no cartão creme permanecem 255.
        Assert.Equal(0, decoded.GetPixel(30, 12).A);
        Assert.Equal(255, decoded.GetPixel(4, 12).A);
    }

    [Fact]
    public void PackCli_SupportsDeriveHalfScaleAndOptionalBc7SidecarsWithDeepValidation()
    {
        using var ws = new TempWorkspace();
        PackTestKit.Spec[] specs =
        [
            new("star_00", 32, 32),
            new("star_01", 32, 32),
        ];

        // Exporta apenas 1x e 2x (sem pasta 0.5x/); --derive-half deve gerar 0.5x via Lanczos-3 PMA e --bc7 gera sidecars DDS.
        PackTestKit.WriteJob(ws, PackTestKit.BuildJob(specs, "low_bc7_ctx"));
        PackTestKit.WriteExports(ws, specs, 1f, 2f);

        var cli = PackTestKit.RunPack(ws, "--derive-half", "--bc7");
        Assert.Equal(AtlasPackerCli.ExitOk, cli.ExitCode);

        var atlasPath = Path.Combine(ws.Out, "low_bc7_ctx.atlas.json");
        var validate = AtlasFileValidator.Validate(atlasPath, deep: true);
        Assert.True(validate.IsValid, string.Join(" | ", validate.Problems));

        var atlas = validate.Atlas!;
        Assert.Equal([0.5f, 1f, 2f], atlas.Variants.Select(v => v.Scale).ToArray());

        // Escala 0.5x escolhida automaticamente quando o cap do perfil LOW é 0.5x!
        Assert.Equal(0.5f, ToonAtlasScalePolicy.WantedScale([0.5f, 1f, 2f], renderScale: 1.0f, profileAtlasScale: 0.5f));
        Assert.Equal(1.0f, ToonAtlasScalePolicy.WantedScale([0.5f, 1f, 2f], renderScale: 1.0f, profileAtlasScale: 1.0f));

        // Cada página tem sidecar .bc7.dds válido com exatamente 1/4 dos bytes RGBA8.
        foreach (var variant in atlas.Variants)
        {
            Assert.Equal(variant.TotalBytes(preferBc7: false) / 4L, variant.TotalBytes(preferBc7: true));
            foreach (var page in variant.Pages)
            {
                Assert.NotNull(page.Bc7File);
                Assert.True(ToonAtlasNaming.IsPlainBc7FileName(page.Bc7File));
                var sidecarPath = Path.Combine(ws.Out, page.Bc7File!);
                Assert.True(File.Exists(sidecarPath));
                var ddsHeader = Bc7Codec.ReadDdsHeader(File.ReadAllBytes(sidecarPath));
                Assert.Equal(page.Width, ddsHeader.Width);
                Assert.Equal(page.Height, ddsHeader.Height);
            }
        }

        // Corromper um sidecar .bc7.dds é detectado imediatamente pelo validador!
        var firstSidecar = Path.Combine(ws.Out, atlas.Variants[0].Pages[0].Bc7File!);
        File.WriteAllBytes(firstSidecar, [1, 2, 3, 4]);
        var broken = AtlasFileValidator.Validate(atlasPath, deep: false);
        Assert.False(broken.IsValid);
        Assert.Contains(broken.Problems, p => p.Contains("sidecar BC7", StringComparison.OrdinalIgnoreCase));
    }

    private static bool HasOpaqueNeighbor(PngImage image, int cx, int cy, int radius)
    {
        var y0 = Math.Max(0, cy - radius);
        var y1 = Math.Min(image.Height - 1, cy + radius);
        var x0 = Math.Max(0, cx - radius);
        var x1 = Math.Min(image.Width - 1, cx + radius);

        for (var y = y0; y <= y1; y++)
        {
            for (var x = x0; x <= x1; x++)
            {
                if (image.GetPixel(x, y).A > 0)
                    return true;
            }
        }

        return false;
    }

    private static float Bilinear(byte c00, byte c10, byte c01, byte c11, float fx, float fy)
    {
        var top = c00 + ((c10 - c00) * fx);
        var bottom = c01 + ((c11 - c01) * fx);
        return top + ((bottom - top) * fy);
    }
}

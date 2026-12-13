using System.Numerics;
using AlphaKids.ArtBake.Mesh;
using AlphaKids.AtlasPacker;
using AlphaKids.Domain.Toon;

namespace AlphaKids.ArtBake.Raster;

/// <summary>Um quadro renderizado do turntable: a imagem (RGBA8, alfa direto) e o ponto do brilho (socket <c>glint</c>) em px lógicos.</summary>
internal sealed record SpinFrame(PngImage Image, Vector2 GlintLogical);

/// <summary>
/// Renderizador em software do turntable cartum: G-buffer (profundidade, normal e triângulo) com recorte de faces de costas, três
/// bandas chapadas por N·L (base, sombra, luz), emblema de estrela no piso da moeda, brilho elíptico projetado na borda da face
/// voltada para a câmera, contorno de tinta externo (anel de distância exata em volta da silhueta) e linhas internas mais finas
/// nas descontinuidades de profundidade e nas dobras (ângulo entre as normais <i>planas</i> dos triângulos). Cada escala é
/// renderizada <b>nativamente</b> com superamostragem e reduzida em espaço pré-multiplicado (<see cref="ImageOps.Resize"/> com
/// filtro caixa), sem franjas escuras.
/// </summary>
internal static class SpinRenderer
{
    /// <summary>Salto de profundidade (unidades do mundo) que vira linha interna.</summary>
    public const float DepthEdgeThreshold = 0.03f;

    /// <summary>Cosseno máximo entre as normais planas de dois triângulos vizinhos para haver uma dobra (linha interna).</summary>
    public const float CreaseCosine = 0.62f;

    /// <summary>Quanto a face precisa estar voltada para a câmera (componente Z da normal) para receber emblema e brilho.</summary>
    public const float FacingThreshold = 0.14f;

    /// <summary>Tolerância de profundidade (mundo) para considerar um pixel sobre o plano de uma face.</summary>
    public const float PlaneDepthTolerance = 0.012f;

    /// <summary>Quanto a normal plana do triângulo precisa concordar com a normal da face para ser "plano da face".</summary>
    public const float PlanarDot = 0.99f;

    /// <summary>Espessura do contorno da estrela como fração do contorno externo.</summary>
    public const float EmblemInkRatio = 0.5f;

    /// <summary>Distância mínima de uma linha interna à silhueta, em raios de linha interna (mais perto que isso a linha é omitida).</summary>
    public const float InnerLineBorderGap = 2.6f;

    /// <summary>Deslocamento (mundo) da sombra que a borda projeta no piso, para baixo e para a direita (luz do alto à esquerda).</summary>
    public const float RimShadowOffset = 0.045f;

    private enum SurfaceKind : byte
    {
        Smooth = 0,
        RimTop = 1,
        Floor = 2,
    }

    /// <summary>Lado do desenho, em pixels reais, de uma escala (<see cref="ToonAtlasScalePolicy.ScaledSize"/>).</summary>
    public static int PixelSize(SpinLayout layout, float scale)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return ToonAtlasScalePolicy.ScaledSize(layout.Size, scale);
    }

    /// <summary>Renderiza o quadro <paramref name="frame"/> na escala <paramref name="scale"/>.</summary>
    public static SpinFrame RenderFrame(ToonMeshData mesh, SpinLayout layout, int frame, float scale) =>
        RenderAngle(mesh, layout, layout.AngleOf(frame), scale);

    /// <summary>Renderiza o turntable num ângulo qualquer (graus) na escala <paramref name="scale"/>.</summary>
    public static SpinFrame RenderAngle(ToonMeshData mesh, SpinLayout layout, float angleDegrees, float scale)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(layout);
        if (!float.IsFinite(scale) || scale <= 0f)
            throw new ArgumentOutOfRangeException(nameof(scale), "A escala deve ser um número finito maior que zero.");

        var pixels = PixelSize(layout, scale);
        var factor = (float)pixels / layout.Size; // fator real (ScaledSize arredonda): o centro cai exatamente em pixels/2
        var ss = layout.Supersample;
        var width = pixels * ss;
        var unit = factor * ss; // px de superamostragem por px lógico
        var rotation = layout.RotationAt(angleDegrees);

        // 1) G-buffer: vértices em vista, normais planas por triângulo e rasterização com recorte de costas.
        var target = new RasterTarget(width, width);
        var vertices = new ScreenVertex[mesh.Positions.Length];
        for (var i = 0; i < vertices.Length; i++)
        {
            var view = rotation.Apply(mesh.Positions[i] - layout.MeshCenter);
            var logical = layout.ToLogical(view);
            var normal = rotation.Apply(mesh.Normals[i]);
            vertices[i] = new ScreenVertex(logical.X * unit, logical.Y * unit, view.Z, normal);
        }

        var indices = mesh.Indices;
        var triangles = indices.Length / 3;
        var flatNormals = new Vector3[triangles];
        var kinds = new SurfaceKind[triangles];
        for (var t = 0; t < triangles; t++)
        {
            var i0 = indices[t * 3];
            var i1 = indices[(t * 3) + 1];
            var i2 = indices[(t * 3) + 2];
            flatNormals[t] = FlatNormal(mesh, layout, rotation, i0, i1, i2, out kinds[t]);
            SoftRasterizer.DrawTriangle(target, in vertices[i0], in vertices[i1], in vertices[i2], CullMode.Back, t);
        }

        // 2) Bandas chapadas: o plano da borda e o piso usam a normal plana (uniformes); o resto usa a normal suave.
        var image = PngImage.CreateTransparent(width, width);
        var pixelBytes = image.Pixels;
        var covered = new bool[target.Depth.Length];
        for (var i = 0; i < covered.Length; i++)
        {
            if (!(target.Depth[i] > float.NegativeInfinity))
                continue;

            covered[i] = true;
            var face = target.Face[i];
            var kind = face >= 0 ? kinds[face] : SurfaceKind.Smooth;
            var n = kind == SurfaceKind.Smooth ? SafeNormalize(target.Attribute[i]) : flatNormals[face];
            var ndl = Vector3.Dot(n, ToonLook.LightDirection);
            var band = ndl >= ToonLook.LightBandThreshold ? Band.Light : ndl <= ToonLook.ShadeBandThreshold ? Band.Shade : Band.Base;
            if (kind == SurfaceKind.RimTop && band != Band.Light)
                band = band == Band.Shade ? Band.Base : Band.Light; // a borda é um degrau mais clara que o piso
            Put(pixelBytes, i, BandColor(band));
        }

        // 3) Emblema de estrela e sombra da borda no piso de cada face voltada para a câmera.
        if (layout.HasFace)
            PaintFloor(layout, rotation, target, flatNormals, pixelBytes, unit);

        // 4) Brilho na borda da face voltada para a câmera (e o ponto do socket).
        var glint = PaintHighlight(layout, rotation, target, flatNormals, pixelBytes, unit);

        // 5) Contorno externo (anel fora da silhueta) e linhas internas (descontinuidades).
        DrawInk(layout, target, covered, flatNormals, pixelBytes, unit);

        // 6) Redução em espaço pré-multiplicado.
        var final = ImageOps.Resize(image, pixels, pixels, ResizeFilter.Box);
        return new SpinFrame(final, glint);
    }

    private enum Band
    {
        Shade = 0,
        Base = 1,
        Light = 2,
    }

    private static Rgba8 BandColor(Band band) => band switch
    {
        Band.Light => ToonLook.GoldLight,
        Band.Shade => ToonLook.GoldShade,
        _ => ToonLook.GoldBase,
    };

    /// <summary>
    /// Normal plana (em vista) do triângulo, orientada como as normais dos vértices, e a classificação do triângulo: plano da borda
    /// (paralelo às faces, na altura da borda), piso (paralelo às faces, na altura do piso rebaixado) ou superfície suave.
    /// </summary>
    private static Vector3 FlatNormal(ToonMeshData mesh, SpinLayout layout, ViewRotation rotation, int i0, int i1, int i2, out SurfaceKind kind)
    {
        var p0 = mesh.Positions[i0] - layout.MeshCenter;
        var p1 = mesh.Positions[i1] - layout.MeshCenter;
        var p2 = mesh.Positions[i2] - layout.MeshCenter;
        var model = Vector3.Cross(p1 - p0, p2 - p0);
        var smooth = mesh.Normals[i0] + mesh.Normals[i1] + mesh.Normals[i2];
        if (Vector3.Dot(model, smooth) < 0f)
            model = -model;

        model = SafeNormalize(model);
        kind = SurfaceKind.Smooth;
        if (layout.HasFace && MathF.Abs(model.Z) >= PlanarDot)
        {
            var meanZ = MathF.Abs((p0.Z + p1.Z + p2.Z) / 3f);
            var mid = 0.5f * (layout.Face.FloorZ + layout.Face.HalfDepth);
            kind = meanZ > mid ? SurfaceKind.RimTop : SurfaceKind.Floor;
        }

        return SafeNormalize(rotation.Apply(model));
    }

    // ───────────────────────────── Piso: sombra da borda + emblema ─────────────────────────────

    private static void PaintFloor(
        SpinLayout layout,
        ViewRotation rotation,
        RasterTarget target,
        Vector3[] flatNormals,
        byte[] pixelBytes,
        float unit)
    {
        var emblem = layout.Emblem!;
        var face = layout.Face;
        var inkWorld = layout.OuterInk * EmblemInkRatio / layout.PixelsPerUnit;

        for (var side = 0; side < 2; side++)
        {
            var sign = side == 0 ? 1f : -1f;
            var viewNormal = rotation.Apply(new Vector3(0f, 0f, sign));
            if (viewNormal.Z < FacingThreshold)
                continue;

            var center = rotation.Apply(new Vector3(0f, 0f, sign * face.FloorZ));
            var screenCenter = layout.ToLogical(center) * unit;
            var reach = (face.RecessRadius * 1.25f * layout.PixelsPerUnit * unit) + 2f;
            var minX = Math.Max(0, (int)MathF.Floor(screenCenter.X - reach));
            var maxX = Math.Min(target.Width - 1, (int)MathF.Ceiling(screenCenter.X + reach));
            var minY = Math.Max(0, (int)MathF.Floor(screenCenter.Y - reach));
            var maxY = Math.Min(target.Height - 1, (int)MathF.Ceiling(screenCenter.Y + reach));

            for (var y = minY; y <= maxY; y++)
            {
                for (var x = minX; x <= maxX; x++)
                {
                    var index = (y * target.Width) + x;
                    if (!OnFacePlane(layout, target, flatNormals, index, x, y, unit, center, viewNormal, out var planeZ))
                        continue;

                    var local = rotation.ApplyInverse(new Vector3(
                        ViewX(layout, x, unit) - center.X,
                        ViewY(layout, y, unit) - center.Y,
                        planeZ - center.Z));
                    var u = sign * local.X;
                    var v = local.Y;

                    // Só o piso (dentro do vão da borda): a borda alta fica na altura da face e não passa no teste do plano.
                    if (MathF.Abs(target.Depth[index] - planeZ) > PlaneDepthTolerance)
                        continue;

                    // Sombra da borda: o piso é "luz" se, deslocado para cima/esquerda, ainda está dentro do vão.
                    var lit = RecessMetric(u - RimShadowOffset, v + RimShadowOffset, face.RecessRadius) <= 1f;
                    Put(pixelBytes, index, lit ? ToonLook.GoldBase : ToonLook.GoldShade);

                    var sd = emblem.SignedDistance(u, v);
                    if (sd <= emblem.Roundness)
                    {
                        // Dois tons: a luz do alto à esquerda clareia a estrela; o terço de baixo/direita fica no tom base.
                        var shaded = ((u * 0.55f) - (v * 0.83f)) > 0.30f * emblem.OuterReach;
                        Put(pixelBytes, index, shaded ? ToonLook.GoldBase : ToonLook.GoldLight);
                    }
                    else if (sd <= emblem.Roundness + inkWorld)
                    {
                        Put(pixelBytes, index, ToonLook.Ink);
                    }
                }
            }
        }
    }

    /// <summary>Métrica do vão da moeda: ≤ 1 dentro. Interseção do quadrado (±raio) com o losango que corta os cantos (|x|+|y| ≤ 1,57·raio).</summary>
    private static float RecessMetric(float u, float v, float radius)
    {
        var ax = MathF.Abs(u) / radius;
        var ay = MathF.Abs(v) / radius;
        return MathF.Max(MathF.Max(ax, ay), (ax + ay) / 1.57f);
    }

    // ───────────────────────────── Brilho ─────────────────────────────

    private static Vector2 PaintHighlight(
        SpinLayout layout,
        ViewRotation rotation,
        RasterTarget target,
        Vector3[] flatNormals,
        byte[] pixelBytes,
        float unit)
    {
        // Duas faces candidatas (frente em +Z, costas em −Z); a de costas é a da frente girada 180° em torno do eixo vertical,
        // então o brilho dela fica no canto superior esquerdo quando ela é a face voltada para a câmera.
        var anchor = layout.HighlightAnchor;
        Span<Vector3> anchors = [anchor, new Vector3(-anchor.X, anchor.Y, -anchor.Z)];
        Span<Vector3> normals = [Vector3.UnitZ, -Vector3.UnitZ];
        Span<float> tilts = [layout.HighlightTiltDegrees, 180f - layout.HighlightTiltDegrees];

        var bestFacing = float.NegativeInfinity;
        var bestPoint = Vector2.Zero;
        for (var face = 0; face < 2; face++)
        {
            var viewNormal = rotation.Apply(normals[face]);
            var viewAnchor = rotation.Apply(anchors[face]);
            var projected = layout.ToLogical(viewAnchor);

            // O socket segue a face mais voltada para a câmera; empate (de perfil) fica com a da frente.
            if (viewNormal.Z > bestFacing + 1e-5f)
            {
                bestFacing = viewNormal.Z;
                bestPoint = projected;
            }

            if (viewNormal.Z < FacingThreshold)
                continue;

            PaintEllipse(layout, rotation, target, flatNormals, pixelBytes, unit, viewNormal, viewAnchor, tilts[face]);
        }

        return new Vector2(MathF.Round(bestPoint.X, 2), MathF.Round(bestPoint.Y, 2));
    }

    private static void PaintEllipse(
        SpinLayout layout,
        ViewRotation rotation,
        RasterTarget target,
        Vector3[] flatNormals,
        byte[] pixelBytes,
        float unit,
        Vector3 faceNormal,
        Vector3 faceAnchor,
        float tiltDegrees)
    {
        var cosTilt = MathF.Cos(tiltDegrees * (MathF.PI / 180f));
        var sinTilt = MathF.Sin(tiltDegrees * (MathF.PI / 180f));
        var radii = layout.HighlightRadii;

        // Região de busca na tela: o semieixo maior projetado nunca passa do raio maior.
        var center = layout.ToLogical(faceAnchor) * unit;
        var reach = (radii.X * layout.PixelsPerUnit * unit) + 2f;
        var minX = Math.Max(0, (int)MathF.Floor(center.X - reach));
        var maxX = Math.Min(target.Width - 1, (int)MathF.Ceiling(center.X + reach));
        var minY = Math.Max(0, (int)MathF.Floor(center.Y - reach));
        var maxY = Math.Min(target.Height - 1, (int)MathF.Ceiling(center.Y + reach));

        for (var y = minY; y <= maxY; y++)
        {
            for (var x = minX; x <= maxX; x++)
            {
                var index = (y * target.Width) + x;
                if (!OnFacePlane(layout, target, flatNormals, index, x, y, unit, faceAnchor, faceNormal, out var planeZ))
                    continue;

                if (MathF.Abs(target.Depth[index] - planeZ) > PlaneDepthTolerance)
                    continue;

                var local = rotation.ApplyInverse(new Vector3(
                    ViewX(layout, x, unit) - faceAnchor.X,
                    ViewY(layout, y, unit) - faceAnchor.Y,
                    planeZ - faceAnchor.Z));
                var ex = (local.X * cosTilt) + (local.Y * sinTilt);
                var ey = (-local.X * sinTilt) + (local.Y * cosTilt);
                var q = (ex * ex / (radii.X * radii.X)) + (ey * ey / (radii.Y * radii.Y));
                if (q > 1f)
                    continue;

                var o = index * PngImage.BytesPerPixel;
                var current = new Rgba8(pixelBytes[o], pixelBytes[o + 1], pixelBytes[o + 2], 255);
                Put(pixelBytes, index, ToonLook.Mix(current, ToonLook.FromRgb(0xFFFFFF), ToonLook.HighlightMix));
            }
        }
    }

    // ───────────────────────────── Geometria do plano de uma face ─────────────────────────────

    private static float ViewX(SpinLayout layout, int x, float unit) =>
        layout.ViewCenter.X + ((((x + 0.5f) / unit) - (layout.Size * 0.5f)) / layout.PixelsPerUnit);

    private static float ViewY(SpinLayout layout, int y, float unit) =>
        layout.ViewCenter.Y - ((((y + 0.5f) / unit) - (layout.Size * 0.5f)) / layout.PixelsPerUnit);

    /// <summary>
    /// Verdadeiro se o pixel está coberto por um triângulo paralelo à face (normal plana ≈ normal da face); devolve a profundidade
    /// em que o raio do pixel cruza o plano da face (por <paramref name="planeOrigin"/> e <paramref name="faceNormal"/>).
    /// </summary>
    private static bool OnFacePlane(
        SpinLayout layout,
        RasterTarget target,
        Vector3[] flatNormals,
        int index,
        int x,
        int y,
        float unit,
        Vector3 planeOrigin,
        Vector3 faceNormal,
        out float planeZ)
    {
        planeZ = 0f;
        if (!(target.Depth[index] > float.NegativeInfinity))
            return false;

        var triangle = target.Face[index];
        if (triangle < 0 || Vector3.Dot(flatNormals[triangle], faceNormal) < PlanarDot)
            return false;

        var viewX = ViewX(layout, x, unit);
        var viewY = ViewY(layout, y, unit);
        planeZ = planeOrigin.Z - (((faceNormal.X * (viewX - planeOrigin.X)) + (faceNormal.Y * (viewY - planeOrigin.Y))) / faceNormal.Z);
        return true;
    }

    // ───────────────────────────── Tinta ─────────────────────────────

    private static void DrawInk(SpinLayout layout, RasterTarget target, bool[] covered, Vector3[] flatNormals, byte[] pixelBytes, float unit)
    {
        var width = target.Width;
        var height = target.Height;

        // Linhas internas: descontinuidades de profundidade (marca o lado mais perto) e dobras convexas entre normais planas.
        var edge = new bool[covered.Length];
        var anyEdge = false;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = (y * width) + x;
                if (!covered[i])
                    continue;

                if (x + 1 < width && covered[i + 1])
                    anyEdge |= MarkEdge(layout, target, flatNormals, edge, unit, i, i + 1);

                if (y + 1 < height && covered[i + width])
                    anyEdge |= MarkEdge(layout, target, flatNormals, edge, unit, i, i + width);
            }
        }

        var innerRadius = layout.InnerInk * unit * 0.5f;
        var outerRadius = layout.OuterInk * unit;
        var outside = DistanceField.SquaredDistanceToSet(covered, width, height);

        if (anyEdge)
        {
            // Uma linha interna colada na silhueta só engrossaria o contorno externo (ex.: laterais da moeda de frente): some.
            var empty = new bool[covered.Length];
            for (var i = 0; i < empty.Length; i++)
                empty[i] = !covered[i];

            var toEmpty = DistanceField.SquaredDistanceToSet(empty, width, height);
            var keep = innerRadius * InnerLineBorderGap;
            for (var i = 0; i < edge.Length; i++)
            {
                if (edge[i] && toEmpty[i] < keep * keep)
                    edge[i] = false;
            }
        }

        var inside = anyEdge ? DistanceField.SquaredDistanceToSet(edge, width, height) : null;
        var inkRgba = ToonLook.Ink;

        for (var i = 0; i < covered.Length; i++)
        {
            if (covered[i])
            {
                if (inside is not null && inside[i] <= innerRadius * innerRadius)
                    Put(pixelBytes, i, inkRgba);
            }
            else if (outside[i] <= outerRadius * outerRadius)
            {
                Put(pixelBytes, i, inkRgba);
            }
        }
    }

    private static bool MarkEdge(SpinLayout layout, RasterTarget target, Vector3[] flatNormals, bool[] edge, float unit, int a, int b)
    {
        var za = target.Depth[a];
        var zb = target.Depth[b];
        if (MathF.Abs(za - zb) > DepthEdgeThreshold)
        {
            // A linha fica do lado mais perto da câmera (a borda do objeto que oclui).
            edge[za > zb ? a : b] = true;
            return true;
        }

        var fa = target.Face[a];
        var fb = target.Face[b];
        if (fa < 0 || fb < 0 || fa == fb || !(Vector3.Dot(flatNormals[fa], flatNormals[fb]) < CreaseCosine))
            return false;

        // Só dobras convexas (quinas): o fundo de um vale (parede do vão com o piso) não leva linha — evita linhas empilhadas.
        var width = target.Width;
        var pa = new Vector3(ViewX(layout, a % width, unit), ViewY(layout, a / width, unit), za);
        var pb = new Vector3(ViewX(layout, b % width, unit), ViewY(layout, b / width, unit), zb);
        var delta = pb - pa;
        if (Vector3.Dot(delta, flatNormals[fa]) > 0f && Vector3.Dot(delta, flatNormals[fb]) < 0f)
            return false;

        edge[a] = true;
        edge[b] = true;
        return true;
    }

    private static Vector3 SafeNormalize(Vector3 v)
    {
        var lengthSquared = v.LengthSquared();
        return lengthSquared > 1e-12f ? v / MathF.Sqrt(lengthSquared) : Vector3.UnitZ;
    }

    private static void Put(byte[] pixels, int index, Rgba8 color)
    {
        var o = index * PngImage.BytesPerPixel;
        pixels[o] = color.R;
        pixels[o + 1] = color.G;
        pixels[o + 2] = color.B;
        pixels[o + 3] = 255;
    }
}

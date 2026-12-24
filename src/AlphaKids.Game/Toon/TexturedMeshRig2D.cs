using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaKids.Infrastructure.Diagnostics;
using Raylib_cs;

namespace AlphaKids.Game.Toon;

/// <summary>Peso de influência de até 4 ossos sobre 1 vértice da malha 2D UV (<c>struct</c> plana — 0 B/frame GC).</summary>
public readonly record struct BoneVertexWeight2D(
    ushort Bone0,
    ushort Bone1,
    ushort Bone2,
    ushort Bone3,
    float Weight0,
    float Weight1,
    float Weight2,
    float Weight3);

/// <summary>Sub-malha triangular UV deformável vinculada a uma região de <see cref="ToonAtlas"/>.</summary>
public sealed class DeformableUvSubMesh2D
{
    public required string Id { get; init; }
    public required string RegionId { get; init; }
    public required Vector2[] BindVertices { get; init; }
    public required Vector2[] LocalUvs { get; init; }
    public required int[] Triangles { get; init; }
    public required BoneVertexWeight2D[] Weights { get; init; }

    public int VertexCount => BindVertices.Length;
    public int TriangleCount => Triangles.Length / 3;
}

/// <summary>
/// Rig 2D Texturizado com Malhas Deformáveis UV (<c>*.rig.json</c> -> <i>Linear Blend Skinning</i> em buffers fixos,
/// <c>0 Bytes</c> alocados por quadro — ISO Fase 0 / WBS 0.3 — REQ-ARC-001, REQ-VIS-003, REQ-PERF-003).
/// </summary>
public sealed class TexturedMeshRig2D
{
    public const int MaxRigVerticesIsoBudget = 220;
    public const long MaxRigJsonBytes = 2L * 1024 * 1024;

    private readonly DeformableUvSubMesh2D[] _meshes;
    private readonly Vector2[][] _deformedScratch;
    private readonly Vector2[][] _atlasUvScratch;

    public TexturedMeshRig2D(string rigId, int boneCount, IReadOnlyList<DeformableUvSubMesh2D> meshes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rigId);
        ArgumentOutOfRangeException.ThrowIfLessThan(boneCount, 1);
        ArgumentNullException.ThrowIfNull(meshes);

        var totalVerts = 0;
        foreach (var m in meshes)
            totalVerts += m.VertexCount;

        if (totalVerts > MaxRigVerticesIsoBudget)
        {
            throw new InvalidDataException(
                $"Rig '{rigId}' possui {totalVerts} vértices, excedendo o orçamento ISO de {MaxRigVerticesIsoBudget} vértices (REQ-PERF-002).");
        }

        RigId = rigId;
        BoneCount = boneCount;
        TotalVertices = totalVerts;
        _meshes = [.. meshes];
        _deformedScratch = new Vector2[_meshes.Length][];
        _atlasUvScratch = new Vector2[_meshes.Length][];

        for (var i = 0; i < _meshes.Length; i++)
        {
            _deformedScratch[i] = new Vector2[_meshes[i].VertexCount];
            _atlasUvScratch[i] = new Vector2[_meshes[i].VertexCount];
        }
    }

    public string RigId { get; }
    public int BoneCount { get; }
    public int TotalVertices { get; }
    public IReadOnlyList<DeformableUvSubMesh2D> Meshes => _meshes;

    /// <summary>Outra instância sobre as mesmas malhas (imutáveis), com buffers de deformação próprios.</summary>
    internal TexturedMeshRig2D CreateInstance() => new(RigId, BoneCount, _meshes);

    /// <summary>Carrega e valida um arquivo <c>*.rig.json</c> com proteção contra symlinks e excesso de memória (CWE-59/CWE-400).</summary>
    public static TexturedMeshRig2D LoadFromFile(string rigJsonPath) => ParseJson(ReadRigText(rigJsonPath));

    /// <summary>
    /// Lê o texto do rig com as mesmas proteções de <see cref="LoadFromFile"/>, para quem também interpreta os metadados
    /// extras do mesmo arquivo (ver <see cref="TexturedRigDocument"/>).
    /// </summary>
    internal static string ReadRigText(string rigJsonPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rigJsonPath);
        var full = Path.GetFullPath(rigJsonPath);
        var fi = new FileInfo(full);
        if (!fi.Exists)
            throw new FileNotFoundException("Arquivo .rig.json não encontrado.", full);
        if ((fi.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Symlinks não são permitidos em pacotes de rig (CWE-59).");
        if (fi.Length <= 2 || fi.Length > MaxRigJsonBytes)
            throw new InvalidDataException("Tamanho de .rig.json fora dos limites de segurança (CWE-400).");

        var dir = Path.GetDirectoryName(full);
        if (dir is not null && CrashFlightRecorder.ContainsReparsePoint(dir))
            throw new InvalidDataException("Diretório do rig contém symlink não confiável (CWE-59).");

        return File.ReadAllText(full, Encoding.UTF8);
    }

    public static TexturedMeshRig2D ParseJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > MaxRigJsonBytes)
            throw new InvalidDataException("Conteúdo .rig.json vazio ou acima do limite.");

        var dto = JsonSerializer.Deserialize<RigDto>(json, JsonOpts)
                  ?? throw new InvalidDataException("JSON de rig inválido.");

        if (string.IsNullOrWhiteSpace(dto.RigId) || dto.BoneCount < 1 || dto.BoneCount > 128)
            throw new InvalidDataException("Cabeçalho de rig inválido (rigId/boneCount).");

        Span<ushort> bIdx = stackalloc ushort[4];
        Span<float> bW = stackalloc float[4];

        var subMeshes = new List<DeformableUvSubMesh2D>(dto.Meshes?.Count ?? 0);
        if (dto.Meshes is not null)
        {
            foreach (var m in dto.Meshes)
            {
                if (m is null || string.IsNullOrWhiteSpace(m.Id) || string.IsNullOrWhiteSpace(m.RegionId)
                    || m.Vertices is null || m.Uvs is null || m.Triangles is null || m.Weights is null)
                {
                    throw new InvalidDataException("Sub-malha incompleta no .rig.json.");
                }

                if (m.Vertices.Length < 6 || (m.Vertices.Length % 2) != 0 || m.Uvs.Length != m.Vertices.Length)
                    throw new InvalidDataException($"Contagem inválida de vértices/UVs na malha '{m.Id}'.");

                var vCount = m.Vertices.Length / 2;
                if (m.Triangles.Length < 3 || (m.Triangles.Length % 3) != 0 || m.Weights.Count != vCount)
                    throw new InvalidDataException($"Triângulos ou pesos inconsistentes na malha '{m.Id}'.");

                var bindVerts = new Vector2[vCount];
                var localUvs = new Vector2[vCount];
                for (var v = 0; v < vCount; v++)
                {
                    bindVerts[v] = new Vector2(m.Vertices[v * 2], m.Vertices[(v * 2) + 1]);
                    localUvs[v] = new Vector2(
                        Math.Clamp(m.Uvs[v * 2], 0f, 1f),
                        Math.Clamp(m.Uvs[(v * 2) + 1], 0f, 1f));
                }

                foreach (var triIdx in m.Triangles)
                {
                    if ((uint)triIdx >= (uint)vCount)
                        throw new InvalidDataException($"Índice de triângulo fora do intervalo na malha '{m.Id}'.");
                }

                var packedWeights = new BoneVertexWeight2D[vCount];
                for (var v = 0; v < vCount; v++)
                {
                    var rawList = m.Weights[v];
                    if (rawList is null || rawList.Count == 0 || rawList.Count > 4)
                        throw new InvalidDataException($"Cada vértice deve ter 1..4 influências na malha '{m.Id}'.");

                    bIdx.Clear();
                    bW.Clear();
                    var sum = 0f;
                    for (var k = 0; k < rawList.Count; k++)
                    {
                        var pair = rawList[k];
                        if (pair is null || pair.Length != 2)
                            throw new InvalidDataException($"Par [bone, weight] malformado na malha '{m.Id}'.");
                        var bi = (int)pair[0];
                        var bw = pair[1];
                        if ((uint)bi >= (uint)dto.BoneCount || !float.IsFinite(bw) || bw < 0f)
                            throw new InvalidDataException($"Índice de osso ou peso inválido na malha '{m.Id}'.");

                        bIdx[k] = (ushort)bi;
                        bW[k] = bw;
                        sum += bw;
                    }

                    if (sum <= 0.0001f)
                        throw new InvalidDataException($"Soma de pesos nula na malha '{m.Id}'.");

                    var inv = 1f / sum;
                    packedWeights[v] = new BoneVertexWeight2D(
                        bIdx[0], bIdx[1], bIdx[2], bIdx[3],
                        bW[0] * inv, bW[1] * inv, bW[2] * inv, bW[3] * inv);
                }

                subMeshes.Add(new DeformableUvSubMesh2D
                {
                    Id = m.Id,
                    RegionId = m.RegionId,
                    BindVertices = bindVerts,
                    LocalUvs = localUvs,
                    Triangles = [.. m.Triangles],
                    Weights = packedWeights,
                });
            }
        }

        return new TexturedMeshRig2D(dto.RigId, dto.BoneCount, subMeshes);
    }

    /// <summary>
    /// Deforma todas as sub-malhas usando <i>Linear Blend Skinning</i> (LBS 2D) sobre os buffers internos pré-alocados
    /// (<b>0 Bytes alocados por quadro</b> — testável em modo headless!).
    /// </summary>
    public void DeformInPlace(ReadOnlySpan<Matrix3x2> boneSkinningMatrices)
    {
        if (boneSkinningMatrices.Length < BoneCount)
            throw new ArgumentException($"Esperadas >= {BoneCount} matrizes de ossos.", nameof(boneSkinningMatrices));

        for (var mIdx = 0; mIdx < _meshes.Length; mIdx++)
        {
            var mesh = _meshes[mIdx];
            var bind = mesh.BindVertices;
            var weights = mesh.Weights;
            var dst = _deformedScratch[mIdx];

            for (var v = 0; v < bind.Length; v++)
            {
                var p = bind[v];
                var w = weights[v];
                var acc = Vector2.Transform(p, boneSkinningMatrices[w.Bone0]) * w.Weight0;
                if (w.Weight1 > 0f)
                    acc += Vector2.Transform(p, boneSkinningMatrices[w.Bone1]) * w.Weight1;
                if (w.Weight2 > 0f)
                    acc += Vector2.Transform(p, boneSkinningMatrices[w.Bone2]) * w.Weight2;
                if (w.Weight3 > 0f)
                    acc += Vector2.Transform(p, boneSkinningMatrices[w.Bone3]) * w.Weight3;

                dst[v] = acc;
            }
        }
    }

    /// <summary>Lê os vértices já deformados da sub-malha <paramref name="subMeshIndex"/> (0 B alocados).</summary>
    public ReadOnlySpan<Vector2> GetDeformedVertices(int subMeshIndex) => _deformedScratch[subMeshIndex];

    /// <summary>
    /// Envia os triângulos UV deformados diretamente para a GPU mapeados nas regiões de <paramref name="atlas"/>
    /// (zero formas geométricas primitivas, 0 B/frame GC).
    /// </summary>
    public void Draw(ToonAtlas atlas, Color tint, bool premultipliedAlpha = false)
    {
        if (!Raylib.IsWindowReady() || atlas is null || atlas.IsDisposed)
            return;

        if (premultipliedAlpha)
            Raylib.BeginBlendMode(BlendMode.AlphaPremultiply);

        for (var mIdx = 0; mIdx < _meshes.Length; mIdx++)
            SubmitMesh(mIdx, atlas, _meshes[mIdx].RegionId, tint);

        if (premultipliedAlpha)
            Raylib.EndBlendMode();
    }

    /// <summary>Índice da sub-malha <paramref name="meshId"/> (comparação ordinal) ou <c>-1</c> quando não existe.</summary>
    public int FindMeshIndex(string meshId)
    {
        for (var i = 0; i < _meshes.Length; i++)
        {
            if (string.Equals(_meshes[i].Id, meshId, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    /// <summary>
    /// Desenha uma única sub-malha já deformada com a região <paramref name="regionId"/> de <paramref name="atlas"/>
    /// (várias poses compartilham a malha e trocam só o desenho). Região ausente não desenha nada; 0 B/frame GC.
    /// </summary>
    public void DrawMesh(int meshIndex, ToonAtlas atlas, string regionId, Color tint, bool premultipliedAlpha = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(meshIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(meshIndex, _meshes.Length);

        if (!Raylib.IsWindowReady() || atlas is null || atlas.IsDisposed)
            return;

        if (premultipliedAlpha)
            Raylib.BeginBlendMode(BlendMode.AlphaPremultiply);

        SubmitMesh(meshIndex, atlas, regionId, tint);

        if (premultipliedAlpha)
            Raylib.EndBlendMode();
    }

    private void SubmitMesh(int meshIndex, ToonAtlas atlas, string regionId, Color tint)
    {
        var mesh = _meshes[meshIndex];
        if (!atlas.TryGetRegion(regionId, out var regIdx))
            return;

        var page = atlas.GetPage(regIdx);
        if (!atlas.TryGetPageTexture(page, out var tex) || tex.Width <= 0 || tex.Height <= 0)
            return;

        var srcRect = atlas.GetSourceRect(regIdx);
        var invW = 1f / tex.Width;
        var invH = 1f / tex.Height;
        var u0 = srcRect.X * invW;
        var v0 = srcRect.Y * invH;
        var du = srcRect.Width * invW;
        var dv = srcRect.Height * invH;

        var localUvs = mesh.LocalUvs;
        var atlasUvs = _atlasUvScratch[meshIndex];
        for (var v = 0; v < localUvs.Length; v++)
            atlasUvs[v] = new Vector2(u0 + (localUvs[v].X * du), v0 + (localUvs[v].Y * dv));

        var verts = _deformedScratch[meshIndex];
        var tris = mesh.Triangles;

        Rlgl.SetTexture(tex.Id);
        Rlgl.Begin(DrawMode.Triangles);
        Rlgl.Color4ub(tint.R, tint.G, tint.B, tint.A);

        for (var t = 0; t < tris.Length; t += 3)
        {
            var i0 = tris[t];
            var i1 = tris[t + 1];
            var i2 = tris[t + 2];

            var p0 = verts[i0];
            var p1 = verts[i1];
            var p2 = verts[i2];

            // Garante orientação anti-horária em espaço de tela (Y para baixo) mesmo sob espelhamento horizontal
            var cross = ((p1.X - p0.X) * (p2.Y - p0.Y)) - ((p1.Y - p0.Y) * (p2.X - p0.X));
            if (cross > 0f)
                (i1, i2) = (i2, i1);

            Rlgl.TexCoord2f(atlasUvs[i0].X, atlasUvs[i0].Y);
            Rlgl.Vertex2f(verts[i0].X, verts[i0].Y);

            Rlgl.TexCoord2f(atlasUvs[i1].X, atlasUvs[i1].Y);
            Rlgl.Vertex2f(verts[i1].X, verts[i1].Y);

            Rlgl.TexCoord2f(atlasUvs[i2].X, atlasUvs[i2].Y);
            Rlgl.Vertex2f(verts[i2].X, verts[i2].Y);
        }

        Rlgl.End();

        // SetTexture(0) não troca a textura do lote: linhas e triângulos desenhados depois (chão, rabicho do balão) caíam
        // no mesmo modo de desenho e amostravam o atlas, sumindo da tela
        Rlgl.SetTexture(Rlgl.GetTextureIdDefault());
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private sealed class RigDto
    {
        [JsonPropertyName("rigId")] public string? RigId { get; set; }
        [JsonPropertyName("boneCount")] public int BoneCount { get; set; }
        [JsonPropertyName("meshes")] public List<SubMeshDto?>? Meshes { get; set; }
    }

    private sealed class SubMeshDto
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("regionId")] public string? RegionId { get; set; }
        [JsonPropertyName("vertices")] public float[]? Vertices { get; set; }
        [JsonPropertyName("uvs")] public float[]? Uvs { get; set; }
        [JsonPropertyName("triangles")] public int[]? Triangles { get; set; }
        [JsonPropertyName("weights")] public List<List<float[]>>? Weights { get; set; }
    }
}

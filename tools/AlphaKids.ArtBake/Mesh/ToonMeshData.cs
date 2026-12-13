using System.Numerics;
using AlphaKids.Domain.Simulation;

namespace AlphaKids.ArtBake.Mesh;

/// <summary>Perfil de uma moeda: altura do piso rebaixado, raio do vão da borda e meia-espessura (unidades do mundo, a partir do centro).</summary>
/// <param name="FloorZ">Distância do piso ao plano médio.</param>
/// <param name="RecessRadius">Menor raio (plano XY) do vão que a borda alta deixa no meio.</param>
/// <param name="HalfDepth">Meia-espessura da moeda (altura da borda).</param>
internal readonly record struct CoinFace(float FloorZ, float RecessRadius, float HalfDepth);

/// <summary>Malha triangulada em memória (posições e normais já decodificadas de <see cref="CompactVertex16"/>), LOD 0 de um asset do pacote <c>.akpak</c>.</summary>
internal sealed class ToonMeshData
{
    /// <summary>Cria a malha; valida que há triângulos e que os índices estão dentro do intervalo.</summary>
    public ToonMeshData(string id, Vector3[] positions, Vector3[] normals, int[] indices)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(normals);
        ArgumentNullException.ThrowIfNull(indices);
        if (positions.Length == 0 || normals.Length != positions.Length)
            throw new ArgumentException("A malha precisa de vértices e de uma normal por vértice.", nameof(positions));

        if (indices.Length < 3 || indices.Length % 3 != 0)
            throw new ArgumentException("A malha precisa de um número de índices múltiplo de 3 (triângulos).", nameof(indices));

        foreach (var index in indices)
        {
            if (index < 0 || index >= positions.Length)
                throw new ArgumentException("Há um índice de triângulo fora do intervalo dos vértices.", nameof(indices));
        }

        Id = id;
        Positions = positions;
        Normals = normals;
        Indices = indices;
    }

    /// <summary>ID do asset no pacote.</summary>
    public string Id { get; }

    /// <summary>Posições dos vértices (unidades do mundo do pacote).</summary>
    public Vector3[] Positions { get; }

    /// <summary>Normais unitárias por vértice.</summary>
    public Vector3[] Normals { get; }

    /// <summary>Índices de triângulo (3 por triângulo, antihorário visto de fora).</summary>
    public int[] Indices { get; }

    /// <summary>Quantidade de triângulos.</summary>
    public int TriangleCount => Indices.Length / 3;

    /// <summary>Menor canto da caixa envolvente.</summary>
    public Vector3 BoundsMin
    {
        get
        {
            var min = new Vector3(float.PositiveInfinity);
            foreach (var p in Positions)
                min = Vector3.Min(min, p);
            return min;
        }
    }

    /// <summary>Maior canto da caixa envolvente.</summary>
    public Vector3 BoundsMax
    {
        get
        {
            var max = new Vector3(float.NegativeInfinity);
            foreach (var p in Positions)
                max = Vector3.Max(max, p);
            return max;
        }
    }

    /// <summary>
    /// Mede a "face" de uma moeda: o piso rebaixado (menor |z| de um plano de relevo, relativo ao centro da caixa) e o menor raio (no
    /// plano XY) da borda alta que o contorna. Serve para posicionar o emblema e o brilho; devolve <c>false</c> se a malha não tem
    /// esse perfil (borda alta + piso mais baixo).
    /// </summary>
    public bool TryMeasureFace(out CoinFace face)
    {
        var center = (BoundsMin + BoundsMax) * 0.5f;
        var halfDepth = (BoundsMax.Z - BoundsMin.Z) * 0.5f;
        var floorZ = float.PositiveInfinity;
        var recessRadius = float.PositiveInfinity;
        foreach (var p in Positions)
        {
            var dz = MathF.Abs(p.Z - center.Z);
            if (dz >= 0.25f * halfDepth)
                floorZ = MathF.Min(floorZ, dz);

            if (dz >= 0.9f * halfDepth)
                recessRadius = MathF.Min(recessRadius, MathF.Sqrt(((p.X - center.X) * (p.X - center.X)) + ((p.Y - center.Y) * (p.Y - center.Y))));
        }

        // Só há "face" se o piso é de fato mais baixo que a borda e a borda deixa um vão no meio.
        if (!float.IsFinite(floorZ) || !float.IsFinite(recessRadius) || floorZ > 0.9f * halfDepth || recessRadius < 1e-3f)
        {
            face = default;
            return false;
        }

        face = new CoinFace(floorZ, recessRadius, halfDepth);
        return true;
    }

    /// <summary>
    /// Achata o relevo central das duas faces: todo vértice a até <paramref name="xyRadius"/> do eixo da moeda (no plano XY) passa a
    /// ficar na altura do piso (<see cref="CoinFace.FloorZ"/>) com a normal da face. Tira a barrinha em relevo do miolo para que o
    /// emblema desenhado pelo baker fique liso e sem linhas de tinta perdidas. Devolve a mesma malha se não há piso a achatar.
    /// </summary>
    public ToonMeshData FlattenCenterRelief(float xyRadius)
    {
        if (!TryMeasureFace(out var face) || xyRadius <= 0f)
            return this;

        var center = (BoundsMin + BoundsMax) * 0.5f;
        var positions = (Vector3[])Positions.Clone();
        var normals = (Vector3[])Normals.Clone();
        for (var i = 0; i < positions.Length; i++)
        {
            var dx = positions[i].X - center.X;
            var dy = positions[i].Y - center.Y;
            var dz = positions[i].Z - center.Z;
            if (((dx * dx) + (dy * dy)) > xyRadius * xyRadius || MathF.Abs(dz) < face.FloorZ - 1e-4f || MathF.Abs(dz) > face.HalfDepth - 1e-4f)
                continue;

            var sign = dz < 0f ? -1f : 1f;
            positions[i] = new Vector3(positions[i].X, positions[i].Y, center.Z + (sign * face.FloorZ));
            normals[i] = new Vector3(0f, 0f, sign);
        }

        return new ToonMeshData(Id, positions, normals, Indices);
    }

    /// <summary>
    /// Lê o LOD 0 do asset <paramref name="meshId"/> do pacote <paramref name="packPath"/> (<see cref="MeshPackFormat.TryReadFromFile"/>,
    /// que já confere assinatura, SHA-256 e limites).
    /// </summary>
    /// <exception cref="FileNotFoundException">O pacote não existe.</exception>
    /// <exception cref="InvalidDataException">O pacote é inválido ou não contém o asset.</exception>
    public static ToonMeshData Load(string packPath, string meshId)
    {
        ArgumentException.ThrowIfNullOrEmpty(packPath);
        ArgumentException.ThrowIfNullOrEmpty(meshId);
        if (!File.Exists(packPath))
            throw new FileNotFoundException($"Pacote de malhas não encontrado: {packPath}", packPath);

        if (!MeshPackFormat.TryReadFromFile(packPath, out var archive, out var error) || archive is null)
            throw new InvalidDataException($"Pacote de malhas inválido ({packPath}): {error}");

        if (!archive.Assets.TryGetValue(meshId, out var asset))
        {
            var known = string.Join(", ", archive.Assets.Keys.Order(StringComparer.Ordinal));
            throw new InvalidDataException($"O pacote não contém a malha '{meshId}'. Malhas disponíveis: {known}.");
        }

        var lod = asset.Lods.FirstOrDefault(static l => l.LodIndex == 0) ?? asset.Lods[0];
        return FromLod(asset.Id, lod);
    }

    /// <summary>Converte um LOD do pacote em malha.</summary>
    public static ToonMeshData FromLod(string id, MeshLodData lod)
    {
        ArgumentNullException.ThrowIfNull(lod);
        var positions = new Vector3[lod.Vertices.Length];
        var normals = new Vector3[lod.Vertices.Length];
        for (var i = 0; i < positions.Length; i++)
        {
            positions[i] = lod.Vertices[i].DecodePosition();
            var n = lod.Vertices[i].DecodeNormal();
            normals[i] = n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitZ;
        }

        var indices = new int[lod.Indices.Length];
        for (var i = 0; i < indices.Length; i++)
            indices[i] = lod.Indices[i];

        return new ToonMeshData(id, positions, normals, indices);
    }
}

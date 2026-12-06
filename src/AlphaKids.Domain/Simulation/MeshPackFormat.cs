using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace AlphaKids.Domain.Simulation;

/// <summary>
/// Spatial triangle cluster (64–128 triangles) with bounding sphere for frustum/visibility culling
/// (inspired by METIS/CLU meshlet partitioning — ADR-0012 / Doc 02 §2.3).
/// </summary>
public readonly record struct MeshletDescriptor(
    int IndexOffset,
    int TriangleCount,
    Vector3 Center,
    float Radius);

/// <summary>Single LOD level unpacked from an <c>.akpak</c> mesh entry using <see cref="CompactVertex16"/>.</summary>
public sealed class MeshLodData
{
    public required int LodIndex { get; init; }
    public required CompactVertex16[] Vertices { get; init; }
    public required ushort[] Indices { get; init; }
    public required MeshletDescriptor[] Meshlets { get; init; }
    public required Vector3 BoundsMin { get; init; }
    public required Vector3 BoundsMax { get; init; }

    public int VertexCount => Vertices.Length;
    public int TriangleCount => Indices.Length / 3;
}

/// <summary>Conditioned 3D asset entry containing up to 4 QEM-decimated LODs (<c>LOD0 Ultra .. LOD3 Low</c>).</summary>
public sealed class MeshPackAsset
{
    public required string Id { get; init; }
    public required string Category { get; init; }
    public required string SourceLicense { get; init; }
    public required float TileScaleUnits { get; init; }
    public required MeshLodData[] Lods { get; init; }

    /// <summary>Selects the LOD index matching the active graphics quality tier (clamped safely to available LODs).</summary>
    public MeshLodData GetLodForTier(Progress.GraphicsQualityTier tier)
    {
        var desired = tier switch
        {
            Progress.GraphicsQualityTier.Ultra => 0,
            Progress.GraphicsQualityTier.High => 1,
            Progress.GraphicsQualityTier.Medium => 2,
            _ => 3,
        };
        var idx = Math.Clamp(desired, 0, Lods.Length - 1);
        return Lods[idx];
    }
}

/// <summary>Parsed and integrity-verified <c>.akpak</c> container (ADR-0012).</summary>
public sealed class MeshPackArchive
{
    public required int FormatVersion { get; init; }
    public required string PayloadSha256Hex { get; init; }
    public required int CompressedPayloadBytes { get; init; }
    public required int UncompressedPayloadBytes { get; init; }
    public required IReadOnlyDictionary<string, MeshPackAsset> Assets { get; init; }
}

/// <summary>
/// Hardened zero-unsafe binary reader/writer for Alpha Kids conditioned 3D mesh packs (<c>.akpak</c>, ADR-0012):
/// <list type="bullet">
///   <item>Header: <c>AKPK</c> (4 B) + version <c>uint16</c> (2 B) + flags <c>uint16</c> (2 B, bit0 = zlib)
///         + uncompressed size <c>uint32</c> (4 B) + compressed size <c>uint32</c> (4 B) + SHA-256 of uncompressed payload (32 B).</item>
///   <item>Payload: asset count + per-asset metadata + 4 QEM LODs (vertices stored directly as 16-byte <see cref="CompactVertex16"/>,
///         <c>ushort</c> indices, and spatial <see cref="MeshletDescriptor"/> bounding spheres).</item>
///   <item>Strict AppSec caps against CWE-20 / CWE-400 / CWE-409 decompression bombs.</item>
/// </list>
/// </summary>
public static class MeshPackFormat
{
    public const ushort CurrentVersion = 1;
    public const ushort FlagZlibCompressed = 1;
    public const int HeaderSize = 48;

    // Strict AppSec bounds (CWE-20 / CWE-400 / CWE-409)
    public const int MaxArchiveFileBytes = 32 * 1024 * 1024;
    public const int MaxUncompressedPayloadBytes = 48 * 1024 * 1024;
    public const int MaxAssetsPerPack = 256;
    public const int MaxLodsPerAsset = 4;
    public const int MaxVerticesPerLod = 24_000;
    public const int MaxTrianglesPerLod = 36_000;
    public const int MaxMeshletsPerLod = 1024;

    private static ReadOnlySpan<byte> Magic => "AKPK"u8;

    public static bool TryReadFromFile(string path, out MeshPackArchive? archive, out string? error)
    {
        archive = null;
        error = null;

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            error = "Arquivo .akpak não encontrado.";
            return false;
        }

        var info = new FileInfo(path);
        if (info.Length is < HeaderSize or > MaxArchiveFileBytes)
        {
            error = $"Tamanho de arquivo .akpak fora do limite permitido ({info.Length} B).";
            return false;
        }

        try
        {
            var raw = File.ReadAllBytes(path);
            return TryReadFromBytes(raw, out archive, out error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"Falha de leitura do .akpak: {ex.Message}";
            return false;
        }
    }

    public static bool TryReadFromBytes(ReadOnlySpan<byte> raw, out MeshPackArchive? archive, out string? error)
    {
        archive = null;
        error = null;

        if (raw.Length < HeaderSize || raw.Length > MaxArchiveFileBytes)
        {
            error = "Cabeçalho .akpak inválido ou acima do limite.";
            return false;
        }

        if (!raw[..4].SequenceEqual(Magic))
        {
            error = "Assinatura mágica AKPK ausente.";
            return false;
        }

        var version = BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(4, 2));
        if (version != CurrentVersion)
        {
            error = $"Versão .akpak não suportada: {version}.";
            return false;
        }

        var flags = BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(6, 2));
        var uncompressedLen = BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(8, 4));
        var compressedLen = BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(12, 4));
        var expectedSha = raw.Slice(16, 32);

        if (uncompressedLen is 0 or > MaxUncompressedPayloadBytes)
        {
            error = $"Payload descomprimido inválido ({uncompressedLen} B).";
            return false;
        }

        if (compressedLen == 0 || HeaderSize + (long)compressedLen > raw.Length)
        {
            error = "Payload comprimido truncado ou inválido.";
            return false;
        }

        var compressedSlice = raw.Slice(HeaderSize, (int)compressedLen);
        byte[] payload;

        if ((flags & FlagZlibCompressed) != 0)
        {
            if (!TryDecompressBoundedZlib(compressedSlice, (int)uncompressedLen, out payload, out error))
                return false;
        }
        else
        {
            if (compressedLen != uncompressedLen)
            {
                error = "Tamanho inconsistente em .akpak não comprimido.";
                return false;
            }

            payload = compressedSlice.ToArray();
        }

        Span<byte> actualSha = stackalloc byte[32];
        SHA256.HashData(payload, actualSha);
        if (!actualSha.SequenceEqual(expectedSha))
        {
            error = "Falha de integridade SHA-256 no pacote .akpak.";
            return false;
        }

        try
        {
            var assets = ParsePayload(payload);
            archive = new MeshPackArchive
            {
                FormatVersion = version,
                PayloadSha256Hex = Convert.ToHexString(actualSha).ToLowerInvariant(),
                CompressedPayloadBytes = (int)compressedLen,
                UncompressedPayloadBytes = payload.Length,
                Assets = assets,
            };
            return true;
        }
        catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException)
        {
            error = $"Estrutura interna .akpak corrompida: {ex.Message}";
            return false;
        }
    }

    /// <summary>Serializes a collection of <see cref="MeshPackAsset"/> into a verified ZLib-compressed <c>.akpak</c> byte array.</summary>
    public static byte[] WriteToBytes(IReadOnlyList<MeshPackAsset> assets, bool compress = true)
    {
        ArgumentNullException.ThrowIfNull(assets);
        if (assets.Count > MaxAssetsPerPack)
            throw new InvalidDataException($"Máximo de {MaxAssetsPerPack} assets por .akpak.");

        using var payloadMs = new MemoryStream();
        using (var bw = new BinaryWriter(payloadMs, Encoding.UTF8, leaveOpen: true))
        {
            bw.Write((ushort)assets.Count);
            foreach (var asset in assets)
            {
                WriteShortString(bw, asset.Id);
                WriteShortString(bw, asset.Category);
                WriteShortString(bw, asset.SourceLicense);
                bw.Write(asset.TileScaleUnits);
                if (asset.Lods.Length is 0 or > MaxLodsPerAsset)
                    throw new InvalidDataException($"Asset '{asset.Id}' possui contagem inválida de LODs.");

                bw.Write((byte)asset.Lods.Length);
                foreach (var lod in asset.Lods)
                {
                    if (lod.Vertices.Length > MaxVerticesPerLod || lod.TriangleCount > MaxTrianglesPerLod)
                        throw new InvalidDataException($"LOD {lod.LodIndex} de '{asset.Id}' excede orçamento geométrico.");

                    bw.Write((byte)lod.LodIndex);
                    bw.Write(lod.BoundsMin.X);
                    bw.Write(lod.BoundsMin.Y);
                    bw.Write(lod.BoundsMin.Z);
                    bw.Write(lod.BoundsMax.X);
                    bw.Write(lod.BoundsMax.Y);
                    bw.Write(lod.BoundsMax.Z);

                    bw.Write((uint)lod.Vertices.Length);
                    bw.Write((uint)lod.Indices.Length);
                    bw.Write((ushort)lod.Meshlets.Length);

                    foreach (var v in lod.Vertices)
                    {
                        bw.Write(BitConverter.HalfToUInt16Bits(v.PosX));
                        bw.Write(BitConverter.HalfToUInt16Bits(v.PosY));
                        bw.Write(BitConverter.HalfToUInt16Bits(v.PosZ));
                        bw.Write(v.OctNx);
                        bw.Write(v.OctNy);
                        bw.Write(v.U);
                        bw.Write(v.V);
                        bw.Write(v.R);
                        bw.Write(v.G);
                        bw.Write(v.B);
                        bw.Write(v.A);
                    }

                    foreach (var idx in lod.Indices)
                        bw.Write(idx);

                    foreach (var m in lod.Meshlets)
                    {
                        bw.Write((uint)m.IndexOffset);
                        bw.Write((ushort)m.TriangleCount);
                        bw.Write(m.Center.X);
                        bw.Write(m.Center.Y);
                        bw.Write(m.Center.Z);
                        bw.Write(m.Radius);
                    }
                }
            }
        }

        var uncompressed = payloadMs.ToArray();
        Span<byte> sha = stackalloc byte[32];
        SHA256.HashData(uncompressed, sha);

        byte[] body;
        ushort flags = 0;
        if (compress)
        {
            using var compMs = new MemoryStream();
            using (var zs = new ZLibStream(compMs, CompressionLevel.SmallestSize, leaveOpen: true))
                zs.Write(uncompressed, 0, uncompressed.Length);
            body = compMs.ToArray();
            flags = FlagZlibCompressed;
        }
        else
        {
            body = uncompressed;
        }

        var output = new byte[HeaderSize + body.Length];
        Magic.CopyTo(output.AsSpan(0, 4));
        BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(4, 2), CurrentVersion);
        BinaryPrimitives.WriteUInt16LittleEndian(output.AsSpan(6, 2), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(8, 4), (uint)uncompressed.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(12, 4), (uint)body.Length);
        sha.CopyTo(output.AsSpan(16, 32));
        body.CopyTo(output.AsSpan(HeaderSize));
        return output;
    }

    private static bool TryDecompressBoundedZlib(ReadOnlySpan<byte> compressed, int expectedLength, out byte[] payload, out string? error)
    {
        payload = [];
        error = null;

        try
        {
            using var inMs = new MemoryStream(compressed.ToArray());
            using var zs = new ZLibStream(inMs, CompressionMode.Decompress);
            var buffer = new byte[expectedLength];
            var totalRead = 0;
            while (totalRead < expectedLength)
            {
                var read = zs.Read(buffer, totalRead, expectedLength - totalRead);
                if (read == 0) break;
                totalRead += read;
            }

            // Detect trailing extra data (decompression bomb check CWE-409)
            if (totalRead != expectedLength || zs.ReadByte() != -1)
            {
                error = "Tamanho descomprimido diverge do cabeçalho .akpak.";
                return false;
            }

            payload = buffer;
            return true;
        }
        catch (InvalidDataException ex)
        {
            error = $"Fluxo ZLib inválido no .akpak: {ex.Message}";
            return false;
        }
    }

    private static Dictionary<string, MeshPackAsset> ParsePayload(byte[] payload)
    {
        using var ms = new MemoryStream(payload, writable: false);
        using var br = new BinaryReader(ms, Encoding.UTF8);

        var assetCount = br.ReadUInt16();
        if (assetCount > MaxAssetsPerPack)
            throw new InvalidDataException($"Contagem de assets excede limite ({assetCount}).");

        var dict = new Dictionary<string, MeshPackAsset>(assetCount, StringComparer.OrdinalIgnoreCase);

        for (var a = 0; a < assetCount; a++)
        {
            var id = ReadShortString(br, 96);
            var category = ReadShortString(br, 64);
            var license = ReadShortString(br, 64);
            var tileScale = br.ReadSingle();
            if (!float.IsFinite(tileScale) || tileScale <= 0f) tileScale = 1f;

            var lodCount = br.ReadByte();
            if (lodCount is 0 or > MaxLodsPerAsset)
                throw new InvalidDataException($"Contagem de LODs inválida para '{id}': {lodCount}.");

            var lods = new MeshLodData[lodCount];
            for (var l = 0; l < lodCount; l++)
            {
                var lodIndex = br.ReadByte();
                var bMin = ReadSafeVec3(br);
                var bMax = ReadSafeVec3(br);
                var vCount = br.ReadUInt32();
                var iCount = br.ReadUInt32();
                var mCount = br.ReadUInt16();

                if (vCount is 0 or > MaxVerticesPerLod)
                    throw new InvalidDataException($"Vértices fora do limite em '{id}' LOD{lodIndex}: {vCount}.");
                if (iCount < 3 || iCount % 3 != 0 || (iCount / 3) > MaxTrianglesPerLod)
                    throw new InvalidDataException($"Índices fora do limite em '{id}' LOD{lodIndex}: {iCount}.");
                if (mCount > MaxMeshletsPerLod)
                    throw new InvalidDataException($"Meshlets fora do limite em '{id}' LOD{lodIndex}: {mCount}.");

                var verts = new CompactVertex16[vCount];
                for (var vi = 0; vi < vCount; vi++)
                {
                    var hx = BitConverter.UInt16BitsToHalf(br.ReadUInt16());
                    var hy = BitConverter.UInt16BitsToHalf(br.ReadUInt16());
                    var hz = BitConverter.UInt16BitsToHalf(br.ReadUInt16());
                    var nx = br.ReadSByte();
                    var ny = br.ReadSByte();
                    var u = br.ReadUInt16();
                    var v = br.ReadUInt16();
                    var r = br.ReadByte();
                    var g = br.ReadByte();
                    var b = br.ReadByte();
                    var alpha = br.ReadByte();

                    var pos = new Vector3((float)hx, (float)hy, (float)hz);
                    var norm = OctahedralNormal.Decode(nx, ny);
                    var uv = new Vector2(u / 65535f, v / 65535f);
                    verts[vi] = new CompactVertex16(pos, norm, uv, r, g, b, alpha);
                }

                var inds = new ushort[iCount];
                for (var ii = 0; ii < iCount; ii++)
                {
                    var idx = br.ReadUInt16();
                    if (idx >= vCount)
                        throw new InvalidDataException($"Índice fora do intervalo em '{id}' LOD{lodIndex}.");
                    inds[ii] = idx;
                }

                var meshlets = new MeshletDescriptor[mCount];
                for (var mi = 0; mi < mCount; mi++)
                {
                    var offset = (int)br.ReadUInt32();
                    var triCount = (int)br.ReadUInt16();
                    var center = ReadSafeVec3(br);
                    var radius = br.ReadSingle();
                    if (!float.IsFinite(radius) || radius < 0f) radius = 0.5f;
                    if (offset < 0 || offset + (triCount * 3) > iCount)
                        throw new InvalidDataException($"Meshlet fora do buffer de índices em '{id}'.");
                    meshlets[mi] = new MeshletDescriptor(offset, triCount, center, radius);
                }

                lods[l] = new MeshLodData
                {
                    LodIndex = lodIndex,
                    Vertices = verts,
                    Indices = inds,
                    Meshlets = meshlets,
                    BoundsMin = bMin,
                    BoundsMax = bMax,
                };
            }

            dict[id] = new MeshPackAsset
            {
                Id = id,
                Category = category,
                SourceLicense = license,
                TileScaleUnits = tileScale,
                Lods = lods,
            };
        }

        return dict;
    }

    private static void WriteShortString(BinaryWriter bw, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value ?? "");
        if (bytes.Length > 255) throw new InvalidDataException("String excede 255 bytes.");
        bw.Write((byte)bytes.Length);
        bw.Write(bytes);
    }

    private static string ReadShortString(BinaryReader br, int maxBytes)
    {
        var len = br.ReadByte();
        if (len > maxBytes) throw new InvalidDataException($"String acima do limite ({len} > {maxBytes}).");
        var bytes = br.ReadBytes(len);
        if (bytes.Length != len) throw new EndOfStreamException();
        return Encoding.UTF8.GetString(bytes);
    }

    private static Vector3 ReadSafeVec3(BinaryReader br)
    {
        var x = br.ReadSingle();
        var y = br.ReadSingle();
        var z = br.ReadSingle();
        return new Vector3(
            float.IsFinite(x) ? x : 0f,
            float.IsFinite(y) ? y : 0f,
            float.IsFinite(z) ? z : 0f);
    }
}

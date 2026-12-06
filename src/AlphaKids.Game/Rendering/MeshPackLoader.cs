using System.Numerics;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Simulation;
using Raylib_cs;

namespace AlphaKids.Game.Rendering;

/// <summary>
/// Runtime GPU loader &amp; LOD resident cache for conditioned CC0/MIT <c>.akpak</c> 3D mesh packs (ADR-0012).
/// Zero <c>unsafe</c> blocks; automatically uploads the LOD matching the active <see cref="GraphicsQualityTier"/>
/// (<c>Low → LOD3</c>, <c>Medium → LOD2</c>, <c>High → LOD1</c>, <c>Ultra → LOD0</c>) and tracks exact VRAM.
/// </summary>
public sealed class MeshPackLoader : IDisposable
{
    private readonly Dictionary<string, BuiltSculptedMesh> _gpuMeshes = new(StringComparer.OrdinalIgnoreCase);
    private MeshPackArchive? _archive;
    private GraphicsQualityTier _uploadedTier = (GraphicsQualityTier)(-1);
    private long _residentVramBytes;
    private bool _disposed;

    public static MeshPackLoader? Active { get; internal set; }

    public bool IsLoaded => !_disposed && _archive is not null && _archive.Assets.Count > 0;
    public int AssetCount => _archive?.Assets.Count ?? 0;
    public GraphicsQualityTier UploadedTier => _uploadedTier;
    public long ResidentVramBytes => _residentVramBytes;
    public string? LastError { get; private set; }
    public MeshPackArchive? Archive => _archive;

    /// <summary>Loads the default conditioned Pindorama mesh pack from <c>Assets/Packs/pindorama_meshes.akpak</c>.</summary>
    public bool TryLoadDefaultPack(GraphicsQualityTier initialTier)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Assets", "Packs", "pindorama_meshes.akpak"),
            Path.Combine(Environment.CurrentDirectory, "src", "AlphaKids.Game", "Assets", "Packs", "pindorama_meshes.akpak"),
        };

        foreach (var path in candidates)
        {
            if (File.Exists(path))
                return TryLoadFromFile(path, initialTier);
        }

        LastError = "Pacote padrão pindorama_meshes.akpak não encontrado.";
        return false;
    }

    public bool TryLoadFromFile(string path, GraphicsQualityTier initialTier)
    {
        if (_disposed) return false;

        if (!MeshPackFormat.TryReadFromFile(path, out var archive, out var error) || archive is null)
        {
            LastError = error;
            return false;
        }

        _archive = archive;
        LastError = null;
        EnsureUploadedForTier(initialTier);
        return true;
    }

    /// <summary>Uploads or swaps GPU meshes whenever the active <see cref="GraphicsQualityTier"/> changes.</summary>
    public void EnsureUploadedForTier(GraphicsQualityTier tier)
    {
        if (_disposed || _archive is null) return;
        var resolved = tier == GraphicsQualityTier.Auto ? GraphicsQualityTier.Medium : tier;
        if (_uploadedTier == resolved && _gpuMeshes.Count > 0) return;

        UnloadGpuMeshes();
        _uploadedTier = resolved;
        long totalVram = 0;

        foreach (var (id, asset) in _archive.Assets)
        {
            var lod = asset.GetLodForTier(resolved);
            var built = UploadLod(lod);
            if (built.IsValid)
            {
                _gpuMeshes[id] = built;
                totalVram += built.GpuVramBytes;
            }
        }

        _residentVramBytes = totalVram;
    }

    public bool TryGetMesh(string assetId, out BuiltSculptedMesh mesh)
    {
        if (!_disposed && _gpuMeshes.TryGetValue(assetId, out mesh) && mesh.IsValid)
            return true;

        mesh = default;
        return false;
    }

    public IEnumerable<string> GetLoadedAssetIds() => _gpuMeshes.Keys;

    private static BuiltSculptedMesh UploadLod(MeshLodData lod)
    {
        var vCount = lod.Vertices.Length;
        var tCount = lod.TriangleCount;
        if (vCount < 3 || tCount < 1)
            return default;

        var mesh = new Mesh(vCount, tCount);
        mesh.AllocVertices();
        mesh.AllocNormals();
        mesh.AllocTexCoords();
        mesh.AllocColors();
        mesh.AllocIndices();

        var verts = mesh.VerticesAs<Vector3>();
        var norms = mesh.NormalsAs<Vector3>();
        var uvs = mesh.TexCoordsAs<Vector2>();
        var cols = mesh.ColorsAs<Color>();
        var inds = mesh.IndicesAs<ushort>();

        for (var i = 0; i < vCount; i++)
        {
            var cv = lod.Vertices[i];
            verts[i] = cv.DecodePosition();
            norms[i] = cv.DecodeNormal();
            uvs[i] = cv.DecodeUv();
            cols[i] = new Color(cv.R, cv.G, cv.B, cv.A);
        }

        for (var i = 0; i < lod.Indices.Length; i++)
            inds[i] = lod.Indices[i];

        Raylib.UploadMesh(ref mesh, dynamic: false);

        var gpuBytes = ((long)vCount * 36L) + ((long)tCount * 3L * 2L);
        return new BuiltSculptedMesh
        {
            Mesh = mesh,
            VertexCount = vCount,
            TriangleCount = tCount,
            CompactCpuBytes = vCount * 16,
            GpuVramBytes = gpuBytes,
            BoundsMin = lod.BoundsMin,
            BoundsMax = lod.BoundsMax,
            IsValid = mesh.VaoId > 0,
        };
    }

    private void UnloadGpuMeshes()
    {
        foreach (var kv in _gpuMeshes)
        {
            var m = kv.Value;
            m.Dispose();
        }

        _gpuMeshes.Clear();
        _residentVramBytes = 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (ReferenceEquals(Active, this))
            Active = null;

        UnloadGpuMeshes();
        _archive = null;
    }
}

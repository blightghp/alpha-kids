using System.Text.Json;
using AlphaKids.Domain.Progress;
using AlphaKids.Domain.Toon;

namespace AlphaKids.Game.Toon;

/// <summary>
/// Rigs texturizados copiados para a saída (<c>Assets/Toon/rig/&lt;personagem&gt;.rig.json</c>; a arte é local e não sobe ao
/// repositório público). Lê cada arquivo uma vez e entrega instâncias com buffers próprios.
/// </summary>
public sealed class CharacterRigCatalog
{
    private readonly string _directory;
    private readonly Dictionary<string, (TexturedMeshRig2D Meshes, TexturedRigDocument Document)?> _entries =
        new(StringComparer.Ordinal);

    public CharacterRigCatalog(string? directory = null) => _directory = directory ?? DefaultDirectory;

    public static string DefaultDirectory => Path.Combine(AppContext.BaseDirectory, "Assets", "Toon", "rig");

    /// <summary>Personagem que dá voz à persona escolhida.</summary>
    public static string CharacterIdFor(VoicePersona persona) => persona switch
    {
        VoicePersona.LucasJovem => "lucas",
        VoicePersona.BiaSuave => "bia",
        _ => "lala",
    };

    public string PathFor(string characterId) => Path.Combine(_directory, characterId + ".rig.json");

    /// <summary>Instância nova do rig do personagem; <c>null</c> quando o arquivo falta ou é inválido.</summary>
    public TexturedCharacterRig? TryCreate(string characterId)
    {
        if (!ToonAtlasNaming.IsValidId(characterId))
            return null;

        if (!_entries.TryGetValue(characterId, out var entry))
        {
            entry = Read(PathFor(characterId));
            _entries[characterId] = entry;
        }

        return entry is { } found ? new TexturedCharacterRig(found.Meshes.CreateInstance(), found.Document) : null;
    }

    private static (TexturedMeshRig2D, TexturedRigDocument)? Read(string path)
    {
        if (!File.Exists(path))
            return null;

        try
        {
            var json = TexturedMeshRig2D.ReadRigText(path);
            var meshes = TexturedMeshRig2D.ParseJson(json);
            return (meshes, TexturedRigDocument.Parse(json, meshes));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            System.Diagnostics.Debug.WriteLine($"[Rig] {Path.GetFileName(path)} indisponível: {ex.Message}");
            return null;
        }
    }
}

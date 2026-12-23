using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Toon.Lala;

namespace AlphaKids.Game.Toon;

/// <summary>Osso do rig texturizado: pai (índice menor; <c>-1</c> só na raiz) e posição de repouso em unidades do rig.</summary>
public readonly record struct LalaRigBone(string Id, int Parent, Vector2 Bind);

/// <summary>IK de 2 ossos da asa distante (ombro → cotovelo → ponta), com o setor em radianos e o alcance relativo.</summary>
public readonly record struct LalaRigFarWingIk(
    int Upper,
    int Lower,
    int Tip,
    bool BendClockwise,
    float MinAngleRad,
    float MaxAngleRad,
    float MinReach,
    float MaxReach,
    float HalfLifeSeconds);

/// <summary>Ossos do topete e limites (radianos) usados para repassar a cadeia XPBD do domínio às malhas.</summary>
public readonly record struct LalaRigCrest(
    int Root,
    int Mid,
    int Tip,
    float MidLimitRad,
    float TipLimitRad,
    float LiteLimitRad);

/// <summary>Anexo de um slot: malha completa, malha leve (a própria completa quando não há) e região do atlas.</summary>
public sealed record LalaRigAttachment(string Name, int Mesh, int LiteMesh, string RegionId);

/// <summary>Posição na ordem de desenho (menor <paramref name="Order"/> = mais ao fundo) e os anexos aceitos.</summary>
public sealed record LalaRigSlot(string Id, int Order, IReadOnlyList<LalaRigAttachment> Attachments);

/// <summary>Comportamento nomeado (expressão + regras de duração e gatilho) tocado pelo <see cref="LalaSplashActor"/>.</summary>
public sealed record LalaRigClip(
    string Id,
    LalaExpression Expression,
    bool Loop,
    string? Trigger,
    bool WhileSpeaking,
    float MaxSeconds,
    float DurationSeconds,
    float FirstDelaySeconds,
    float RepeatSeconds,
    string? PointTarget);

/// <summary>
/// Metadados do rig texturizado da Lalá (ossos, IK, topete, poleiro, slots, estados e clipes), lidos do mesmo texto do
/// <c>lala.rig.json</c> que o <see cref="TexturedMeshRig2D"/> interpreta e conferidos contra as malhas. Imutável.
/// </summary>
public sealed class LalaRigDocument
{
    public const int SupportedSchemaVersion = 1;

    /// <summary>Estado de um slot que a expressão esconde.</summary>
    public const int HiddenAttachment = -1;

    /// <summary>Estado <c>"base"</c> da cabeça: o bico aberto ou fechado é escolhido pela sincronia labial.</summary>
    public const int LipSyncAttachment = -2;

    private const string LipSyncName = "base";
    private const float DegToRad = MathF.PI / 180f;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly int[][] _states;
    private readonly LalaRigBone[] _bones;
    private readonly LalaRigSlot[] _slots;
    private readonly LalaRigClip[] _clips;

    private LalaRigDocument(
        string atlasContext,
        string perchRegionId,
        LalaRigBone[] bones,
        LalaRigFarWingIk farWing,
        LalaRigCrest crest,
        LalaRigSlot[] slots,
        int[][] states,
        LalaRigClip[] clips,
        LalaRigClip idleClip)
    {
        AtlasContext = atlasContext;
        PerchRegionId = perchRegionId;
        _bones = bones;
        FarWing = farWing;
        Crest = crest;
        _slots = slots;
        _states = states;
        _clips = clips;
        IdleClip = idleClip;
        TimerClip = Array.Find(clips, c => string.Equals(c.Trigger, "timer", StringComparison.Ordinal));

        HeadSlot = FindSlot("head");
        TorsoSlot = FindSlot("torso");
        EyelidSlot = FindSlot("eyelid");
        FarWingSlot = FindSlot("wing_far");
        BaseOpenAttachment = FindAttachment(HeadSlot, "base_open");
        BaseClosedAttachment = FindAttachment(HeadSlot, "base_closed");
        EyelidAttachment = FindAttachment(EyelidSlot, "closed");
        FarWingPointAttachment = FindAttachment(FarWingSlot, "point");
        FarWingOpenAttachment = FindAttachment(FarWingSlot, "open");
    }

    public string AtlasContext { get; }
    public string PerchRegionId { get; }
    public IReadOnlyList<LalaRigBone> Bones => _bones;
    public LalaRigFarWingIk FarWing { get; }
    public LalaRigCrest Crest { get; }

    /// <summary>Slots em ordem de desenho (fundo primeiro).</summary>
    public IReadOnlyList<LalaRigSlot> Slots => _slots;

    public IReadOnlyList<LalaRigClip> Clips => _clips;

    /// <summary>Clipe em laço para o qual todos os outros voltam.</summary>
    public LalaRigClip IdleClip { get; }

    /// <summary>Clipe disparado por tempo (apontar o botão principal); <c>null</c> se o rig não tiver um.</summary>
    public LalaRigClip? TimerClip { get; }

    public int HeadSlot { get; }
    public int TorsoSlot { get; }
    public int EyelidSlot { get; }
    public int FarWingSlot { get; }
    public int BaseOpenAttachment { get; }
    public int BaseClosedAttachment { get; }
    public int EyelidAttachment { get; }
    public int FarWingPointAttachment { get; }
    public int FarWingOpenAttachment { get; }

    /// <summary>
    /// Anexo do slot no estado da expressão: índice em <see cref="LalaRigSlot.Attachments"/>,
    /// <see cref="HiddenAttachment"/> ou <see cref="LipSyncAttachment"/> (0 B alocados).
    /// </summary>
    public int GetStateAttachment(LalaExpression expression, int slotIndex) => _states[(int)expression][slotIndex];

    public bool TryGetClip(string clipId, out LalaRigClip clip)
    {
        foreach (var candidate in _clips)
        {
            if (string.Equals(candidate.Id, clipId, StringComparison.Ordinal))
            {
                clip = candidate;
                return true;
            }
        }

        clip = null!;
        return false;
    }

    /// <summary>Interpreta e valida os metadados; <paramref name="meshes"/> são as malhas lidas do mesmo texto.</summary>
    /// <exception cref="InvalidDataException">Conteúdo ausente, inconsistente ou fora do contrato.</exception>
    public static LalaRigDocument Parse(string json, TexturedMeshRig2D meshes)
    {
        ArgumentNullException.ThrowIfNull(meshes);
        if (string.IsNullOrWhiteSpace(json) || json.Length > TexturedMeshRig2D.MaxRigJsonBytes)
            throw Invalid("conteúdo vazio ou acima do limite");

        var dto = JsonSerializer.Deserialize<DocumentDto>(json, JsonOpts) ?? throw Invalid("JSON vazio");
        if (dto.SchemaVersion != SupportedSchemaVersion)
            throw Invalid($"schemaVersion {dto.SchemaVersion} não suportada");
        if (!string.Equals(dto.RigId, meshes.RigId, StringComparison.Ordinal))
            throw Invalid("rigId diferente do das malhas");
        if (!ToonAtlasNaming.IsValidId(dto.AtlasContext))
            throw Invalid("atlasContext inválido");
        if (!ToonAtlasNaming.IsValidId(dto.Perch?.Region))
            throw Invalid("região do poleiro inválida");

        var bones = ParseBones(dto, meshes);
        var slots = ParseSlots(dto.Slots, meshes);
        var clips = ParseClips(dto.Clips);
        var idle = Array.Find(clips, c => c.Loop) ?? throw Invalid("falta o clipe em laço (idle)");
        var document = new LalaRigDocument(
            dto.AtlasContext!,
            dto.Perch!.Region!,
            bones,
            ParseFarWing(dto.Ik?.FarWing, bones),
            ParseCrest(dto.Crest, bones),
            slots,
            ParseStates(dto.States, slots),
            clips,
            idle);

        document.ValidateLipSync();
        return document;
    }

    private int FindSlot(string id) => Array.FindIndex(_slots, s => string.Equals(s.Id, id, StringComparison.Ordinal));

    private int FindAttachment(int slotIndex, string name)
    {
        if (slotIndex < 0)
            return HiddenAttachment;

        var attachments = _slots[slotIndex].Attachments;
        for (var i = 0; i < attachments.Count; i++)
        {
            if (string.Equals(attachments[i].Name, name, StringComparison.Ordinal))
                return i;
        }

        return HiddenAttachment;
    }

    // "base" só vale para a cabeça e exige os dois bicos
    private void ValidateLipSync()
    {
        foreach (var state in _states)
        {
            for (var s = 0; s < state.Length; s++)
            {
                if (state[s] == LipSyncAttachment
                    && (s != HeadSlot || BaseOpenAttachment < 0 || BaseClosedAttachment < 0))
                {
                    throw Invalid("o estado 'base' exige a cabeça com base_open e base_closed");
                }
            }
        }
    }

    private static LalaRigBone[] ParseBones(DocumentDto dto, TexturedMeshRig2D meshes)
    {
        var source = dto.Bones;
        if (source is null || source.Length != dto.BoneCount || dto.BoneCount != meshes.BoneCount
            || source.Length < LalaSkeleton2D.BoneCount)
        {
            throw Invalid("boneCount inconsistente");
        }

        var bones = new LalaRigBone[source.Length];
        for (var i = 0; i < source.Length; i++)
        {
            var b = source[i];
            if (b is null || string.IsNullOrWhiteSpace(b.Id) || b.Bind is not { Length: 2 }
                || !float.IsFinite(b.Bind[0]) || !float.IsFinite(b.Bind[1]))
            {
                throw Invalid($"osso {i} incompleto");
            }

            var parentOk = i == 0 ? b.Parent == -1 : (uint)b.Parent < (uint)i;
            if (!parentOk)
                throw Invalid($"osso '{b.Id}' precisa ter um pai de índice menor");

            // Os primeiros ossos espelham o esqueleto do domínio: o ator repassa as rotações por índice
            if (i < LalaSkeleton2D.BoneCount && b.Parent != LalaSkeleton2D.GetParentIndex((LalaBoneId)i))
                throw Invalid($"osso '{b.Id}' diverge do esqueleto canônico");

            bones[i] = new LalaRigBone(b.Id, b.Parent, new Vector2(b.Bind[0], b.Bind[1]));
        }

        return bones;
    }

    private static LalaRigFarWingIk ParseFarWing(FarWingDto? ik, LalaRigBone[] bones)
    {
        if (ik is null
            || (uint)ik.Upper >= (uint)bones.Length || (uint)ik.Lower >= (uint)bones.Length || (uint)ik.Tip >= (uint)bones.Length
            || bones[ik.Lower].Parent != ik.Upper || bones[ik.Tip].Parent != ik.Lower
            || Vector2.Distance(bones[ik.Upper].Bind, bones[ik.Lower].Bind) < 1f
            || Vector2.Distance(bones[ik.Lower].Bind, bones[ik.Tip].Bind) < 1f)
        {
            throw Invalid("cadeia de IK da asa inválida");
        }

        if (!(ik.MinAngleDeg >= -180f && ik.MaxAngleDeg <= 180f && ik.MinAngleDeg <= ik.MaxAngleDeg)
            || !(ik.MinReach > 0f && ik.MaxReach <= 1f && ik.MinReach <= ik.MaxReach)
            || !(ik.HalfLifeSeconds > 0f && ik.HalfLifeSeconds <= 2f))
        {
            throw Invalid("limites do IK da asa inválidos");
        }

        return new LalaRigFarWingIk(
            ik.Upper,
            ik.Lower,
            ik.Tip,
            ik.BendClockwise,
            ik.MinAngleDeg * DegToRad,
            ik.MaxAngleDeg * DegToRad,
            ik.MinReach,
            ik.MaxReach,
            ik.HalfLifeSeconds);
    }

    private static LalaRigCrest ParseCrest(CrestDto? crest, LalaRigBone[] bones)
    {
        if (crest is null
            || (uint)crest.Root >= (uint)bones.Length || (uint)crest.Mid >= (uint)bones.Length
            || (uint)crest.Tip >= (uint)bones.Length
            || bones[crest.Mid].Parent != crest.Root || bones[crest.Tip].Parent != crest.Mid)
        {
            throw Invalid("cadeia do topete inválida");
        }

        if (!(crest.MidLimitDeg >= 0f && crest.MidLimitDeg <= 90f)
            || !(crest.TipLimitDeg >= 0f && crest.TipLimitDeg <= 90f)
            || !(crest.LiteLimitDeg >= 0f && crest.LiteLimitDeg <= 90f))
        {
            throw Invalid("limites do topete inválidos");
        }

        return new LalaRigCrest(
            crest.Root,
            crest.Mid,
            crest.Tip,
            crest.MidLimitDeg * DegToRad,
            crest.TipLimitDeg * DegToRad,
            crest.LiteLimitDeg * DegToRad);
    }

    private static LalaRigSlot[] ParseSlots(SlotDto?[]? source, TexturedMeshRig2D meshes)
    {
        if (source is null || source.Length == 0)
            throw Invalid("nenhum slot");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var slots = new List<LalaRigSlot>(source.Length);
        foreach (var slot in source)
        {
            if (slot is null || string.IsNullOrWhiteSpace(slot.Id) || !ids.Add(slot.Id)
                || slot.Attachments is null || slot.Attachments.Count == 0)
            {
                throw Invalid("slot sem id único ou sem anexos");
            }

            var attachments = new List<LalaRigAttachment>(slot.Attachments.Count);
            foreach (var (name, a) in slot.Attachments)
            {
                if (a?.Mesh is null || !ToonAtlasNaming.IsValidId(a.Region))
                    throw Invalid($"anexo '{slot.Id}/{name}' incompleto");

                var mesh = meshes.FindMeshIndex(a.Mesh);
                var lite = a.LiteMesh is null ? mesh : meshes.FindMeshIndex(a.LiteMesh);
                if (mesh < 0 || lite < 0)
                    throw Invalid($"anexo '{slot.Id}/{name}' cita malha inexistente");

                attachments.Add(new LalaRigAttachment(name, mesh, lite, a.Region!));
            }

            slots.Add(new LalaRigSlot(slot.Id, slot.Order, attachments));
        }

        return [.. slots.OrderBy(s => s.Order)];
    }

    // Uma linha por expressão do domínio; cada slot recebe o índice do anexo, "escondido" ou "sincronia labial"
    private static int[][] ParseStates(Dictionary<string, Dictionary<string, string?>?>? source, LalaRigSlot[] slots)
    {
        if (source is null)
            throw Invalid("sem estados");

        var expressions = Enum.GetValues<LalaExpression>();
        var states = new int[expressions.Length][];
        foreach (var expression in expressions)
        {
            if (!source.TryGetValue(expression.ToString(), out var entries) || entries is null)
                throw Invalid($"falta o estado '{expression}'");

            var row = new int[slots.Length];
            Array.Fill(row, HiddenAttachment);
            foreach (var (slotId, name) in entries)
            {
                var s = Array.FindIndex(slots, x => string.Equals(x.Id, slotId, StringComparison.Ordinal));
                if (s < 0)
                    throw Invalid($"estado '{expression}' cita o slot inexistente '{slotId}'");

                if (string.Equals(name, LipSyncName, StringComparison.Ordinal))
                {
                    row[s] = LipSyncAttachment;
                    continue;
                }

                var index = -1;
                for (var i = 0; i < slots[s].Attachments.Count; i++)
                {
                    if (string.Equals(slots[s].Attachments[i].Name, name, StringComparison.Ordinal))
                        index = i;
                }

                row[s] = index >= 0 ? index : throw Invalid($"estado '{expression}' cita o anexo inexistente '{slotId}/{name}'");
            }

            states[(int)expression] = row;
        }

        return states;
    }

    private static LalaRigClip[] ParseClips(ClipDto?[]? source)
    {
        if (source is null || source.Length == 0)
            throw Invalid("sem clipes");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var expressions = Enum.GetValues<LalaExpression>();
        var clips = new LalaRigClip[source.Length];
        for (var i = 0; i < source.Length; i++)
        {
            var c = source[i];
            if (c is null || string.IsNullOrWhiteSpace(c.Id) || !ids.Add(c.Id))
                throw Invalid("clipe sem id único");

            var found = Array.FindIndex(expressions, e => string.Equals(e.ToString(), c.Expression, StringComparison.Ordinal));
            if (found < 0)
                throw Invalid($"clipe '{c.Id}' com expressão desconhecida");

            if (!IsSeconds(c.MaxSeconds) || !IsSeconds(c.DurationSeconds)
                || !IsSeconds(c.FirstDelaySeconds) || !IsSeconds(c.RepeatSeconds))
            {
                throw Invalid($"clipe '{c.Id}' com tempo inválido");
            }

            // Todo clipe que não é laço precisa acabar; o de tempo precisa de intervalo
            if (!c.Loop && c.DurationSeconds <= 0f && c.MaxSeconds <= 0f)
                throw Invalid($"clipe '{c.Id}' sem duração");
            if (string.Equals(c.Trigger, "timer", StringComparison.Ordinal) && (c.Loop || c.RepeatSeconds <= 0f))
                throw Invalid($"clipe de tempo '{c.Id}' sem repeatSeconds");

            clips[i] = new LalaRigClip(
                c.Id,
                expressions[found],
                c.Loop,
                c.Trigger,
                c.WhileSpeaking,
                c.MaxSeconds,
                c.DurationSeconds,
                c.FirstDelaySeconds,
                c.RepeatSeconds,
                c.PointTarget);
        }

        return clips;
    }

    private static bool IsSeconds(float value) => float.IsFinite(value) && value >= 0f;

    private static InvalidDataException Invalid(string reason) => new($"lala.rig.json inválido: {reason}.");

    private sealed class DocumentDto
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; }
        [JsonPropertyName("rigId")] public string? RigId { get; set; }
        [JsonPropertyName("atlasContext")] public string? AtlasContext { get; set; }
        [JsonPropertyName("boneCount")] public int BoneCount { get; set; }
        [JsonPropertyName("bones")] public BoneDto?[]? Bones { get; set; }
        [JsonPropertyName("ik")] public IkDto? Ik { get; set; }
        [JsonPropertyName("crest")] public CrestDto? Crest { get; set; }
        [JsonPropertyName("perch")] public PerchDto? Perch { get; set; }
        [JsonPropertyName("slots")] public SlotDto?[]? Slots { get; set; }
        [JsonPropertyName("states")] public Dictionary<string, Dictionary<string, string?>?>? States { get; set; }
        [JsonPropertyName("clips")] public ClipDto?[]? Clips { get; set; }
    }

    private sealed class BoneDto
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("parent")] public int Parent { get; set; }
        [JsonPropertyName("bind")] public float[]? Bind { get; set; }
    }

    private sealed class IkDto
    {
        [JsonPropertyName("farWing")] public FarWingDto? FarWing { get; set; }
    }

    private sealed class FarWingDto
    {
        [JsonPropertyName("upper")] public int Upper { get; set; }
        [JsonPropertyName("lower")] public int Lower { get; set; }
        [JsonPropertyName("tip")] public int Tip { get; set; }
        [JsonPropertyName("bendClockwise")] public bool BendClockwise { get; set; }
        [JsonPropertyName("minAngleDeg")] public float MinAngleDeg { get; set; }
        [JsonPropertyName("maxAngleDeg")] public float MaxAngleDeg { get; set; }
        [JsonPropertyName("minReach")] public float MinReach { get; set; }
        [JsonPropertyName("maxReach")] public float MaxReach { get; set; }
        [JsonPropertyName("halfLifeSeconds")] public float HalfLifeSeconds { get; set; }
    }

    private sealed class CrestDto
    {
        [JsonPropertyName("root")] public int Root { get; set; }
        [JsonPropertyName("mid")] public int Mid { get; set; }
        [JsonPropertyName("tip")] public int Tip { get; set; }
        [JsonPropertyName("midLimitDeg")] public float MidLimitDeg { get; set; }
        [JsonPropertyName("tipLimitDeg")] public float TipLimitDeg { get; set; }
        [JsonPropertyName("liteLimitDeg")] public float LiteLimitDeg { get; set; }
    }

    private sealed class PerchDto
    {
        [JsonPropertyName("region")] public string? Region { get; set; }
    }

    private sealed class SlotDto
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("order")] public int Order { get; set; }
        [JsonPropertyName("attachments")] public Dictionary<string, AttachmentDto?>? Attachments { get; set; }
    }

    private sealed class AttachmentDto
    {
        [JsonPropertyName("mesh")] public string? Mesh { get; set; }
        [JsonPropertyName("liteMesh")] public string? LiteMesh { get; set; }
        [JsonPropertyName("region")] public string? Region { get; set; }
    }

    private sealed class ClipDto
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("expression")] public string? Expression { get; set; }
        [JsonPropertyName("loop")] public bool Loop { get; set; }
        [JsonPropertyName("trigger")] public string? Trigger { get; set; }
        [JsonPropertyName("whileSpeaking")] public bool WhileSpeaking { get; set; }
        [JsonPropertyName("maxSeconds")] public float MaxSeconds { get; set; }
        [JsonPropertyName("durationSeconds")] public float DurationSeconds { get; set; }
        [JsonPropertyName("firstDelaySeconds")] public float FirstDelaySeconds { get; set; }
        [JsonPropertyName("repeatSeconds")] public float RepeatSeconds { get; set; }
        [JsonPropertyName("pointTarget")] public string? PointTarget { get; set; }
    }
}

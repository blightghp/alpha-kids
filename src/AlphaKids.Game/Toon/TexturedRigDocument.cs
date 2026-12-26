using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using AlphaKids.Domain.Toon;
using AlphaKids.Domain.Toon.Lala;

namespace AlphaKids.Game.Toon;

/// <summary>Quem move os ossos de um rig texturizado.</summary>
public enum RigDriver : byte
{
    /// <summary>Os primeiros ossos espelham o esqueleto do domínio (Lalá): cauda, tronco, cabeça, asas e topete.</summary>
    DomainSkeleton = 0,

    /// <summary>Ossos nomeados por papel e poses por expressão (personagens humanos: Lucas e os próximos).</summary>
    Poses = 1,
}

/// <summary>Osso: pai (índice menor; <c>-1</c> só na raiz) e posição de repouso em unidades do rig.</summary>
public readonly record struct RigBone(string Id, int Parent, Vector2 Bind);

/// <summary>IK de 2 ossos para apontar (ombro → cotovelo → ponta), com o setor em radianos e o alcance relativo.</summary>
/// <param name="Slot">Slot cujo anexo liga o apontar (asa distante da Lalá, mão do Lucas).</param>
/// <param name="Attachment">Anexo do slot que aponta.</param>
/// <param name="Fallback">Anexo usado sem alvo (ou quando ele levaria os dedos à zona protegida); <c>-1</c> esconde.</param>
/// <param name="AimRad">Direção do dedo no repouso: quando presente, a mão gira para mirar o alvo.</param>
/// <param name="TipLength">Comprimento além da ponta (os dedos), usado para não invadir a zona de leitura.</param>
public readonly record struct RigPointIk(
    int Upper,
    int Lower,
    int Tip,
    bool BendClockwise,
    float MinAngleRad,
    float MaxAngleRad,
    float MinReach,
    float MaxReach,
    float HalfLifeSeconds,
    int Slot,
    int Attachment,
    int Fallback,
    float? AimRad,
    float TipLength);

/// <summary>Ossos do topete e limites (radianos) usados para repassar a cadeia XPBD do domínio às malhas.</summary>
public readonly record struct RigCrest(
    int Root,
    int Mid,
    int Tip,
    float MidLimitRad,
    float TipLimitRad,
    float LiteLimitRad);

/// <summary>Ajuste de um osso enquanto o anexo está visível (ex.: o chapéu acompanhando uma cabeça desenhada inclinada).</summary>
public readonly record struct RigBoneAdjust(int Bone, float RotationRad, Vector2 Offset);

/// <summary>Anexo de um slot: malha completa, malha leve (a própria completa quando não há) e região do atlas.</summary>
public sealed record RigAttachment(string Name, int Mesh, int LiteMesh, string RegionId, RigBoneAdjust? Adjust = null);

/// <summary>Posição na ordem de desenho (menor <paramref name="Order"/> = mais ao fundo) e os anexos aceitos.</summary>
public sealed record RigSlot(string Id, int Order, IReadOnlyList<RigAttachment> Attachments);

/// <summary>Comportamento nomeado (expressão + regras de duração e gatilho) tocado pelos atores.</summary>
public sealed record RigClip(
    string Id,
    LalaExpression Expression,
    bool Loop,
    string? Trigger,
    bool WhileSpeaking,
    float MaxSeconds,
    float DurationSeconds,
    float FirstDelaySeconds,
    float RepeatSeconds,
    string? PointTarget)
{
    /// <summary>Anexo por slot que o clipe troca enquanto toca (<c>null</c>: nenhum); ver <see cref="TexturedRigDocument.NoOverride"/>.</summary>
    internal int[]? Overrides { get; init; }
}

/// <summary>Nível da boca/bico: o anexo e as amplitudes para abrir nele e para voltar ao anterior.</summary>
public readonly record struct RigLipLevel(int Attachment, float OpenAt, float CloseAt);

/// <summary>Movimento dos rigs com <see cref="RigDriver.Poses"/> (ossos por índice, ângulos em radianos).</summary>
internal sealed record RigMotion(
    int[] BreathBones,
    int[] BreathLiteBones,
    float BreathScale,
    float HopScale,
    float ChestLeanGain,
    float HeadTiltGain,
    int[] GestureBones,
    float[] GestureRad,
    float GestureFrequency,
    float PoseHalfLifeSeconds);

/// <summary>
/// Metadados de um rig texturizado (ossos, papéis, IK, sincronia labial, piscada, poses, slots, estados e clipes), lidos
/// do mesmo texto do <c>*.rig.json</c> que o <see cref="TexturedMeshRig2D"/> interpreta e conferidos contra as malhas.
/// Imutável depois de <see cref="Parse"/>.
/// </summary>
public sealed class TexturedRigDocument
{
    public const int SupportedSchemaVersion = 1;

    /// <summary>Estado de um slot que a expressão esconde.</summary>
    public const int HiddenAttachment = -1;

    /// <summary>Estado <c>"base"</c>/<c>"lip"</c>: o desenho da boca (ou bico) é escolhido pela sincronia labial.</summary>
    public const int LipSyncAttachment = -2;

    /// <summary>Slot que um visual ou clipe não altera.</summary>
    public const int NoOverride = -3;

    private const float DegToRad = MathF.PI / 180f;
    private const float DefaultLipHoldSeconds = 0.07f;
    private const int MaxSlots = 64;
    private const int MaxAttachmentsPerSlot = 64;
    private const int MaxClips = 32;
    private const int MaxLipLevels = 8;
    private const int MaxLooks = 8;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly LalaExpression[] Expressions = Enum.GetValues<LalaExpression>();

    // Padrões da Lalá, cujo rig não declara lip-sync, piscada nem caixas de toque
    private static readonly string[] DefaultHitSlots = ["tail", "legs", "torso", "head", "wing_near", "wing_near_under"];

    private readonly Dictionary<string, int[]> _looks = new(StringComparer.Ordinal);
    private RigBone[] _bones = [];
    private RigSlot[] _slots = [];
    private RigClip[] _clips = [];
    private int[][] _states = [];
    private int[] _lipRest = [];
    private float[][] _poses = [];
    private bool[] _blinkAllowed = [];
    private bool[] _tiltAllowed = [];
    private bool[] _hitSlot = [];
    private RigLipLevel[] _lipLevels = [];

    private TexturedRigDocument()
    {
    }

    public RigDriver Driver { get; private set; }

    /// <summary>Visuais alternativos declarados em <c>looks</c> (acessórios que o estado normal não mostra).</summary>
    public IReadOnlyCollection<string> LookIds => _looks.Keys;

    internal int[]? LookOverrides(string lookId) => _looks.GetValueOrDefault(lookId);
    public string AtlasContext { get; private set; } = string.Empty;

    /// <summary>Região do poleiro (só a Lalá); vazia quando o rig não declara.</summary>
    public string PerchRegionId { get; private set; } = string.Empty;

    public IReadOnlyList<RigBone> Bones => _bones;

    /// <summary>Slots em ordem de desenho (fundo primeiro).</summary>
    public IReadOnlyList<RigSlot> Slots => _slots;

    public IReadOnlyList<RigClip> Clips => _clips;

    /// <summary>Clipe em laço para o qual todos os outros voltam.</summary>
    public RigClip IdleClip { get; private set; } = null!;

    /// <summary>Clipe disparado por tempo (apontar o botão principal); <c>null</c> se o rig não tiver um.</summary>
    public RigClip? TimerClip { get; private set; }

    public RigPointIk? PointIk { get; private set; }

    /// <summary>Anexo "open" do slot do apontar (asas abertas da Lalá); <c>-1</c> quando não há.</summary>
    public int PointOpenAttachment { get; private set; } = HiddenAttachment;

    public RigCrest? Crest { get; private set; }

    public int HeadSlot { get; private set; } = HiddenAttachment;
    public int TorsoSlot { get; private set; } = HiddenAttachment;

    /// <summary>Slot da sincronia labial; <c>-1</c> quando o rig não tem boca articulada.</summary>
    public int LipSlot { get; private set; } = HiddenAttachment;

    public float LipHoldSeconds { get; private set; } = DefaultLipHoldSeconds;

    /// <summary>Slot da pálpebra; <c>-1</c> quando o rig não pisca.</summary>
    public int BlinkSlot { get; private set; } = HiddenAttachment;

    public int BlinkAttachment { get; private set; } = HiddenAttachment;

    internal int RootBone { get; private set; }
    internal int ChestBone { get; private set; }
    internal int HeadBone { get; private set; }
    internal RigMotion? Motion { get; private set; }
    internal ReadOnlySpan<RigLipLevel> LipLevels => _lipLevels;

    /// <summary>
    /// Anexo do slot no estado da expressão: índice em <see cref="RigSlot.Attachments"/>,
    /// <see cref="HiddenAttachment"/> ou <see cref="LipSyncAttachment"/> (0 B alocados).
    /// </summary>
    public int GetStateAttachment(LalaExpression expression, int slotIndex) => _states[(int)expression][slotIndex];

    /// <summary>Anexo da boca no nível pedido (no silêncio vale o desenho de repouso da expressão).</summary>
    public int GetLipAttachment(LalaExpression expression, int level) =>
        level <= 0 && _lipRest[(int)expression] >= 0 ? _lipRest[(int)expression] : _lipLevels[Math.Max(0, level)].Attachment;

    internal bool IsBlinkAllowed(LalaExpression expression) => _blinkAllowed[(int)expression];
    internal bool IsHeadTiltAllowed(LalaExpression expression) => _tiltAllowed[(int)expression];
    internal bool IsHitSlot(int slotIndex) => _hitSlot[slotIndex];

    /// <summary>Rotação local (radianos) de cada osso na expressão.</summary>
    internal ReadOnlySpan<float> PoseOf(LalaExpression expression) => _poses[(int)expression];

    public bool TryGetClip(string clipId, out RigClip clip)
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
    public static TexturedRigDocument Parse(string json, TexturedMeshRig2D meshes)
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

        var document = new TexturedRigDocument
        {
            AtlasContext = dto.AtlasContext!,
            Driver = dto.Driver switch
            {
                null or "domainSkeleton" => RigDriver.DomainSkeleton,
                "poses" => RigDriver.Poses,
                _ => throw Invalid($"driver '{dto.Driver}' desconhecido"),
            },
        };

        document.ReadBones(dto, meshes);
        document.ReadPerchAndRoles(dto);
        document.ReadSlots(dto.Slots, meshes);
        document.ReadLipSync(dto.LipSync);
        document.ReadStates(dto.States);
        document.ReadLooks(dto.Looks);
        document.ReadBlink(dto.Blink);
        document.ReadPointIk(dto.Ik);
        if (document.Driver == RigDriver.DomainSkeleton)
            document.Crest = document.ReadCrest(dto.Crest);
        document.ReadMotion(dto.Motion);
        document.ReadPoses(dto.Poses);
        document.ReadHitSlots(dto.HitSlots);
        document.ReadClips(dto.Clips);
        return document;
    }

    private int FindSlot(string? id) =>
        id is null ? HiddenAttachment : Array.FindIndex(_slots, s => string.Equals(s.Id, id, StringComparison.Ordinal));

    private int FindAttachment(int slotIndex, string? name)
    {
        if (slotIndex < 0 || name is null)
            return HiddenAttachment;

        var attachments = _slots[slotIndex].Attachments;
        for (var i = 0; i < attachments.Count; i++)
        {
            if (string.Equals(attachments[i].Name, name, StringComparison.Ordinal))
                return i;
        }

        return HiddenAttachment;
    }

    private int FindBone(string? id)
    {
        var index = id is null ? -1 : Array.FindIndex(_bones, b => string.Equals(b.Id, id, StringComparison.Ordinal));
        return index >= 0 ? index : throw Invalid($"osso '{id}' inexistente");
    }

    private void ReadBones(DocumentDto dto, TexturedMeshRig2D meshes)
    {
        var source = dto.Bones;
        var minimum = Driver == RigDriver.DomainSkeleton ? LalaSkeleton2D.BoneCount : 1;
        if (source is null || source.Length != dto.BoneCount || dto.BoneCount != meshes.BoneCount || source.Length < minimum)
            throw Invalid("boneCount inconsistente");

        var bones = new RigBone[source.Length];
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < source.Length; i++)
        {
            var b = source[i];
            if (b is null || string.IsNullOrWhiteSpace(b.Id) || !ids.Add(b.Id) || b.Bind is not { Length: 2 }
                || !float.IsFinite(b.Bind[0]) || !float.IsFinite(b.Bind[1]))
            {
                throw Invalid($"osso {i} incompleto");
            }

            var parentOk = i == 0 ? b.Parent == -1 : (uint)b.Parent < (uint)i;
            if (!parentOk)
                throw Invalid($"osso '{b.Id}' precisa ter um pai de índice menor");

            // Os primeiros ossos espelham o esqueleto do domínio: o movimento é repassado por índice
            if (Driver == RigDriver.DomainSkeleton && i < LalaSkeleton2D.BoneCount
                && b.Parent != LalaSkeleton2D.GetParentIndex((LalaBoneId)i))
            {
                throw Invalid($"osso '{b.Id}' diverge do esqueleto canônico");
            }

            bones[i] = new RigBone(b.Id, b.Parent, new Vector2(b.Bind[0], b.Bind[1]));
        }

        _bones = bones;
    }

    private void ReadPerchAndRoles(DocumentDto dto)
    {
        var region = dto.Perch?.Region;
        if (Driver == RigDriver.DomainSkeleton && !ToonAtlasNaming.IsValidId(region))
            throw Invalid("região do poleiro inválida");
        PerchRegionId = ToonAtlasNaming.IsValidId(region) ? region! : string.Empty;

        if (Driver == RigDriver.DomainSkeleton)
        {
            RootBone = (int)LalaBoneId.RootGroundPivot;
            ChestBone = (int)LalaBoneId.SpineChest;
            HeadBone = (int)LalaBoneId.Head;
            return;
        }

        var roles = dto.Roles ?? throw Invalid("sem papéis (roles)");
        RootBone = Role(roles, "root");
        ChestBone = Role(roles, "chest");
        HeadBone = Role(roles, "head");
    }

    private int Role(Dictionary<string, string?> roles, string name) =>
        roles.TryGetValue(name, out var bone) ? FindBone(bone) : throw Invalid($"falta o papel '{name}'");

    private void ReadSlots(SlotDto?[]? source, TexturedMeshRig2D meshes)
    {
        if (source is null || source.Length == 0 || source.Length > MaxSlots)
            throw Invalid("lista de slots vazia ou acima do limite");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var slots = new List<RigSlot>(source.Length);
        foreach (var slot in source)
        {
            if (slot is null || string.IsNullOrWhiteSpace(slot.Id) || !ids.Add(slot.Id)
                || slot.Attachments is null || slot.Attachments.Count == 0 || slot.Attachments.Count > MaxAttachmentsPerSlot)
            {
                throw Invalid("slot sem id único ou sem anexos");
            }

            var attachments = new List<RigAttachment>(slot.Attachments.Count);
            foreach (var (name, a) in slot.Attachments)
            {
                if (a?.Mesh is null || !ToonAtlasNaming.IsValidId(a.Region))
                    throw Invalid($"anexo '{slot.Id}/{name}' incompleto");

                var mesh = meshes.FindMeshIndex(a.Mesh);
                var lite = a.LiteMesh is null ? mesh : meshes.FindMeshIndex(a.LiteMesh);
                if (mesh < 0 || lite < 0)
                    throw Invalid($"anexo '{slot.Id}/{name}' cita malha inexistente");

                attachments.Add(new RigAttachment(name, mesh, lite, a.Region!, ReadAdjust(a.BoneAdjust)));
            }

            slots.Add(new RigSlot(slot.Id, slot.Order, attachments));
        }

        _slots = [.. slots.OrderBy(s => s.Order)];
        HeadSlot = FindSlot("head");
        TorsoSlot = FindSlot("torso");
    }

    private RigBoneAdjust? ReadAdjust(AdjustDto? adjust)
    {
        if (adjust is null)
            return null;

        if (!IsWithin(adjust.RotationDeg, -90f, 90f) || adjust.Offset is not { Length: 2 }
            || !IsWithin(adjust.Offset[0], -200f, 200f) || !IsWithin(adjust.Offset[1], -200f, 200f))
        {
            throw Invalid("boneAdjust inválido");
        }

        return new RigBoneAdjust(
            FindBone(adjust.Bone), adjust.RotationDeg * DegToRad, new Vector2(adjust.Offset[0], adjust.Offset[1]));
    }

    private void ReadLipSync(LipSyncDto? lip)
    {
        if (lip is null)
        {
            // Lalá: a cabeça com o bico fechado e o aberto
            var head = HeadSlot;
            var closed = FindAttachment(head, "base_closed");
            var open = FindAttachment(head, "base_open");
            if (closed >= 0 && open >= 0)
            {
                LipSlot = head;
                _lipLevels = [new RigLipLevel(closed, 0f, 0f), new RigLipLevel(open, 0.45f, 0.30f)];
            }

            return;
        }

        var slot = FindSlot(lip.Slot);
        if (slot < 0 || lip.Levels is null || lip.Levels.Length < 2 || lip.Levels.Length > MaxLipLevels)
            throw Invalid("lipSync sem slot ou sem níveis");

        var levels = new RigLipLevel[lip.Levels.Length];
        for (var i = 0; i < levels.Length; i++)
        {
            var level = lip.Levels[i];
            var attachment = FindAttachment(slot, level?.Attachment);
            if (level is null || attachment < 0)
                throw Invalid("lipSync cita um anexo inexistente");

            if (i > 0 && !(level.Close > 0f && level.Close <= level.Open && level.Open <= 1f && level.Open > levels[i - 1].OpenAt))
                throw Invalid("limiares do lipSync fora de ordem");

            levels[i] = i == 0 ? new RigLipLevel(attachment, 0f, 0f) : new RigLipLevel(attachment, level.Open, level.Close);
        }

        if (!IsWithin(lip.HoldSeconds, 0f, 1f))
            throw Invalid("holdSeconds do lipSync inválido");

        LipSlot = slot;
        LipHoldSeconds = lip.HoldSeconds > 0f ? lip.HoldSeconds : DefaultLipHoldSeconds;
        _lipLevels = levels;
    }

    // Uma linha por expressão do domínio; cada slot recebe o índice do anexo, "escondido" ou "sincronia labial"
    private void ReadStates(Dictionary<string, Dictionary<string, string?>?>? source)
    {
        if (source is null)
            throw Invalid("sem estados");

        var states = new int[Expressions.Length][];
        var lipRest = new int[Expressions.Length];
        foreach (var expression in Expressions)
        {
            if (!source.TryGetValue(expression.ToString(), out var entries) || entries is null)
                throw Invalid($"falta o estado '{expression}'");

            var row = new int[_slots.Length];
            Array.Fill(row, HiddenAttachment);
            lipRest[(int)expression] = HiddenAttachment;
            foreach (var (slotId, name) in entries)
            {
                var s = FindSlot(slotId);
                if (s < 0)
                    throw Invalid($"estado '{expression}' cita o slot inexistente '{slotId}'");

                if (name is "base" or "lip" || (name is not null && name.StartsWith("lip:", StringComparison.Ordinal)))
                {
                    if (s != LipSlot)
                        throw Invalid($"estado '{expression}' pede sincronia labial no slot '{slotId}', que não tem boca");

                    row[s] = LipSyncAttachment;
                    if (name.StartsWith("lip:", StringComparison.Ordinal))
                    {
                        var rest = FindAttachment(s, name[4..]);
                        lipRest[(int)expression] = rest >= 0 ? rest : throw Invalid($"boca de repouso '{name}' inexistente");
                    }

                    continue;
                }

                var index = FindAttachment(s, name);
                row[s] = index >= 0 ? index : throw Invalid($"estado '{expression}' cita o anexo inexistente '{slotId}/{name}'");
            }

            states[(int)expression] = row;
        }

        _states = states;
        _lipRest = lipRest;
    }

    private void ReadLooks(Dictionary<string, Dictionary<string, string?>?>? source)
    {
        if (source is null)
            return;
        if (source.Count > MaxLooks)
            throw Invalid("looks acima do limite");

        foreach (var (id, entries) in source)
        {
            if (!ToonAtlasNaming.IsValidId(id))
                throw Invalid("visual sem id válido");
            _looks[id] = ReadOverrides(entries, $"visual '{id}'") ?? throw Invalid($"visual '{id}' vazio");
        }
    }

    // Só os slots citados mudam; "slot": null esconde
    private int[]? ReadOverrides(Dictionary<string, string?>? source, string owner)
    {
        if (source is null || source.Count == 0)
            return null;

        var row = new int[_slots.Length];
        Array.Fill(row, NoOverride);
        foreach (var (slotId, name) in source)
        {
            var s = FindSlot(slotId);
            if (s < 0)
                throw Invalid($"{owner} cita o slot inexistente '{slotId}'");

            if (name is null)
            {
                row[s] = HiddenAttachment;
                continue;
            }

            var index = FindAttachment(s, name);
            row[s] = index >= 0 ? index : throw Invalid($"{owner} cita o anexo inexistente '{slotId}/{name}'");
        }

        return row;
    }

    private void ReadBlink(BlinkDto? blink)
    {
        _blinkAllowed = new bool[Expressions.Length];
        if (blink is null)
        {
            // Lalá: a pálpebra só existe para as cabeças "base" (as demais têm os olhos pintados)
            BlinkSlot = FindSlot("eyelid");
            BlinkAttachment = FindAttachment(BlinkSlot, "closed");
            if (BlinkAttachment < 0)
                BlinkSlot = HiddenAttachment;
            for (var e = 0; e < Expressions.Length; e++)
                _blinkAllowed[e] = BlinkSlot >= 0 && HeadSlot >= 0 && _states[e][HeadSlot] == LipSyncAttachment;
            return;
        }

        BlinkSlot = FindSlot(blink.Slot);
        BlinkAttachment = FindAttachment(BlinkSlot, blink.Attachment);
        if (BlinkAttachment < 0 || HeadSlot < 0 || blink.WhenHead is not { Length: > 0 })
            throw Invalid("piscada sem pálpebra ou sem cabeças");

        for (var e = 0; e < Expressions.Length; e++)
            _blinkAllowed[e] = HeadIsOneOf(e, blink.WhenHead);
    }

    private bool HeadIsOneOf(int expression, string?[] names)
    {
        var index = HeadSlot >= 0 ? _states[expression][HeadSlot] : HiddenAttachment;
        return index >= 0 && Array.IndexOf(names, _slots[HeadSlot].Attachments[index].Name) >= 0;
    }

    private void ReadPointIk(IkDto? ik)
    {
        if (ik?.Point is { } point)
        {
            var slot = FindSlot(point.Slot);
            var attachment = FindAttachment(slot, point.Attachment);
            var fallback = FindAttachment(slot, point.Fallback);
            if (attachment < 0 || (point.Fallback is not null && fallback < 0))
                throw Invalid("IK de apontar cita um slot ou anexo inexistente");
            if (point.AimDeg is { } aim && !IsWithin(aim, -180f, 180f))
                throw Invalid("aimDeg inválido");
            if (!IsWithin(point.TipLength, 0f, 500f))
                throw Invalid("tipLength inválido");

            PointIk = ReadChain(point, slot, attachment, fallback, point.AimDeg * DegToRad, point.TipLength);
            PointOpenAttachment = FindAttachment(slot, "open");
            return;
        }

        if (ik?.FarWing is { } wing)
        {
            var slot = FindSlot("wing_far");
            var attachment = FindAttachment(slot, "point");
            PointIk = ReadChain(wing, attachment >= 0 ? slot : HiddenAttachment, attachment, HiddenAttachment, null, 0f);
            PointOpenAttachment = FindAttachment(slot, "open");
            return;
        }

        if (Driver == RigDriver.DomainSkeleton)
            throw Invalid("cadeia de IK da asa inválida");
    }

    private RigPointIk ReadChain(ChainDto ik, int slot, int attachment, int fallback, float? aimRad, float tipLength)
    {
        var count = _bones.Length;
        if ((uint)ik.Upper >= (uint)count || (uint)ik.Lower >= (uint)count || (uint)ik.Tip >= (uint)count
            || _bones[ik.Lower].Parent != ik.Upper || _bones[ik.Tip].Parent != ik.Lower
            || Vector2.Distance(_bones[ik.Upper].Bind, _bones[ik.Lower].Bind) < 1f
            || Vector2.Distance(_bones[ik.Lower].Bind, _bones[ik.Tip].Bind) < 1f)
        {
            throw Invalid("cadeia de IK inválida");
        }

        // O IK escreve a cadeia depois da cinemática direta: outro filho ficaria para trás
        for (var i = 0; i < count; i++)
        {
            var parent = _bones[i].Parent;
            if ((parent == ik.Upper && i != ik.Lower) || (parent == ik.Lower && i != ik.Tip) || parent == ik.Tip)
                throw Invalid($"o osso '{_bones[i].Id}' não pode pender da cadeia de IK");
        }

        if (!(ik.MinAngleDeg >= -180f && ik.MaxAngleDeg <= 180f && ik.MinAngleDeg <= ik.MaxAngleDeg)
            || !(ik.MinReach > 0f && ik.MaxReach <= 1f && ik.MinReach <= ik.MaxReach)
            || !(ik.HalfLifeSeconds > 0f && ik.HalfLifeSeconds <= 2f))
        {
            throw Invalid("limites do IK inválidos");
        }

        return new RigPointIk(
            ik.Upper,
            ik.Lower,
            ik.Tip,
            ik.BendClockwise,
            ik.MinAngleDeg * DegToRad,
            ik.MaxAngleDeg * DegToRad,
            ik.MinReach,
            ik.MaxReach,
            ik.HalfLifeSeconds,
            slot,
            attachment,
            fallback,
            aimRad,
            tipLength);
    }

    private RigCrest ReadCrest(CrestDto? crest)
    {
        var count = _bones.Length;
        if (crest is null
            || (uint)crest.Root >= (uint)count || (uint)crest.Mid >= (uint)count || (uint)crest.Tip >= (uint)count
            || _bones[crest.Mid].Parent != crest.Root || _bones[crest.Tip].Parent != crest.Mid)
        {
            throw Invalid("cadeia do topete inválida");
        }

        if (!IsWithin(crest.MidLimitDeg, 0f, 90f) || !IsWithin(crest.TipLimitDeg, 0f, 90f)
            || !IsWithin(crest.LiteLimitDeg, 0f, 90f))
        {
            throw Invalid("limites do topete inválidos");
        }

        return new RigCrest(
            crest.Root,
            crest.Mid,
            crest.Tip,
            crest.MidLimitDeg * DegToRad,
            crest.TipLimitDeg * DegToRad,
            crest.LiteLimitDeg * DegToRad);
    }

    private void ReadMotion(MotionDto? motion)
    {
        _tiltAllowed = new bool[Expressions.Length];
        Array.Fill(_tiltAllowed, true);
        if (Driver != RigDriver.Poses)
            return;

        motion ??= new MotionDto();
        if (!IsWithin(motion.BreathScale ?? 1f, 0f, 20f) || !IsWithin(motion.HopScale ?? 4.82f, 0f, 20f)
            || !IsWithin(motion.ChestLeanGain ?? 1f, -3f, 3f) || !IsWithin(motion.HeadTiltGain ?? 1f, -3f, 3f)
            || !IsWithin(motion.GestureFrequency ?? 7f, 0f, 30f) || !IsWithin(motion.PoseHalfLifeSeconds ?? 0.12f, 0.02f, 1f))
        {
            throw Invalid("movimento fora dos limites");
        }

        var gesture = motion.Gesture ?? [];
        var gestureBones = new int[gesture.Count];
        var gestureRad = new float[gesture.Count];
        var g = 0;
        foreach (var (bone, degrees) in gesture)
        {
            if (!IsWithin(degrees, -45f, 45f))
                throw Invalid("gesto fora dos limites");
            gestureBones[g] = FindBone(bone);
            gestureRad[g++] = degrees * DegToRad;
        }

        Motion = new RigMotion(
            BoneList(motion.Breath),
            BoneList(motion.BreathLite),
            motion.BreathScale ?? 1f,
            motion.HopScale ?? 4.82f,
            motion.ChestLeanGain ?? 1f,
            motion.HeadTiltGain ?? 1f,
            gestureBones,
            gestureRad,
            motion.GestureFrequency ?? 7f,
            motion.PoseHalfLifeSeconds ?? 0.12f);

        if (motion.HeadTiltHeads is { } heads)
        {
            for (var e = 0; e < Expressions.Length; e++)
                _tiltAllowed[e] = HeadIsOneOf(e, heads);
        }
    }

    private int[] BoneList(string?[]? names) => names is null ? [] : [.. names.Select(FindBone)];

    private void ReadPoses(Dictionary<string, Dictionary<string, float>?>? source)
    {
        _poses = new float[Expressions.Length][];
        for (var e = 0; e < Expressions.Length; e++)
            _poses[e] = new float[_bones.Length];

        if (source is null)
            return;

        foreach (var (name, entries) in source)
        {
            var expression = Array.FindIndex(Expressions, x => string.Equals(x.ToString(), name, StringComparison.Ordinal));
            if (expression < 0 || entries is null)
                throw Invalid($"pose de expressão desconhecida '{name}'");

            foreach (var (bone, degrees) in entries)
            {
                if (!IsWithin(degrees, -360f, 360f))
                    throw Invalid($"pose '{name}' fora dos limites");
                _poses[expression][FindBone(bone)] = degrees * DegToRad;
            }
        }
    }

    private void ReadHitSlots(string?[]? names)
    {
        _hitSlot = new bool[_slots.Length];
        foreach (var id in names ?? DefaultHitSlots)
        {
            var s = FindSlot(id);
            if (s >= 0)
                _hitSlot[s] = true;
            else if (names is not null)
                throw Invalid($"hitSlots cita o slot inexistente '{id}'");
        }
    }

    private void ReadClips(ClipDto?[]? source)
    {
        if (source is null || source.Length == 0 || source.Length > MaxClips)
            throw Invalid("sem clipes");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var clips = new RigClip[source.Length];
        for (var i = 0; i < source.Length; i++)
        {
            var c = source[i];
            if (c is null || string.IsNullOrWhiteSpace(c.Id) || !ids.Add(c.Id))
                throw Invalid("clipe sem id único");

            var found = Array.FindIndex(Expressions, e => string.Equals(e.ToString(), c.Expression, StringComparison.Ordinal));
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

            clips[i] = new RigClip(
                c.Id,
                Expressions[found],
                c.Loop,
                c.Trigger,
                c.WhileSpeaking,
                c.MaxSeconds,
                c.DurationSeconds,
                c.FirstDelaySeconds,
                c.RepeatSeconds,
                c.PointTarget)
            {
                Overrides = ReadOverrides(c.Overrides, $"clipe '{c.Id}'"),
            };
        }

        _clips = clips;
        IdleClip = Array.Find(clips, c => c.Loop) ?? throw Invalid("falta o clipe em laço (idle)");
        TimerClip = Array.Find(clips, c => string.Equals(c.Trigger, "timer", StringComparison.Ordinal));
    }

    private static bool IsSeconds(float value) => float.IsFinite(value) && value >= 0f;

    private static bool IsWithin(float value, float min, float max) => float.IsFinite(value) && value >= min && value <= max;

    private static InvalidDataException Invalid(string reason) => new($"rig.json inválido: {reason}.");

    private sealed class DocumentDto
    {
        [JsonPropertyName("schemaVersion")] public int SchemaVersion { get; set; }
        [JsonPropertyName("rigId")] public string? RigId { get; set; }
        [JsonPropertyName("atlasContext")] public string? AtlasContext { get; set; }
        [JsonPropertyName("boneCount")] public int BoneCount { get; set; }
        [JsonPropertyName("driver")] public string? Driver { get; set; }
        [JsonPropertyName("bones")] public BoneDto?[]? Bones { get; set; }
        [JsonPropertyName("roles")] public Dictionary<string, string?>? Roles { get; set; }
        [JsonPropertyName("motion")] public MotionDto? Motion { get; set; }
        [JsonPropertyName("ik")] public IkDto? Ik { get; set; }
        [JsonPropertyName("crest")] public CrestDto? Crest { get; set; }
        [JsonPropertyName("perch")] public PerchDto? Perch { get; set; }
        [JsonPropertyName("lipSync")] public LipSyncDto? LipSync { get; set; }
        [JsonPropertyName("blink")] public BlinkDto? Blink { get; set; }
        [JsonPropertyName("poses")] public Dictionary<string, Dictionary<string, float>?>? Poses { get; set; }
        [JsonPropertyName("hitSlots")] public string?[]? HitSlots { get; set; }
        [JsonPropertyName("slots")] public SlotDto?[]? Slots { get; set; }
        [JsonPropertyName("states")] public Dictionary<string, Dictionary<string, string?>?>? States { get; set; }
        [JsonPropertyName("clips")] public ClipDto?[]? Clips { get; set; }
        [JsonPropertyName("looks")] public Dictionary<string, Dictionary<string, string?>?>? Looks { get; set; }
    }

    private sealed class BoneDto
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("parent")] public int Parent { get; set; }
        [JsonPropertyName("bind")] public float[]? Bind { get; set; }
    }

    private sealed class IkDto
    {
        [JsonPropertyName("farWing")] public ChainDto? FarWing { get; set; }
        [JsonPropertyName("point")] public PointDto? Point { get; set; }
    }

    private class ChainDto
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

    private sealed class PointDto : ChainDto
    {
        [JsonPropertyName("slot")] public string? Slot { get; set; }
        [JsonPropertyName("attachment")] public string? Attachment { get; set; }
        [JsonPropertyName("fallback")] public string? Fallback { get; set; }
        [JsonPropertyName("aimDeg")] public float? AimDeg { get; set; }
        [JsonPropertyName("tipLength")] public float TipLength { get; set; }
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

    private sealed class MotionDto
    {
        [JsonPropertyName("breath")] public string?[]? Breath { get; set; }
        [JsonPropertyName("breathLite")] public string?[]? BreathLite { get; set; }
        [JsonPropertyName("breathScale")] public float? BreathScale { get; set; }
        [JsonPropertyName("hopScale")] public float? HopScale { get; set; }
        [JsonPropertyName("chestLeanGain")] public float? ChestLeanGain { get; set; }
        [JsonPropertyName("headTiltGain")] public float? HeadTiltGain { get; set; }
        [JsonPropertyName("headTiltHeads")] public string?[]? HeadTiltHeads { get; set; }
        [JsonPropertyName("gesture")] public Dictionary<string, float>? Gesture { get; set; }
        [JsonPropertyName("gestureFrequency")] public float? GestureFrequency { get; set; }
        [JsonPropertyName("poseHalfLifeSeconds")] public float? PoseHalfLifeSeconds { get; set; }
    }

    private sealed class LipSyncDto
    {
        [JsonPropertyName("slot")] public string? Slot { get; set; }
        [JsonPropertyName("holdSeconds")] public float HoldSeconds { get; set; }
        [JsonPropertyName("levels")] public LipLevelDto?[]? Levels { get; set; }
    }

    private sealed class LipLevelDto
    {
        [JsonPropertyName("attachment")] public string? Attachment { get; set; }
        [JsonPropertyName("open")] public float Open { get; set; }
        [JsonPropertyName("close")] public float Close { get; set; }
    }

    private sealed class BlinkDto
    {
        [JsonPropertyName("slot")] public string? Slot { get; set; }
        [JsonPropertyName("attachment")] public string? Attachment { get; set; }
        [JsonPropertyName("whenHead")] public string?[]? WhenHead { get; set; }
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
        [JsonPropertyName("boneAdjust")] public AdjustDto? BoneAdjust { get; set; }
    }

    private sealed class AdjustDto
    {
        [JsonPropertyName("bone")] public string? Bone { get; set; }
        [JsonPropertyName("rotationDeg")] public float RotationDeg { get; set; }
        [JsonPropertyName("offset")] public float[]? Offset { get; set; }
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
        [JsonPropertyName("overrides")] public Dictionary<string, string?>? Overrides { get; set; }
    }
}

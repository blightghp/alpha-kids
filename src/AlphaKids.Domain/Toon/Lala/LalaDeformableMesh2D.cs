using System.Numerics;
using AlphaKids.Domain.Graphics;

namespace AlphaKids.Domain.Toon.Lala;

/// <summary>Sub-região anatômica de uma malha deformável da Lalá (para cor/sombreamento por parte).</summary>
public enum LalaMeshPartId : byte
{
    LeftWing = 0,
    RightWing = 1,
    BodyAndTail = 2,
}

/// <summary>
/// Malha 2D deformável da Lalá com <b>Linear Blend Skinning (LBS) de até 2 ossos por vértice</b>
/// em buffers SoA pré-alocados (<b>0 B alocados por quadro</b> — T-GDD §3.2 &amp; §4.2):
/// <list type="bullet">
///   <item><b>LOW:</b> <c>0</c> vértices / <c>0</c> triângulos (<see cref="IsRigidFallback"/> = verdadeiro, renderização rígida leve).</item>
///   <item><b>MÉDIO:</b> <c>40</c> vértices / <c>56</c> triângulos.</item>
///   <item><b>ALTO:</b> <c>112</c> vértices / <c>168</c> triângulos.</item>
///   <item><b>MUITO ALTO:</b> <c>208</c> vértices / <c>320</c> triângulos.</item>
/// </list>
/// </summary>
public sealed class LalaDeformableMesh2D
{
    private readonly Vector2[] _restPos;
    private readonly Vector2[] _uv;
    private readonly byte[] _bone0;
    private readonly byte[] _bone1;
    private readonly float[] _weight0;
    private readonly byte[] _partId;
    private readonly ushort[] _triangles; // 3 índices por triângulo
    private readonly byte[] _trianglePartId;
    private readonly Vector2[] _worldPos;

    // Cache de offsets locais por vértice relativos à bind-pose dos 2 ossos (evita inversão de matriz por quadro!)
    private readonly Vector2[] _localInBone0;
    private readonly Vector2[] _localInBone1;

    private LalaDeformableMesh2D(
        GraphicsQualityLevel tierLevel,
        Vector2[] restPos,
        Vector2[] uv,
        byte[] bone0,
        byte[] bone1,
        float[] weight0,
        byte[] partId,
        ushort[] triangles,
        byte[] trianglePartId)
    {
        TierLevel = tierLevel;
        _restPos = restPos;
        _uv = uv;
        _bone0 = bone0;
        _bone1 = bone1;
        _weight0 = weight0;
        _partId = partId;
        _triangles = triangles;
        _trianglePartId = trianglePartId;
        _worldPos = new Vector2[restPos.Length];
        _localInBone0 = new Vector2[restPos.Length];
        _localInBone1 = new Vector2[restPos.Length];

        // Pré-calcula as coordenadas de cada vértice no referencial local da bind-pose dos seus 2 ossos
        var bindSkeleton = new LalaSkeleton2D();
        var bind = bindSkeleton.BindPoseTransforms;
        for (var i = 0; i < restPos.Length; i++)
        {
            _localInBone0[i] = restPos[i] - bind[bone0[i]].Position;
            _localInBone1[i] = restPos[i] - bind[bone1[i]].Position;
            _worldPos[i] = restPos[i];
        }
    }

    public GraphicsQualityLevel TierLevel { get; }
    public int VertexCount => _restPos.Length;
    public int TriangleCount => _triangles.Length / 3;
    public bool IsRigidFallback => _restPos.Length == 0;

    public ReadOnlySpan<Vector2> RestPositions => _restPos;
    public ReadOnlySpan<Vector2> Uvs => _uv;
    public ReadOnlySpan<byte> Bone0 => _bone0;
    public ReadOnlySpan<byte> Bone1 => _bone1;
    public ReadOnlySpan<float> Weight0 => _weight0;
    public ReadOnlySpan<byte> VertexParts => _partId;
    public ReadOnlySpan<ushort> Triangles => _triangles;
    public ReadOnlySpan<byte> TriangleParts => _trianglePartId;
    public ReadOnlySpan<Vector2> WorldPositions => _worldPos;

    /// <summary>Cria a malha deformável com a contagem exata de vértices e triângulos exigida pelo perfil.</summary>
    public static LalaDeformableMesh2D ForProfile(GraphicsQualityProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return ForLevel(profile.DeformableMesh2DEnabled ? profile.Level : GraphicsQualityLevel.Low);
    }

    /// <summary>Cria a malha deformável para um dos 4 níveis estritos (<c>0 / 40 / 112 / 208</c> vértices).</summary>
    public static LalaDeformableMesh2D ForLevel(GraphicsQualityLevel level)
    {
        if (level == GraphicsQualityLevel.Low)
        {
            return new LalaDeformableMesh2D(
                GraphicsQualityLevel.Low,
                [],
                [],
                [],
                [],
                [],
                [],
                [],
                []);
        }

        // Configuração exata das 3 sub-malhas (Asa Esq, Asa Dir, Tronco+Cauda) batendo 1:1 com GraphicsQualityProfiles:
        // MÉDIO:      13v/18t + 13v/18t + 14v/20t =  40 vértices,  56 triângulos
        // ALTO:       36v/54t + 36v/54t + 40v/60t = 112 vértices, 168 triângulos
        // MUITO ALTO: 68v/106t + 68v/106t + 72v/108t = 208 vértices, 320 triângulos
        var (wingM, wingC, wingExtra, bodyM, bodyC, bodyExtra) = level switch
        {
            GraphicsQualityLevel.Medium => (2, 3, 5, 2, 3, 6),
            GraphicsQualityLevel.High => (7, 4, 6, 8, 4, 6),
            _ => (13, 5, 1, 16, 4, 6),
        };

        var totalVerts = (2 * (2 + (wingM * wingC) + wingExtra)) + (2 + (bodyM * bodyC) + bodyExtra);
        var totalTris = (2 * ((2 * wingM * (wingC - 1)) + (2 * wingExtra))) + ((2 * bodyM * (bodyC - 1)) + (2 * bodyExtra));

        var restPos = new Vector2[totalVerts];
        var uv = new Vector2[totalVerts];
        var bone0 = new byte[totalVerts];
        var bone1 = new byte[totalVerts];
        var weight0 = new float[totalVerts];
        var partId = new byte[totalVerts];
        var triangles = new ushort[totalTris * 3];
        var triParts = new byte[totalTris];

        var vCursor = 0;
        var tCursor = 0;

        // 1) Asa Esquerda (ombro -> cotovelo -> ponta)
        BuildFeatheredStrip(
            LalaMeshPartId.LeftWing,
            wingM,
            wingC,
            wingExtra,
            new Vector2(-5f, -24f),
            new Vector2(-14f, -28f),
            new Vector2(-26f, -36f),
            halfThicknessPx: 6.2f,
            (byte)LalaBoneId.WingLShoulder,
            (byte)LalaBoneId.WingLElbow,
            (byte)LalaBoneId.WingLTip,
            restPos,
            uv,
            bone0,
            bone1,
            weight0,
            partId,
            triangles,
            triParts,
            ref vCursor,
            ref tCursor);

        // 2) Asa Direita (ombro -> cotovelo -> ponta)
        BuildFeatheredStrip(
            LalaMeshPartId.RightWing,
            wingM,
            wingC,
            wingExtra,
            new Vector2(6f, -24f),
            new Vector2(15f, -28f),
            new Vector2(27f, -36f),
            halfThicknessPx: 6.2f,
            (byte)LalaBoneId.WingRShoulder,
            (byte)LalaBoneId.WingRElbow,
            (byte)LalaBoneId.WingRTip,
            restPos,
            uv,
            bone0,
            bone1,
            weight0,
            partId,
            triangles,
            triParts,
            ref vCursor,
            ref tCursor);

        // 3) Tronco + Cauda contínua (peito -> pelve -> ponta da cauda)
        BuildFeatheredStrip(
            LalaMeshPartId.BodyAndTail,
            bodyM,
            bodyC,
            bodyExtra,
            new Vector2(1f, -30f),
            new Vector2(-1f, -12f),
            new Vector2(-21f, 3f),
            halfThicknessPx: 9.2f,
            (byte)LalaBoneId.SpineChest,
            (byte)LalaBoneId.Pelvis,
            (byte)LalaBoneId.TailTip,
            restPos,
            uv,
            bone0,
            bone1,
            weight0,
            partId,
            triangles,
            triParts,
            ref vCursor,
            ref tCursor);

        return new LalaDeformableMesh2D(level, restPos, uv, bone0, bone1, weight0, partId, triangles, triParts);
    }

    /// <summary>
    /// Executa <b>Linear Blend Skinning (LBS)</b> de 2 ossos sobre todos os vértices no buffer pré-alocado
    /// (<c>0 B</c> alocados no heap). Quando <see cref="IsRigidFallback"/> é verdadeiro (LOW), é no-op em <c>O(1)</c>.
    /// </summary>
    public void Skin(LalaSkeleton2D skeleton)
    {
        ArgumentNullException.ThrowIfNull(skeleton);
        if (_restPos.Length == 0)
            return;

        var transforms = skeleton.WorldTransforms;
        var facing = skeleton.FacingDir < 0 ? -1f : 1f;
        var sq = skeleton.SquashScale;

        for (var i = 0; i < _restPos.Length; i++)
        {
            var b0 = transforms[_bone0[i]];
            var b1 = transforms[_bone1[i]];
            var w0 = _weight0[i];
            var w1 = 1f - w0;

            var l0 = _localInBone0[i];
            var l1 = _localInBone1[i];

            var p0 = b0.TransformPoint(new Vector2(l0.X * facing * sq.X, l0.Y * sq.Y));
            var p1 = b1.TransformPoint(new Vector2(l1.X * facing * sq.X, l1.Y * sq.Y));

            _worldPos[i] = new Vector2((w0 * p0.X) + (w1 * p1.X), (w0 * p0.Y) + (w1 * p1.Y));
        }
    }

    private static void BuildFeatheredStrip(
        LalaMeshPartId part,
        int mSections,
        int cCols,
        int extraInteriorPoints,
        Vector2 start,
        Vector2 mid,
        Vector2 end,
        float halfThicknessPx,
        byte boneStart,
        byte boneMid,
        byte boneEnd,
        Vector2[] restPos,
        Vector2[] uv,
        byte[] bone0,
        byte[] bone1,
        float[] weight0,
        byte[] partId,
        ushort[] triangles,
        byte[] triParts,
        ref int vCursor,
        ref int tCursor)
    {
        var baseV = vCursor;
        var baseT = tCursor;

        // Vértice 0: ápice raiz
        WriteVertex(baseV, start, new Vector2(0f, 0.5f), boneStart, boneMid, 1.0f, part, restPos, uv, bone0, bone1, weight0, partId);
        vCursor++;

        // mSections seções transversais com cCols vértices cada
        for (var s = 0; s < mSections; s++)
        {
            var u = (s + 1f) / (mSections + 1f);
            var spinePos = QuadraticBezier(start, mid, end, u);
            var tangent = QuadraticBezierTangent(start, mid, end, u);
            var normal = tangent.LengthSquared() > 1e-6f
                ? Vector2.Normalize(new Vector2(-tangent.Y, tangent.X))
                : Vector2.UnitY;

            // Perfil orgânico de pena/asa (mais largo no meio, afilando nas pontas)
            var profileWidth = halfThicknessPx * MathF.Sin(u * MathF.PI);
            if (part == LalaMeshPartId.BodyAndTail && u < 0.55f)
                profileWidth *= 1.15f;

            // Pesos suaves de 2 ossos ao longo do eixo u ∈ [0, 1]
            byte b0;
            byte b1;
            float w0;
            if (u <= 0.5f)
            {
                b0 = boneStart;
                b1 = boneMid;
                w0 = 1f - (u * 2f);
            }
            else
            {
                b0 = boneMid;
                b1 = boneEnd;
                w0 = 1f - ((u - 0.5f) * 2f);
            }

            for (var c = 0; c < cCols; c++)
            {
                var v = c / (float)(cCols - 1); // 0 = borda superior, 1 = borda inferior
                var offset = ((v * 2f) - 1f) * profileWidth;
                WriteVertex(vCursor, spinePos + (normal * offset), new Vector2(u, v), b0, b1, w0, part, restPos, uv, bone0, bone1, weight0, partId);
                vCursor++;
            }
        }

        // Ápice final (ponta das penas / cauda)
        var tipIdx = vCursor;
        WriteVertex(tipIdx, end, new Vector2(1f, 0.5f), boneEnd, boneMid, 1.0f, part, restPos, uv, bone0, bone1, weight0, partId);
        vCursor++;

        // Triângulos: leque inicial
        for (var c = 0; c < cCols - 1; c++)
            WriteTri((ushort)baseV, (ushort)(baseV + 1 + c), (ushort)(baseV + 2 + c), part, triangles, triParts, ref tCursor);

        // Triângulos: faixas intermediárias
        for (var s = 0; s < mSections - 1; s++)
        {
            var rowA = baseV + 1 + (s * cCols);
            var rowB = baseV + 1 + ((s + 1) * cCols);
            for (var c = 0; c < cCols - 1; c++)
            {
                var a0 = (ushort)(rowA + c);
                var a1 = (ushort)(rowA + c + 1);
                var b0i = (ushort)(rowB + c);
                var b1i = (ushort)(rowB + c + 1);
                WriteTri(a0, b0i, b1i, part, triangles, triParts, ref tCursor);
                WriteTri(a0, b1i, a1, part, triangles, triParts, ref tCursor);
            }
        }

        // Triângulos: leque da ponta
        var lastRow = baseV + 1 + ((mSections - 1) * cCols);
        for (var c = 0; c < cCols - 1; c++)
            WriteTri((ushort)(lastRow + c), (ushort)tipIdx, (ushort)(lastRow + c + 1), part, triangles, triParts, ref tCursor);

        // Refinamentos internos (inserção de centroide: cada vértice subdivide 1 triângulo em 3 -> +1v, +2t)
        for (var e = 0; e < extraInteriorPoints; e++)
        {
            var triIdx = baseT + (e % Math.Max(1, tCursor - baseT));
            var i0 = triangles[(triIdx * 3) + 0];
            var i1 = triangles[(triIdx * 3) + 1];
            var i2 = triangles[(triIdx * 3) + 2];

            var cPos = (restPos[i0] + restPos[i1] + restPos[i2]) / 3f;
            var cUv = (uv[i0] + uv[i1] + uv[i2]) / 3f;
            var cW0 = Math.Clamp((weight0[i0] + weight0[i1] + weight0[i2]) / 3f, 0f, 1f);

            var newV = (ushort)vCursor;
            WriteVertex(newV, cPos, cUv, bone0[i0], bone1[i0], cW0, part, restPos, uv, bone0, bone1, weight0, partId);
            vCursor++;

            // Substitui o triângulo original (i0, i1, i2) por (i0, i1, newV) e anexa (i1, i2, newV) + (i2, i0, newV)
            triangles[(triIdx * 3) + 2] = newV;
            WriteTri(i1, i2, newV, part, triangles, triParts, ref tCursor);
            WriteTri(i2, i0, newV, part, triangles, triParts, ref tCursor);
        }
    }

    private static void WriteVertex(
        int idx,
        Vector2 pos,
        Vector2 texUv,
        byte b0,
        byte b1,
        float w0,
        LalaMeshPartId part,
        Vector2[] restPos,
        Vector2[] uv,
        byte[] bone0,
        byte[] bone1,
        float[] weight0,
        byte[] partId)
    {
        restPos[idx] = pos;
        uv[idx] = texUv;
        bone0[idx] = b0;
        bone1[idx] = b1;
        weight0[idx] = Math.Clamp(w0, 0f, 1f);
        partId[idx] = (byte)part;
    }

    private static void WriteTri(
        ushort a,
        ushort b,
        ushort c,
        LalaMeshPartId part,
        ushort[] triangles,
        byte[] triParts,
        ref int tCursor)
    {
        triangles[(tCursor * 3) + 0] = a;
        triangles[(tCursor * 3) + 1] = b;
        triangles[(tCursor * 3) + 2] = c;
        triParts[tCursor] = (byte)part;
        tCursor++;
    }

    private static Vector2 QuadraticBezier(Vector2 a, Vector2 b, Vector2 c, float t)
    {
        var inv = 1f - t;
        return (inv * inv * a) + (2f * inv * t * b) + (t * t * c);
    }

    private static Vector2 QuadraticBezierTangent(Vector2 a, Vector2 b, Vector2 c, float t) =>
        (2f * (1f - t) * (b - a)) + (2f * t * (c - b));
}

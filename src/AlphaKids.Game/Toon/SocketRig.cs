using System.Numerics;
using AlphaKids.Domain.Toon;

namespace AlphaKids.Game.Toon;

/// <summary>Pose de mundo de um socket: posição na tela virtual e rotação em graus (horária), já com escala, espelhamento e rotação do desenho aplicados.</summary>
/// <param name="Position">Posição de mundo do socket.</param>
/// <param name="RotationDegrees">Rotação de mundo do socket (não normalizada; use <see cref="ToonSocketMath.NormalizeDegrees"/>).</param>
public readonly record struct SocketPose(Vector2 Position, float RotationDegrees);

/// <summary>
/// Resolve sockets (bocas, mãos, brilhos, acessórios) de um desenho do atlas para coordenadas de mundo — sem alocação, com a mesma
/// convenção do <c>DrawTexturePro</c> de <see cref="ToonSprite"/> (<see cref="ToonSocketMath"/>). Falha em silêncio (<c>false</c>)
/// para atlas descarregado, região inválida ou socket ausente: o acessório simplesmente não aparece.
/// </summary>
public static class SocketRig
{
    /// <summary>
    /// Pose do socket de slot <paramref name="socketSlot"/> (<see cref="ToonAtlas.SocketSlot"/>) no desenho
    /// <paramref name="regionIndex"/>, para um sprite desenhado em <paramref name="pivotWorld"/> com <paramref name="scale"/> e
    /// <paramref name="rotationDegrees"/>.
    /// </summary>
    public static bool TryResolve(
        ToonAtlas atlas,
        int regionIndex,
        int socketSlot,
        Vector2 pivotWorld,
        Vector2 scale,
        float rotationDegrees,
        out SocketPose pose)
    {
        pose = default;
        if (atlas is null || atlas.IsDisposed || socketSlot < 0 || !atlas.IsValidRegion(regionIndex))
            return false;

        var region = atlas.Region(regionIndex);
        var end = region.SocketStart + region.SocketCount;
        for (var i = region.SocketStart; i < end; i++)
        {
            var socket = atlas.SocketAt(i);
            if (socket.Slot != socketSlot)
                continue;

            var position = ToonSocketMath.SocketPosition(
                pivotWorld,
                new Vector2(region.PivotX, region.PivotY),
                new Vector2(socket.X, socket.Y),
                scale,
                rotationDegrees);
            pose = new SocketPose(position, ToonSocketMath.SocketRotation(socket.Rotation, scale, rotationDegrees));
            return true;
        }

        return false;
    }

    /// <summary>Atalho para um <paramref name="sprite"/> real (sprites de substituição e vazios não têm sockets).</summary>
    public static bool TryResolve(in ToonSprite sprite, int socketSlot, Vector2 pivotWorld, Vector2 scale, float rotationDegrees, out SocketPose pose)
    {
        if (sprite.Atlas is null)
        {
            pose = default;
            return false;
        }

        return TryResolve(sprite.Atlas, sprite.RegionIndex, socketSlot, pivotWorld, scale, rotationDegrees, out pose);
    }

    /// <summary>Como <see cref="TryResolve(ToonAtlas, int, int, Vector2, Vector2, float, out SocketPose)"/>, pelo nome do socket (busca por dicionário, ainda sem alocação).</summary>
    public static bool TryResolve(
        ToonAtlas atlas,
        int regionIndex,
        string socketName,
        Vector2 pivotWorld,
        Vector2 scale,
        float rotationDegrees,
        out SocketPose pose)
    {
        if (atlas is null)
        {
            pose = default;
            return false;
        }

        return TryResolve(atlas, regionIndex, atlas.SocketSlot(socketName), pivotWorld, scale, rotationDegrees, out pose);
    }
}

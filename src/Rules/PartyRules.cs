using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using UndeFATEable.Models;

namespace UndeFATEable.Rules;

/// <summary>Playing in a party from what the game shows of the others: nothing is sent between the players.</summary>
public static class PartyRules
{
    /// <summary>Behind the leader by more than this and we go after them.</summary>
    public const float Behind = 60f;

    /// <summary>A leader flying straight at a FATE is this close to its direction.</summary>
    private const float Straight = 12f * MathF.PI / 180f;

    /// <summary>The FATE the leader is in, or the first one on the line they're flying. Null when it can't be told.</summary>
    /// <param name="before">Where the leader was a few seconds ago.</param>
    public static FateInfo? LeadersFate(IEnumerable<FateInfo> fates, Vector3 before, Vector3 now)
    {
        var open = fates.Where(f => f.Phase != FatePhase.Over).ToList();
        if (open.Where(f => Flat(f.Position - now).Length() < f.Radius + 5f).MinBy(f => Flat(f.Position - now).Length()) is { } inside) return inside;
        var way = Flat(now - before);
        if (way.Length() < 25f) return null;
        way = Vector2.Normalize(way);
        return open.Select(f => (Fate: f, To: Flat(f.Position - now)))
            .Where(x => MathF.Acos(Math.Clamp(Vector2.Dot(Vector2.Normalize(x.To), way), -1f, 1f)) < Straight + MathF.Atan2(x.Fate.Radius * 0.5f, x.To.Length()))
            .OrderBy(x => x.To.Length()).Select(x => x.Fate).FirstOrDefault();
    }

    /// <summary>The leader sets off once everyone still up has come close, or has had their time.</summary>
    public static bool SetOff(IEnumerable<(bool Here, bool Up, float Distance)> others, double waited, double patience)
        => waited >= patience || others.All(o => o is { Here: true, Up: true, Distance: < Behind });

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);
}

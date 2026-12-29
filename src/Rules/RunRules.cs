using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace UndeFATEable.Rules;

/// <summary>Which zone comes next.</summary>
public static class ZoneOrder
{
    /// <summary>The one left the longest ago: its FATEs had the most time to come back. Null when there's nowhere else to go.</summary>
    public static uint? Next(IEnumerable<uint> zones, uint current, IReadOnlyDictionary<uint, DateTime> leftAt, Func<uint, bool> usable)
    {
        var found = zones.Where(z => z != current && usable(z)).OrderBy(z => leftAt.TryGetValue(z, out var t) ? t : DateTime.MinValue).ThenBy(z => z).ToList();
        return found.Count == 0 ? null : found[0];
    }
}

/// <summary>When the player's own limits end the run.</summary>
public static class StopRules
{
    public const int GemCap = 1500;

    /// <summary>The most one FATE has paid is well under this: past it some would be lost.</summary>
    public const int GemRoom = 60;

    public static string? Reason(int afterMinutes, int afterFates, bool atGemCap, TimeSpan running, int fates, int gems)
    {
        if (afterMinutes > 0 && running.TotalMinutes >= afterMinutes) return $"{afterMinutes} minutes are up";
        if (afterFates > 0 && fates >= afterFates) return $"{fates} FATEs done";
        if (atGemCap && gems >= GemCap - GemRoom) return $"{gems} gemstones, the cap is {GemCap}";
        return null;
    }
}

public enum Stall
{
    None,

    /// <summary>Nothing for a while: worth walking to the nearest enemy.</summary>
    Nudge,

    /// <summary>Nothing for too long: leave it.</summary>
    GiveUp,
}

/// <summary>Notices a fight that isn't going anywhere, from whatever should be changing in it.</summary>
public sealed class StallWatch(float nudgeAfter = 8f, float giveUpAfter = 100f)
{
    private int signature;
    private double changedAt, nudgedAt;

    public void Reset(double now)
    {
        signature = 0;
        changedAt = nudgedAt = now;
    }

    public Stall Look(int now, double time)
    {
        if (now != signature)
        {
            signature = now;
            changedAt = nudgedAt = time;
            return Stall.None;
        }
        if (time - changedAt >= giveUpAfter) return Stall.GiveUp;
        if (time - nudgedAt < nudgeAfter) return Stall.None;
        nudgedAt = time;
        return Stall.Nudge;
    }
}

/// <summary>Small differences between one run and another, so several players don't land on the same spot in the same moment.</summary>
public static class Humanizer
{
    /// <summary>
    /// A spot inside the ring, on the side we come from: crossing the whole FATE to land wakes everything on the way. Always
    /// short of the edge, where a step back would leave the FATE. In a party each member has its own part of that side.
    /// </summary>
    public static Vector3 Landing(Vector3 center, float radius, Vector3 from, Random random, int member = 0, int members = 1)
    {
        const float wide = MathF.PI * 0.8f;
        var side = MathF.Atan2(from.Z - center.Z, from.X - center.X);
        var part = wide / Math.Max(1, members);
        var angle = side - wide / 2f + part * (member + 0.1f + 0.8f * (float)random.NextDouble());
        var distance = Math.Max(0f, radius - 4f) * (0.25f + 0.4f * (float)random.NextDouble());
        return new Vector3(center.X + MathF.Cos(angle) * distance, center.Y, center.Z + MathF.Sin(angle) * distance);
    }

    /// <summary>Seconds between one FATE and leaving for the next.</summary>
    public static float Pause(Random random) => 0.4f + 2f * (float)(random.NextDouble() * random.NextDouble());
}

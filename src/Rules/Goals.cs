using System;
using System.Collections.Generic;
using System.Linq;

namespace UndeFATEable.Rules;

/// <summary>Where a job of a given level gets on best.</summary>
public static class LevelZones
{
    /// <summary>Each zone's FATE levels, lowest, middle and highest, as the game's own table has them.</summary>
    public static readonly IReadOnlyDictionary<uint, (int Low, int Middle, int High)> All = new Dictionary<uint, (int, int, int)>
    {
        [134] = (3, 7, 14), [135] = (3, 10, 13), [137] = (30, 32, 34), [138] = (10, 18, 49), [139] = (20, 30, 34), [140] = (5, 10, 23),
        [141] = (5, 7, 50), [145] = (5, 26, 44), [146] = (25, 45, 49), [147] = (49, 49, 49), [148] = (4, 11, 50), [152] = (10, 40, 50),
        [153] = (21, 32, 50), [154] = (3, 28, 50), [155] = (35, 39, 50), [156] = (44, 45, 48), [180] = (30, 41, 48),
        [397] = (50, 50, 56), [398] = (52, 53, 60), [399] = (58, 58, 59), [400] = (54, 54, 56), [401] = (50, 57, 59), [402] = (59, 59, 59),
        [612] = (60, 61, 67), [613] = (62, 62, 63), [614] = (64, 64, 70), [620] = (60, 60, 68), [621] = (69, 69, 70), [622] = (65, 65, 66),
        [813] = (71, 71, 71), [814] = (70, 78, 80), [815] = (70, 76, 77), [816] = (72, 73, 73), [817] = (74, 75, 75), [818] = (79, 79, 80),
        [956] = (80, 85, 88), [957] = (80, 85, 90), [958] = (82, 83, 83), [959] = (83, 84, 84), [960] = (89, 89, 90), [961] = (86, 87, 87),
        [1187] = (90, 93, 93), [1188] = (90, 92, 92), [1189] = (94, 94, 94), [1190] = (95, 96, 100), [1191] = (97, 98, 98), [1192] = (99, 99, 100),
    };

    /// <summary>The two zones whose FATEs are closest to our level. Those above it count as further away: they hit harder.</summary>
    public static List<uint> For(int level, Func<uint, bool> usable)
        => All.Where(z => usable(z.Key) && z.Value.Low <= level + 1)
            .OrderBy(z => z.Value.Middle > level ? (z.Value.Middle - level) * 2 : level - z.Value.Middle).ThenBy(z => z.Key)
            .Take(2).Select(z => z.Key).ToList();
}

/// <summary>Shared FATE ranks, from how many FATEs were done in a zone.</summary>
public static class SharedRank
{
    public const int Total = 66;

    private static readonly int[] Older = [6, 60], Dawntrail = [6, 20, 40];

    /// <summary>The rank, the highest there is, and how far the next one is.</summary>
    public static (int Rank, int Max, int Done, int Needed) Of(int fates, bool dawntrail)
    {
        var steps = dawntrail ? Dawntrail : Older;
        var rank = 1;
        foreach (var step in steps)
        {
            if (fates < step) return (rank, steps.Length + 1, fates, step);
            fates -= step;
            rank++;
        }
        return (rank, rank, 0, 0);
    }
}

/// <summary>Several copies of the same zone, each with its own FATEs.</summary>
public static class Instances
{
    /// <summary>Its FATEs need this long to come back.</summary>
    public static readonly TimeSpan Rest = TimeSpan.FromMinutes(6);

    /// <summary>The one left the longest ago, 0 when all were left a moment ago.</summary>
    public static int Next(int count, int current, Func<int, DateTime?> leftAt, DateTime now)
        => Enumerable.Range(1, Math.Max(0, count)).Where(i => i != current && (leftAt(i) is not { } at || now - at > Rest))
            .OrderBy(i => leftAt(i) ?? DateTime.MinValue).FirstOrDefault();
}

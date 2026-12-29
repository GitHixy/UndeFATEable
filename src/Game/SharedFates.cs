using System;
using System.Collections.Generic;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game.UI;

namespace UndeFATEable.Game;

/// <summary>
/// How many FATEs were done in each zone with Shared FATE ranks. The game keeps the count in an achievement of each zone and
/// answers one question at a time.
/// </summary>
public sealed unsafe class SharedFates
{
    private static readonly Dictionary<uint, uint> Achievements = new()
    {
        [813] = 2343, [814] = 2344, [815] = 2345, [816] = 2346, [817] = 2347, [818] = 2348,
        [956] = 3022, [957] = 3023, [958] = 3024, [959] = 3025, [961] = 3026, [960] = 3027,
        [1187] = 3559, [1188] = 3560, [1189] = 3561, [1190] = 3562, [1191] = 3563, [1192] = 3564,
    };

    private readonly Dictionary<uint, int> done = [];
    private readonly Dictionary<uint, DateTime> due = [];
    private uint asking;
    private DateTime askedAt;

    public static bool Has(uint zone) => Achievements.ContainsKey(zone);

    /// <summary>Null until the game has answered.</summary>
    public int? Done(uint zone) => done.TryGetValue(zone, out var n) ? n : null;

    public void Ask(IEnumerable<uint> zones)
    {
        foreach (var z in zones.Where(Has)) due.TryAdd(z, DateTime.UtcNow);
    }

    /// <summary>One more was won there: counted at once, and asked again when the game has it too.</summary>
    public void Won(uint zone)
    {
        if (!Has(zone)) return;
        if (done.TryGetValue(zone, out var n)) done[zone] = n + 1;
        due[zone] = DateTime.UtcNow.AddSeconds(5);
    }

    /// <summary>Another character has its own.</summary>
    public void Forget()
    {
        done.Clear();
        due.Clear();
        asking = 0;
    }

    public void Update()
    {
        var achievement = Achievement.Instance();
        if (achievement == null) return;
        var now = DateTime.UtcNow;
        if (asking != 0)
        {
            if (achievement->ProgressRequestState == Achievement.AchievementState.Loaded && achievement->ProgressAchievementId == Achievements[asking])
            {
                done[asking] = (int)achievement->ProgressCurrent;
                asking = 0;
            }
            else if (now - askedAt > TimeSpan.FromSeconds(5))
            {
                due[asking] = now.AddSeconds(20);
                asking = 0;
            }
            return;
        }
        if (now - askedAt < TimeSpan.FromSeconds(1) || due.Count == 0) return;
        var (zone, at) = due.MinBy(d => d.Value);
        if (at > now) return;
        due.Remove(zone);
        (asking, askedAt) = (zone, now);
        achievement->RequestAchievementProgress(Achievements[zone]);
    }
}

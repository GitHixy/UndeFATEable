using System;
using System.Collections.Generic;
using System.Linq;
using UndeFATEable.Game;
using UndeFATEable.Models;
using UndeFATEable.Rules;

namespace UndeFATEable.Engine;

/// <summary>One line of a goal: how much is done of how much.</summary>
public readonly record struct GoalLine(string Name, int Done, int Needed)
{
    public bool Complete => Done >= Needed;
}

/// <summary>What the run is for: which zones it takes us to, how far it is and when it's done.</summary>
public sealed class Goals(Configuration config, Zones zones, SharedFates ranks)
{
    /// <summary>The zones worth farming now, for the goal chosen.</summary>
    public IReadOnlyCollection<uint> Where => config.Goal switch
    {
        Goal.SharedFates => config.Zones.Where(z => SharedFates.Has(z) && !Ranked(z)).ToList(),
        Goal.Items => Drops().Where(d => Player.ItemCount(d.Item) < d.Count).SelectMany(d => d.Zones).Distinct().ToList(),
        Goal.Levelling => LevelZones.For(Player.Level, zones.Reachable),
        _ => config.Zones,
    };

    /// <summary>Why there's nothing to start, null when there is.</summary>
    public string? Problem => config.Goal switch
    {
        Goal.SharedFates when !config.Zones.Any(SharedFates.Has) => "Pick zones of Shadowbringers or later: the others have no Shared FATE ranks",
        Goal.Items when Drops().Count == 0 => "Choose which items to farm",
        Goal.Levelling when config.LevelJobs.Count == 0 => "Choose the jobs to level",
        Goal.Levelling when NextJob() is { } job && !HasSet(job) => $"Save a gearset for {JobName(job)} first",
        Goal.Gems or Goal.SharedFates when config.Zones.Count == 0 => "Pick at least one zone",
        _ => null,
    };

    /// <summary>The goal is reached, in a line. Null while it isn't.</summary>
    public string? Reached => config.Goal switch
    {
        Goal.SharedFates when config.Zones.Where(SharedFates.Has).ToList() is { Count: > 0 } all && all.All(Ranked) => "every zone you picked is at its highest rank",
        Goal.Items when Drops() is { Count: > 0 } all && all.All(d => Player.ItemCount(d.Item) >= d.Count) => "you have all the items",
        Goal.Levelling when config.LevelJobs.Count > 0 && NextJob() == null => $"every job on the list is level {config.LevelTarget}",
        _ => null,
    };

    /// <summary>How far the goal is, line by line. Empty for one that never ends.</summary>
    public List<GoalLine> Progress() => config.Goal switch
    {
        Goal.SharedFates => config.Zones.Where(SharedFates.Has).Order().Select(z => new GoalLine(zones.Name(z), Math.Min(ranks.Done(z) ?? 0, SharedRank.Total), SharedRank.Total)).ToList(),
        Goal.Items => Drops().Select(d => new GoalLine(Belongings.Name(d.Item), Player.ItemCount(d.Item), d.Count)).ToList(),
        Goal.Levelling => config.LevelJobs.Select(j => new GoalLine(JobName(j), Belongings.LevelOf(j), config.LevelTarget)).ToList(),
        _ => [],
    };

    /// <summary>The first job on the list still under the level asked for.</summary>
    public uint? NextJob() => config.LevelJobs.Where(j => Belongings.LevelOf(j) < config.LevelTarget).Select(j => (uint?)j).FirstOrDefault();

    private List<Drop> Drops()
        => config.OwnItem != 0 && config.ItemSet == "" ? [new Drop(config.OwnItem, [.. config.Zones], config.OwnItemCount)] : ItemSets.Find(config.ItemSet)?.Drops.ToList() ?? [];

    /// <summary>One we don't know yet still has to be farmed.</summary>
    private bool Ranked(uint zone) => ranks.Done(zone) >= SharedRank.Total;

    private static bool HasSet(uint job) => Belongings.Gearsets().Any(g => g.Job == job);

    public static string JobName(uint job)
        => Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().GetRowOrDefault(job)?.Name.ExtractText() is { Length: > 0 } n ? char.ToUpperInvariant(n[0]) + n[1..] : $"job {job}";
}

using System;
using System.Collections.Generic;
using System.Linq;
using UndeFATEable.Models;

namespace UndeFATEable.Rules;

/// <summary>What the choice needs to know besides the FATE itself.</summary>
public sealed record ChoiceContext
{
    public required int PlayerLevel { get; init; }
    public required Func<FateInfo, float> TravelSeconds { get; init; }

    /// <summary>Percent per second others are adding.</summary>
    public Func<FateInfo, float> Rate { get; init; } = _ => 0;
    public Func<FateKind, float> FightSeconds { get; init; } = FightTime.Default;
    public IReadOnlySet<FateKind> SkippedKinds { get; init; } = new HashSet<FateKind>();
    public IReadOnlySet<ushort> SkippedFates { get; init; } = new HashSet<ushort>();

    /// <summary>Set aside for a while: we got stuck there, or knocked out twice.</summary>
    public Func<ushort, bool> SetAside { get; init; } = _ => false;
    public int MaxProgress { get; init; } = 80;
    public int MinSecondsLeft { get; init; } = 60;
}

/// <summary>A FATE with what it's worth, or why it isn't taken.</summary>
/// <param name="Score">Gemstones a minute, trip included. In zones that pay none, a plain measure of speed.</param>
public sealed record Candidate(FateInfo Fate, float Score, float Gems, float Travel, float Fight, string? Rejected)
{
    public bool Ok => Rejected == null;
}

/// <summary>Picks the FATE that pays the most for the time it takes.</summary>
public static class FateChooser
{
    /// <summary>The reward, the next choice and getting going again.</summary>
    private const float Overhead = 10f;

    /// <summary>Over our level by more than this and the monsters hit too hard.</summary>
    private const int LevelsAbove = 3;

    /// <summary>What a FATE counts for where none pays gemstones: only their order matters there.</summary>
    private const float NoGems = 10f;

    /// <summary>How much better another one must be to turn round for it.</summary>
    private const float WorthTurning = 1.3f;

    /// <summary>Gemstones for a gold medal, by the FATE's level.</summary>
    public static int GoldGems(int level) => level switch
    {
        > 90 => 16,
        > 80 => 14,
        > 70 => 12,
        _ => 0,
    };

    public static Candidate Judge(FateInfo f, ChoiceContext c)
    {
        var travel = c.TravelSeconds(f);
        var rate = Math.Max(0, c.Rate(f));
        var onArrival = Math.Min(100f, f.Progress + rate * travel);
        var left = 100f - onArrival;
        var fight = left / 100f * c.FightSeconds(f.Kind);
        if (rate > 0) fight = Math.Min(fight, left / rate);
        fight = Math.Max(fight, 10f);

        // The less there is left to do, the smaller the chance of a gold medal.
        var medal = onArrival <= 50 ? 1f : 1f - (onArrival - 50f) / 100f;
        var gems = GoldGems(f.Level) * (f.Bonus ? 2f : 1f) * medal;
        var worth = gems > 0 ? gems : NoGems * (f.Bonus ? 2f : 1f) * medal;
        return new Candidate(f, worth / (travel + fight + Overhead) * 60f, gems, travel, fight, Reject(f, c, travel, fight, onArrival));
    }

    private static string? Reject(FateInfo f, ChoiceContext c, float travel, float fight, float onArrival)
    {
        if (f.Phase == FatePhase.Over) return "over";
        if (f.Phase == FatePhase.Preparing && !f.WaitsForNpc) return "hasn't started";
        if (c.SkippedFates.Contains(f.Id)) return "on your skip list";
        if (c.SkippedKinds.Contains(f.Kind)) return $"{f.Kind.Label().ToLowerInvariant()} FATEs are off";
        if (c.SetAside(f.Id)) return "went wrong a moment ago";
        if (f.Level > c.PlayerLevel + LevelsAbove) return $"level {f.Level}, too high";
        if (onArrival > c.MaxProgress) return f.Progress > c.MaxProgress ? $"already at {f.Progress}%" : "nearly done by the time we're there";
        if (f.SecondsLeft is { } seconds)
        {
            var there = seconds - travel;
            if (there < c.MinSecondsLeft) return "running out of time";
            if (there < fight) return "not enough time to finish it";
        }
        return null;
    }

    /// <summary>Every FATE judged, the best first and the refused last.</summary>
    public static List<Candidate> Rank(IEnumerable<FateInfo> fates, ChoiceContext c)
        => fates.Select(f => Judge(f, c)).OrderByDescending(x => x.Ok).ThenByDescending(x => x.Score).ToList();

    /// <summary>The one to go for. On the way to one, another has to be clearly better.</summary>
    public static Candidate? Pick(IReadOnlyList<Candidate> ranked, ushort headingTo = 0)
    {
        var best = ranked.FirstOrDefault(x => x.Ok);
        if (best == null || headingTo == 0) return best;
        var current = ranked.FirstOrDefault(x => x.Ok && x.Fate.Id == headingTo);
        return current != null && best.Score < current.Score * WorthTurning ? current : best;
    }
}

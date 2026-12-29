using Xunit;
using System.Numerics;
using UndeFATEable.Models;
using UndeFATEable.Rules;

namespace UndeFATEable.Tests;

public class FateKindTests
{
    [Theory]
    [InlineData(1, 60501u, FateKind.Slay)]
    [InlineData(1, 60502u, FateKind.Boss)]
    [InlineData(4, 60502u, FateKind.Boss)]
    [InlineData(2, 60503u, FateKind.Collect)]
    [InlineData(3, 60505u, FateKind.Escort)]
    [InlineData(4, 60504u, FateKind.Defend)]
    [InlineData(7, 0u, FateKind.Other)]
    public void Kind_comes_from_the_rule_unless_the_icon_says_boss(byte rule, uint icon, FateKind kind) => Assert.Equal(kind, FateKinds.Of(rule, icon));
}

public class FateChooserTests
{
    private static FateInfo Fate(ushort id, int progress = 0, float? left = 800, bool bonus = false, int level = 98, FateKind kind = FateKind.Slay)
        => new() { Id = id, Level = level, Progress = progress, SecondsLeft = left, Bonus = bonus, Kind = kind };

    /// <summary>The trip in seconds is the id: near ones have small ids.</summary>
    private static ChoiceContext Context(Func<FateInfo, float>? rate = null, HashSet<FateKind>? skipped = null)
        => new() { PlayerLevel = 100, TravelSeconds = f => f.Id, Rate = rate ?? (_ => 0), SkippedKinds = skipped ?? [] };

    [Fact]
    public void The_nearer_of_two_equal_fates_wins()
        => Assert.Equal(20, FateChooser.Pick(FateChooser.Rank([Fate(60), Fate(20)], Context()))!.Fate.Id);

    [Fact]
    public void A_bonus_fate_is_worth_a_longer_trip()
        => Assert.Equal(60, FateChooser.Pick(FateChooser.Rank([Fate(60, bonus: true), Fate(20)], Context()))!.Fate.Id);

    [Fact]
    public void One_that_others_will_have_finished_is_refused()
    {
        Assert.NotNull(FateChooser.Judge(Fate(50, progress: 40), Context(rate: _ => 1)).Rejected);
        Assert.Null(FateChooser.Judge(Fate(50, progress: 40), Context()).Rejected);
    }

    [Fact]
    public void One_that_cannot_be_finished_in_time_is_refused()
    {
        Assert.NotNull(FateChooser.Judge(Fate(20, left: 130), Context()).Rejected);
        Assert.NotNull(FateChooser.Judge(Fate(20, left: 70, progress: 70), Context()).Rejected);
        Assert.Null(FateChooser.Judge(Fate(20, left: 200), Context()).Rejected);
    }

    [Fact]
    public void Preparing_is_taken_only_with_an_npc_to_start_it()
    {
        var waiting = Fate(20, left: null) with { Phase = FatePhase.Preparing };
        Assert.NotNull(FateChooser.Judge(waiting, Context()).Rejected);
        Assert.Null(FateChooser.Judge(waiting with { StartNpc = 5 }, Context()).Rejected);
    }

    [Fact]
    public void Skipped_kinds_and_too_high_levels_are_refused()
    {
        Assert.NotNull(FateChooser.Judge(Fate(20, kind: FateKind.Escort), Context(skipped: [FateKind.Escort])).Rejected);
        Assert.NotNull(FateChooser.Judge(Fate(20, level: 98), Context() with { PlayerLevel = 90 }).Rejected);
        Assert.Null(FateChooser.Judge(Fate(20, level: 30), Context()).Rejected);
    }

    [Fact]
    public void On_the_way_only_a_clearly_better_one_turns_us_round()
    {
        var c = Context();
        Assert.Equal(30, FateChooser.Pick(FateChooser.Rank([Fate(30), Fate(20)], c), 30)!.Fate.Id);
        Assert.Equal(20, FateChooser.Pick(FateChooser.Rank([Fate(30), Fate(20, bonus: true)], c), 30)!.Fate.Id);
        Assert.Equal(20, FateChooser.Pick(FateChooser.Rank([Fate(30, progress: 90), Fate(20)], c), 30)!.Fate.Id);
    }

    [Fact]
    public void Zones_without_gemstones_still_get_an_order()
        => Assert.Equal(20, FateChooser.Pick(FateChooser.Rank([Fate(60, level: 45), Fate(20, level: 45)], Context()))!.Fate.Id);
}

public class EstimateTests
{
    [Fact]
    public void Progress_rate_needs_a_few_seconds_and_starts_over_when_an_id_comes_back()
    {
        var p = new ProgressTracker();
        p.Add(1, 10, 0);
        p.Add(1, 12, 2);
        Assert.Equal(0, p.Rate(1));
        p.Add(1, 30, 10);
        Assert.Equal(2, p.Rate(1), 3);
        p.Add(1, 0, 12);
        Assert.Equal(0, p.Rate(1));
    }

    [Fact]
    public void Old_progress_is_forgotten()
    {
        var p = new ProgressTracker();
        for (var t = 0; t <= 200; t += 2) p.Add(1, t < 100 ? t / 2 : 50, t);
        Assert.Equal(0, p.Rate(1));
    }

    [Fact]
    public void A_fight_joined_near_its_end_teaches_nothing()
    {
        Assert.Equal(120, FightTime.Learn(120, 10, 80));
        Assert.Equal(136, FightTime.Learn(120, 100, 50), 3);
    }

    [Fact]
    public void A_teleport_is_counted_when_it_is_quicker()
    {
        var far = new Vector3(1500, 0, 0);
        var direct = TravelTime.To(default, far, [], 18);
        Assert.True(TravelTime.To(default, far, [new Vector2(1450, 0)], 18) < direct);
        Assert.Equal(direct, TravelTime.To(default, far, [new Vector2(-900, 0)], 18));
    }

    [Fact]
    public void Travel_speed_learns_from_long_trips_only()
    {
        Assert.Equal(18, TravelTime.Learn(18, 100, 20));
        Assert.Equal(18.4f, TravelTime.Learn(18, 400, 27), 3);
    }
}

public class RunRuleTests
{
    [Fact]
    public void The_zone_left_the_longest_ago_comes_next()
    {
        var left = new Dictionary<uint, DateTime> { [1] = new(2026, 1, 1, 12, 0, 0), [2] = new(2026, 1, 1, 11, 0, 0) };
        Assert.Equal(2u, ZoneOrder.Next([1, 2, 3], 3, left, _ => true));
        Assert.Equal(1u, ZoneOrder.Next([1, 2, 3], 3, left, z => z != 2));
        Assert.Equal(4u, ZoneOrder.Next([1, 2, 4], 3, left, _ => true));
        Assert.Null(ZoneOrder.Next([3], 3, left, _ => true));
    }

    [Fact]
    public void Limits_stop_the_run()
    {
        Assert.Null(StopRules.Reason(0, 0, true, TimeSpan.FromHours(9), 200, 1000));
        Assert.NotNull(StopRules.Reason(60, 0, false, TimeSpan.FromMinutes(60), 0, 0));
        Assert.NotNull(StopRules.Reason(0, 10, false, default, 10, 0));
        Assert.NotNull(StopRules.Reason(0, 0, true, default, 0, 1450));
        Assert.Null(StopRules.Reason(0, 0, false, default, 0, 1500));
    }

    [Fact]
    public void A_fight_going_nowhere_is_nudged_then_left()
    {
        var w = new StallWatch(20, 100);
        w.Reset(0);
        Assert.Equal(Stall.None, w.Look(7, 1));
        Assert.Equal(Stall.None, w.Look(7, 15));
        Assert.Equal(Stall.Nudge, w.Look(7, 22));
        Assert.Equal(Stall.None, w.Look(7, 23));
        Assert.Equal(Stall.Nudge, w.Look(7, 43));
        Assert.Equal(Stall.None, w.Look(8, 60));
        Assert.Equal(Stall.GiveUp, w.Look(8, 161));
    }

    [Fact]
    public void Landings_are_inside_the_ring_on_our_side()
    {
        var random = new Random(1);
        var center = new Vector3(100, 5, -40);
        var from = new Vector3(400, 60, -40);
        for (var i = 0; i < 500; i++)
        {
            var spot = Humanizer.Landing(center, 40, from, random);
            Assert.True(TravelTime.Flat(spot, center) <= 40 * 0.65f);
            Assert.True(TravelTime.Flat(spot, from) < TravelTime.Flat(center, from));
        }
    }

    [Fact]
    public void Settings_from_a_broken_file_come_back_into_range()
    {
        var c = new Configuration { MaxProgress = 400, TravelSpeed = float.NaN, FightSeconds = { [FateKind.Boss] = -3 } };
        c.Sanitize();
        Assert.Equal(99, c.MaxProgress);
        Assert.Equal(TravelTime.DefaultSpeed, c.TravelSpeed);
        Assert.Equal(FightTime.Shortest, c.FightSeconds[FateKind.Boss]);
    }
}

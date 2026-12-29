using System.Buffers.Binary;
using System.Numerics;
using UndeFATEable.Cinema;
using UndeFATEable.Ipc;
using UndeFATEable.Models;
using UndeFATEable.Rules;
using Xunit;

namespace UndeFATEable.Tests;

public class UnstickTests
{
    private static List<Remedy> Watch(Func<double, Vector3> at, double seconds, Func<double, bool>? moving = null)
    {
        var (u, found) = (new Unstick(), new List<Remedy>());
        u.Reset(at(0), 0);
        for (var t = 0.1; t <= seconds; t += 0.1)
            if (u.Look(at(t), t, moving?.Invoke(t) ?? true) is var r and not Remedy.None) found.Add(r);
        return found;
    }

    [Fact]
    public void Standing_still_goes_through_every_remedy_once()
        => Assert.Equal([Remedy.Jump, Remedy.NewRoute, Remedy.StepAside, Remedy.Remount, Remedy.StepAside, Remedy.GiveUp], Watch(_ => default, 60));

    [Fact]
    public void Shaking_against_a_wall_is_still_stuck()
        => Assert.Contains(Remedy.GiveUp, Watch(t => new Vector3(3 * MathF.Sin((float)t * 5), 0, 0), 40));

    [Fact]
    public void Walking_is_not_stuck() => Assert.Empty(Watch(t => new Vector3((float)t * 6, 0, 0), 60));

    [Fact]
    public void Standing_still_on_purpose_is_not_stuck() => Assert.Empty(Watch(_ => default, 60, _ => false));

    [Fact]
    public void Time_nobody_was_watching_does_not_count()
    {
        var u = new Unstick();
        u.Reset(default, 0);
        Assert.Equal(Remedy.None, u.Look(default, 100, true));
    }
}

public class SpendingTests
{
    private static readonly Dictionary<uint, int> Prices = new() { [1] = 600, [2] = 100, [3] = 0 };

    private static (uint Item, int Total)? Next(int gems, Dictionary<uint, int> held, uint refused, params Wish[] wishes)
        => Spending.Next(wishes, gems, i => held.GetValueOrDefault(i), i => Prices.GetValueOrDefault(i), i => i == refused);

    [Fact]
    public void A_dear_item_on_top_is_saved_for() => Assert.Null(Next(500, [], 0, new Wish(1, 1), new Wish(2, 5)));

    [Fact]
    public void A_complete_or_refused_item_lets_the_next_through()
    {
        Assert.Equal((2u, 5), Next(500, new() { [1] = 1 }, 0, new Wish(1, 1), new Wish(2, 5)));
        Assert.Equal((2u, 5), Next(500, [], 1, new Wish(1, 1), new Wish(2, 5)));
    }

    [Fact]
    public void It_buys_what_the_gemstones_pay_for_and_no_more_than_wanted()
    {
        Assert.Equal((2u, 7), Next(350, new() { [2] = 4 }, 0, new Wish(2, 99)));
        Assert.Equal((2u, 5), Next(900, new() { [2] = 4 }, 0, new Wish(2, 5)));
        Assert.Equal((2u, 13), Next(900, new() { [2] = 4 }, 0, new Wish(2, 0)));
    }

    [Fact]
    public void Supplies_are_bought_only_when_running_out()
    {
        Supply[] supplies = [new(1, 13, 99), new(2, 2, 20)];
        (uint, int)? Restock(int first, int second, uint refused = 0) => Spending.Restock(supplies, i => i == 1 ? first : second, i => i == refused);
        Assert.Null(Restock(13, 2));
        Assert.Equal((1u, 99), Restock(12, 0));
        Assert.Equal((2u, 20), Restock(50, 1));
        Assert.Equal((2u, 20), Restock(0, 0, refused: 1));
    }

    [Fact]
    public void An_item_without_a_price_is_passed_over() => Assert.Equal((2u, 1), Next(100, [], 0, new Wish(3, 1), new Wish(2, 1)));

    [Fact]
    public void Shopping_waits_for_a_dear_item_but_never_past_the_cap()
    {
        Assert.Equal(1000, Spending.GoAt(1000, 100));
        Assert.Equal(1200, Spending.GoAt(1000, 1200));
        Assert.Equal(1440, Spending.GoAt(1000, 5000));
    }
}

public class GoalTests
{
    [Fact]
    public void Levelling_goes_where_the_fates_suit_the_level()
    {
        Assert.Contains(1187u, LevelZones.For(93, _ => true));
        Assert.DoesNotContain(1187u, LevelZones.For(93, z => z != 1187));
        for (var level = 5; level <= 100; level++)
        {
            var zones = LevelZones.For(level, _ => true);
            Assert.NotEmpty(zones);
            Assert.All(zones, z => Assert.True(LevelZones.All[z].Low <= level + 1));
        }
    }

    [Theory]
    [InlineData(0, false, 1, 3, 6)]
    [InlineData(6, false, 2, 3, 60)]
    [InlineData(66, false, 3, 3, 0)]
    [InlineData(25, true, 2, 4, 20)]
    [InlineData(66, true, 4, 4, 0)]
    public void Shared_fate_ranks(int fates, bool dawntrail, int rank, int max, int needed)
    {
        var r = SharedRank.Of(fates, dawntrail);
        Assert.Equal((rank, max, needed), (r.Rank, r.Max, r.Needed));
    }

    [Fact]
    public void The_instance_left_the_longest_ago_comes_next_after_its_rest()
    {
        var now = new DateTime(2026, 1, 1, 12, 0, 0);
        Assert.Equal(3, Instances.Next(3, 1, i => i == 2 ? now.AddMinutes(-10) : null, now));
        Assert.Equal(2, Instances.Next(3, 1, i => now.AddMinutes(i == 2 ? -10 : -1), now));
        Assert.Equal(0, Instances.Next(3, 1, _ => now.AddMinutes(-1), now));
        Assert.Equal(0, Instances.Next(0, 0, _ => null, now));
    }
}

public class PartyTests
{
    private static FateInfo Fate(ushort id, float x, float z) => new() { Id = id, Position = new Vector3(x, 0, z), Radius = 40 };

    [Fact]
    public void The_leaders_fate_is_the_one_around_them_or_ahead_of_them()
    {
        FateInfo[] fates = [Fate(1, 500, 0), Fate(2, 0, 500), Fate(3, 900, 0)];
        Assert.Equal((ushort?)2, PartyRules.LeadersFate(fates, default, new Vector3(0, 0, 480))?.Id);
        Assert.Equal((ushort?)1, PartyRules.LeadersFate(fates, default, new Vector3(60, 0, 0))?.Id);
        Assert.Null(PartyRules.LeadersFate(fates, default, new Vector3(5, 0, 0)));
        Assert.Null(PartyRules.LeadersFate(fates, default, new Vector3(-60, 0, 0)));
    }

    [Fact]
    public void The_leader_waits_for_everyone_up_to_a_point()
    {
        Assert.True(PartyRules.SetOff([(true, true, 10)], 0, 30));
        Assert.False(PartyRules.SetOff([(true, true, 10), (true, false, 5)], 0, 30));
        Assert.False(PartyRules.SetOff([(false, true, 0)], 29, 30));
        Assert.True(PartyRules.SetOff([(false, true, 0)], 30, 30));
    }

    [Fact]
    public void Members_land_apart_and_inside_the_ring()
    {
        var random = new Random(3);
        var from = new Vector3(400, 0, 0);
        for (var i = 0; i < 200; i++)
        {
            var angles = Enumerable.Range(0, 4).Select(m => Humanizer.Landing(default, 40, from, random, m, 4)).ToList();
            Assert.All(angles, a => Assert.True(a.Length() < 36));
            var turned = angles.Select(a => MathF.Atan2(a.Z, a.X)).ToList();
            Assert.Equal(turned.Order(), turned);
        }
    }
}

public class WalkableMapTests
{
    private const int Size = 40;

    /// <summary>Flat ground with a wall all along x = 20 and a ledge from z = 30 on.</summary>
    private static WalkableMap Map()
    {
        var floors = new float[Size * Size];
        for (var z = 0; z < Size; z++)
            for (var x = 0; x < Size; x++)
                floors[z * Size + x] = x == 20 ? float.NaN : z >= 30 ? 5f : 0f;
        return WalkableMap.Around(floors, Size, default, 1f, new Vector3(5.5f, 0, 5.5f))!;
    }

    [Fact]
    public void Only_what_can_be_walked_to_is_on_it()
    {
        var map = Map();
        Assert.Equal((20, 30), (map.Width, map.Height));
        Assert.True(map.Holds(new Vector3(10, 0, 10)));
        Assert.False(map.Holds(new Vector3(30, 0, 10)));
        Assert.False(map.Holds(new Vector3(10, 5, 35)));
        Assert.Null(WalkableMap.Around(Enumerable.Repeat(float.NaN, 100).ToArray(), 10, default, 1f, new Vector3(5, 0, 5)));
    }

    [Fact]
    public void The_share_of_a_ring_that_can_be_walked_on()
    {
        Assert.Equal(1f, Map().Share(new Vector3(10, 0, 15), 5));
        Assert.InRange(Map().Share(new Vector3(20, 0, 15), 8), 0.4f, 0.6f);
        Assert.Equal(0f, Map().Share(new Vector3(35, 0, 15), 5));
    }

    [Fact]
    public void The_picture_has_the_size_it_says()
    {
        var file = Map().ToBitmap();
        Assert.Equal((byte)'B', file[0]);
        Assert.Equal(file.Length, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(2)));
        Assert.Equal(62 + 30 * 4, file.Length);
        Assert.Equal(0, file[62]);
        Assert.Equal(0x0F, file[62 + 2] & 0x0F);
    }
}

public class ShotTests
{
    [Fact]
    public void On_a_mount_no_shot_stands_still()
    {
        var random = new Random(5);
        for (var i = 0; i < 300; i++)
            Assert.False(ShotRule.Stands(ShotRule.Next(false, Shot.Follow, Shot.Side, random.NextDouble, _ => true, riding: true)!.Value));
    }

    [Fact]
    public void Shots_of_a_monster_need_one()
    {
        var random = new Random(6);
        for (var i = 0; i < 300; i++)
            Assert.False(ShotRule.NeedsFoe(ShotRule.Next(true, Shot.Orbit, Shot.High, random.NextDouble, _ => true)!.Value));
        Assert.Null(ShotRule.Next(true, Shot.Orbit, Shot.High, random.NextDouble, _ => false));
    }
}

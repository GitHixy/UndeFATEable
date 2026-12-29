using System;
using System.Collections.Generic;
using System.Linq;
using UndeFATEable.Rules;

namespace UndeFATEable.Models;

public enum AttackEngine
{
    /// <summary>VBM's own rotation.</summary>
    Vbm,

    /// <summary>RotationSolver Reborn attacks; VBM still picks targets, moves and dodges.</summary>
    Rsr,
}

/// <summary>What the run is for. The order is saved in the settings: add new ones at the end.</summary>
public enum Goal
{
    Gems,
    SharedFates,
    Items,
    Levelling,
}

public enum PartyRole
{
    Solo,

    /// <summary>Chooses the FATEs and waits for the others.</summary>
    Lead,

    /// <summary>Goes where the party leader goes.</summary>
    Follow,
}

public enum RepairWay
{
    Off,

    /// <summary>With our own dark matter, at a mender when that can't be done.</summary>
    Self,
    Mender,
}

/// <summary>The companion chocobo's stances, by the game's own ids.</summary>
public enum Stance : uint
{
    Free = 4,
    Defender = 5,
    Attacker = 6,
    Healer = 7,
}

public sealed class Configuration
{
    public Goal Goal { get; set; } = Goal.Gems;

    /// <summary>The Dawntrail zones, for a first start with something to do.</summary>
    public HashSet<uint> Zones { get; set; } = [1187, 1188, 1189, 1190, 1191, 1192];

    /// <summary>Which of the known sets of items is being farmed, and an item of the player's own choice.</summary>
    public string ItemSet { get; set; } = "";
    public uint OwnItem { get; set; }
    public int OwnItemCount { get; set; } = 1;

    /// <summary>Jobs to level, in order, by their ClassJob id.</summary>
    public List<uint> LevelJobs { get; set; } = [];
    public int LevelTarget { get; set; } = 100;

    public HashSet<FateKind> SkippedKinds { get; set; } = [];

    /// <summary>FATEs never taken. The first four are known to leave a bot stuck.</summary>
    public HashSet<ushort> SkippedFates { get; set; } = [1831, 1832, 1914, 1915];

    /// <summary>A FATE expected to be past this on arrival isn't worth the trip.</summary>
    public int MaxProgress { get; set; } = 80;
    public int MinSecondsLeft { get; set; } = 60;

    /// <summary>How long a zone with nothing to do is given before the next one.</summary>
    public int ZonePatience { get; set; } = 30;

    /// <summary>Other instances of a zone come before other zones.</summary>
    public bool SwitchInstance { get; set; } = true;

    public AttackEngine Attacks { get; set; } = AttackEngine.Vbm;

    /// <summary>Enemies fought at once, 0 for no limit.</summary>
    public int MaxPull { get; set; } = 5;

    /// <summary>Seconds on the ground before going back to the home point, for someone to raise us.</summary>
    public int RaiseWait { get; set; } = 15;

    /// <summary>Varied landing spots and short pauses between FATEs.</summary>
    public bool Humanize { get; set; } = true;

    public PartyRole Party { get; set; } = PartyRole.Solo;

    /// <summary>Seconds the leader waits for the others before the next FATE.</summary>
    public int PartyWait { get; set; } = 20;

    public bool Spend { get; set; }

    /// <summary>What to buy, in order, by the expansion being farmed.</summary>
    public Dictionary<uint, List<Wish>> Wishes { get; set; } = [];
    public int SpendAt { get; set; } = 1000;

    public RepairWay Repair { get; set; } = RepairWay.Self;
    public int RepairBelow { get; set; } = 25;

    /// <summary>Dark matter is bought when it runs out, up to this many. Only for our own repairs.</summary>
    public bool BuyDarkMatter { get; set; }
    public int DarkMatterStock { get; set; } = 99;
    public bool Eat { get; set; }

    /// <summary>0 eats the best meal in the bags.</summary>
    public uint Food { get; set; }
    public bool ExtractMateria { get; set; }
    public bool Chocobo { get; set; }
    public Stance ChocoboStance { get; set; } = Stance.Healer;

    /// <summary>Gysahl Greens are bought when they run out, up to this many. Only with the chocobo on.</summary>
    public bool BuyGreens { get; set; }
    public int GreensStock { get; set; } = 20;
    public bool Retainers { get; set; }

    public int StopAfterMinutes { get; set; }
    public int StopAfterFates { get; set; }
    public bool StopAtGemCap { get; set; } = true;

    public bool Overlay { get; set; } = true;
    public bool OverlayLocked { get; set; }

    /// <summary>The key of the cinematic view, 0 for none. F10 to begin with.</summary>
    public int CinemaKey { get; set; } = 0x79;

    /// <summary>What this player's fights and trips really take: the choice gets better with use.</summary>
    public Dictionary<FateKind, float> FightSeconds { get; set; } = [];
    public float TravelSpeed { get; set; } = TravelTime.DefaultSpeed;

    public List<Wish> WishesOf(uint expansion) => Wishes.TryGetValue(expansion, out var list) ? list : Wishes[expansion] = [];
    public bool Shopping => Spend && Wishes.Values.Any(w => w.Count > 0);

    public bool KeepsDarkMatter => Repair == RepairWay.Self && BuyDarkMatter;
    public bool KeepsGreens => Chocobo && BuyGreens;

    /// <summary>Knightshopper has something to do for us.</summary>
    public bool UsesShop => Shopping || KeepsDarkMatter || KeepsGreens;

    public void Sanitize()
    {
        MaxProgress = Math.Clamp(MaxProgress, 10, 99);
        MinSecondsLeft = Math.Clamp(MinSecondsLeft, 0, 600);
        ZonePatience = Math.Clamp(ZonePatience, 5, 600);
        MaxPull = Math.Clamp(MaxPull, 0, 30);
        RaiseWait = Math.Clamp(RaiseWait, 0, 120);
        PartyWait = Math.Clamp(PartyWait, 0, 120);
        SpendAt = Math.Clamp(SpendAt, 50, StopRules.GemCap - StopRules.GemRoom);
        RepairBelow = Math.Clamp(RepairBelow, 1, 99);
        DarkMatterStock = Math.Clamp(DarkMatterStock, 20, 999);
        GreensStock = Math.Clamp(GreensStock, 5, 999);
        LevelTarget = Math.Clamp(LevelTarget, 2, 100);
        OwnItemCount = Math.Clamp(OwnItemCount, 1, 9999);
        StopAfterMinutes = Math.Max(0, StopAfterMinutes);
        StopAfterFates = Math.Max(0, StopAfterFates);
        foreach (var list in Wishes.Values)
            for (var i = 0; i < list.Count; i++) list[i] = list[i] with { Target = Math.Clamp(list[i].Target, 0, 9999) };
        TravelSpeed = float.IsFinite(TravelSpeed) ? Math.Clamp(TravelSpeed, TravelTime.SlowestSpeed, TravelTime.FastestSpeed) : TravelTime.DefaultSpeed;
        foreach (var kind in FightSeconds.Keys.ToList())
            FightSeconds[kind] = float.IsFinite(FightSeconds[kind]) ? Math.Clamp(FightSeconds[kind], FightTime.Shortest, FightTime.Longest) : FightTime.Default(kind);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using Dalamud.Game.ClientState.Objects.Types;
using UndeFATEable.Game;
using UndeFATEable.Ipc;
using UndeFATEable.Models;
using UndeFATEable.Rules;

namespace UndeFATEable.Engine;

public enum Phase
{
    Idle,

    /// <summary>Picking the next FATE, or waiting for one.</summary>
    Choosing,
    Travelling,

    /// <summary>Talking to the NPC that starts it.</summary>
    Starting,
    Fighting,

    /// <summary>Handing in the last items of a collect FATE that is already full.</summary>
    HandingIn,
    ChangingZone,

    /// <summary>Repairs, food, shopping, retainers, another instance.</summary>
    Errand,

    /// <summary>Attacked outside a FATE.</summary>
    Defending,
    KnockedOut,
}

/// <summary>
/// The run: pick a FATE, get there, finish it, again. VBM fights and Mapping the Realm moves us, and never both at once. The FATE is
/// read again from the game at every step.
/// </summary>
public sealed partial class Runner : IDisposable
{
    private static readonly TimeSpan TickEvery = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan SetAsideFor = TimeSpan.FromMinutes(10);

    /// <summary>With Twist of Fate on, FATEs pay more and leaving the zone loses it.</summary>
    private const int TwistPatience = 4;

    /// <summary>From this progress on it's worth knowing where to go next.</summary>
    private const int AlmostDone = 70;

    /// <summary>Trips in a row that led nowhere before teleporting out, leaving the zone, and stopping.</summary>
    private const int TeleportOut = 2, LeaveZone = 4, StopTrying = 7;

    private const double SlowestPlan = 8;

    private const string Looking = "Looking for a FATE";

    private readonly Plugin plugin;
    private readonly Random random = new();
    private readonly ProgressTracker progress = new();
    private readonly Rewards rewards;
    private readonly WindowHelpers helpers = new();
    private readonly StallWatch stall = new();
    private readonly Dictionary<ushort, DateTime> setAside = [];
    private readonly Dictionary<uint, DateTime> zoneSetAside = [], zoneLeftAt = [];
    private readonly Dictionary<ushort, int> knockOutsAt = [];

    /// <summary>FATEs we took part in whose reward is still to come: leaving the zone would lose it.</summary>
    private readonly Dictionary<ushort, (FateInfo Fate, DateTime Since, float Seconds)> owed = [];

    private readonly Dictionary<int, DateTime> lastTimes = [];
    private readonly Unstick unstick = new();
    private readonly Goals goals;
    private DateTime? asideUntil;
    private DateTime setOffAt;
    private Vector3 setOffFrom;
    private int lostTrips, teleportedAfter;
    private DateTime arrivedInZone;
    private uint lastZone;
    private DateTime lastTick, since, movedAt, readyAt, combatOverAt, strayedAt, problemAt;
    private Vector3 lastPosition;
    private ushort goal;
    private FateInfo? goalFate;
    private uint farmZone;
    private int attempts;
    private Vector3 landing, headingFor;
    private float? trip;
    private int progressOnArrival;
    private bool walkingBack;

    public Vbm Vbm { get; } = new();
    public Realm Realm { get; } = new();
    public Rsr Rsr { get; } = new();
    public Zones Zones { get; } = new();
    public GemShop Gemstones { get; } = new();
    public Knightshopper Shop { get; } = new();
    public Lifestream Lifestream { get; } = new();
    public AutoRetainer Retainers { get; } = new();
    public FateLimit FateLimit { get; } = new();
    public SharedFates Ranks { get; } = new();
    public ObstacleMaps Maps { get; }
    public Goals Goals => goals;
    public Dependencies Deps { get; }

    public Phase Phase { get; private set; } = Phase.Idle;
    public bool Running => Phase != Phase.Idle;

    /// <summary>What it's doing, in a line.</summary>
    public string Step { get; private set; } = "Ready";

    /// <summary>Why the last run ended.</summary>
    public string? Ended { get; private set; }
    public bool EndedBadly { get; private set; }
    public Session? Session { get; private set; }
    public FateInfo? Current => goalFate;

    /// <summary>Where we go after this one, once it's nearly over.</summary>
    public Candidate? Next { get; private set; }
    public bool FightingBoss => Phase == Phase.Fighting && goalFate?.Kind == FateKind.Boss;

    /// <summary>Something is in the way and it's working its way out.</summary>
    public bool Struggling => Phase is Phase.Travelling or Phase.ChangingZone && unstick.Struggling;

    /// <summary>This zone's FATEs, the best first. Also read while stopped, for the window.</summary>
    public IReadOnlyList<Candidate> Ranked { get; private set; } = [];
    public bool RewardsKnown => rewards.Watching;
    public List<(DateTime At, string Text)> Events { get; } = [];

    private Configuration Config => plugin.Configuration;
    private static DateTime Now => DateTime.UtcNow;
    private static double Clock => Environment.TickCount64 / 1000.0;
    private double InPhase => (Now - since).TotalSeconds;

    public Runner(Plugin plugin)
    {
        this.plugin = plugin;
        Maps = new ObstacleMaps(Vbm);
        goals = new Goals(Config, Zones, Ranks);
        Deps = new Dependencies(Config, Vbm, Realm, Rsr, Shop, Lifestream, Retainers);
        // Last: it hooks the game, and anything failing after it would leave the hook behind.
        rewards = new Rewards();
    }

    // ------------------------------------------------------------------ Start and stop

    /// <summary>Why it can't start now, null when it can.</summary>
    public string? CantStart()
    {
        if (Player.Me == null) return "Log in first";
        if (Player.InDuty) return "You're in a duty";
        var levelling = Config.Goal == Models.Goal.Levelling && Config.Party != PartyRole.Follow;
        if (!Player.CanFight && !levelling) return "Change to a combat job";
        if (Config.Party != PartyRole.Follow)
        {
            if (goals.Problem is { } problem) return problem;
            if (goals.Reached is { } reached) return $"Nothing left to do: {reached}";
            if (!levelling && !goals.Where.Any(Zones.Reachable)) return "You aren't attuned to any aetheryte in the zones to farm";
        }
        if (Config.UsesShop && KnightshopperConsent.Missing(Plugin.InternalName) is { } consent) return $"In Knightshopper's settings, {consent}";
        return Deps.Problem;
    }

    public void Start()
    {
        if (Running) return;
        Deps.Refresh(force: true);
        var problem = CantStart() ?? Vbm.Prepare(Config.Attacks, Config.MaxPull, Player.FightsClose, Config.Humanize);
        if (problem != null)
        {
            Vbm.GiveBack();
            (Ended, EndedBadly) = (problem, true);
            Tell($"Can't start: {problem}");
            return;
        }

        setAside.Clear();
        zoneSetAside.Clear();
        zoneLeftAt.Clear();
        knockOutsAt.Clear();
        owed.Clear();
        rewards.Clear();
        restingUntil.Clear();
        wontSell.Clear();
        instanceLeftAt.Clear();
        leaderTrail.Clear();
        lostTrips = teleportedAfter = 0;
        readyToGo = null;
        Next = null;
        helpers.Begin();
        Ranks.Ask(Config.Zones);
        Vbm.Fight(false);
        Session = new Session();
        problemAt = Now;
        (Ended, EndedBadly) = (null, false);
        farmZone = goals.Where.Contains(Player.Zone) ? Player.Zone : 0;
        Tell("Started");
        Enter(Phase.Choosing, Looking);
    }

    public void Stop(string why, bool badly = false)
    {
        if (!Running) return;
        Phase = Phase.Idle;
        Step = "Stopped";
        (Ended, EndedBadly) = (why, badly);
        EndErrand();
        Drop();
        Next = null;
        Realm.Stop();
        Rsr.Off();
        Maps.Clear();
        FateLimit.Focus(0);
        Vbm.GiveBack();
        helpers.End();
        Session?.End();
        plugin.ConfigService.Save();
        Tell($"Stopped: {why}");
    }

    public void Dispose()
    {
        Stop("the plugin was turned off");
        rewards.Dispose();
        Maps.Dispose();
    }

    private void Tell(string text)
    {
        Events.Add((DateTime.Now, text));
        if (Events.Count > 300) Events.RemoveAt(0);
        Plugin.Log.Info("{Event}", text);
    }

    private void Enter(Phase phase, string step)
    {
        if (phase != Phase) Plugin.Log.Debug("{From} -> {To}: {Step}", Phase, phase, step);
        Phase = phase;
        Step = step;
        since = movedAt = Now;
        lastPosition = Player.Me?.Position ?? default;
    }

    private void Drop()
    {
        goal = 0;
        goalFate = null;
        attempts = 0;
        trip = null;
        walkingBack = false;
        asideUntil = null;
    }

    /// <summary>True once every so many seconds, for what mustn't be done at every tick. Each place that asks has its own clock.</summary>
    private bool Every(double seconds, [CallerLineNumber] int place = 0)
    {
        if (lastTimes.TryGetValue(place, out var last) && (Now - last).TotalSeconds < seconds) return false;
        lastTimes[place] = Now;
        return true;
    }

    // ------------------------------------------------------------------ Every tick

    public void Update()
    {
        if (Now - lastTick < TickEvery) return;
        lastTick = Now;
        if (Player.Loading)
        {
            Ranked = [];
            unstick.Reset(default, Clock);
            // The loading screen isn't standing still, and a teleport says nothing about how fast we fly.
            movedAt = Now;
            trip = null;
            return;
        }

        if (lastZone != Player.Zone) (lastZone, arrivedInZone) = (Player.Zone, Now);
        Ranks.Update();
        var fates = Fates.Read();
        foreach (var f in fates) progress.Add(f.Id, f.Progress, Clock);
        progress.Keep(fates.Select(f => f.Id).ToHashSet());
        Ranked = FateChooser.Rank(fates, Context());
        if (!Running) return;

        if (Player.InDuty)
        {
            Stop("you entered a duty");
            return;
        }
        // A plugin that updates itself is gone for a few seconds.
        if (Deps.Problem is not { } problem) problemAt = Now;
        else if ((Now - problemAt).TotalSeconds > 10)
        {
            Stop(problem, badly: true);
            return;
        }

        goalFate = goal == 0 ? null : fates.FirstOrDefault(f => f.Id == goal);
        FateLimit.Focus(goal);
        Next = Phase is Phase.Fighting or Phase.HandingIn && goalFate is { } now && (now.Progress >= AlmostDone || now.SecondsLeft < 40)
            ? FateChooser.Pick(Ranked.Where(c => c.Fate.Id != goal).ToList()) : null;
        CollectRewards(fates);
        if (Player.Dead)
        {
            if (Phase != Phase.KnockedOut) KnockedOut();
            WaitForRevive();
            return;
        }

        switch (Phase)
        {
            case Phase.Choosing: Choose(); break;
            case Phase.Travelling: Travel(); break;
            case Phase.Starting: StartFate(); break;
            case Phase.Fighting: Fight(); break;
            case Phase.HandingIn: HandInTheRest(); break;
            case Phase.ChangingZone: ChangeZone(); break;
            case Phase.Errand: RunErrand(); break;
            case Phase.Defending: Defend(); break;
            case Phase.KnockedOut:
                Tell("Back on our feet");
                Enter(Phase.Choosing, Looking);
                break;
        }
    }

    private ChoiceContext Context()
    {
        var from = Player.Me!.Position;
        var landings = Zones.Landings(Player.Zone);
        return new ChoiceContext
        {
            PlayerLevel = Player.Level,
            TravelSeconds = f => TravelTime.To(from, f.Position, landings, Config.TravelSpeed),
            Rate = f => progress.Rate(f.Id),
            FightSeconds = k => FightTime.Of(Config.FightSeconds, k),
            SkippedKinds = Config.SkippedKinds,
            SkippedFates = Config.SkippedFates,
            SetAside = id => setAside.TryGetValue(id, out var until) && until > Now,
            MaxProgress = Config.MaxProgress,
            MinSecondsLeft = Config.MinSecondsLeft,
        };
    }

    private void SetAside(string why)
    {
        if (goal != 0) setAside[goal] = Now + SetAsideFor;
        owed.Remove(goal);
        Tell($"Leaving {goalFate?.Name ?? "the FATE"}: {why}");
        EndFight();
        Drop();
        Enter(Phase.Choosing, Looking);
    }

    /// <summary>The player doesn't want this one.</summary>
    public void Skip()
    {
        if (goal == 0 || Phase is not (Phase.Travelling or Phase.Starting or Phase.Fighting or Phase.HandingIn)) return;
        Realm.Stop();
        SetAside("you skipped it");
    }

    // ------------------------------------------------------------------ Choosing

    private void Choose()
    {
        if (Attacked()) return;
        if (Player.Occupied || Now < readyAt) return;

        var toBuy = WantsToBuy();
        var follows = Config.Party == PartyRole.Follow;
        var enough = StopRules.Reason(Config.StopAfterMinutes, Config.StopAfterFates, Config.StopAtGemCap && (toBuy == null || !Rested<BuyItem>()), Session!.Length, Session.Won, Player.Gems)
                     ?? (follows ? null : goals.Reached);
        if (enough != null)
        {
            // The last FATE may still have to pay.
            if (owed.Count == 0) Stop(enough);
            else Step = "Waiting for the last reward";
            return;
        }

        if (NextErrand() is { } errand)
        {
            Begin(errand);
            return;
        }
        if (lostTrips >= TeleportOut && lostTrips > teleportedAfter && Rested<BackToAetheryte>() && Zones.Nearest(Player.Zone, Player.Me!.Position) is { } way)
        {
            teleportedAfter = lostTrips;
            Begin(new BackToAetheryte(way.Id));
            return;
        }
        if (follows)
        {
            FollowLeader();
            return;
        }

        if (farmZone == 0 || !goals.Where.Contains(farmZone))
        {
            NextZone();
            return;
        }
        if (Player.Zone != farmZone)
        {
            GoToZone(farmZone);
            return;
        }

        if (FateChooser.Pick(Ranked) is { } pick)
        {
            if (PartyReady()) Go(pick);
            return;
        }

        var patience = Config.ZonePatience * (Player.HasTwist ? TwistPatience : 1);
        Step = owed.Count > 0 ? "No FATE worth taking. Waiting for a reward" : "No FATE worth taking here yet";
        // In the saddle already when the next one appears.
        if (InPhase > 3 && !Player.Mounted && Every(4)) Player.Mount();
        if (InPhase > patience && owed.Count == 0 && !TryOtherInstance()) NextZone();
    }

    private void Go(Candidate pick)
    {
        Realm.Stop();
        Drop();
        goal = pick.Fate.Id;
        goalFate = pick.Fate;
        Plugin.Log.Info("Going for {Name} ({Id}, {Kind}, {Progress}%): {Score:F1} a minute, {Travel:F0} s to get there, {Fight:F0} s to do",
            pick.Fate.Name, pick.Fate.Id, pick.Fate.Kind, pick.Fate.Progress, pick.Score, pick.Travel, pick.Fight);
        Enter(Phase.Travelling, $"On the way to {pick.Fate.Name}");
        trip = TravelTime.Flat(Player.Me!.Position, pick.Fate.Position);
        readyToGo = null;
        unstick.Reset(Player.Me.Position, Clock);
        Maps.Prepare(pick.Fate);
        SetOff();
    }

    // ------------------------------------------------------------------ Getting there

    private void SetOff()
    {
        var f = goalFate!;
        headingFor = f.Position;
        var me = Player.Me!.Position;
        (setOffFrom, setOffAt) = (me, Now);
        movedAt = Now;
        asideUntil = null;
        if (f.WaitsForNpc)
        {
            landing = f.Position;
            Realm.Go(Player.Zone, landing, 4f);
            return;
        }
        // Another spot each time: the one that didn't work may be on a rock.
        var (place, members) = Config.Party == PartyRole.Solo ? (0, 1) : Company.Place();
        landing = f.Position;
        for (var i = 0; i < 6; i++)
        {
            var spot = Config.Humanize || attempts > 0 || members > 1 || unstick.Struggling ? Humanizer.Landing(f.Position, f.Radius, me, random, place, members) : f.Position;
            if (Realm.Floor(spot) is not { } ground) continue;
            landing = ground;
            break;
        }
        Realm.Go(Player.Zone, landing, 5f);
    }

    private void Travel()
    {
        if (goalFate is not { Phase: not FatePhase.Over } f)
        {
            Realm.Stop();
            Tell("It ended before we got there");
            Drop();
            Enter(Phase.Choosing, Looking);
            return;
        }

        var moving = Moving();
        var inside = Player.FlatDistance(f.Position) < f.Radius - 2f;
        // The FATE's own monsters got to us first.
        if (inside && f.Phase == FatePhase.Running && Player.InCombat && !Player.Mounted)
        {
            Realm.Stop();
            Arrive(f);
            return;
        }
        if (!f.WaitsForNpc && inside && !Player.Flying && Realm.State != Trip.UnderWay)
        {
            if (!Player.Mounted)
            {
                Arrive(f);
                return;
            }
            if (Every(1)) Player.Dismount();
            if ((Now - movedAt).TotalSeconds < 6) return;
        }
        if (f.WaitsForNpc && Realm.State == Trip.Arrived && Player.FlatDistance(f.Position) < 15f)
        {
            if (Player.Mounted)
            {
                if (Every(1)) Player.Dismount();
                return;
            }
            Enter(Phase.Starting, $"Starting {f.Name}");
            return;
        }

        if (!Player.Mounted && Attacked()) return;

        // Another one may have become clearly better, or this one no longer worth it.
        if (Config.Party == PartyRole.Follow)
        {
            if (Every(1) && LeadersFate() is { } theirs && theirs.Id != goal && Ranked.FirstOrDefault(c => c.Fate.Id == theirs.Id) is { } instead)
            {
                Tell($"The leader is going to {theirs.Name}");
                Go(instead);
                return;
            }
        }
        else if (InPhase > 3 && Every(3))
        {
            var pick = FateChooser.Pick(Ranked, goal);
            if (pick == null || pick.Fate.Id != goal)
            {
                var refused = Ranked.FirstOrDefault(c => c.Fate.Id == goal)?.Rejected;
                Tell(refused != null ? $"Not going to {f.Name} any more: {refused}" : $"{pick!.Fate.Name} is a better choice than {f.Name}");
                if (pick != null) Go(pick);
                else
                {
                    Realm.Stop();
                    Drop();
                    Enter(Phase.Choosing, Looking);
                }
                return;
            }
        }

        // An escort walks away from where we were going.
        if (Vector3.Distance(headingFor, f.Position) > Math.Max(15f, f.Radius * 0.6f))
        {
            SetOff();
            return;
        }

        if (asideUntil is { } until)
        {
            if (Now < until) return;
            SetOff();
            return;
        }
        if (Untangle(SetOff)) return;
        var ended = Realm.State is Trip.Arrived or Trip.Failed;
        if (!ended || moving)
        {
            Step = unstick.Struggling ? $"Finding another way to {f.Name}" : $"On the way to {f.Name}, {Player.FlatDistance(f.Position):F0} y";
            return;
        }
        if (Player.Mounted && Player.Flying && inside)
        {
            if (Every(1)) Player.Dismount();
            if ((Now - movedAt).TotalSeconds < 6) return;
        }
        if (Realm.State == Trip.Failed) Plugin.Log.Debug("The trip failed: {Why}", Realm.Failure);
        if ((Now - movedAt).TotalSeconds < 2) return;
        if (++attempts > 3)
        {
            NoWay();
            return;
        }
        Plugin.Log.Debug("Another way to {Name}, attempt {Attempt}", f.Name, attempts + 1);
        SetOff();
    }

    /// <summary>A trip that should be moving and isn't gets help. True when it was given up.</summary>
    private bool Untangle(Action again)
    {
        var me = Player.Me!.Position;
        // A long way takes seconds to work out, standing still: starting it over then would never end.
        var going = Vector3.Distance(me, setOffFrom) > 1.5f || (Now - setOffAt).TotalSeconds > SlowestPlan;
        var remedy = unstick.Look(me, Clock, going && Realm.State == Trip.UnderWay && !Player.Casting && Realm.Building == null);
        if (remedy != Remedy.None) Plugin.Log.Debug("Not getting anywhere at {Where:F0}: {Remedy}", me, remedy);
        switch (remedy)
        {
            case Remedy.Jump:
                Player.Jump();
                break;
            case Remedy.NewRoute:
                (setOffFrom, setOffAt) = (me, Now);
                again();
                break;
            case Remedy.StepAside:
                for (var i = 0; i < 8; i++)
                {
                    var (sin, cos) = MathF.SinCos((float)random.NextDouble() * MathF.Tau);
                    if (Realm.Floor(me + new Vector3(sin, 0, cos) * (6f + 6f * (float)random.NextDouble())) is not { } ground) continue;
                    Realm.Walk(Player.Zone, ground, 1.5f);
                    break;
                }
                Player.Jump();
                asideUntil = Now.AddSeconds(3);
                break;
            case Remedy.Remount:
                Realm.Stop();
                if (Player.Mounted) Player.Dismount();
                else Player.Mount();
                asideUntil = Now.AddSeconds(3);
                break;
            case Remedy.GiveUp:
                NoWay();
                return true;
        }
        return false;
    }

    /// <summary>One place can be out of reach. Several in a row and it's us who are somewhere there's no way out of.</summary>
    private void NoWay()
    {
        Realm.Stop();
        lostTrips++;
        if (Phase == Phase.ChangingZone) zoneSetAside[farmZone] = Now.AddMinutes(30);
        if (lostTrips >= StopTrying)
        {
            Stop("it can't get out of here by itself", badly: true);
            return;
        }
        if (lostTrips >= LeaveZone) farmZone = 0;
        if (goal != 0) SetAside("no way to get there");
        else
        {
            farmZone = 0;
            Enter(Phase.Choosing, Looking);
        }
    }

    /// <summary>Getting somewhere, or busy with something that takes standing still: a cast, or a map being built.</summary>
    private bool Moving()
    {
        var at = Player.Me!.Position;
        if (Vector3.Distance(at, lastPosition) > 1.5f || Player.Casting || Realm.Building != null)
        {
            lastPosition = at;
            movedAt = Now;
        }
        return (Now - movedAt).TotalSeconds < 1;
    }

    private void StartFate()
    {
        if (goalFate is not { Phase: not FatePhase.Over } f)
        {
            Drop();
            Enter(Phase.Choosing, Looking);
            return;
        }
        if (f.Phase == FatePhase.Running)
        {
            Realm.Stop();
            Arrive(f);
            return;
        }
        if (Attacked()) return;
        if (InPhase > 45)
        {
            SetAside("its NPC didn't start it");
            return;
        }
        if (Prompts.Asking)
        {
            if (Every(0.6)) Prompts.Yes();
            return;
        }
        if (Prompts.Talking)
        {
            if (Every(helpers.TextAdvanceHelps ? 3 : 0.6)) Prompts.Advance();
            return;
        }
        TalkTo(f.StartNpc);
    }

    /// <summary>Walks up to an NPC and talks to it.</summary>
    private void TalkTo(uint npc)
    {
        if (Player.Occupied || Plugin.ObjectTable.SearchByEntityId(npc) is not { IsTargetable: true } who) return;
        if (Reach(who, 4f) && Every(1.5)) Player.Interact(who);
    }

    /// <summary>Walks up to something. True once it's in reach.</summary>
    private bool Reach(IGameObject what, float reach)
    {
        if (Player.FlatDistance(what.Position) <= reach + what.HitboxRadius)
        {
            Realm.Stop();
            return true;
        }
        if (Realm.State != Trip.UnderWay && Every(1)) Realm.Walk(Player.Zone, what.Position, 2.5f);
        return false;
    }

    // ------------------------------------------------------------------ The fight

    private void Arrive(FateInfo f)
    {
        if (trip is { } distance && attempts == 0 && Phase == Phase.Travelling)
            Config.TravelSpeed = TravelTime.Learn(Config.TravelSpeed, distance, (float)InPhase);
        lostTrips = teleportedAfter = 0;
        progressOnArrival = f.Progress;
        strayedAt = Now;
        walkingBack = false;
        stall.Reset(Clock);
        Enter(Phase.Fighting, f.Name);
        Vbm.Fight(true);
    }

    private void Fight()
    {
        if (goalFate is not { Phase: not FatePhase.Over } f)
        {
            Done();
            return;
        }
        Owe(f);
        if (Player.Mounted)
        {
            if (Every(1)) Player.Dismount();
            return;
        }
        HandOver(f);
        Maps.Fight(f, Player.Me!.Position);

        // VBM only hands in ten at a time: what's left at the end would be lost.
        if (f is { Kind: FateKind.Collect } and ({ Progress: >= 100 } or { SecondsLeft: < 25 }))
        {
            if (Player.ItemCount(f.Item) > 0 && f.HandInNpc != 0)
            {
                EndFight();
                Enter(Phase.HandingIn, $"Handing in the last items of {f.Name}");
            }
            else Done();
            return;
        }

        if (!Vbm.Fighting && Every(2)) Vbm.Fight(true);
        if (Config.Attacks == AttackEngine.Rsr) Rsr.Attack();
        Step = $"{f.Name}, {f.Progress}%";

        // Whatever should be changing in a FATE that is going somewhere.
        var me = Player.Me.Position;
        // Going from one item to the next is something too.
        var place = f.Kind == FateKind.Collect ? HashCode.Combine((int)(me.X / 6f), (int)(me.Z / 6f)) : 0;
        var signature = HashCode.Combine(f.Progress, f.HandedIn, Player.ItemCount(f.Item), Player.EnemiesSignature(f.Id), place);
        var look = stall.Look(signature, Clock);
        if (look == Stall.GiveUp)
        {
            SetAside("nothing happens there any more");
            return;
        }
        if (StayInside(f) || look != Stall.Nudge) return;
        var enemy = Player.NearestEnemy(f.Id);
        Plugin.Log.Debug("Nothing is happening in {Name}: walking to {Where}", f.Name, enemy?.Name.TextValue ?? "its middle");
        WalkBack(enemy?.Position ?? f.Position, 3f);
    }

    /// <summary>
    /// Outside its ring a FATE's monsters can't be hurt, and VBM only knows the ground inside. The middle of an escort walks away,
    /// so there we keep close to it. True while something else is walking us.
    /// </summary>
    private bool StayInside(FateInfo f)
    {
        var distance = Player.FlatDistance(f.Position);
        var strayed = distance > f.Radius - 0.5f || (Fates.Current != f.Id && InPhase > 5);
        if (!strayed) strayedAt = Now;
        else if ((Now - strayedAt).TotalSeconds > 45)
        {
            SetAside("no way back inside");
            return true;
        }
        if (walkingBack)
        {
            if (Realm.State == Trip.UnderWay && InWalk < 10)
            {
                if (unstick.Look(Player.Me!.Position, Clock, true) != Remedy.None) Player.Jump();
                return true;
            }
            Realm.Stop();
            walkingBack = false;
            Vbm.Stand(false);
            return false;
        }
        var leftBehind = f.Kind == FateKind.Escort && !Player.InCombat && distance > 12f;
        if ((!strayed && !leftBehind) || !Every(1)) return false;
        WalkBack(f.Position, leftBehind ? 5f : Math.Max(3f, f.Radius * 0.4f));
        return true;
    }

    private DateTime walkingSince;
    private double InWalk => (Now - walkingSince).TotalSeconds;

    /// <summary>Mapping the Realm walks us while VBM goes on attacking from where it stands.</summary>
    private void WalkBack(Vector3 to, float reach)
    {
        walkingBack = true;
        walkingSince = Now;
        unstick.Reset(Player.Me!.Position, Clock);
        Vbm.Stand(true);
        Realm.Walk(Player.Zone, to, reach);
    }

    private void EndFight()
    {
        if (walkingBack) Realm.Stop();
        walkingBack = false;
        Rsr.Off();
        Vbm.Fight(false);
        Maps.Clear();
    }

    private DateTime requestSince;

    /// <summary>The window that takes the items. TextAdvance is quicker when it's there: ours steps in if it stays open.</summary>
    private void HandOver(FateInfo f)
    {
        if (!Prompts.Requesting)
        {
            requestSince = Now;
            if (Prompts.Talking && f.Kind == FateKind.Collect && Every(helpers.TextAdvanceHelps ? 3 : 0.6)) Prompts.Advance();
            return;
        }
        if ((Now - requestSince).TotalSeconds < (helpers.TextAdvanceHelps ? 2.5 : 0.4) || !Every(0.4)) return;
        if (!TurnIn.Fill(f.Item) && TurnIn.HandOver() is { } why) Plugin.Log.Debug("Handing over: {Why}", why);
    }

    private void HandInTheRest()
    {
        if (goalFate is not { Phase: not FatePhase.Over } f || (Player.ItemCount(f.Item) == 0 && !Player.Occupied) || InPhase > 40)
        {
            Done();
            return;
        }
        Owe(f);
        if (Prompts.Requesting || Prompts.Talking) HandOver(f);
        else TalkTo(f.HandInNpc);
    }

    /// <summary>The fight is over: the next FATE can be picked at once, the reward finds us anywhere in the zone.</summary>
    private void Done()
    {
        if (goalFate is { Kind: not FateKind.Collect } f && f.Progress >= 100 && Phase == Phase.Fighting)
            Config.FightSeconds[f.Kind] = FightTime.Learn(FightTime.Of(Config.FightSeconds, f.Kind), (float)InPhase, progressOnArrival);
        EndFight();
        if (goal != 0) knockOutsAt.Remove(goal);
        Drop();
        readyAt = Config.Humanize ? Now.AddSeconds(Humanizer.Pause(random)) : Now;
        Enter(Phase.Choosing, Looking);
    }

    // ------------------------------------------------------------------ Rewards

    private void Owe(FateInfo f)
    {
        var started = owed.TryGetValue(f.Id, out var known) ? known.Seconds : 0;
        owed[f.Id] = (f, Now, Phase == Phase.Fighting ? (float)InPhase : started);
    }

    private void CollectRewards(List<FateInfo> fates)
    {
        while (rewards.TryNext(out var r))
        {
            // One we only flew over can pay too, if we were attacked there.
            var known = owed.Remove(r.Fate, out var o);
            var name = known ? o.Fate.Name : Fates.Name(r.Fate);
            Session!.Add(new Finished(DateTime.Now, Player.Zone, r.Fate, name, known ? o.Fate.Kind : FateKind.Other, r.Medal, r.Won, r.Gems, known ? o.Seconds : 0));
            if (r.Won) Ranks.Won(Player.Zone);
            Tell(r.Won ? $"{name}: {r.Medal.ToString().ToLowerInvariant()}{(r.Gems > 0 ? $", {r.Gems} gemstones" : "")}" : $"{name} failed");
        }

        foreach (var (id, o) in owed.ToList())
        {
            if (id == goal) continue;
            // A collect FATE pays when it leaves the map, which can take minutes. The others pay as soon as they end.
            if (fates.Any(f => f.Id == id && f.Phase != FatePhase.Over))
            {
                owed[id] = o with { Since = Now };
                continue;
            }
            if ((Now - o.Since).TotalSeconds < 12) continue;
            owed.Remove(id);
            Session!.Add(new Finished(DateTime.Now, Player.Zone, id, o.Fate.Name, o.Fate.Kind, null, false, 0, o.Seconds));
            Tell($"{o.Fate.Name}: no reward came");
        }
    }

    // ------------------------------------------------------------------ Attacked outside a FATE

    /// <summary>Something is on us: mounting isn't possible, so it's dealt with first.</summary>
    private bool Attacked()
    {
        if (!Player.InCombat || Player.Mounted) return false;
        Realm.Stop();
        Enter(Phase.Defending, "Fighting off what followed us");
        combatOverAt = default;
        Vbm.Fight(true);
        return true;
    }

    private void Defend()
    {
        if (Config.Attacks == AttackEngine.Rsr) Rsr.Attack();
        if (Player.InCombat && InPhase < 60)
        {
            combatOverAt = default;
            return;
        }
        // Combat drops for a moment between one monster and the next.
        if (combatOverAt == default) combatOverAt = Now;
        if ((Now - combatOverAt).TotalSeconds < 0.5) return;
        EndFight();
        Drop();
        Enter(Phase.Choosing, Looking);
    }

    // ------------------------------------------------------------------ Knocked out

    private void KnockedOut()
    {
        Session!.KnockOuts++;
        Realm.Stop();
        EndFight();
        Tell(goalFate is { } f ? $"Knocked out at {f.Name}" : "Knocked out");
        if (goal != 0)
        {
            var times = knockOutsAt[goal] = knockOutsAt.GetValueOrDefault(goal) + 1;
            // Once can be bad luck.
            if (times >= 2) setAside[goal] = Now + SetAsideFor;
        }
        Drop();
        Enter(Phase.KnockedOut, "Knocked out");
    }

    private void WaitForRevive()
    {
        var raise = Prompts.RaiseOffered;
        Step = raise ? "Taking the raise" : $"Knocked out, going home in {Math.Max(0, Config.RaiseWait - InPhase):F0} s unless someone raises us";
        if (InPhase < 2 || (!raise && InPhase < Config.RaiseWait) || !Every(1.5)) return;
        Prompts.AcceptRevive();
    }

    // ------------------------------------------------------------------ Zones

    private bool Usable(uint zone) => Zones.Reachable(zone) && !(zoneSetAside.TryGetValue(zone, out var until) && until > Now);

    private void NextZone()
    {
        if (ZoneOrder.Next(goals.Where, Player.Zone, zoneLeftAt, Usable) is { } next)
        {
            GoToZone(next);
            return;
        }
        if (goals.Where.Contains(Player.Zone))
        {
            // The only one there is: its FATEs come back.
            farmZone = Player.Zone;
            since = Now;
            return;
        }
        Stop("none of the zones to farm can be reached", badly: true);
    }

    private void GoToZone(uint zone)
    {
        zoneLeftAt[Player.Zone] = Now;
        farmZone = zone;
        attempts = 0;
        asideUntil = null;
        unstick.Reset(Player.Me!.Position, Clock);
        (setOffFrom, setOffAt) = (Player.Me.Position, Now);
        Tell($"Going to {Zones.Name(zone)}");
        Enter(Phase.ChangingZone, $"On the way to {Zones.Name(zone)}");
        Realm.GoToZone(zone);
    }

    private void ChangeZone()
    {
        if (Player.Zone == farmZone)
        {
            // Its map can still be loading. FATEs are read at once, but nothing could get us to them.
            if (!Realm.ZoneReady && InPhase < 180)
            {
                Step = Realm.Building is { } done ? $"Mapping the Realm is building this zone's map, {done:P0}" : "Waiting for this zone's map";
                return;
            }
            Realm.Stop();
            Enter(Phase.Choosing, Looking);
            return;
        }
        if (Attacked()) return;
        var moving = Moving();
        if (asideUntil is { } until)
        {
            if (Now < until) return;
            asideUntil = null;
            Realm.GoToZone(farmZone);
        }
        if (Untangle(() => Realm.GoToZone(farmZone)) || moving) return;
        var ended = Realm.State is Trip.Arrived or Trip.Failed;
        if ((Now - movedAt).TotalSeconds < (ended ? 3 : 25)) return;
        if (Realm.State == Trip.Failed) Plugin.Log.Debug("The trip failed: {Why}", Realm.Failure);
        if (++attempts > 2)
        {
            Realm.Stop();
            Tell($"No way to {Zones.Name(farmZone)}: trying another zone");
            zoneSetAside[farmZone] = Now.AddMinutes(30);
            farmZone = 0;
            Enter(Phase.Choosing, Looking);
            return;
        }
        movedAt = Now;
        Realm.GoToZone(farmZone);
    }
}

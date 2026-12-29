using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using UndeFATEable.Game;
using UndeFATEable.Ipc;
using UndeFATEable.Models;
using UndeFATEable.Rules;

namespace UndeFATEable.Engine;

/// <summary>What happens between one FATE and the next: errands, the party, the other instances of a zone.</summary>
public sealed partial class Runner
{
    /// <summary>A meal is renewed when it has this many seconds left: between two FATEs there may be no other chance.</summary>
    private const float MealRunningOut = 120f;

    private static readonly TimeSpan AfterFailure = TimeSpan.FromMinutes(10), AfterSuccess = TimeSpan.FromSeconds(20);

    private readonly Dictionary<Type, DateTime> restingUntil = [];
    private readonly HashSet<uint> wontSell = [];
    private readonly Dictionary<(uint Zone, int Instance), DateTime> instanceLeftAt = [];
    private readonly Queue<(DateTime At, Vector3 Where)> leaderTrail = [];
    private uint leaderZone;
    private DateTime? readyToGo;

    public Errand? Errand { get; private set; }

    // ------------------------------------------------------------------ Errands

    private bool Rested<T>() where T : Errand => !restingUntil.TryGetValue(typeof(T), out var until) || Now > until;

    /// <summary>What needs seeing to before the next FATE. What takes us out of the zone waits for the rewards still to come.</summary>
    private Errand? NextErrand()
    {
        if (Config.Goal == Goal.Levelling && Config.Party != PartyRole.Follow && goals.NextJob() is { } job && Player.Me!.ClassJob.RowId != job && Rested<WearGearset>()
            && Belongings.Gearsets().Where(g => g.Job == job).Select(g => (Gearset?)g).FirstOrDefault() is { } set)
            return new WearGearset(set);

        if (Config.Eat && Rested<EatMeal>() && Player.StatusLeft(Belongings.WellFed) < MealRunningOut && Meal() is { } meal) return new EatMeal(meal);
        if (Config.ExtractMateria && Rested<ExtractMateria>() && Belongings.Spiritbonded > 0 && Belongings.FreeSlots > 0) return new ExtractMateria();

        var worn = Config.Repair != RepairWay.Off && Belongings.Condition <= Config.RepairBelow;
        var supply = WantsSupply();
        // The dark matter first: without enough of it the repair would only fail.
        var waits = worn && supply?.Item == Belongings.DarkMatter;
        if (worn && !waits && Config.Repair == RepairWay.Self && Rested<RepairOurselves>()) return new RepairOurselves();
        if (owed.Count > 0) return Chocobo();
        if (supply is { } s) return new Restock(s.Item, s.Total);
        if (worn && Rested<VisitMender>()) return new VisitMender();
        if (Rested<BuyItem>() && WantsToBuy() is { } buy) return new BuyItem(buy.Item, buy.Total);
        if (Config.Retainers && Rested<SeeToRetainers>() && Retainers is { Available: true, Waiting: true }) return new SeeToRetainers(Expansion);
        // After the trips to town: it doesn't come along.
        return Chocobo();
    }

    private CallChocobo? Chocobo()
        => Config.Chocobo && Rested<CallChocobo>() && Belongings.ChocoboLeft < CallChocobo.RunningOut && Player.ItemCount(Belongings.GysahlGreens) > 0
           && Zones.Find(Player.Zone) != null
            ? new CallChocobo(Config.ChocoboStance) : null;

    /// <summary>What the run uses up and is about to run out of.</summary>
    private (uint Item, int Total)? WantsSupply()
    {
        if (!Rested<Restock>() || Belongings.FreeSlots == 0) return null;
        var supplies = new List<Supply>();
        if (Config.KeepsDarkMatter) supplies.Add(new Supply(Belongings.DarkMatter, Belongings.FullRepair, Config.DarkMatterStock));
        if (Config.KeepsGreens) supplies.Add(new Supply(Belongings.GysahlGreens, 2, Config.GreensStock));
        return Spending.Restock(supplies, Player.ItemCount, wontSell.Contains);
    }

    private uint? Meal()
    {
        if (Config.Food != 0) return Player.ItemCount(Config.Food) > 0 ? Config.Food : null;
        return Belongings.Meals() is { Count: > 0 } meals ? meals[0].Id : null;
    }

    private uint Expansion => Zones.Find(farmZone != 0 ? farmZone : Player.Zone)?.Expansion ?? 0;

    /// <summary>The list of the expansion we farm first, then the others: the gemstones are the same.</summary>
    private List<Wish> Wishes() => [.. Config.WishesOf(Expansion), .. Config.Wishes.Where(w => w.Key != Expansion).OrderByDescending(w => w.Key).SelectMany(w => w.Value)];

    /// <summary>Learning an item uses it up: by the count in the bags alone it would be bought again and again.</summary>
    private bool PassedOver(uint item) => wontSell.Contains(item) || Player.Learned(item);

    private (uint Item, int Total)? WantsToBuy()
    {
        if (!Config.Shopping) return null;
        var wishes = Wishes();
        var next = Spending.Open(wishes, Player.ItemCount, PassedOver).FirstOrDefault();
        if (next == null || Player.Gems < Spending.GoAt(Config.SpendAt, Gemstones.Price(next.Item))) return null;
        return Spending.Next(wishes, Player.Gems, Player.ItemCount, Gemstones.Price, PassedOver);
    }

    private void Begin(Errand errand)
    {
        Realm.Stop();
        Errand = errand;
        if (errand.HandsOff) helpers.End();
        Tell(errand.Name);
        Enter(Phase.Errand, errand.Step);
    }

    private void RunErrand()
    {
        if (Errand is not { } errand)
        {
            Enter(Phase.Choosing, Looking);
            return;
        }
        if (Player.InCombat && !Player.Mounted)
        {
            // Dealt with first; it's still to be done and comes up again.
            EndErrand();
            Attacked();
            return;
        }
        var outcome = errand.Tick(this);
        Step = errand.Step;
        if (outcome == Outcome.GoingOn && !errand.TooLong) return;
        var done = outcome == Outcome.Done;
        restingUntil[errand.GetType()] = Now + (done ? AfterSuccess : AfterFailure);
        if (!done) Tell($"{errand.Name}: {errand.Why}");
        if (errand is BuyItem buy)
        {
            if (buy.Refused) wontSell.Add(buy.Item);
            // One item at a time: the next on the list needn't wait, whether this one was bought or refused.
            if (done || buy.Refused) restingUntil.Remove(errand.GetType());
        }
        // Another job fights from another distance.
        if (done && errand is WearGearset && Vbm.Build(Config.Attacks, Config.MaxPull, Player.FightsClose, Config.Humanize) is { } problem) Plugin.Log.Warning("After the change of job: {Problem}", problem);
        EndErrand();
        Enter(Phase.Choosing, Looking);
    }

    private void EndErrand()
    {
        if (Errand is not { } errand) return;
        Errand = null;
        errand.End(this);
        if (errand.HandsOff) helpers.Begin();
    }

    // ------------------------------------------------------------------ Instances

    /// <summary>Another copy of this zone may have FATEs when this one has run dry.</summary>
    private bool TryOtherInstance()
    {
        if (!Config.SwitchInstance || Config.Party != PartyRole.Solo || Player.Instance == 0 || !Rested<ChangeInstance>() || !Lifestream.Available) return false;
        instanceLeftAt[(Player.Zone, Player.Instance)] = Now;
        // Until Lifestream has seen the list once it says 0: there are at least two wherever there's an instance at all.
        var next = Instances.Next(Math.Max(2, Lifestream.Count), Player.Instance, i => instanceLeftAt.TryGetValue((Player.Zone, i), out var at) ? at : null, Now);
        if (next == 0) return false;
        Begin(new ChangeInstance(next));
        return true;
    }

    // ------------------------------------------------------------------ The party

    /// <summary>The others are with us, or have had their time.</summary>
    private bool PartyReady()
    {
        if (Config.Party != PartyRole.Lead) return true;
        // Someone in another zone altogether isn't following: only just after we've changed zone ourselves are they on their way.
        var onTheWay = (Now - arrivedInZone).TotalSeconds < 60;
        var others = Company.Others().Where(o => o.Here || onTheWay).Select(o => (o.Here, o.Up, Player.FlatDistance(o.Position))).ToList();
        readyToGo ??= Now;
        if (PartyRules.SetOff(others, (Now - readyToGo.Value).TotalSeconds, Config.PartyWait)) return true;
        Step = "Waiting for the others";
        return false;
    }

    private Companion? Leader => Company.Others().Where(o => o.Leader).Select(o => (Companion?)o).FirstOrDefault();

    /// <summary>The leader's own FATE, from where they are and where they're flying.</summary>
    private FateInfo? LeadersFate()
    {
        if (Leader is not { Here: true } leader) return null;
        if (leaderZone != Player.Zone)
        {
            leaderTrail.Clear();
            leaderZone = Player.Zone;
        }
        leaderTrail.Enqueue((Now, leader.Position));
        while (leaderTrail.Count > 1 && (Now - leaderTrail.Peek().At).TotalSeconds > 4) leaderTrail.Dequeue();
        return PartyRules.LeadersFate(Ranked.Select(c => c.Fate), leaderTrail.Peek().Where, leader.Position);
    }

    private void FollowLeader()
    {
        if (Leader is not { } leader)
        {
            Step = "No party leader to follow";
            return;
        }
        if (!leader.Here)
        {
            Step = "The leader is in another zone";
            if (owed.Count > 0 || leader.Zone == 0 || !Every(5)) return;
            if (Zones.Reachable(leader.Zone)) GoToZone(leader.Zone);
            return;
        }
        farmZone = Player.Zone;
        if (LeadersFate() is { } theirs && Ranked.FirstOrDefault(c => c.Fate.Id == theirs.Id) is { } pick)
        {
            Go(pick);
            return;
        }
        Step = "Waiting for the leader to choose";
        if (Player.FlatDistance(leader.Position) < PartyRules.Behind || Realm.State == Trip.UnderWay || !Every(3)) return;
        Realm.Go(Player.Zone, leader.Position, 15f);
    }
}

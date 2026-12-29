using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using UndeFATEable.Game;
using UndeFATEable.Ipc;
using UndeFATEable.Models;

namespace UndeFATEable.Engine;

public enum Outcome
{
    GoingOn,
    Done,
    Failed,
}

/// <summary>Something to see to between two FATEs. It has a time limit: one that goes wrong is dropped and the farming goes on.</summary>
/// <param name="patience">Seconds it may take, from the start or from the last time another plugin was seen working on it.</param>
public abstract class Errand(string name, double patience)
{
    private readonly Dictionary<int, DateTime> last = [];

    public string Name { get; } = name;
    private DateTime aliveAt = DateTime.UtcNow;
    public bool TooLong => (DateTime.UtcNow - aliveAt).TotalSeconds > patience;
    public string Step { get; protected set; } = name;
    public string Why { get; protected set; } = "it took too long";

    /// <summary>Another plugin answers the game's windows meanwhile: YesAlready and TextAdvance go back to it.</summary>
    public virtual bool HandsOff => false;

    public abstract Outcome Tick(Runner run);

    /// <summary>Whatever way it ended.</summary>
    public virtual void End(Runner run) { }

    /// <summary>Another plugin is busy with it: however long that takes, it isn't stuck.</summary>
    protected void StillWorking() => aliveAt = DateTime.UtcNow;

    protected Outcome Fail(string why)
    {
        Why = why;
        return Outcome.Failed;
    }

    protected bool Every(double seconds, [CallerLineNumber] int place = 0)
    {
        if (last.TryGetValue(place, out var at) && (DateTime.UtcNow - at).TotalSeconds < seconds) return false;
        last[place] = DateTime.UtcNow;
        return true;
    }

    protected bool OnFoot()
    {
        if (Player.Mounted)
        {
            if (Every(1)) Player.Dismount();
            return false;
        }
        return !Player.Casting;
    }

    /// <summary>How close we go before using something. The game counts from the middle of a bell, however big it is.</summary>
    private float close = 3.5f;
    private bool walked;
    private int uses;

    /// <summary>Walks up to something and uses it. When nothing comes of it, tries again from closer.</summary>
    protected void Use(Runner run, IGameObject what)
    {
        var distance = Player.FlatDistance(what.Position);
        var underWay = run.Realm.State == Trip.UnderWay;
        if (distance > close)
        {
            if (underWay) return;
            // Behind a counter this can be as near as it gets.
            if (!walked || distance > 4f + what.HitboxRadius)
            {
                if (!Every(1.5)) return;
                walked = true;
                run.Realm.Walk(Player.Zone, what.Position, close - 1f);
                return;
            }
        }
        if (underWay)
        {
            run.Realm.Stop();
            return;
        }
        if (!OnFoot() || !Every(2)) return;
        if (++uses % 2 == 0 && close > 2f)
        {
            close -= 0.75f;
            walked = false;
            return;
        }
        Player.Interact(what);
    }

    protected static IGameObject? Nearest(Func<IGameObject, bool> which)
        => Plugin.ObjectTable.Where(o => o.IsTargetable && which(o)).MinBy(o => Player.FlatDistance(o.Position));
}

// ---------------------------------------------------------------------- On the spot

public sealed class EatMeal(uint food) : Errand("Eating", 15)
{
    private readonly float before = Player.StatusLeft(Belongings.WellFed);

    public override Outcome Tick(Runner run)
    {
        Step = $"Eating {Belongings.Name(food)}";
        if (Player.StatusLeft(Belongings.WellFed) > before + 60f) return Outcome.Done;
        if (OnFoot() && Every(3)) Belongings.Use(food);
        return Outcome.GoingOn;
    }
}

public sealed class CallChocobo(Stance stance) : Errand("Calling the chocobo", 15)
{
    public const float RunningOut = 60f;

    public override Outcome Tick(Runner run)
    {
        if (!OnFoot()) return Outcome.GoingOn;
        if (Belongings.ChocoboLeft < RunningOut)
        {
            if (Every(4)) Belongings.Use(Belongings.GysahlGreens);
            return Outcome.GoingOn;
        }
        // A stance it hasn't learned stays refused: it still fights in the one it has.
        if (Belongings.ChocoboStance == (uint)stance || Belongings.LevelOfStance(stance) == 0) return Outcome.Done;
        if (Every(1.5)) Belongings.SetStance((uint)stance);
        return Outcome.GoingOn;
    }
}

public sealed unsafe class ExtractMateria() : Errand("Extracting materia", 90)
{
    private const uint Extraction = 14;
    private const string Window = "Materialize", Confirm = "MaterializeDialog";
    private bool onWorn;

    public override Outcome Tick(Runner run)
    {
        if (Belongings.Spiritbonded == 0) return Outcome.Done;
        if (Belongings.FreeSlots == 0) return Fail("your bags are full");
        Step = $"Extracting materia, {Belongings.Spiritbonded} to go";
        if (Plugin.Condition[ConditionFlag.Occupied39] || !OnFoot() || !Every(0.8)) return Outcome.GoingOn;

        if (Menus.Get(Confirm) is var dialog && dialog != null)
        {
            Menus.Press(dialog, ((AddonMaterializeDialog*)dialog)->YesButton);
            return Outcome.GoingOn;
        }
        if (!Menus.Open(Window))
        {
            onWorn = false;
            Player.Do(Extraction);
            return Outcome.GoingOn;
        }
        if (!onWorn)
        {
            // Its first list: what we wear.
            Menus.Answer(Window, false, 1, 0);
            onWorn = true;
            return Outcome.GoingOn;
        }
        var agent = AgentMaterialize.Instance();
        if (agent == null || agent->Category != 0 || agent->ItemCount < 1 || agent->ItemArraySorted == null) return Outcome.GoingOn;
        var first = agent->ItemArraySorted[0];
        // Those that are ready come first.
        if (first != null && first->Spiritbond >= 10000) Menus.AnswerRow(Window, 2, 0);
        return Outcome.GoingOn;
    }

    public override void End(Runner run)
    {
        Menus.Close(Confirm);
        Menus.Close(Window);
    }
}

public sealed class WearGearset(Gearset set) : Errand($"Changing to {Goals.JobName(set.Job)}", 20)
{
    public override Outcome Tick(Runner run)
    {
        if (Player.Me?.ClassJob.RowId == set.Job) return Outcome.Done;
        if (OnFoot() && Every(3)) Belongings.Wear(set);
        return Outcome.GoingOn;
    }
}

/// <summary>The way out of a place we can't walk or fly out of.</summary>
public sealed class BackToAetheryte(uint aetheryte) : Errand("Teleporting out", 40)
{
    private readonly Vector3 from = Player.Me?.Position ?? default;

    public override Outcome Tick(Runner run)
    {
        if (Vector3.Distance(Player.Me!.Position, from) > 40f) return Outcome.Done;
        if (!Player.Casting && Every(4)) Player.Teleport(aetheryte);
        return Outcome.GoingOn;
    }
}

// ---------------------------------------------------------------------- Repairs

public abstract unsafe class RepairGear(string name, double patience) : Errand(name, patience)
{
    private const string Window = "Repair";
    protected static bool Open => Menus.Open(Window);
    protected static bool Whole => Belongings.Condition > 99f;

    /// <summary>Presses Repair All and confirms.</summary>
    protected Outcome Press()
    {
        if (Plugin.Condition[ConditionFlag.Occupied39] || !Every(0.8)) return Outcome.GoingOn;
        if (Prompts.Asking)
        {
            Prompts.Yes();
            return Outcome.GoingOn;
        }
        var window = Menus.Get(Window);
        if (window == null || !Every(2.4)) return Outcome.GoingOn;
        return Menus.Press(window, ((AddonRepair*)window)->RepairAllButton) is { } why ? Refused(why) : Outcome.GoingOn;
    }

    protected virtual Outcome Refused(string why) => Fail(why);

    public override void End(Runner run)
    {
        Menus.Close("SelectYesno");
        Menus.Close(Window);
    }
}

public sealed class RepairOurselves() : RepairGear("Repairing the gear", 45)
{
    private const uint Repair = 6;

    public override Outcome Tick(Runner run)
    {
        if (Whole && !Plugin.Condition[ConditionFlag.Occupied39]) return Outcome.Done;
        if (Open || Prompts.Asking) return Press();
        if (OnFoot() && Every(2)) Player.Do(Repair);
        return Outcome.GoingOn;
    }

    protected override Outcome Refused(string why) => Fail("no dark matter for it, or the crafter's level is too low");
}

public sealed class VisitMender() : RepairGear("Going to a mender", 400)
{
    private Task<(uint BaseId, string Name, uint Zone, Vector3 At)[]>? asked;
    private bool set;

    public override Outcome Tick(Runner run)
    {
        if (Whole) return Outcome.Done;
        if (!set)
        {
            set = true;
            asked = run.Realm.Menders();
            run.Realm.GoToMender();
        }
        if (Open || Prompts.Asking)
        {
            Step = "Having the gear repaired";
            return Press();
        }
        if (Menus.Choices() is { } menu)
        {
            // The menu's own word for it is close to the general action's, in every language: "Repair", "Reparatur", "Réparation", "修理".
            var word = Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.GeneralAction>().GetRow(6).Name.ExtractText();
            var stem = word[..Math.Min(5, word.Length)];
            var choice = menu.Choices.FindIndex(c => c.Contains(stem, StringComparison.OrdinalIgnoreCase));
            if (choice < 0) return Fail("this mender has no repairs on offer");
            if (Every(1)) Menus.Answer(menu.Window, true, choice);
            return Outcome.GoingOn;
        }
        if (Prompts.Talking)
        {
            if (Every(0.6)) Prompts.Advance();
            return Outcome.GoingOn;
        }
        if (asked is not { IsCompletedSuccessfully: true }) return asked is { IsCompleted: true } or null ? Fail("no mender is known") : Outcome.GoingOn;
        var known = asked.Result.Where(m => m.Zone == Player.Zone).Select(m => m.BaseId).ToHashSet();
        var mender = Nearest(o => known.Contains(o.BaseId));
        if (mender != null && Player.FlatDistance(mender.Position) < 12f) Use(run, mender);
        else if (run.Realm.State == Trip.Failed) return Fail(run.Realm.Failure);
        else if (run.Realm.State is Trip.Arrived or Trip.None && Every(5)) run.Realm.GoToMender();
        return Outcome.GoingOn;
    }

    public override void End(Runner run)
    {
        base.End(run);
        Menus.Close("SelectIconString");
        run.Realm.Stop();
    }
}

// ---------------------------------------------------------------------- Shopping, retainers, instances

public class BuyItem(uint item, int total, Currency currency = Currency.Gemstones) : Errand($"Buying {Belongings.Name(item)}", 600)
{
    private readonly int gems = Player.Gems, held = Player.ItemCount(item);
    private Guid id;
    private Purchase state;

    /// <summary>It can't be bought: asking again won't change that.</summary>
    public bool Refused { get; private set; }
    public uint Item => item;
    public override bool HandsOff => true;

    public override Outcome Tick(Runner run)
    {
        if (id == Guid.Empty)
        {
            if (!OnFoot() || !Every(2)) return Outcome.GoingOn;
            (id, var refused, Refused) = run.Shop.Buy(currency, item, total);
            return refused == null ? Outcome.GoingOn : Fail(refused);
        }
        if (!Every(0.5)) return Outcome.GoingOn;
        (state, var message) = run.Shop.Status(id);
        Step = $"Knightshopper is buying {Belongings.Name(item)}, {Player.ItemCount(item)}/{total}";
        return state switch
        {
            Purchase.Running or Purchase.Cancelling => Outcome.GoingOn,
            // Done with nothing bought would send us back for it forever.
            _ => Player.ItemCount(item) > held ? Outcome.Done : Fail(message.Length > 0 ? message : "Knightshopper gave up"),
        };
    }

    public override void End(Runner run)
    {
        if (state == Purchase.Running) run.Shop.Cancel(id);
        var bought = Player.ItemCount(item) - held;
        if (bought <= 0 || run.Session is not { } s) return;
        s.Spent += Math.Max(0, gems - Player.Gems);
        s.Bought[item] = s.Bought.GetValueOrDefault(item) + bought;
    }
}

/// <summary>What the run itself uses up, for gil. Its own kind, so a trip that fails doesn't hold up the gemstones.</summary>
public sealed class Restock(uint item, int total) : BuyItem(item, total, Currency.Gil);

public sealed class SeeToRetainers(uint expansion) : Errand("Seeing to the retainers", 300)
{
    private static readonly uint[] Bells = [2000072, 2000401, 2000403, 2000439, 2000441, 2000661, 2001271, 2001358, 2006565, 2010284, 2014985, 2015131];

    /// <summary>A bell close to a city's aetheryte, for where we farm.</summary>
    private static readonly Dictionary<uint, (uint City, Vector3 Bell)> Closest = new()
    {
        [3] = (819, new(-69.8f, -7.7f, 123.5f)),
        [4] = (962, new(42.1f, 2.5f, -39.4f)),
        [5] = (1185, new(18.6f, -14f, 120.4f)),
    };

    private static readonly (uint City, Vector3 Bell) Limsa = (129, new(-123.9f, 18f, 21.5f));

    private readonly (uint City, Vector3 Bell) where = Closest.TryGetValue(expansion, out var c) && Zones.Attuned(c.City) ? c : Limsa;
    private bool left, started;
    private DateTime quietSince = DateTime.UtcNow;

    public override bool HandsOff => true;

    public override Outcome Tick(Runner run)
    {
        if (!left)
        {
            left = true;
            Step = "Going to a summoning bell";
            run.Realm.Go(where.City, where.Bell, 3f);
        }
        if (Plugin.Condition[ConditionFlag.OccupiedSummoningBell])
        {
            Step = "AutoRetainer is seeing to the retainers";
            if (!started && Menus.Open("RetainerList"))
            {
                started = true;
                AutoRetainer.On();
            }
            // A minute or more for each retainer, with others selling through it: only its own standstill counts.
            if (started && run.Retainers.Busy) StillWorking();
            if (run.Retainers.Busy || run.Retainers.Waiting || !Menus.Open("RetainerList")) quietSince = DateTime.UtcNow;
            return started && (DateTime.UtcNow - quietSince).TotalSeconds > 4 ? Outcome.Done : Outcome.GoingOn;
        }
        // It closes the bell itself when it's told to in its settings.
        if (started && !run.Retainers.Busy) return run.Retainers.Waiting ? Fail("AutoRetainer left some waiting") : Outcome.Done;
        if (Player.Zone == where.City && Nearest(o => Bells.Contains(o.BaseId)) is { } bell && Player.FlatDistance(bell.Position) < 12f) Use(run, bell);
        else if (run.Realm.State == Trip.Failed) return Fail(run.Realm.Failure);
        else if (run.Realm.State == Trip.Arrived && Every(5)) run.Realm.Go(where.City, where.Bell, 3f);
        return Outcome.GoingOn;
    }

    public override void End(Runner run)
    {
        if (started) run.Retainers.Off();
        Menus.Answer("RetainerList", true, -1);
        run.Realm.Stop();
    }
}

public sealed class ChangeInstance(int to) : Errand($"Going to instance {to}", 120)
{
    private Vector2? aetheryte;
    private DateTime? there;
    private bool asked;

    public override bool HandsOff => true;

    public override Outcome Tick(Runner run)
    {
        if (Player.Instance == to && !run.Lifestream.Busy) return Outcome.Done;
        if (run.Lifestream.Busy) return Outcome.GoingOn;
        if (aetheryte == null)
        {
            if (run.Zones.Nearest(Player.Zone, Player.Me!.Position) is not { } near) return Fail("no aetheryte here");
            aetheryte = near.At;
            run.Realm.Go(Player.Zone, new Vector3(near.At.X, 0, near.At.Y), 6f);
        }
        if (run.Realm.State == Trip.UnderWay) return Outcome.GoingOn;
        if (run.Realm.State == Trip.Failed) return Fail(run.Realm.Failure);
        if (!OnFoot()) return Outcome.GoingOn;
        there ??= DateTime.UtcNow;
        if (run.Lifestream.Can)
        {
            if (!Every(20)) return Outcome.GoingOn;
            if (asked) return Fail("Lifestream didn't get there");
            asked = true;
            run.Lifestream.Change(to);
        }
        else if ((DateTime.UtcNow - there.Value).TotalSeconds > 8 && !Player.Occupied) return Fail("Lifestream sees no instances here");
        return Outcome.GoingOn;
    }

    public override void End(Runner run)
    {
        if (run.Lifestream.Busy) run.Lifestream.Abort();
        run.Realm.Stop();
    }
}

using System.Collections.Generic;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Lumina.Excel.Sheets;

namespace UndeFATEable.Game;

/// <summary>A gearset the player has saved, and the job it's for.</summary>
public readonly record struct Gearset(int Id, uint Job, int ItemLevel);

/// <summary>What we carry and wear: gear, food, the chocobo's greens, saved gearsets.</summary>
public static unsafe class Belongings
{
    public const uint GysahlGreens = 4868;

    /// <summary>Grade 8: the highest there is, and it repairs what the lower ones do.</summary>
    public const uint DarkMatter = 33916;

    /// <summary>One for each piece we can wear: with fewer a repair could stop halfway.</summary>
    public const int FullRepair = 13;
    public const uint WellFed = 48;
    private const uint Meal = 46;

    /// <summary>Its slot, the one piece that never wears.</summary>
    private const int SoulCrystal = 13;
    private const uint HighQuality = 1_000_000;
    private const float FullCondition = 30000f, FullSpiritbond = 10000f;

    private static readonly InventoryType[] Bags = [InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4];

    public static int FreeSlots
    {
        get
        {
            var bags = InventoryManager.Instance();
            return bags == null ? 0 : (int)bags->GetEmptySlotsInBag();
        }
    }

    /// <summary>The worst condition of what we wear, 0 to 100.</summary>
    public static float Condition
    {
        get
        {
            var worst = FullCondition;
            foreach (var (_, condition, _) in Worn())
                if (condition < worst) worst = condition;
            return worst / FullCondition * 100f;
        }
    }

    /// <summary>How many pieces we wear are ready to give their materia.</summary>
    public static int Spiritbonded => Worn().Count(w => w.Spiritbond >= FullSpiritbond);

    private static List<(uint Item, ushort Condition, ushort Spiritbond)> Worn()
    {
        var worn = new List<(uint, ushort, ushort)>();
        var bags = InventoryManager.Instance();
        var gear = bags == null ? null : bags->GetInventoryContainer(InventoryType.EquippedItems);
        if (gear == null || !gear->IsLoaded) return worn;
        for (var i = 0; i < gear->Size; i++)
        {
            var slot = gear->GetInventorySlot(i);
            if (slot != null && slot->ItemId != 0 && i != SoulCrystal) worn.Add((slot->ItemId, slot->Condition, slot->SpiritbondOrCollectability));
        }
        return worn;
    }

    /// <summary>The meals in the bags, the best first.</summary>
    public static List<(uint Id, string Name)> Meals()
    {
        var found = new Dictionary<uint, (string Name, uint Level)>();
        var bags = InventoryManager.Instance();
        if (bags == null) return [];
        var items = Plugin.DataManager.GetExcelSheet<Item>();
        foreach (var type in Bags)
        {
            var bag = bags->GetInventoryContainer(type);
            if (bag == null) continue;
            for (var i = 0; i < bag->Size; i++)
            {
                var slot = bag->GetInventorySlot(i);
                if (slot == null || slot->ItemId == 0 || found.ContainsKey(slot->ItemId)) continue;
                if (items.GetRowOrDefault(slot->ItemId) is { } item && item.ItemUICategory.RowId == Meal) found[slot->ItemId] = (item.Name.ExtractText(), item.LevelItem.RowId);
            }
        }
        return found.OrderByDescending(f => f.Value.Level).Select(f => (f.Key, f.Value.Name)).ToList();
    }

    /// <summary>Uses something from the bags, the high quality one first. False when the game won't have it now.</summary>
    public static bool Use(uint item)
    {
        var bags = InventoryManager.Instance();
        var actions = ActionManager.Instance();
        if (bags == null || actions == null || Player.ItemCount(item) == 0) return false;
        var id = bags->GetInventoryItemCount(item, true) > 0 ? item + HighQuality : item;
        // 65535: from whichever slot it's in.
        return actions->GetActionStatus(ActionType.Item, id) == 0 && actions->UseAction(ActionType.Item, id, extraParam: 65535);
    }

    public static string Name(uint item) => Plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(item)?.Name.ExtractText() is { Length: > 0 } name ? name : $"item {item}";
    public static uint Icon(uint item) => Plugin.DataManager.GetExcelSheet<Item>().GetRowOrDefault(item)?.Icon ?? 0;

    // ------------------------------------------------------------------ The chocobo

    /// <summary>Seconds our chocobo still stays, 0 when it isn't out.</summary>
    public static float ChocoboLeft
    {
        get
        {
            var ui = UIState.Instance();
            return ui == null ? 0 : ui->Buddy.CompanionInfo.TimeLeft;
        }
    }

    public static uint ChocoboStance
    {
        get
        {
            var ui = UIState.Instance();
            return ui == null ? 0u : ui->Buddy.CompanionInfo.ActiveCommand;
        }
    }

    /// <summary>How far the chocobo has learned a stance, 0 for not at all. The free one needs no learning.</summary>
    public static int LevelOfStance(Models.Stance stance)
    {
        var ui = UIState.Instance();
        if (ui == null) return 0;
        return stance switch
        {
            Models.Stance.Defender => ui->Buddy.CompanionInfo.Levels[0],
            Models.Stance.Attacker => ui->Buddy.CompanionInfo.Levels[1],
            Models.Stance.Healer => ui->Buddy.CompanionInfo.Levels[2],
            _ => 1,
        };
    }

    public static bool SetStance(uint stance)
    {
        var actions = ActionManager.Instance();
        return actions != null && actions->GetActionStatus(ActionType.BuddyAction, stance) == 0 && actions->UseAction(ActionType.BuddyAction, stance);
    }

    // ------------------------------------------------------------------ Gearsets

    /// <summary>The best saved gearset of each job that has one.</summary>
    public static List<Gearset> Gearsets()
    {
        var found = new List<Gearset>();
        var module = RaptureGearsetModule.Instance();
        if (module == null) return found;
        for (var i = 0; i < 100; i++)
        {
            if (!module->IsValidGearset(i)) continue;
            var set = module->GetGearset(i);
            if (set != null) found.Add(new Gearset(i, set->ClassJob, set->ItemLevel));
        }
        return found.GroupBy(g => g.Job).Select(g => g.MaxBy(s => s.ItemLevel)).ToList();
    }

    public static void Wear(Gearset set)
    {
        var module = RaptureGearsetModule.Instance();
        if (module != null) module->EquipGearset(set.Id);
    }

    public static int LevelOf(uint job)
    {
        var state = PlayerState.Instance();
        if (state == null || Plugin.DataManager.GetExcelSheet<ClassJob>().GetRowOrDefault(job) is not { ExpArrayIndex: >= 0 } row) return 0;
        return state->ClassJobLevels[row.ExpArrayIndex];
    }
}

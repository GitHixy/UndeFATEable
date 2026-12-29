using System;
using System.Linq;
using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using CsGameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace UndeFATEable.Game;

/// <summary>Our character: what state it's in and the few things it does outside a fight.</summary>
public static unsafe class Player
{
    private const uint BicolorGemstone = 26807;

    /// <summary>Twist of Fate, which the Forlorn give. The game has it under two ids.</summary>
    private static readonly uint[] TwistOfFate = [1288, 1289];

    private const uint JumpAction = 2, MountRoulette = 9, DismountAction = 23;

    public static IPlayerCharacter? Me => Plugin.ObjectTable.LocalPlayer;
    public static uint Zone => Plugin.ClientState.TerritoryType;

    public static bool InCombat => Plugin.Condition[ConditionFlag.InCombat];
    public static bool Dead => Plugin.Condition[ConditionFlag.Unconscious] || Me is { IsDead: true };
    public static bool Mounted => Plugin.Condition[ConditionFlag.Mounted];
    public static bool Flying => Plugin.Condition[ConditionFlag.InFlight] || Plugin.Condition[ConditionFlag.Diving];
    public static bool Casting => Plugin.Condition[ConditionFlag.Casting] || Plugin.Condition[ConditionFlag.MountOrOrnamentTransition];
    public static bool Loading => Me == null || Plugin.Condition[ConditionFlag.BetweenAreas] || Plugin.Condition[ConditionFlag.BetweenAreas51];

    public static bool InDuty => Plugin.Condition[ConditionFlag.BoundByDuty] || Plugin.Condition[ConditionFlag.BoundByDuty56]
                                 || Plugin.Condition[ConditionFlag.BoundByDuty95];

    /// <summary>In a conversation, a menu or a cutscene.</summary>
    public static bool Occupied => Plugin.Condition[ConditionFlag.OccupiedInQuestEvent] || Plugin.Condition[ConditionFlag.OccupiedInEvent]
                                   || Plugin.Condition[ConditionFlag.Occupied33] || Plugin.Condition[ConditionFlag.Occupied39]
                                   || Plugin.Condition[ConditionFlag.OccupiedInCutSceneEvent] || Plugin.Condition[ConditionFlag.WatchingCutscene];

    /// <summary>The job's own level, not the one a FATE syncs us to.</summary>
    public static int Level
    {
        get
        {
            var state = FFXIVClientStructs.FFXIV.Client.Game.UI.PlayerState.Instance();
            return state != null && Me != null ? state->CurrentLevel : 0;
        }
    }

    public static bool HasTwist => Me?.StatusList.Any(s => TwistOfFate.Contains(s.StatusId)) ?? false;
    public static int Gems => ItemCount(BicolorGemstone);

    /// <summary>Tank or melee: what has to stand next to its target.</summary>
    public static bool FightsClose => Me?.ClassJob.ValueNullable is { Role: 1 or 2 };

    public static bool CanFight => Me?.ClassJob.ValueNullable is { Role: > 0 };

    public static int ItemCount(uint item)
    {
        var bags = InventoryManager.Instance();
        return bags == null || item == 0 ? 0 : bags->GetInventoryItemCount(item) + bags->GetInventoryItemCount(item, true);
    }

    /// <summary>A minion, roll, card or the like this character has already learned. False for what can't be learned.</summary>
    public static bool Learned(uint item)
        => Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Item>().GetRowOrDefault(item) is { } row && Plugin.UnlockState.IsItemUnlocked(row);

    public static float FlatDistance(Vector3 to) => Me is { } me ? new Vector2(me.Position.X - to.X, me.Position.Z - to.Z).Length() : float.MaxValue;

    /// <summary>In the air the first press lands, the next one gets off.</summary>
    public static void Dismount()
    {
        if (Mounted) Do(DismountAction);
    }

    public static void Mount()
    {
        if (!Mounted && !Casting && !InCombat) Do(MountRoulette);
    }

    public static void Jump() => Do(JumpAction);

    /// <summary>One of the game's general actions. False when it can't be done now.</summary>
    public static bool Do(uint general)
    {
        var actions = ActionManager.Instance();
        return actions != null && actions->GetActionStatus(ActionType.GeneralAction, general) == 0 && actions->UseAction(ActionType.GeneralAction, general);
    }

    /// <summary>Which copy of the zone we're in, 0 where there's only one.</summary>
    public static int Instance
    {
        get
        {
            var state = FFXIVClientStructs.FFXIV.Client.Game.UI.UIState.Instance();
            return state == null ? 0 : (int)state->PublicInstance.InstanceId;
        }
    }

    public static bool Teleport(uint aetheryte)
    {
        var telepo = FFXIVClientStructs.FFXIV.Client.Game.UI.Telepo.Instance();
        return telepo != null && !InCombat && !Casting && telepo->Teleport(aetheryte, 0);
    }

    public static float StatusLeft(uint status) => Me?.StatusList.FirstOrDefault(s => s.StatusId == status)?.RemainingTime ?? 0f;

    public static void Interact(IGameObject what)
    {
        var targets = TargetSystem.Instance();
        if (targets == null) return;
        var o = (CsGameObject*)what.Address;
        targets->Target = o;
        targets->InteractWithObject(o, true);
        Plugin.Log.Debug("Interacting with {Name} ({Id})", what.Name.TextValue, what.BaseId);
    }

    /// <summary>The nearest living enemy of a FATE.</summary>
    public static IBattleNpc? NearestEnemy(ushort fate)
    {
        if (Me is not { } me) return null;
        return Plugin.ObjectTable.OfType<IBattleNpc>()
            .Where(n => !n.IsDead && n.IsTargetable && (byte)n.BattleNpcKind == 5 && FateOf(n) == fate)
            .MinBy(n => Vector3.DistanceSquared(n.Position, me.Position));
    }

    /// <summary>Changes whenever an enemy of the FATE appears, dies or is hurt.</summary>
    public static int EnemiesSignature(ushort fate)
    {
        var hash = new HashCode();
        foreach (var n in Plugin.ObjectTable.OfType<IBattleNpc>())
        {
            if ((byte)n.BattleNpcKind != 5 || FateOf(n) != fate) continue;
            hash.Add(n.EntityId);
            hash.Add(n.CurrentHp);
        }
        return hash.ToHashCode();
    }

    public static bool IsEnemy(IBattleNpc n) => (byte)n.BattleNpcKind == 5 && n.IsTargetable;

    private static ushort FateOf(IGameObject o) => ((CsGameObject*)o.Address)->FateId;
}

using System;
using System.Collections.Generic;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using UndeFATEable.Models;
using UndeFATEable.Rules;

namespace UndeFATEable.Game;

/// <summary>Reads the zone's FATEs from the game.</summary>
public static unsafe class Fates
{
    /// <summary>What the game writes where there's no NPC.</summary>
    private const uint Nobody = 0xE0000000;

    public static List<FateInfo> Read()
    {
        var found = new List<FateInfo>();
        var manager = FateManager.Instance();
        if (manager == null) return found;
        foreach (var entry in manager->Fates)
            if (entry.Value != null && entry.Value->FateId != 0) found.Add(Copy(entry.Value));
        return found;
    }

    /// <summary>The FATE whose ring we're in, 0 outside of any.</summary>
    public static ushort Current
    {
        get
        {
            var manager = FateManager.Instance();
            return manager == null || manager->CurrentFate == null ? (ushort)0 : manager->CurrentFate->FateId;
        }
    }

    public static string Name(ushort id)
        => Plugin.DataManager.GetExcelSheet<Lumina.Excel.Sheets.Fate>().GetRowOrDefault(id)?.Name.ExtractText() is { Length: > 0 } name ? name : $"FATE {id}";

    private static FateInfo Copy(FateContext* f)
    {
        var now = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.GetServerTime();
        return new FateInfo
        {
            Id = f->FateId,
            Name = f->Name.ToString(),
            Kind = FateKinds.Of(f->Rule, f->MapIconId != 0 ? f->MapIconId : f->IconId),
            Phase = f->State switch
            {
                FateState.Running => FatePhase.Running,
                FateState.Ending or FateState.Ended or FateState.Failed => FatePhase.Over,
                _ => FatePhase.Preparing,
            },
            Level = f->Level,
            Progress = f->Progress,
            SecondsLeft = f->State == FateState.Running && f->StartTimeEpoch > 0 ? Math.Max(0, f->StartTimeEpoch + f->Duration - now) : null,
            Bonus = f->IsBonus,
            StartNpc = f->MotivationNpc == Nobody ? 0 : f->MotivationNpc,
            HandInNpc = f->ObjectiveNpc == Nobody ? 0 : f->ObjectiveNpc,
            Item = f->EventItem,
            HandedIn = f->HandInCount,
            Position = f->Location,
            Radius = f->Radius,
        };
    }
}

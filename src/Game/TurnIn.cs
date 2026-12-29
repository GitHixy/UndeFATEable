using System;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace UndeFATEable.Game;

/// <summary>
/// The game's "Request" window, where collect FATEs take their items. Its slots are filled through the trade agent, the way
/// the item picker does it, then the items are handed over.
/// </summary>
public static unsafe class TurnIn
{
    public const string Request = "Request";

    /// <summary>Puts the requested <paramref name="itemId"/> in its slot. False when there's nothing to fill.</summary>
    public static bool Fill(uint itemId)
    {
        var agent = AgentNpcTrade.Instance();
        if (agent == null || !agent->IsAgentActive() || agent->SelectedTurnInSlot >= 0) return false;
        ref var requests = ref UIState.Instance()->NpcTrade.Requests;
        var index = -1;
        for (var i = 0; i < requests.Count; i++)
            if (requests.Items[i].ItemId == itemId) { index = i; break; }
        if (index < 0) return false;

        var res = new AtkValue();
        var param = stackalloc AtkValue[4];
        param[0].SetInt(2); // start filling
        param[1].SetInt(index);
        param[2].SetInt(0);
        param[3].SetInt(0);
        agent->ReceiveEvent(&res, param, 4, 0);
        if (agent->SelectedTurnInSlot != index || agent->SelectedTurnInSlotItemOptions <= 0) return false;

        param[0].SetInt(0); // take the first item that fits
        param[1].SetInt(0);
        agent->ReceiveEvent(&res, param, 4, 1);
        return agent->SelectedTurnInSlot < 0;
    }

    /// <summary>Presses Hand Over. Null when it went, else why not.</summary>
    public static string? HandOver()
    {
        var addon = Menus.Get(Request);
        return addon == null ? "window not ready" : Menus.Press(addon, ((AddonRequest*)addon)->HandOverButton);
    }
}

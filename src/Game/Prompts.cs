using System;
using System.Linq;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace UndeFATEable.Game;

/// <summary>
/// The game's windows a run has to answer: an NPC talking, "begin this FATE?", items to hand over, a raise or the way home.
/// Only answered while the run is waiting for exactly that one, never whatever happens to be open.
/// </summary>
public static unsafe class Prompts
{
    private const string YesNo = "SelectYesno", Talk = "Talk";

    private static AtkUnitBase* Get(string name) => Menus.Get(name);

    public static bool Talking => Get(Talk) != null;
    public static bool Asking => Get(YesNo) != null;
    public static bool Requesting => Get(TurnIn.Request) != null;

    /// <summary>Goes on to the next line of what the NPC says.</summary>
    public static void Advance()
    {
        var addon = Get(Talk);
        var stage = AtkStage.Instance();
        if (addon == null || stage == null) return;
        // The game reads the event's listener and target: an empty event crashes it.
        var evt = new AtkEvent { Listener = &addon->AtkEventListener, Target = &stage->AtkEventTarget };
        var data = new AtkEventData();
        addon->ReceiveEvent(AtkEventType.MouseClick, 0, &evt, &data);
    }

    public static void Yes()
    {
        Menus.Answer(YesNo, true, 0);
    }

    /// <summary>Someone is offering to raise us.</summary>
    public static bool RaiseOffered
    {
        get
        {
            var agent = AgentRevive.Instance();
            return agent != null && agent->State == ReviveState.Reviving && agent->ResurrectingPlayerId is not (0 or 0xE0000000);
        }
    }

    /// <summary>Answers the box on the ground, whether it's a raise or the way home. False while it isn't there.</summary>
    public static bool AcceptRevive()
    {
        var agent = AgentRevive.Instance();
        var addon = Get(YesNo);
        if (agent == null || addon == null) return false;
        // Another box could be open at the same time, a party invitation for one.
        if (agent->AddonId != 0 && agent->AddonId != addon->Id) return false;
        Yes();
        return true;
    }
}

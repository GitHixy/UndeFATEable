using System;
using System.Collections.Generic;
using Dalamud.Hooking;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.Game.Network;

namespace UndeFATEable.Game;

public enum Medal
{
    Gold,
    Silver,
    Bronze,
}

public readonly record struct Reward(ushort Fate, bool Won, Medal Medal, int Gems, uint Experience);

/// <summary>What each FATE really paid, as the server says it. The game sends it when a FATE ends, wherever we are in the zone.</summary>
public sealed unsafe class Rewards : IDisposable
{
    private readonly Hook<FateManager.Delegates.HandleFateRewardPacket>? hook;
    private readonly Queue<Reward> received = [];

    /// <summary>Without it the run goes on and only the medals are unknown.</summary>
    public bool Watching => hook is { IsEnabled: true };

    public Rewards()
    {
        try
        {
            hook = Plugin.GameInterop.HookFromAddress<FateManager.Delegates.HandleFateRewardPacket>(
                (nint)FateManager.MemberFunctionPointers.HandleFateRewardPacket, Received);
            hook.Enable();
        }
        catch (Exception ex)
        {
            Plugin.Log.Warning(ex, "FATE rewards can't be read on this version of the game");
        }
    }

    private void Received(FateManager* manager, FateRewardPacket* packet)
    {
        try
        {
            if (packet != null && !packet->Flags.HasFlag(FateRewardFlag.SuppressPopup))
            {
                var medal = packet->Medal switch { FateRewardMedal.Gold => Medal.Gold, FateRewardMedal.Silver => Medal.Silver, _ => Medal.Bronze };
                received.Enqueue(new Reward(packet->FateId, packet->Flags.HasFlag(FateRewardFlag.Success), medal, (int)packet->FateTokenTypeAmount, packet->Experience));
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Couldn't read a FATE reward");
        }
        hook!.Original(manager, packet);
    }

    public bool TryNext(out Reward reward) => received.TryDequeue(out reward);

    public void Clear() => received.Clear();

    public void Dispose() => hook?.Dispose();
}

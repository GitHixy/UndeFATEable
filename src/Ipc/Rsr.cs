using System;
using Dalamud.Plugin.Ipc;

namespace UndeFATEable.Ipc;

/// <summary>RotationSolver Reborn, when the player wants its rotation: it attacks whatever VBM has targeted.</summary>
public sealed class Rsr
{
    /// <summary>RSR's own values. Manual attacks our target and never picks one.</summary>
    private enum Mode : byte
    {
        Off = 0,
        Manual = 3,
    }

    private readonly ICallGateSubscriber<Mode, object> change = Plugin.PluginInterface.GetIpcSubscriber<Mode, object>("RotationSolverReborn.ChangeOperatingMode");
    private readonly ICallGateSubscriber<bool> running = Plugin.PluginInterface.GetIpcSubscriber<bool>("RotationSolverReborn.AutorotationActive");
    private DateTime askedAt;

    public bool Available => Call.Try("RSR", () => change.HasAction, false);
    public bool Running => Call.Try("RSR", () => running.InvokeFunc(), false);

    /// <summary>Its settings can turn it off between one pull and the next, so this is asked again all along the fight.</summary>
    public void Attack()
    {
        if (DateTime.UtcNow - askedAt < TimeSpan.FromSeconds(2) || Running) return;
        askedAt = DateTime.UtcNow;
        Call.Try("RSR on", () => change.InvokeAction(Mode.Manual));
    }

    public void Off()
    {
        askedAt = DateTime.MinValue;
        if (Running) Call.Try("RSR off", () => change.InvokeAction(Mode.Off));
    }
}

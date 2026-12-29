using System;
using Dalamud.Plugin.Ipc;

namespace UndeFATEable.Ipc;

/// <summary>Lifestream, for what it alone does: going to another instance of the same zone at an aetheryte.</summary>
public sealed class Lifestream
{
    private readonly ICallGateSubscriber<bool> can = Plugin.PluginInterface.GetIpcSubscriber<bool>("Lifestream.CanChangeInstance");
    private readonly ICallGateSubscriber<bool> busy = Plugin.PluginInterface.GetIpcSubscriber<bool>("Lifestream.IsBusy");
    private readonly ICallGateSubscriber<int> count = Plugin.PluginInterface.GetIpcSubscriber<int>("Lifestream.GetNumberOfInstances");
    private readonly ICallGateSubscriber<int, object> change = Plugin.PluginInterface.GetIpcSubscriber<int, object>("Lifestream.ChangeInstance");
    private readonly ICallGateSubscriber<object> abort = Plugin.PluginInterface.GetIpcSubscriber<object>("Lifestream.Abort");

    public bool Available => Call.Try("Lifestream", () => change.HasAction && can.HasFunction, false);

    /// <summary>We're next to an aetheryte that offers it.</summary>
    public bool Can => Call.Try("Lifestream", () => can.InvokeFunc(), false);
    public bool Busy => Call.Try("Lifestream", () => busy.InvokeFunc(), false);

    /// <summary>0 until it has seen the aetheryte's list once.</summary>
    public int Count => Call.Try("Lifestream", () => count.InvokeFunc(), 0);
    public void Change(int instance) => Call.Try("Lifestream", () => change.InvokeAction(instance));
    public void Abort() => Call.Try("Lifestream", () => abort.InvokeAction());
}

/// <summary>AutoRetainer: says when ventures are done, and sees to them once we've opened a bell for it.</summary>
public sealed class AutoRetainer
{
    private const string Prefix = "AutoRetainer.PluginState.";
    private readonly ICallGateSubscriber<bool> busy = Plugin.PluginInterface.GetIpcSubscriber<bool>(Prefix + "IsBusy");
    private readonly ICallGateSubscriber<bool> waiting = Plugin.PluginInterface.GetIpcSubscriber<bool>(Prefix + "AreAnyRetainersAvailableForCurrentChara");
    private readonly ICallGateSubscriber<bool> multi = Plugin.PluginInterface.GetIpcSubscriber<bool>(Prefix + "GetMultiModeStatus");
    private readonly ICallGateSubscriber<object> off = Plugin.PluginInterface.GetIpcSubscriber<object>(Prefix + "DisableAllFunctions");

    public bool Available => Call.Try("AutoRetainer", () => waiting.HasFunction, false);
    public bool Busy => Call.Try("AutoRetainer", () => busy.InvokeFunc(), false);
    public bool Waiting => Call.Try("AutoRetainer", () => waiting.InvokeFunc(), false);

    /// <summary>It's changing characters by itself: nothing of ours can go on under that.</summary>
    public bool Multi => Call.Try("AutoRetainer", () => multi.InvokeFunc(), false);

    public static void On() => Plugin.CommandManager.ProcessCommand("/autoretainer enable");
    public void Off() => Call.Try("AutoRetainer", () => off.InvokeAction());
}

/// <summary>FateLimit draws the edge of the FATE we're in, and keeps it in the picture during the cinematic view.</summary>
public sealed class FateLimit
{
    private readonly ICallGateSubscriber<ushort, object> focus = Plugin.PluginInterface.GetIpcSubscriber<ushort, object>("FateLimit.Focus");
    private readonly ICallGateSubscriber<bool, object> keep = Plugin.PluginInterface.GetIpcSubscriber<bool, object>("FateLimit.KeepVisible");
    private ushort last;

    /// <summary>The FATE whose edge is always shown, 0 for none.</summary>
    public void Focus(ushort fate)
    {
        if (fate == last) return;
        last = fate;
        Call.Try("FateLimit", () => { if (focus.HasAction) focus.InvokeAction(fate); });
    }

    public void KeepVisible(bool on) => Call.Try("FateLimit", () => { if (keep.HasAction) keep.InvokeAction(on); });
}

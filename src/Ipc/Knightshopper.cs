using System;
using System.Linq;
using Dalamud.Plugin.Ipc;

namespace UndeFATEable.Ipc;

/// <summary>What it pays with, by its own numbers.</summary>
public enum Currency
{
    Gemstones = 0,
    Gil = 2,
}

public enum Purchase
{
    Unknown,
    Running,
    Cancelling,
    Done,
    Failed,
    Cancelled,
}

/// <summary>Knightshopper: goes to the right vendor by itself and buys. It only does for plugins the player has allowed.</summary>
public sealed class Knightshopper
{
    public const string InternalName = "Knightshopper";
    private const string Prefix = "Knightshopper.";

    /// <summary>The first version that buys items by their id.</summary>
    private const int Oldest = 8;

    private static readonly string[] Refusals =
    [
        "", "it's busy", "it doesn't know that currency", "nothing to buy", "it isn't ready", "you aren't logged in", "it isn't allowed to buy for us",
        "that vendor doesn't sell it to you yet", "wrong quantity", "no such list", "you have less than the minimum set there",
    ];

    /// <summary>The refusals that would be the same every time: unknown currency, nothing to buy, not for sale to us, wrong quantity.</summary>
    private static readonly int[] ForGood = [2, 3, 7, 8];

    private readonly ICallGateSubscriber<int> version = Plugin.PluginInterface.GetIpcSubscriber<int>(Prefix + "ApiVersion");
    private readonly ICallGateSubscriber<int, (uint, uint)[], (int Result, Guid Id, string Message)> start
        = Plugin.PluginInterface.GetIpcSubscriber<int, (uint, uint)[], (int, Guid, string)>(Prefix + "Purchase.StartItems");
    private readonly ICallGateSubscriber<Guid, (int State, int Index, int Count, uint Item, string Message)> status
        = Plugin.PluginInterface.GetIpcSubscriber<Guid, (int, int, int, uint, string)>(Prefix + "Purchase.GetStatus");
    private readonly ICallGateSubscriber<Guid, bool> cancel = Plugin.PluginInterface.GetIpcSubscriber<Guid, bool>(Prefix + "Purchase.Cancel");

    public bool Available => Call.Try(InternalName, () => version.InvokeFunc(), 0) >= Oldest;

    /// <summary>Buys until we hold <paramref name="total"/> of it.</summary>
    /// <returns>Its id; or why it was refused, and whether asking again later is pointless.</returns>
    public (Guid Id, string? Refused, bool ForGood) Buy(Currency currency, uint item, int total)
    {
        var (result, id, message) = Call.Try("A purchase", () => start.InvokeFunc((int)currency, [(item, (uint)total)]), (-1, Guid.Empty, "it didn't answer"));
        if (result == 0) return (id, null, false);
        return (Guid.Empty, message is { Length: > 0 } ? message : Refusals.ElementAtOrDefault(result) ?? $"refusal {result}", ForGood.Contains(result));
    }

    public (Purchase State, string Message) Status(Guid id)
    {
        var s = Call.Try("A purchase", () => status.InvokeFunc(id), (0, 0, 0, 0u, "it didn't answer"));
        return ((Purchase)s.Item1, s.Item5 ?? "");
    }

    public void Cancel(Guid id) => Call.Try("A purchase", () => cancel.InvokeFunc(id), false);

    /// <summary>Opens its settings, where the player allows us.</summary>
    public static void OpenSettings()
    {
        if (Plugin.PluginInterface.InstalledPlugins.FirstOrDefault(p => p.IsLoaded && p.InternalName == InternalName) is not { } it) return;
        if (it.HasConfigUi) it.OpenConfigUi();
        else if (it.HasMainUi) it.OpenMainUi();
    }
}

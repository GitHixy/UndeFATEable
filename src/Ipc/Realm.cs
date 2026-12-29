using System;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Ipc;

namespace UndeFATEable.Ipc;

public enum Trip
{
    None,
    UnderWay,
    Arrived,
    Failed,
}

/// <summary>Mapping the Realm: walks, flies and teleports. It mounts by the player's own settings there.</summary>
public sealed class Realm
{
    private const string Prefix = "MappingTheRealm.";

    private readonly ICallGateSubscriber<bool> ready = Plugin.PluginInterface.GetIpcSubscriber<bool>(Prefix + "IsReady");
    private readonly ICallGateSubscriber<(uint Zone, bool Ground, bool Flight, bool Jumps, bool Building, float Progress)> mesh
        = Plugin.PluginInterface.GetIpcSubscriber<(uint, bool, bool, bool, bool, float)>(Prefix + "GetMeshStatus");
    private readonly ICallGateSubscriber<Vector3, bool, float, Vector3?> floor = Plugin.PluginInterface.GetIpcSubscriber<Vector3, bool, float, Vector3?>(Prefix + "GetFloor");
    private readonly ICallGateSubscriber<uint, Vector3, float, bool, object?, Task> toArea
        = Plugin.PluginInterface.GetIpcSubscriber<uint, Vector3, float, bool, object?, Task>(Prefix + "PathToArea");
    private readonly ICallGateSubscriber<uint, object?, Task> toZone = Plugin.PluginInterface.GetIpcSubscriber<uint, object?, Task>(Prefix + "PathToTerritory");
    private readonly ICallGateSubscriber<uint[], object?, Task> toObject = Plugin.PluginInterface.GetIpcSubscriber<uint[], object?, Task>(Prefix + "PathToNearestEobj");
    private readonly ICallGateSubscriber<object?, Task> toMender = Plugin.PluginInterface.GetIpcSubscriber<object?, Task>(Prefix + "PathToNearestMender");
    private readonly ICallGateSubscriber<CancellationToken, Task<(uint BaseId, string Name, uint Zone, Vector3 At)[]>> menders
        = Plugin.PluginInterface.GetIpcSubscriber<CancellationToken, Task<(uint, string, uint, Vector3)[]>>(Prefix + "GetMenders");
    private readonly ICallGateSubscriber<object> stop = Plugin.PluginInterface.GetIpcSubscriber<object>(Prefix + "Stop");

    private Task? route;

    public bool Available => Call.Try("Mapping the Realm", () => toArea.HasFunction && ready.HasFunction, false);

    /// <summary>How far the map of this zone is built, 0 to 1; null when it isn't building.</summary>
    public float? Building => Call.Try("Mesh status", () => mesh.InvokeFunc() is { Building: true } s ? s.Progress : (float?)null, null);

    public bool ZoneReady => Call.Try("Mesh status", () => mesh.InvokeFunc() is var s && (s.Ground || s.Flight), false);

    /// <summary>The ground there, looked for up to a few yalms away. Null where nobody can stand.</summary>
    public Vector3? Floor(Vector3 at) => Call.Try("Floor", () => floor.InvokeFunc(at, false, 6f), null);

    public Trip State => route switch
    {
        null => Trip.None,
        { IsCompletedSuccessfully: true } => Trip.Arrived,
        { IsCompleted: true } => Trip.Failed,
        _ => Trip.UnderWay,
    };

    public string Failure => route?.Exception?.GetBaseException().Message ?? "it was stopped";

    /// <summary>To within <paramref name="reach"/> of a spot, by whatever is quickest, ending on foot.</summary>
    public void Go(uint zone, Vector3 to, float reach)
        => Begin(() => toArea.InvokeFunc(zone, to, reach, false, new { ReplaceOwnRoute = true, LandAndDismount = true }));

    /// <summary>A short way without mounting.</summary>
    public void Walk(uint zone, Vector3 to, float reach)
        => Begin(() => toArea.InvokeFunc(zone, to, reach, false, new { ReplaceOwnRoute = true, UseMount = false, UseAetherytes = false, StayInZone = true }));

    public void GoToZone(uint zone) => Begin(() => toZone.InvokeFunc(zone, new { ReplaceOwnRoute = true }));

    /// <summary>To the nearest mender we can reach, in whatever zone that is.</summary>
    public void GoToMender() => Begin(() => toMender.InvokeFunc(new { ReplaceOwnRoute = true }));

    public void GoToObject(uint[] ids) => Begin(() => toObject.InvokeFunc(ids, new { ReplaceOwnRoute = true }));

    /// <summary>The menders of the whole game, by their base id. Null when it can't say.</summary>
    public Task<(uint BaseId, string Name, uint Zone, Vector3 At)[]>? Menders() => Call.Try("Menders", () => menders.InvokeFunc(CancellationToken.None), null!);

    private void Begin(Func<Task> start)
    {
        route = Call.Try("A trip", start, null!) ?? Task.FromException(new InvalidOperationException("Mapping the Realm didn't answer"));
        // Read here even when the trip was replaced meanwhile: an exception nobody looks at is reported as an error later.
        route.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
    }

    public void Stop()
    {
        if (route is { IsCompleted: false }) Call.Try("Stopping", () => stop.InvokeAction());
        route = null;
    }
}

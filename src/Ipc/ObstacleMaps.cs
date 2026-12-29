using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin.Ipc;
using UndeFATEable.Models;

namespace UndeFATEable.Ipc;

/// <summary>
/// Outdoors VBM knows no rocks, walls or cliffs, and dodges straight into them. It can take a map of the ground, but asks
/// vnavmesh for it. Without vnavmesh we answer that one question ourselves, from the ground Mapping the Realm knows, and only
/// for the moment it takes. The map is drawn while we travel, so it's there when the fight begins.
/// </summary>
public sealed class ObstacleMaps(Vbm vbm) : IDisposable
{
    private const float Cell = 0.5f;

    /// <summary>Ground kept around the ring, for dodges that leave it.</summary>
    private const float Around = 15f;

    /// <summary>The largest ground drawn at once, from its middle. An escort walks off it and gets another.</summary>
    private const float Largest = 110f;

    /// <summary>Less ground than this inside the ring and the map is wrong or useless: VBM would think it's fenced in.</summary>
    private const float LeastGround = 0.35f;

    /// <summary>Ground that didn't come out this many times won't: VBM goes on without.</summary>
    private const int MostDrawings = 5;

    private static readonly TimeSpan Again = TimeSpan.FromSeconds(4), Patience = TimeSpan.FromSeconds(3);

    private readonly ICallGateSubscriber<Vector3, float, float, CancellationToken, Task<(Vector2 Origin, int Size, float[] Heights)?>> grid
        = Plugin.PluginInterface.GetIpcSubscriber<Vector3, float, float, CancellationToken, Task<(Vector2, int, float[])?>>("MappingTheRealm.GetWalkableGrid");
    private readonly ICallGateProvider<Vector3, string, float, Vector3, Vector3, (Vector3, Vector3)> answer
        = Plugin.PluginInterface.GetIpcProvider<Vector3, string, float, Vector3, Vector3, (Vector3, Vector3)>(Question);
    private const string Question = "vnavmesh.Nav.BuildBitmapBounded";

    private CancellationTokenSource life = new();
    private Task<WalkableMap?>? drawing;
    private WalkableMap? map;
    private ushort fate;
    private Vector3 center;
    private float radius;
    private DateTime triedAt, offeredAt;
    private bool asked, offered, given;

    /// <summary>Who answered before us: put back as it was.</summary>
    private Delegate? before;
    private int drawings;

    /// <summary>VBM fights with a map of the ground.</summary>
    public bool InUse => given;

    /// <summary>Starts drawing the ground of a FATE we're going to.</summary>
    public void Prepare(FateInfo f)
    {
        if (fate == f.Id && Vector3.Distance(center, f.Position) < 20f) return;
        Clear();
        (fate, center, radius) = (f.Id, f.Position, Math.Min(Largest, f.Radius + Around + (f.Kind == FateKind.Escort ? 40f : 0f)));
        Draw(f.Position);
    }

    private void Draw(Vector3 from)
    {
        triedAt = DateTime.UtcNow;
        drawings++;
        var (at, wide, stop) = (center, radius, life.Token);
        var asked = Call.Try("The ground around the FATE", () => grid.InvokeFunc(at, wide, Cell, stop), null!);
        drawing = asked == null ? null : Cut(asked, from);
    }

    private static async Task<WalkableMap?> Cut(Task<(Vector2 Origin, int Size, float[] Heights)?> asked, Vector3 from)
        => await asked.ConfigureAwait(false) is { } g ? WalkableMap.Around(g.Heights, g.Size, g.Origin, Cell, from) : null;

    /// <summary>To be called all along the fight, on foot: hands the map over, and draws another when we walk off it.</summary>
    public void Fight(FateInfo f, Vector3 at)
    {
        if (asked)
        {
            // VBM asks a frame later, if it asks at all.
            if (!vbm.HasMap && DateTime.UtcNow - offeredAt < Patience) return;
            given = vbm.HasMap;
            asked = false;
            TakeBack();
            return;
        }
        if (fate != f.Id || new Vector2(at.X - center.X, at.Z - center.Z).Length() > radius - 12f) Prepare(f);
        if (given) return;
        if (drawing is { IsCompleted: true } done)
        {
            drawing = null;
            map = done.IsCompletedSuccessfully ? done.Result : null;
            if (done.IsFaulted) Plugin.Log.Debug("No map of the ground: {Why}", done.Exception!.GetBaseException().Message);
        }
        if (DateTime.UtcNow - triedAt < Again) return;
        // The middle of the ring can be the top of a rock, with the fight all around it: then from where we stand.
        if (map == null || !map.Holds(at) || map.Share(f.Position, f.Radius) < LeastGround)
        {
            map = null;
            if (drawing == null && drawings < MostDrawings) Draw(at);
            return;
        }
        triedAt = DateTime.UtcNow;
        // vnavmesh draws its own.
        if (!Loaded("vnavmesh") && !Offer()) return;
        offeredAt = DateTime.UtcNow;
        asked = vbm.DrawMap(at, radius);
        if (!asked) TakeBack();
    }

    /// <summary>
    /// The deep dungeon bots answer the same question from the moment they load, and outside a deep dungeon their answer is an
    /// error. There's one place for an answer and no way to ask who has it, so it's read from inside Dalamud and put back after.
    /// False when that can't be done: then theirs stays, and VBM goes without a map.
    /// </summary>
    private bool Offer()
    {
        before = null;
        if (Answer(out var now) && now != null) before = now;
        else if (now == null && Plugin.PluginInterface.GetIpcSubscriber<Vector3, string, float, Vector3, Vector3, (Vector3, Vector3)>(Question).HasFunction)
            return false;
        answer.RegisterFunc(Write);
        return offered = true;
    }

    private object? Channel => answer.GetType().GetProperty("Channel", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(answer);

    private bool Answer(out Delegate? now)
    {
        now = null;
        if (Channel is not { } channel || channel.GetType().GetProperty("Func") is not { CanWrite: true } func) return false;
        now = func.GetValue(channel) as Delegate;
        return true;
    }

    private static bool Loaded(string plugin) => Plugin.PluginInterface.InstalledPlugins.Any(p => p.IsLoaded && p.InternalName == plugin);

    private (Vector3, Vector3) Write(Vector3 at, string file, float cell, Vector3 min, Vector3 max)
    {
        if (map is not { } drawn || cell != Cell) throw new InvalidOperationException("The ground isn't drawn yet.");
        File.WriteAllBytes(file, drawn.ToBitmap());
        Plugin.Log.Debug("VBM got the ground here: {Width}x{Height} cells, {Share:P0} of the ring can be walked on", drawn.Width, drawn.Height, drawn.Share(center, radius - Around));
        return (drawn.Min, drawn.Max);
    }

    private void TakeBack()
    {
        if (!offered) return;
        offered = false;
        var theirs = before;
        before = null;
        // Someone else has put their own in our place meanwhile, or taken theirs away with the plugin.
        if (Answer(out var now) && now?.Target != this) return;
        if (theirs == null) answer.UnregisterFunc();
        else if (Channel is { } channel) channel.GetType().GetProperty("Func")!.SetValue(channel, theirs);
    }

    /// <summary>The FATE is over: its map would be wrong anywhere else.</summary>
    public void Clear()
    {
        asked = false;
        TakeBack();
        if (given) vbm.ClearMap();
        given = false;
        life.Cancel();
        life = new CancellationTokenSource();
        (drawing, map, fate, triedAt, drawings) = (null, null, 0, default, 0);
    }

    public void Dispose() => Clear();
}

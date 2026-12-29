using System;
using System.Collections.Generic;
using System.Numerics;
using UndeFATEable.Models;

namespace UndeFATEable.Rules;

/// <summary>How long a FATE takes from 0 to 100%.</summary>
public static class FightTime
{
    public const float Shortest = 30f, Longest = 900f;

    /// <summary>A share of a FATE too small to judge the whole by.</summary>
    private const int SmallestShare = 40;

    /// <summary>Before anything was measured.</summary>
    public static float Default(FateKind kind) => kind switch
    {
        FateKind.Slay => 120f,
        FateKind.Boss => 150f,
        FateKind.Collect => 180f,
        FateKind.Defend => 180f,
        FateKind.Escort => 240f,
        _ => 200f,
    };

    public static float Of(IReadOnlyDictionary<FateKind, float> learned, FateKind kind) => learned.TryGetValue(kind, out var s) ? s : Default(kind);

    /// <summary>The estimate after one more fight, from the progress we found on arrival to the end.</summary>
    public static float Learn(float estimate, float seconds, int progressOnArrival)
    {
        var share = 100 - progressOnArrival;
        if (share < SmallestShare || seconds <= 0) return estimate;
        return estimate + 0.2f * (Math.Clamp(seconds * 100f / share, Shortest, Longest) - estimate);
    }
}

/// <summary>How long it takes to get somewhere in a zone.</summary>
public static class TravelTime
{
    public const float DefaultSpeed = 18f, SlowestSpeed = 8f, FastestSpeed = 30f;

    /// <summary>Shorter hops go on foot: mounting takes longer than the walk.</summary>
    public const float OnFoot = 30f;
    private const float Running = 6f;

    /// <summary>Getting on, taking off, landing and getting off.</summary>
    public const float Mounting = 7f;

    /// <summary>The cast and the loading screen.</summary>
    public const float Teleport = 11f;

    public static float Direct(float distance, float speed) => distance <= OnFoot ? distance / Running : Mounting + distance / speed;

    /// <summary>The quickest of flying there and teleporting to one of the zone's aetherytes first.</summary>
    public static float To(Vector3 from, Vector3 to, IEnumerable<Vector2> aetherytes, float speed)
    {
        var best = Direct(Flat(from, to), speed);
        foreach (var a in aetherytes)
            best = Math.Min(best, Teleport + Direct(Vector2.Distance(a, new Vector2(to.X, to.Z)), speed));
        return best;
    }

    /// <summary>The speed after one more trip in one piece. Short ones say more about mounting than about flying.</summary>
    public static float Learn(float speed, float distance, float seconds)
    {
        if (distance < 150f || seconds <= Mounting + 1f) return speed;
        return speed + 0.2f * (Math.Clamp(distance / (seconds - Mounting), SlowestSpeed, FastestSpeed) - speed);
    }

    public static float Flat(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();
}

/// <summary>How fast others are finishing the FATEs around us, read from their progress over the last minute.</summary>
public sealed class ProgressTracker
{
    private const float Window = 60f, Shortest = 6f;
    private readonly Dictionary<ushort, Queue<(double At, int Progress)>> samples = [];

    public void Add(ushort id, int progress, double now)
    {
        if (!samples.TryGetValue(id, out var q)) samples[id] = q = new Queue<(double, int)>();
        // Ids come back: progress going down is another FATE of the same kind.
        if (q.Count > 0 && Last(q).Progress > progress) q.Clear();
        if (q.Count > 0 && now - Last(q).At < 1) return;
        q.Enqueue((now, progress));
        while (q.Count > 1 && now - q.Peek().At > Window) q.Dequeue();
    }

    /// <summary>Percent per second, 0 while nothing is known.</summary>
    public float Rate(ushort id)
    {
        if (!samples.TryGetValue(id, out var q) || q.Count < 2) return 0;
        var (first, last) = (q.Peek(), Last(q));
        var span = last.At - first.At;
        return span < Shortest ? 0 : (float)((last.Progress - first.Progress) / span);
    }

    /// <summary>Forgets the FATEs that left the map.</summary>
    public void Keep(ICollection<ushort> alive)
    {
        foreach (var id in new List<ushort>(samples.Keys))
            if (!alive.Contains(id)) samples.Remove(id);
    }

    private static (double At, int Progress) Last(Queue<(double At, int Progress)> q)
    {
        var last = q.Peek();
        foreach (var s in q) last = s;
        return last;
    }
}

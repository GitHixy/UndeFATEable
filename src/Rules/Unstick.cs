using System.Numerics;

namespace UndeFATEable.Rules;

public enum Remedy
{
    None,

    /// <summary>Over a step or a root. On a mount that can fly it also takes off.</summary>
    Jump,

    /// <summary>The same place by another way.</summary>
    NewRoute,

    /// <summary>A few yalms off to the side first, then on.</summary>
    StepAside,

    /// <summary>Off the mount, or on it.</summary>
    Remount,
    GiveUp,
}

/// <summary>
/// Notices that a trip isn't getting anywhere and says what to try next, from the cheapest to giving up. Real ground covered
/// starts it over; shaking against a wall doesn't.
/// </summary>
public sealed class Unstick
{
    /// <summary>Less than this in a few seconds isn't travelling, on foot either.</summary>
    private const float Progress = 10f;

    /// <summary>Seconds without progress, each with what it calls for.</summary>
    private static readonly (double After, Remedy What)[] Ladder =
        [(3.5, Remedy.Jump), (5.5, Remedy.NewRoute), (9, Remedy.StepAside), (15, Remedy.Remount), (22, Remedy.StepAside), (30, Remedy.GiveUp)];

    private Vector3 from;
    private double still, last;
    private int tried;

    public bool Struggling => tried > 1;

    public void Reset(Vector3 at, double now) => (from, still, last, tried) = (at, 0, now, 0);

    /// <param name="moving">False while standing still is right: a cast, a loading screen, a map being built.</param>
    public Remedy Look(Vector3 at, double now, bool moving)
    {
        // Not asked for a while means nobody was waiting on it.
        var passed = System.Math.Min(now - last, 0.5);
        last = now;
        if (!moving) return Remedy.None;
        if (Vector3.Distance(at, from) > Progress)
        {
            Reset(at, now);
            return Remedy.None;
        }
        still += passed;
        if (tried >= Ladder.Length || still < Ladder[tried].After) return Remedy.None;
        return Ladder[tried++].What;
    }
}

using System;
using System.Collections.Generic;
using UndeFATEable.Game;
using UndeFATEable.Models;

namespace UndeFATEable.Engine;

/// <summary>One FATE of this run and what it paid. No medal when the reward never came.</summary>
public sealed record Finished(DateTime At, uint Zone, ushort Id, string Name, FateKind Kind, Medal? Medal, bool Won, int Gems, float Seconds);

/// <summary>What the run has done so far.</summary>
public sealed class Session
{
    private readonly List<Finished> done = [];

    public DateTime StartedAt { get; } = DateTime.UtcNow;
    public DateTime? EndedAt { get; private set; }
    public TimeSpan Length => (EndedAt ?? DateTime.UtcNow) - StartedAt;

    public IReadOnlyList<Finished> Done => done;
    public int Won { get; private set; }
    public int Gold { get; private set; }
    public int Gems { get; private set; }
    public int KnockOuts { get; set; }
    public int Spent { get; set; }

    /// <summary>What was bought, by item.</summary>
    public Dictionary<uint, int> Bought { get; } = [];

    public float FatesPerHour => PerHour(Won);
    public float GemsPerHour => PerHour(Gems);

    public void Add(Finished f)
    {
        done.Add(f);
        if (f.Won) Won++;
        if (f is { Won: true, Medal: Medal.Gold }) Gold++;
        Gems += f.Gems;
    }

    public void End() => EndedAt ??= DateTime.UtcNow;

    /// <summary>Nothing in the first minutes: one FATE would read as sixty an hour.</summary>
    private float PerHour(int n) => Length.TotalMinutes < 3 ? 0 : (float)(n / Length.TotalHours);
}

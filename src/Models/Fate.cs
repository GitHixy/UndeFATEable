using System.Numerics;

namespace UndeFATEable.Models;

/// <summary>What a FATE asks for. The order is saved in the settings: add new ones at the end.</summary>
public enum FateKind
{
    Slay,
    Boss,
    Collect,
    Defend,
    Escort,
    Other,
}

public enum FatePhase
{
    /// <summary>On the map, not started: some wait for a player to talk to their NPC.</summary>
    Preparing,
    Running,

    /// <summary>Won, lost, or on its way off the map.</summary>
    Over,
}

/// <summary>A FATE as it stood when it was read. The game frees its own copy as soon as the FATE goes, so nothing keeps a pointer.</summary>
public sealed record FateInfo
{
    public required ushort Id { get; init; }
    public string Name { get; init; } = "";
    public FateKind Kind { get; init; }
    public FatePhase Phase { get; init; } = FatePhase.Running;
    public int Level { get; init; }
    public int Progress { get; init; }

    /// <summary>Null when its clock hasn't started.</summary>
    public float? SecondsLeft { get; init; }
    public bool Bonus { get; init; }

    /// <summary>The NPC that starts it, 0 when it starts by itself.</summary>
    public uint StartNpc { get; init; }

    /// <summary>The NPC that takes the items, 0 without one.</summary>
    public uint HandInNpc { get; init; }

    /// <summary>The item a collect FATE wants, 0 without one.</summary>
    public uint Item { get; init; }
    public int HandedIn { get; init; }
    public Vector3 Position { get; init; }
    public float Radius { get; init; }

    public bool WaitsForNpc => Phase == FatePhase.Preparing && StartNpc != 0;
}

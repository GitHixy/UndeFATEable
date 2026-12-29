using UndeFATEable.Models;

namespace UndeFATEable.Rules;

public static class FateKinds
{
    /// <summary>
    /// The kind from the game's own data. A boss is told by its map icon: its rule is the same as for a group of small monsters,
    /// and some bosses come under the rule for defending.
    /// </summary>
    public static FateKind Of(byte rule, uint mapIcon) => mapIcon is 60502 or 60802 ? FateKind.Boss : rule switch
    {
        1 => FateKind.Slay,
        2 => FateKind.Collect,
        3 => FateKind.Escort,
        4 => FateKind.Defend,
        _ => FateKind.Other,
    };

    public static string Label(this FateKind kind) => kind switch
    {
        FateKind.Slay => "Slay",
        FateKind.Boss => "Boss",
        FateKind.Collect => "Collect",
        FateKind.Defend => "Defend",
        FateKind.Escort => "Escort",
        _ => "Other",
    };
}

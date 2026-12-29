using System.Collections.Generic;
using System.Numerics;

namespace UndeFATEable.Game;

/// <summary>Another member of our party, as far as the game tells us.</summary>
public readonly record struct Companion(string Name, uint Zone, Vector3 Position, bool Up, bool Leader)
{
    public bool Here => Zone == Player.Zone;
}

/// <summary>The party we're in.</summary>
public static class Company
{
    /// <summary>Everyone but us.</summary>
    public static List<Companion> Others()
    {
        var others = new List<Companion>();
        for (var i = 0; i < Plugin.PartyList.Length; i++)
            if (Plugin.PartyList[i] is { } m && m.EntityId != Player.Me?.EntityId)
                others.Add(new Companion(m.Name.TextValue, m.Territory.RowId, m.Position, m.CurrentHP > 0, i == Plugin.PartyList.PartyLeaderIndex));
        return others;
    }

    /// <summary>Our place in the party and how many there are: each member lands on its own side of a FATE.</summary>
    public static (int Place, int Of) Place()
    {
        for (var i = 0; i < Plugin.PartyList.Length; i++)
            if (Plugin.PartyList[i]?.EntityId == Player.Me?.EntityId) return (i, Plugin.PartyList.Length);
        return (0, 1);
    }
}

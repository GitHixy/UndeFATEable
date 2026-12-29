using System.Collections.Generic;
using System.Linq;

namespace UndeFATEable.Game;

/// <summary>An item FATEs give, in which zones, and how many a relic asks for.</summary>
public sealed record Drop(uint Item, uint[] Zones, int Count);

public sealed record ItemSet(string Key, string Name, uint Expansion, Drop[] Drops);

/// <summary>The relic steps that are farmed in FATEs. They drop only while the step's quest is active.</summary>
public static class ItemSets
{
    public static readonly IReadOnlyList<ItemSet> All =
    [
        new("demiatma", "Phantom weapons: Demiatma", 5,
        [
            new(47744, [1187], 3), new(47745, [1188], 3), new(47746, [1189], 3), new(47747, [1190], 3), new(47748, [1191], 3), new(47749, [1192], 3),
        ]),
        new("haunting", "Resistance weapons: Haunting and Vexatious Memories", 2,
        [
            new(32957, [612, 620, 621], 18), new(32958, [613, 614, 622], 18),
        ]),
        new("tortured", "Resistance weapons: Tortured, Sorrowful and Harrowing Memories", 1,
        [
            new(31573, [397, 401], 20), new(31574, [398, 400], 20), new(31575, [399, 402], 20),
        ]),
        new("crystals", "Anima weapons: Luminous Crystals", 1,
        [
            new(13569, [397], 1), new(13570, [401], 1), new(13571, [402], 1), new(13572, [398], 1), new(13573, [400], 1), new(13574, [399], 1),
        ]),
        new("atma", "Zodiac weapons: Atma", 0,
        [
            new(7856, [134], 1), new(7859, [135], 1), new(7862, [138], 1), new(7853, [139], 1), new(7857, [140], 1), new(7861, [141], 1),
            new(7855, [145], 1), new(7852, [146], 1), new(7851, [148], 1), new(7854, [152], 1), new(7860, [154], 1), new(7858, [180], 1),
        ]),
    ];

    public static ItemSet? Find(string key) => All.FirstOrDefault(s => s.Key == key);
}

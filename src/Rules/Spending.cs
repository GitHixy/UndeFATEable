using System;
using System.Collections.Generic;
using System.Linq;

namespace UndeFATEable.Rules;

/// <summary>Something to buy with gemstones, for as long as fewer than <paramref name="Target"/> are held. 0 never stops.</summary>
public sealed record Wish(uint Item, int Target);

/// <summary>Something used up along the way: under <paramref name="Low"/> it's bought again, up to <paramref name="Full"/>.</summary>
public sealed record Supply(uint Item, int Low, int Full);

/// <summary>What to buy next, and how many.</summary>
public static class Spending
{
    /// <summary>
    /// The first thing on the list that isn't complete, as many as the gemstones pay for. The list is an order: a dear item at its
    /// top is saved for, and what's under it waits. Null when nothing can be bought now.
    /// </summary>
    /// <param name="refused">What not to buy: the vendor wouldn't sell it, or it's already learned.</param>
    /// <returns>The item and how many we should then hold in all.</returns>
    public static (uint Item, int Total)? Next(IEnumerable<Wish> wishes, int gems, Func<uint, int> held, Func<uint, int> price, Func<uint, bool> refused)
    {
        foreach (var w in Open(wishes, held, refused))
        {
            var cost = price(w.Item);
            if (cost <= 0) continue;
            var pays = gems / cost;
            if (pays == 0) return null;
            var have = held(w.Item);
            return (w.Item, w.Target == 0 ? have + pays : Math.Min(w.Target, have + pays));
        }
        return null;
    }

    public static IEnumerable<Wish> Open(IEnumerable<Wish> wishes, Func<uint, int> held, Func<uint, bool> refused)
        => wishes.Where(w => !refused(w.Item) && (w.Target == 0 || held(w.Item) < w.Target));

    /// <summary>The first supply running out, and how many we should then hold in all.</summary>
    public static (uint Item, int Total)? Restock(IEnumerable<Supply> supplies, Func<uint, int> held, Func<uint, bool> refused)
        => supplies.Where(s => !refused(s.Item) && held(s.Item) < s.Low).Select(s => ((uint, int)?)(s.Item, Math.Max(s.Low, s.Full))).FirstOrDefault();

    /// <summary>When to go shopping: at the player's threshold, or later when the next item costs more than that.</summary>
    public static int GoAt(int threshold, int nextPrice) => Math.Min(StopRules.GemCap - StopRules.GemRoom, Math.Max(threshold, nextPrice));
}

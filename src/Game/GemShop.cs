using System.Collections.Generic;
using System.Linq;
using Lumina.Excel.Sheets;

namespace UndeFATEable.Game;

public sealed record GemItem(uint Id, string Name, uint Icon, int Price, uint Expansion);

/// <summary>Everything bicolor gemstones buy, by expansion, from the game's own shops.</summary>
public sealed class GemShop
{
    public const uint Shadowbringers = 3, Endwalker = 4, Dawntrail = 5;
    private const uint BicolorGemstone = 26807;

    /// <summary>The first gemstone shop of Endwalker and of Dawntrail: the table doesn't say whose vendor each one is.</summary>
    private const uint FirstEndwalker = 1770458, FirstDawntrail = 1770736;

    public IReadOnlyList<GemItem> All { get; }

    public GemShop()
    {
        var found = new Dictionary<(uint, uint), GemItem>();
        foreach (var shop in Plugin.DataManager.GetExcelSheet<SpecialShop>())
        {
            var expansion = shop.RowId >= FirstDawntrail ? Dawntrail : shop.RowId >= FirstEndwalker ? Endwalker : Shadowbringers;
            foreach (var offer in shop.Item)
            {
                var price = offer.ItemCosts.Where(c => c.ItemCost.RowId == BicolorGemstone).Select(c => c.CurrencyCost).FirstOrDefault();
                if (price == 0 || offer.ReceiveItems.Count == 0 || offer.ReceiveItems[0].Item.ValueNullable is not { RowId: > 0 } item) continue;
                found.TryAdd((expansion, item.RowId), new GemItem(item.RowId, item.Name.ExtractText(), item.Icon, (int)price, expansion));
            }
        }
        All = found.Values.Where(i => i.Name.Length > 0).OrderBy(i => i.Name).ToList();
    }

    public GemItem? Find(uint item) => All.FirstOrDefault(i => i.Id == item);
    public int Price(uint item) => Find(item)?.Price ?? 0;
}

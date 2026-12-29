using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;

namespace UndeFATEable.Game;

/// <param name="Aetherytes">Id and place of each of its big aetherytes.</param>
public sealed record Zone(uint Id, string Name, uint Expansion, IReadOnlyList<(uint Id, Vector2 At)> Aetherytes);

/// <summary>The open world zones, from the game's own data.</summary>
public sealed class Zones
{
    private const uint Overworld = 1;

    /// <summary>Marked as open world, but it's the PvP pier.</summary>
    private const uint WolvesDenPier = 250;

    private const byte AetheryteMarker = 3;

    public IReadOnlyList<Zone> All { get; }

    public static readonly string[] Expansions = ["A Realm Reborn", "Heavensward", "Stormblood", "Shadowbringers", "Endwalker", "Dawntrail"];

    public Zones()
    {
        var aetherytes = Plugin.DataManager.GetExcelSheet<Aetheryte>().Where(a => a.IsAetheryte && a.Territory.RowId != 0).ToLookup(a => a.Territory.RowId, a => a.RowId);
        All = Plugin.DataManager.GetExcelSheet<TerritoryType>()
            .Where(t => t.TerritoryIntendedUse.RowId == Overworld && t.Aetheryte.RowId != 0 && t.RowId != WolvesDenPier && aetherytes.Contains(t.RowId))
            .Select(t => new Zone(t.RowId, t.PlaceName.ValueNullable?.Name.ExtractText() ?? "", t.ExVersion.RowId, Place(t, [.. aetherytes[t.RowId]])))
            .Where(z => z.Name.Length > 0)
            .OrderByDescending(z => z.Expansion).ThenBy(z => z.Id)
            .ToList();
    }

    public Zone? Find(uint id) => All.FirstOrDefault(z => z.Id == id);
    public string Name(uint id) => Find(id)?.Name ?? $"zone {id}";

    /// <summary>We're attuned to one of its aetherytes, so it can be reached.</summary>
    public unsafe bool Reachable(uint id)
    {
        var state = UIState.Instance();
        return state != null && Find(id) is { } z && z.Aetherytes.Any(a => state->IsAetheryteUnlocked(a.Id));
    }

    /// <summary>Where the aetherytes we can teleport to are.</summary>
    public unsafe List<Vector2> Landings(uint id)
    {
        var state = UIState.Instance();
        return state == null || Find(id) is not { } z ? [] : z.Aetherytes.Where(a => state->IsAetheryteUnlocked(a.Id)).Select(a => a.At).ToList();
    }

    /// <summary>The aetheryte nearest to a spot, among those we can teleport to.</summary>
    public unsafe (uint Id, Vector2 At)? Nearest(uint id, Vector3 to)
    {
        var state = UIState.Instance();
        var open = state == null || Find(id) is not { } z ? [] : z.Aetherytes.Where(a => state->IsAetheryteUnlocked(a.Id)).ToList();
        return open.Count == 0 ? null : open.MinBy(a => Vector2.Distance(a.At, new Vector2(to.X, to.Z)));
    }

    /// <summary>We're attuned to the aetheryte of a city or any other zone.</summary>
    public static unsafe bool Attuned(uint territory)
    {
        var state = UIState.Instance();
        return state != null && Plugin.DataManager.GetExcelSheet<Aetheryte>().Any(a => a.IsAetheryte && a.Territory.RowId == territory && state->IsAetheryteUnlocked(a.RowId));
    }

    /// <summary>The map has the aetherytes as markers, in its own pixels.</summary>
    private static List<(uint, Vector2)> Place(TerritoryType zone, HashSet<uint> ids)
    {
        var placed = new List<(uint, Vector2)>();
        if (zone.Map.ValueNullable is not { } map || Plugin.DataManager.GetSubrowExcelSheet<MapMarker>().GetRowOrDefault(map.MapMarkerRange) is not { } markers) return placed;
        foreach (var m in markers)
            if (m.DataType == AetheryteMarker && ids.Contains(m.DataKey.RowId))
                placed.Add((m.DataKey.RowId, ToWorld(new Vector2(m.X, m.Y), map.SizeFactor, new Vector2(map.OffsetX, map.OffsetY))));
        return placed;
    }

    internal static Vector2 ToWorld(Vector2 pixel, float sizeFactor, Vector2 offset) => (pixel - new Vector2(1024f)) / (sizeFactor / 100f) - offset;
}

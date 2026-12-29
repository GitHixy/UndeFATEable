using System.Numerics;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

namespace UndeFATEable.Game;

/// <summary>The game's own collision, ray by ray.</summary>
public static class Walls
{
    /// <summary>What stops a line of sight, and the filter of the game wrapper's own rays.</summary>
    private const int Sight = 0x4000;
    /// <summary>What stops the character: some walls have this one only, and a sight ray goes through them.</summary>
    private const int Body = 0x2000;

    /// <summary>The first thing of any of these materials that way, as a thin ray or a swept sphere.</summary>
    private static unsafe bool Cast(Vector3 origin, Vector3 dir, float max, int materials, bool sweep, out Vector3 point)
    {
        point = default;
        var module = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework.Instance()->BGCollisionModule;
        if (module == null) return false;
        // Mask, then value (64 bits each): with no value, any bit of the mask will do.
        var filter = stackalloc int[] { materials, 0, 0, 0 };
        var hit = new RaycastHit();
        var found = sweep
            ? module->SweepSphereMaterialFilter(&hit, &origin, &dir, max, 1, filter)
            : module->RaycastMaterialFilter(&hit, &origin, &dir, max, 1, filter);
        point = hit.Point;
        return found;
    }

    /// <summary>How far a straight line gets from one point towards another before something stops the sight, at any angle.</summary>
    public static float Free(Vector3 from, Vector3 to)
    {
        var way = to - from;
        var length = way.Length();
        if (length < 0.01f) return length;
        try
        {
            return Cast(from, way / length, length, Sight | Body, sweep: false, out var point) ? Vector3.Distance(from, point) : length;
        }
        catch
        {
            return length;
        }
    }
}

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace UndeFATEable.Ipc;

/// <summary>
/// The ground around a FATE in square cells: true is walkable. Written as the black and white
/// picture VBM reads its obstacle maps from.
/// </summary>
public sealed class WalkableMap
{
    /// <summary>The highest step between two cells next to each other: a stair or a slope, not a ledge.</summary>
    private const float Step = 1f;

    private readonly bool[] cells;

    public float Cell { get; }
    public Vector3 Min { get; }
    public Vector3 Max { get; }
    public int Width { get; }
    public int Height { get; }

    private WalkableMap(bool[] cells, int width, int height, float cell, Vector3 min, Vector3 max)
        => (this.cells, Width, Height, Cell, Min, Max) = (cells, width, height, cell, min, max);

    public bool this[int x, int z] => x >= 0 && z >= 0 && x < Width && z < Height && cells[z * Width + x];

    /// <summary>The spot is on the map, or within a yalm of it: right against a wall is off the ground a mesh keeps.</summary>
    public bool Holds(Vector3 spot)
    {
        if (spot.Y < Min.Y - 4f || spot.Y > Max.Y + 4f) return false;
        var (x, z) = ((int)MathF.Floor((spot.X - Min.X) / Cell), (int)MathF.Floor((spot.Z - Min.Z) / Cell));
        var near = (int)MathF.Ceiling(1f / Cell);
        for (var dz = -near; dz <= near; dz++)
            for (var dx = -near; dx <= near; dx++)
                if (this[x + dx, z + dz]) return true;
        return false;
    }

    /// <summary>What can be reached on foot from one spot. Null without ground there.</summary>
    /// <param name="floors">The height of the ground cell by cell, NaN where there is none.</param>
    public static WalkableMap? Around(float[] floors, int size, Vector2 origin, float cell, Vector3 start)
    {
        var reached = new bool[floors.Length];
        var at = Index(start.X, start.Z, origin, cell, size);
        if (at < 0) return null;
        var near = Near(at, size, (int)MathF.Ceiling(2f / cell))
            .Where(c => MathF.Abs(floors[c] - start.Y) <= 3f).OrderBy(c => Square(c % size - at % size) + Square(c / size - at / size)).Take(1).ToList();
        if (near.Count == 0) return null;
        Spread(floors, size, near[0], reached);
        return Cut(floors, reached, size, origin, cell);
    }

    private static int Square(int v) => v * v;

    private static int Index(float x, float z, Vector2 origin, float cell, int size)
    {
        var (cx, cz) = ((int)MathF.Floor((x - origin.X) / cell), (int)MathF.Floor((z - origin.Y) / cell));
        return cx < 0 || cz < 0 || cx >= size || cz >= size ? -1 : cz * size + cx;
    }

    private static IEnumerable<int> Near(int at, int size, int reach)
    {
        for (var z = Math.Max(0, at / size - reach); z <= Math.Min(size - 1, at / size + reach); z++)
            for (var x = Math.Max(0, at % size - reach); x <= Math.Min(size - 1, at % size + reach); x++)
                yield return z * size + x;
    }

    /// <summary>Marks every cell that can be walked to from this one and returns them.</summary>
    private static List<int> Spread(float[] floors, int size, int from, bool[] reached)
    {
        var all = new List<int> { from };
        reached[from] = true;
        for (var i = 0; i < all.Count; i++)
        {
            var at = all[i];
            var x = at % size;
            if (x > 0) Reach(at - 1);
            if (x < size - 1) Reach(at + 1);
            if (at >= size) Reach(at - size);
            if (at + size < floors.Length) Reach(at + size);

            void Reach(int next)
            {
                if (reached[next] || !(MathF.Abs(floors[next] - floors[at]) <= Step)) return;
                reached[next] = true;
                all.Add(next);
            }
        }
        return all;
    }

    /// <summary>The smallest map that holds these cells.</summary>
    private static WalkableMap Cut(float[] floors, bool[] on, int size, Vector2 origin, float cell)
    {
        int minX = size, minZ = size, maxX = 0, maxZ = 0;
        float low = float.MaxValue, high = float.MinValue;
        for (var at = 0; at < on.Length; at++)
        {
            if (!on[at]) continue;
            var (x, z) = (at % size, at / size);
            (minX, maxX, minZ, maxZ) = (Math.Min(minX, x), Math.Max(maxX, x), Math.Min(minZ, z), Math.Max(maxZ, z));
            if (!float.IsNaN(floors[at])) (low, high) = (MathF.Min(low, floors[at]), MathF.Max(high, floors[at]));
        }
        var (width, height) = (maxX - minX + 1, maxZ - minZ + 1);
        var cells = new bool[width * height];
        for (var z = 0; z < height; z++) Array.Copy(on, (z + minZ) * size + minX, cells, z * width, width);
        var min = new Vector3(origin.X + minX * cell, low, origin.Y + minZ * cell);
        return new WalkableMap(cells, width, height, cell, min, new Vector3(min.X + width * cell, high, min.Z + height * cell));
    }

    private const int Header = 62;

    /// <summary>How much of a circle can be walked on, 0 to 1.</summary>
    public float Share(Vector3 center, float radius)
    {
        var (inside, ground) = (0, 0);
        for (var z = center.Z - radius; z <= center.Z + radius; z += 1f)
            for (var x = center.X - radius; x <= center.X + radius; x += 1f)
            {
                if (new Vector2(x - center.X, z - center.Z).Length() > radius) continue;
                inside++;
                if (this[(int)MathF.Floor((x - Min.X) / Cell), (int)MathF.Floor((z - Min.Z) / Cell)]) ground++;
            }
        return inside == 0 ? 0f : (float)ground / inside;
    }

    /// <summary>One bit a cell, set where nobody can walk, rows from the north padded to four bytes; the resolution is cells per 1024 yalms.</summary>
    public byte[] ToBitmap()
    {
        var row = (Width + 31) >> 5 << 2;
        var file = new byte[Header + Height * row];
        var head = file.AsSpan(0, Header);
        head[0] = (byte)'B';
        head[1] = (byte)'M';
        Put(head[2..], file.Length);
        Put(head[10..], Header);
        Put(head[14..], 40);
        Put(head[18..], Width);
        Put(head[22..], -Height);
        head[26] = 1;
        head[28] = 1;
        var resolution = (int)(1024f / Cell);
        Put(head[38..], resolution);
        Put(head[42..], resolution);
        BinaryPrimitives.WriteUInt32LittleEndian(head[58..], 0xffff7f00u);
        var pixels = file.AsSpan(Header);
        pixels.Fill(0xFF);
        for (var z = 0; z < Height; z++)
            for (var x = 0; x < Width; x++)
                if (cells[z * Width + x])
                    pixels[z * row + (x >> 3)] &= (byte)~(0x80 >> (x & 7));
        return file;

        static void Put(Span<byte> at, int value) => BinaryPrimitives.WriteInt32LittleEndian(at, value);
    }
}

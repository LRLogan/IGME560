using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>A finite, non-wrapping 3D grid. Each cell holds its remaining tile IDs.</summary>
public sealed class WFCGrid
{
    private readonly List<int>[] cells;

    public Vector3Int Size { get; }
    public int TileCount { get; }
    public int CellCount => cells.Length;

    public WFCGrid(Vector3Int size, int tileCount)
    {
        if (size.x <= 0 || size.y <= 0 || size.z <= 0)
            throw new ArgumentOutOfRangeException(nameof(size), "Grid dimensions must be positive.");
        if (tileCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(tileCount));

        Size = size;
        TileCount = tileCount;
        cells = new List<int>[checked(size.x * size.y * size.z)];
        for (int cell = 0; cell < cells.Length; cell++)
        {
            cells[cell] = new List<int>(tileCount);
            for (int tile = 0; tile < tileCount; tile++)
                cells[cell].Add(tile);
        }
    }

    public bool Contains(Vector3Int p) =>
        p.x >= 0 && p.x < Size.x && p.y >= 0 && p.y < Size.y && p.z >= 0 && p.z < Size.z;

    public int GetIndex(Vector3Int p)
    {
        if (!Contains(p))
            throw new ArgumentOutOfRangeException(nameof(p));
        return p.x + Size.x * (p.z + Size.z * p.y);
    }

    public Vector3Int GetPosition(int index)
    {
        if (index < 0 || index >= CellCount)
            throw new ArgumentOutOfRangeException(nameof(index));
        return new Vector3Int(index % Size.x, index / (Size.x * Size.z), index / Size.x % Size.z);
    }

    public IReadOnlyList<int> GetOptions(int index) => cells[index].AsReadOnly();

    /// <summary>Apply boundary conditions or other initial constraints before solving.</summary>
    public void Restrict(Vector3Int position, Predicate<int> allowed)
    {
        if (allowed == null)
            throw new ArgumentNullException(nameof(allowed));
        cells[GetIndex(position)].RemoveAll(tile => !allowed(tile));
    }

    /// <summary>Pinning only removes options; it cannot restore a previously forbidden tile.</summary>
    public void Pin(Vector3Int position, int tile)
    {
        if (tile < 0 || tile >= TileCount)
            throw new ArgumentOutOfRangeException(nameof(tile));
        Restrict(position, candidate => candidate == tile);
    }

    public int GetTile(Vector3Int position)
    {
        List<int> options = cells[GetIndex(position)];
        if (options.Count != 1)
            throw new InvalidOperationException("Cell is not collapsed to one tile.");
        return options[0];
    }

    // Only the solver may mutate domains by index. Public readers cannot change them.
    internal List<int> Options(int index) => cells[index];
}

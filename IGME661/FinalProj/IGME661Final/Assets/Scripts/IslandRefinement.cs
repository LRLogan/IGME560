using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Island-specific rules applied to a solved wave, before rendering. The temporary
/// height view is sufficient because this model has solid columns without caves.
/// Add new refinement rules here; the general WFC solver does not need to change.
/// </summary>
public static class IslandRefinement
{
    /// <summary>
    /// Accepts a fully solved IslandShape wave. Returns a separate, fully collapsed
    /// grid, leaving the input untouched.
    /// A rule that cannot be satisfied rejects the attempt so the generator can retry.
    /// </summary>
    public static bool TryRefine(WFCGrid solved, int peakHeight, out WFCGrid result)
    {
        if (solved == null)
            throw new ArgumentNullException(nameof(solved));
        result = null;
        WFCGrid limits = IslandShape.CreateGrid(solved.Size, peakHeight);
        var heights = new int[solved.Size.x, solved.Size.z];
        for (int z = 0; z < solved.Size.z; z++)
            for (int x = 0; x < solved.Size.x; x++)
                for (int y = 0; y < solved.Size.y; y++)
                    if (solved.GetTile(new Vector3Int(x, y, z)) != IslandShape.Air)
                        heights[x, z] = y + 1;

        // Rule order matters: terrace growth may add shoreline cells, so test
        // coastline topology afterwards. Put future shape rules before validation.
        // Merging a small lower region into a higher terrace can split another
        // region. Repeat until stable. Every change raises cells, bounded by the
        // peak and footprint, so this loop cannot oscillate or grow indefinitely.
        bool changed;
        do
        {
            if (!GrowTerraces(heights, limits, peakHeight, out changed))
                return false;
        }
        while (changed);
        if (HasDiagonalCoastContact(heights))
            return false;

        // Rebuild Ground* Surface Air* columns instead of changing individual voxels.
        // Pin against the original model limits so no boundary or summit pin is lost.
        for (int cell = 0; cell < limits.CellCount; cell++)
        {
            Vector3Int p = limits.GetPosition(cell);
            limits.Pin(p, TileAtHeight(p.y, heights[p.x, p.z]));
        }

        // A fully pinned wave still needs propagation: this catches contradictions
        // with both initial constraints and adjacency rules, including future changes.
        if (!new WaveFunctionCollapse(IslandShape.CreateRules()).TrySolve(limits, 0))
            return false;
        result = limits;
        return true;
    }

    private static int TileAtHeight(int y, int height) => y >= height ? IslandShape.Air
        : y == height - 1 ? IslandShape.Surface : IslandShape.Ground;

    private static bool GrowTerraces(int[,] heights, WFCGrid limits, int peakHeight, out bool changed)
    {
        changed = false;
        // Higher platforms get first choice. A lower outcrop can join a higher
        // platform, but never cuts one down. Height-one beaches may remain small.
        for (int height = peakHeight; height >= 2; height--)
        {
            var visited = new bool[limits.Size.x, limits.Size.z];
            for (int z = 0; z < limits.Size.z; z++)
            {
                for (int x = 0; x < limits.Size.x; x++)
                {
                    if (heights[x, z] != height || visited[x, z])
                        continue;

                    List<Vector2Int> terrace = FindTerrace(heights, x, z, visited);
                    int bestX = -1;
                    int bestZ = -1;
                    int bestHeight = height;
                    int bestCost = int.MaxValue;
                    // A same-height region needs one flat 2x2 core. Its edges can
                    // remain irregular, instead of requiring every cell to be square.
                    // Prefer the least added height; an existing core costs zero.
                    foreach (Vector2Int cell in terrace)
                    {
                        for (int patchZ = cell.y - 1; patchZ <= cell.y; patchZ++)
                        {
                            for (int patchX = cell.x - 1; patchX <= cell.x; patchX++)
                            {
                                int cost = PatchCost(heights, limits, patchX, patchZ, height, out int targetHeight);
                                if (cost >= 0 && cost < bestCost)
                                {
                                    bestCost = cost;
                                    bestX = patchX;
                                    bestZ = patchZ;
                                    bestHeight = targetHeight;
                                }
                            }
                        }
                    }

                    if (bestX < 0)
                        return false;
                    changed |= bestCost > 0;
                    for (int dz = 0; dz < 2; dz++)
                        for (int dx = 0; dx < 2; dx++)
                            heights[bestX + dx, bestZ + dz] = bestHeight;
                }
            }
        }
        return true;
    }

    private static List<Vector2Int> FindTerrace(int[,] heights, int x, int z, bool[,] visited)
    {
        var cells = new List<Vector2Int> { new Vector2Int(x, z) };
        var found = new HashSet<Vector2Int> { cells[0] };
        // The list doubles as a flood-fill queue. Include previously visited cells:
        // growing a patch may have joined a region that already has a terrace core.
        for (int i = 0; i < cells.Count; i++)
        {
            Vector2Int cell = cells[i];
            visited[cell.x, cell.y] = true;
            foreach (Vector2Int step in new[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down })
            {
                Vector2Int next = cell + step;
                if (next.x >= 0 && next.y >= 0 && next.x < heights.GetLength(0) && next.y < heights.GetLength(1)
                    && heights[next.x, next.y] == heights[x, z] && found.Add(next))
                    cells.Add(next);
            }
        }
        return cells;
    }

    private static int PatchCost(int[,] heights, WFCGrid limits, int x, int z, int height, out int targetHeight)
    {
        targetHeight = height;
        if (x < 0 || z < 0 || x + 1 >= limits.Size.x || z + 1 >= limits.Size.z)
            return -1;
        for (int dz = 0; dz < 2; dz++)
            for (int dx = 0; dx < 2; dx++)
                targetHeight = Math.Max(targetHeight, heights[x + dx, z + dz]);
        int cost = 0;
        for (int dz = 0; dz < 2; dz++)
        {
            for (int dx = 0; dx < 2; dx++)
            {
                int current = heights[x + dx, z + dz];
                for (int y = 0; y < limits.Size.y; y++)
                {
                    var p = new Vector3Int(x + dx, y, z + dz);
                    var options = limits.GetOptions(limits.GetIndex(p));
                    bool allowed = false;
                    for (int i = 0; i < options.Count; i++)
                        if (options[i] == TileAtHeight(y, targetHeight))
                            allowed = true;
                    if (!allowed)
                        return -1;
                }
                cost += targetHeight - current;
            }
        }
        return cost;
    }

    /// <summary>Reject both checkerboard orientations, even if connected elsewhere.</summary>
    private static bool HasDiagonalCoastContact(int[,] heights)
    {
        for (int z = 0; z < heights.GetLength(1) - 1; z++)
        {
            for (int x = 0; x < heights.GetLength(0) - 1; x++)
            {
                bool a = heights[x, z] > 0;
                bool b = heights[x + 1, z] > 0;
                bool c = heights[x, z + 1] > 0;
                bool d = heights[x + 1, z + 1] > 0;
                if (a == d && b == c && a != b)
                    return true;
            }
        }
        return false;
    }
}

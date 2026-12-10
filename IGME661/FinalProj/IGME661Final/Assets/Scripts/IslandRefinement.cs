using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Post-WFC shape rules. Build distinct, nested terraces from the solved coastline
/// and height preferences, then rebuild and validate the full 3D grid.
/// </summary>
public static class IslandRefinement
{
    // Broad islands reserve four exposed columns per elevation. Compact islands
    // use smaller ledges, since a 2x2 footprint cannot expose every requested level.
    private const int MinimumLedgeArea = 4;

    // All masks use [x, z]. Vector2Int.y therefore represents the Z coordinate here
    private static readonly Vector2Int[] Steps =
        { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };

    /// <summary>
    /// Leaves the solved input untouched. An impossible layout rejects the attempt.
    /// </summary>
    public static bool TryRefine(WFCGrid solved, int peakHeight, out WFCGrid result)
    {
        if (solved == null)
            throw new ArgumentNullException(nameof(solved));

        result = null;
        WFCGrid limits = IslandShape.CreateGrid(solved.Size, peakHeight);
        bool compact = IslandShape.UsesCompactLayers(solved.Size, peakHeight);

        // Heights count occupied cells: 0 is ocean, 1 is a beach with surface Y=0.
        // Keeping the raw heights lets the layer planner favor the WFC solution.
        int[,] raw = new int[solved.Size.x, solved.Size.z];
        bool[,] footprint = new bool[solved.Size.x, solved.Size.z];

        for (int z = 0; z < solved.Size.z; z++)
        {
            for (int x = 0; x < solved.Size.x; x++)
            {
                for (int y = 0; y < solved.Size.y; y++)
                    if (solved.GetTile(new Vector3Int(x, y, z)) != IslandShape.Air)
                    {
                        raw[x, z] = y + 1;
                        footprint[x, z] = true;
                    }
            }
        }

        // Keep the main island, remove stray islets, and close enclosed sea holes.
        bool[,] main = new bool[solved.Size.x, solved.Size.z];
        Queue<Vector2Int> pending = new Queue<Vector2Int>();
        Vector2Int summit = new Vector2Int(solved.Size.x / 2, solved.Size.z / 2);

        if (!footprint[summit.x, summit.y])
            return false;

        main[summit.x, summit.y] = true;
        pending.Enqueue(summit);
        Flood(footprint, main, pending, true);
        footprint = main;
        FillHoles(footprint);

        // Preserve a layout that already meets the rules. Besides avoiding needless
        // edits, this makes repeated refinement stable instead of replanning forever.
        int[,] heights = raw;
        if (!HasLayerStructure(heights, peakHeight, compact))
        {
            heights = new int[solved.Size.x, solved.Size.z];

            if (!BuildLayers(raw, footprint, limits, peakHeight, heights)
                || !HasLayerStructure(heights, peakHeight, compact))
            {
                if (compact) return false;
                // A high air weight can leave a tiny landmass even in a large
                // envelope. Fit that actual footprint with smaller ledges too.
                BuildCompactLayers(footprint, limits, peakHeight, heights);
                if (!HasLayerStructure(heights, peakHeight, true)) return false;
            }
        }
        if (HasDiagonalCoastContact(footprint))
            return false;

        // Reconstruct supported Ground* Surface Air* columns against the model's
        // initial restrictions. Never restore an option forbidden by a model pin.
        for (int cell = 0; cell < limits.CellCount; cell++)
        {
            Vector3Int p = limits.GetPosition(cell);
            int height = heights[p.x, p.z];
            limits.Pin(p, p.y >= height ? IslandShape.Air
                : p.y == height - 1 ? IslandShape.Surface : IslandShape.Ground);
        }
        if (!new WaveFunctionCollapse(IslandShape.CreateRules()).TrySolve(limits, 0))
            return false;

        result = limits;
        return true;
    }

    /// <summary>
    /// Checks visible tier area, small summit size, gentle interior steps, and layer topology.
    /// </summary>
    private static bool HasLayerStructure(int[,] heights, int peakHeight, bool compact)
    {
        int width = heights.GetLength(0), depth = heights.GetLength(1), area = 0;
        var exposed = new int[peakHeight + 1];

        for (int z = 0; z < depth; z++)
        {
            for (int x = 0; x < width; x++)
            {
                int height = heights[x, z];
                if (height < 0 || height > peakHeight) return false;

                exposed[height]++;

                if (height == 0) continue;

                area++;

                // Limit drops only between two land columns. An ocean neighbor
                // does not limit height, allowing deliberate sea-facing cliffs.
                foreach (Vector2Int step in Steps)
                {
                    int nx = x + step.x, nz = z + step.y;
                    if (nx >= 0 && nz >= 0 && nx < width && nz < depth
                        && heights[nx, nz] > 0 && Math.Abs(height - heights[nx, nz]) > 1)
                        return false;
                }
            }
        }

        int summitArea = IslandShape.UsesCompactLayers(new Vector3Int(width, peakHeight + 1, depth), peakHeight) ? 2 : 4;
        if (peakHeight > 1 && exposed[peakHeight] > Math.Max(summitArea, area / (peakHeight * 2)))
            return false;

        // Exposed cells are exactly this height; a layer mask also includes all
        // higher tiers. Validate both the visible terrace and its supporting mass.
        for (int height = 1; height <= peakHeight; height++)
        {
            // Compact islands retain the requested peak and pinned summit, but
            // may have buried lower levels rather than four visible cells at each.
            int minimum = compact ? (height == peakHeight ? summitArea : 0) : MinimumLedgeArea;
            if (exposed[height] < minimum) return false;

            bool landing = height == 1 || compact;
            var layer = new bool[width, depth];
            var connected = new bool[width, depth];
            var pending = new Queue<Vector2Int>();

            for (int z = 0; z < depth; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    layer[x, z] = heights[x, z] >= height;
                    if (layer[x, z] && pending.Count == 0)
                    {
                        connected[x, z] = true;
                        pending.Enqueue(new Vector2Int(x, z));
                    }
                    if (x + 1 < width && z + 1 < depth && heights[x, z] == height
                        && heights[x + 1, z] == height && heights[x, z + 1] == height
                        && heights[x + 1, z + 1] == height)
                        landing = true;
                }
            }

            if (!landing) return false;

            Flood(layer, connected, pending, true);

            // Filling a copy reveals depressions enclosed by this layer. Reject
            // them rather than letting a low pocket remain inside higher terrain.
            bool[,] filled = (bool[,])layer.Clone();
            FillHoles(filled);

            for (int z = 0; z < depth; z++)
            {
                for (int x = 0; x < width; x++)
                {
                    if (layer[x, z] != connected[x, z] || layer[x, z] != filled[x, z])
                        return false; // No isolated upper outcrops or enclosed pits.
                }
            }
        }
        return true;
    }

    /// <summary>
    /// Plans nested tiers from the summit downward, keeping exposed room for lower terraces.
    /// </summary>
    private static bool BuildLayers(int[,] raw, bool[,] footprint, WFCGrid limits,
        int peakHeight, int[,] heights)
    {
        if (IslandShape.UsesCompactLayers(limits.Size, peakHeight))
        {
            BuildCompactLayers(footprint, limits, peakHeight, heights);
            return true;
        }
        int area = Count(footprint);

        // Every requested elevation needs visible land. A tiny footprint cannot
        // support many meaningful terraces, even when a tall column would fit.
        if (area / MinimumLedgeArea < peakHeight)
            return false;

        ApplyLayer(heights, footprint, 1);

        if (peakHeight == 1)
            return true;

        // Recover the required summit from the original model's pinned cells;
        // these cells must remain even when the raw solution is heavily reshaped.
        bool[,] upper = new bool[limits.Size.x, limits.Size.z];

        for (int z = 0; z < limits.Size.z; z++)
        {
            for (int x = 0; x < limits.Size.x; x++)
            {
                var p = new Vector3Int(x, peakHeight - 1, z);
                var options = limits.GetOptions(limits.GetIndex(p));
                upper[x, z] = options.Count == 1 && options[0] == IslandShape.Surface;
            }
        }

        // Keep the summit small. WFC height preferences choose its extra cells;
        // reserved area prevents repair from promoting the whole island to the top.
        if (!GrowLayer(upper, footprint, raw, Math.Max(4, area / (peakHeight * 2)), peakHeight))
            return false;

        FillHoles(upper);

        if (Count(upper) > area - MinimumLedgeArea * (peakHeight - 1))
            return false;

        ApplyLayer(heights, upper, peakHeight);

        for (int height = peakHeight - 1; height >= 2; height--)
        {
            bool[,] layer = (bool[,])upper.Clone();

            // A one-cell apron on existing land prevents multi-level INTERNAL
            // drops. At the shoreline the apron stops, allowing exposed cliffs.
            for (int z = 0; z < limits.Size.z; z++)
            {
                for (int x = 0; x < limits.Size.x; x++)
                {
                    if (upper[x, z])
                        foreach (Vector2Int step in Steps)
                        {
                            int nx = x + step.x, nz = z + step.y;
                            if (Inside(layer, nx, nz) && footprint[nx, nz])
                                layer[nx, nz] = true;
                        }
                }
            }

            // Reserve a flat landing outside the upper tier. It will remain
            // exposed at this height; lower layers cannot overwrite it later.
            if (!AddLanding(layer, upper, footprint, raw, height))
                return false;

            // Broaden successively lower tiers, but reserve enough unused area
            // for all elevations still to come, including the beach.
            int target = Math.Max(Count(layer), area * (peakHeight - height + 1) / peakHeight);
            int cap = area - MinimumLedgeArea * (height - 1);

            if (Count(layer) > cap || !GrowLayer(layer, footprint, raw, Math.Min(target, cap), height))
                return false;

            FillHoles(layer);

            if (Count(layer) > cap) return false;

            ApplyLayer(heights, layer, height);
            upper = layer;
        }
        return true;
    }

    /// <summary>
    /// Builds small ledges by stepping down one level per land-cell distance from
    /// the pinned summit. Shared-edge neighbors differ by at most one level, even
    /// on a 2x2 island. Narrow islands need not fit a 2x2 landing at every elevation.
    /// </summary>
    private static void BuildCompactLayers(bool[,] footprint, WFCGrid limits, int peakHeight, int[,] heights)
    {
        var visited = new bool[limits.Size.x, limits.Size.z];
        var pending = new Queue<Vector2Int>();
        for (int z = 0; z < limits.Size.z; z++)
            for (int x = 0; x < limits.Size.x; x++)
            {
                var p = new Vector3Int(x, peakHeight - 1, z);
                var options = limits.GetOptions(limits.GetIndex(p));
                if (options.Count != 1 || options[0] != IslandShape.Surface) continue;
                heights[x, z] = peakHeight;
                visited[x, z] = true;
                pending.Enqueue(new Vector2Int(x, z));
            }

        // A breadth-first flood reaches each column by its shortest route to the
        // summit, keeping each upper layer connected and avoiding isolated spikes.
        while (pending.Count > 0)
        {
            Vector2Int p = pending.Dequeue();
            foreach (Vector2Int step in Steps)
            {
                Vector2Int n = p + step;
                if (!Inside(footprint, n.x, n.y) || !footprint[n.x, n.y] || visited[n.x, n.y]) continue;
                visited[n.x, n.y] = true;
                heights[n.x, n.y] = Math.Max(1, heights[p.x, p.y] - 1);
                pending.Enqueue(n);
            }
        }
    }

    /// <summary>
    /// Adds a connected 2x2 patch outside the upper tier so this terrace has a flat exposed area.
    /// </summary>
    private static bool AddLanding(bool[,] layer, bool[,] upper, bool[,] footprint, int[,] raw, int height)
    {
        int bestX = -1, bestZ = -1, bestScore = int.MinValue;
        for (int z = 0; z < layer.GetLength(1) - 1; z++)
        {
            for (int x = 0; x < layer.GetLength(0) - 1; x++)
            {
                bool legal = true, touches = false;
                int score = 0;

                for (int dz = 0; dz < 2; dz++)
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int nx = x + dx, nz = z + dz;
                        legal &= footprint[nx, nz] && !upper[nx, nz];
                        touches |= layer[nx, nz] || Neighbors(layer, nx, nz) > 0;

                        // Reuse existing layer cells where possible, then favor
                        // positions where WFC already preferred taller terrain.
                        score += (layer[nx, nz] ? 8 : 0) + Math.Min(raw[nx, nz], height);
                    }
                if (legal && touches && score > bestScore)
                {
                    bestX = x; bestZ = z; bestScore = score;
                }
            }
        }
        if (bestX < 0) return false;

        for (int dz = 0; dz < 2; dz++)
        {
            for (int dx = 0; dx < 2; dx++)
                layer[bestX + dx, bestZ + dz] = true;
        }
        return true;
    }

    /// <summary>
    /// Grows through face-connected land until the target area is reached, or no extension fits.
    /// </summary>
    private static bool GrowLayer(bool[,] layer, bool[,] footprint, int[,] raw, int target, int height)
    {
        int count = Count(layer);
        while (count < target)
        {
            int bestX = -1, bestZ = -1, bestScore = int.MinValue;

            for (int z = 0; z < layer.GetLength(1); z++)
            {
                for (int x = 0; x < layer.GetLength(0); x++)
                {
                    if (layer[x, z] || !footprint[x, z])
                        continue;
                    int neighbors = Neighbors(layer, x, z);

                    // Prefer compact, connected growth, then the original wave's
                    // taller columns. Ties use stable scan order for reproducibility.
                    int score = neighbors * 8 + Math.Min(raw[x, z], height);
                    if (neighbors > 0 && score > bestScore)
                    {
                        bestX = x; bestZ = z; bestScore = score;
                    }
                }
            }

            if (bestX < 0) return false;

            layer[bestX, bestZ] = true;
            count++;
        }
        return true;
    }

    /// <summary>
    /// Raises masked columns to at least this height, preserving higher tiers already planned.
    /// </summary>
    private static void ApplyLayer(int[,] heights, bool[,] layer, int height)
    {
        for (int z = 0; z < layer.GetLength(1); z++)
        {
            for (int x = 0; x < layer.GetLength(0); x++)
            {
                if (layer[x, z])
                    heights[x, z] = Math.Max(heights[x, z], height);
            }
        }
    }

    /// <summary>
    /// Counts the columns included in a footprint or terrace mask.
    /// </summary>
    private static int Count(bool[,] mask)
    {
        int count = 0;
        foreach (bool value in mask)
            if (value) count++;

        return count;
    }

    /// <summary>
    /// Checks horizontal array bounds before inspecting a mask neighbor.
    /// </summary>
    private static bool Inside(bool[,] mask, int x, int z) =>
        x >= 0 && z >= 0 && x < mask.GetLength(0) && z < mask.GetLength(1);

    /// <summary>
    /// Counts included neighbors sharing an edge; corner contacts do not count.
    /// </summary>
    private static int Neighbors(bool[,] mask, int x, int z)
    {
        int count = 0;
        foreach (Vector2Int step in Steps)
            if (Inside(mask, x + step.x, z + step.y) && mask[x + step.x, z + step.y])
                count++;

        return count;
    }

    /// <summary>Fills excluded cells enclosed by the mask, while preserving water connected to the border.</summary>
    private static void FillHoles(bool[,] mask)
    {
        bool[,] outside = new bool[mask.GetLength(0), mask.GetLength(1)];
        Queue<Vector2Int> pending = new Queue<Vector2Int>();
        for (int z = 0; z < mask.GetLength(1); z++)
        {
            for (int x = 0; x < mask.GetLength(0); x++)
            {
                if ((x == 0 || z == 0 || x == mask.GetLength(0) - 1 || z == mask.GetLength(1) - 1)
                    && !mask[x, z])
                {
                    outside[x, z] = true;
                    pending.Enqueue(new Vector2Int(x, z));
                }
            }
        }

        // Flood through excluded border cells to mark the exterior. Everything
        // unreachable is either already land or an enclosed hole to turn into land.
        Flood(mask, outside, pending, false);

        for (int z = 0; z < mask.GetLength(1); z++)
        {
            for (int x = 0; x < mask.GetLength(0); x++)
                if (!outside[x, z]) mask[x, z] = true;
        }
    }

    /// <summary>
    /// Expands the caller's seed queue through face neighbors whose mask value matches.
    /// </summary>
    private static void Flood(bool[,] mask, bool[,] visited, Queue<Vector2Int> pending, bool value)
    {
        while (pending.Count > 0)
        {
            Vector2Int p = pending.Dequeue();
            foreach (Vector2Int step in Steps)
            {
                Vector2Int n = p + step;
                if (Inside(mask, n.x, n.y) && !visited[n.x, n.y] && mask[n.x, n.y] == value)
                {
                    visited[n.x, n.y] = true;
                    pending.Enqueue(n);
                }
            }
        }
    }

    /// <summary>
    /// Detects either 2x2 checkerboard pattern where land touches only across a corner.
    /// </summary>
    private static bool HasDiagonalCoastContact(bool[,] land)
    {
        for (int z = 0; z < land.GetLength(1) - 1; z++)
        {
            for (int x = 0; x < land.GetLength(0) - 1; x++)
            {
                if (land[x, z] == land[x + 1, z + 1] && land[x + 1, z] == land[x, z + 1]
                    && land[x, z] != land[x + 1, z])
                    return true;
            }
        }
        return false;
    }
}

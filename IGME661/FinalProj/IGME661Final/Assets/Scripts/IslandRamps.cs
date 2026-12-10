using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Select exposed surface blocks to render as stairs. The ramp occupies the UPPER
/// cell of a one-level step, with a flat landing at each end. Terrain stays unchanged.
/// </summary>
public static class IslandRamps
{
    // Stable preference order makes the ramp plan repeatable for a given terrain grid.
    private static readonly GridDirection[] Directions =
        { GridDirection.Forward, GridDirection.Right, GridDirection.Back, GridDirection.Left };

    /// <summary>
    /// Map ramp cell -> uphill direction. No ramp may become another's landing.
    /// </summary>
    public static Dictionary<Vector3Int, GridDirection> Plan(WFCGrid grid, int rampsPerLevel)
    {
        if (grid == null) throw new ArgumentNullException(nameof(grid));
        if (rampsPerLevel < 0) throw new ArgumentOutOfRangeException(nameof(rampsPerLevel));
        var ramps = new Dictionary<Vector3Int, GridDirection>();
        var landings = new HashSet<Vector3Int>();
        for (int y = 1; y < grid.Size.y; y++)
        {
            int placed = 0;
            for (int z = 0; z < grid.Size.z && placed < rampsPerLevel; z++)
            {
                for (int x = 0; x < grid.Size.x && placed < rampsPerLevel; x++)
                {
                    var p = new Vector3Int(x, y, z);
                    if (landings.Contains(p)) continue;
                    foreach (GridDirection direction in Directions)
                    {
                        if (!CanPlace(grid, p, direction)) continue;
                        Vector3Int step = GridDirections.Offset(direction);

                        // p is the upper-level block replaced by the stair. Its
                        // low landing is behind and one cell down; its high landing
                        // is ahead at the same level. Reserve both as flat tiles.
                        Vector3Int lower = p - step + Vector3Int.down;
                        Vector3Int upper = p + step;

                        if (ramps.ContainsKey(lower) || ramps.ContainsKey(upper)) continue;

                        ramps.Add(p, direction);
                        landings.Add(lower);
                        landings.Add(upper);
                        placed++;
                        break;
                    }
                }
            }
        }
        return ramps;
    }

    /// <summary>
    /// The stair rises from floor Y to Y+1, meeting the lower surface behind it
    /// and an equal-height upper surface ahead. Check the whole column for overhead
    /// tiles, rather than assuming every caller supplies a valid island wave.
    /// </summary>
    public static bool CanPlace(WFCGrid grid, Vector3Int p, GridDirection uphill)
    {
        if (uphill == GridDirection.Up || uphill == GridDirection.Down)
            return false;

        if (!grid.Contains(p) || p.y < 1 || grid.GetTile(p) != IslandShape.Surface)
            return false;

        for (int y = p.y + 1; y < grid.Size.y; y++)
            if (grid.GetTile(new Vector3Int(p.x, y, p.z)) != IslandShape.Air)
                return false;

        Vector3Int step = GridDirections.Offset(uphill);
        Vector3Int lower = p - step + Vector3Int.down;
        Vector3Int upper = p + step;

        if (!grid.Contains(lower) || !grid.Contains(upper)
            || grid.GetTile(lower) != IslandShape.Surface || grid.GetTile(upper) != IslandShape.Surface)
            return false;

        // Flat landings need clear space above them too, including the opening
        // beside the ramp's low end. This also rules out stairs leading into cliffs.
        for (int y = lower.y + 1; y < grid.Size.y; y++)
            if (grid.GetTile(new Vector3Int(lower.x, y, lower.z)) != IslandShape.Air)
                return false;

        for (int y = upper.y + 1; y < grid.Size.y; y++)
            if (grid.GetTile(new Vector3Int(upper.x, y, upper.z)) != IslandShape.Air)
                return false;

        return true;
    }
}

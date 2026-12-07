using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Island-specific rules and initial constraints, separate from the general solver.</summary>
public static class IslandShape
{
    // IDs are shared by the rules and the preview renderer. Air also represents
    // empty ocean columns; water is presentation, not another terrain state yet.
    public const int Air = 0;
    public const int Ground = 1;
    public const int Surface = 2;

    public static WFCRules CreateRules(double airWeight = 1.4)
    {
        var rules = new WFCRules(airWeight, 1, 1);

        // Read these pairs bottom -> top. Every land column is Ground* Surface Air*.
        rules.Allow(Ground, GridDirection.Up, Ground);
        rules.Allow(Ground, GridDirection.Up, Surface);
        rules.Allow(Surface, GridDirection.Up, Air);
        rules.Allow(Air, GridDirection.Up, Air);

        // A ground interior cannot touch air sideways. Together with the vertical
        // rules this limits adjacent column heights to one tile, creating terraces.
        foreach (GridDirection direction in new[] { GridDirection.Right, GridDirection.Forward })
        {
            for (int a = 0; a < 3; a++)
                for (int b = 0; b < 3; b++)
                    if (!((a == Ground && b == Air) || (a == Air && b == Ground)))
                        rules.Allow(a, direction, b);
        }
        return rules;
    }

    public static void Validate(Vector3Int size, int peakHeight)
    {
        if (size.x < 5 || size.z < 5 || size.y < 2)
            throw new ArgumentOutOfRangeException(nameof(size), "Use at least 5 x 2 x 5 cells (X, Y, Z).");

        // Leave one air layer above the peak and enough horizontal room to reach
        // the water border through one-tile steps. This also supports even sizes.
        int maxPeak = Math.Min(size.y - 1, (Math.Min(size.x, size.z) - 1) / 2);
        if (peakHeight < 1 || peakHeight > maxPeak)
            throw new ArgumentOutOfRangeException(nameof(peakHeight), $"Peak height must be 1..{maxPeak} for this grid.");
    }

    public static WFCGrid CreateGrid(Vector3Int size, int peakHeight)
    {
        Validate(size, peakHeight);
        var grid = new WFCGrid(size, 3);
        double centerX = (size.x - 1) * 0.5;
        double centerZ = (size.z - 1) * 0.5;

        for (int cell = 0; cell < grid.CellCount; cell++)
        {
            Vector3Int p = grid.GetPosition(cell);
            double x = (p.x - centerX) / ((size.x - 2) * 0.5);
            double z = (p.z - centerZ) / ((size.z - 2) * 0.5);
            bool border = p.x == 0 || p.z == 0 || p.x == size.x - 1 || p.z == size.z - 1;

            // This ellipse is only an outer bound, not a precomputed height map.
            // WFC still decides which interior columns exist and how high they rise.
            if (border || x * x + z * z > 1 || p.y >= peakHeight)
                grid.Pin(p, Air);
        }

        // A central peak guarantees non-empty output and a supported island core.
        // The bottom is open to solid ground outside the finite grid (no bedrock tile).
        grid.Pin(new Vector3Int(size.x / 2, peakHeight - 1, size.z / 2), Surface);
        return grid;
    }

    /// <summary>
    /// Local adjacency alone does not imply global connectivity. Reject disconnected
    /// footprints rather than silently editing the solved output or complicating WFC.
    /// Call only on a fully solved island grid.
    /// </summary>
    public static bool IsConnected(WFCGrid grid)
    {
        var visited = new HashSet<Vector3Int>();
        var pending = new Queue<Vector3Int>();
        int landCount = 0;
        for (int z = 0; z < grid.Size.z; z++)
        {
            for (int x = 0; x < grid.Size.x; x++)
            {
                var p = new Vector3Int(x, 0, z);
                if (grid.GetTile(p) == Air)
                    continue;
                landCount++;
                if (landCount == 1)
                {
                    pending.Enqueue(p);
                    visited.Add(p);
                }
            }
        }

        while (pending.Count > 0)
        {
            Vector3Int p = pending.Dequeue();
            foreach (GridDirection d in new[] { GridDirection.Right, GridDirection.Left, GridDirection.Forward, GridDirection.Back })
            {
                Vector3Int neighbor = p + GridDirections.Offset(d);
                if (grid.Contains(neighbor) && grid.GetTile(neighbor) != Air && visited.Add(neighbor))
                    pending.Enqueue(neighbor);
            }
        }
        return landCount > 0 && visited.Count == landCount;
    }

    /// <summary>Each retry builds fresh domains; failed partial waves are never reused.</summary>
    public static bool TryGenerate(Vector3Int size, int peakHeight, double airWeight,
        int seed, int maxAttempts, out WFCGrid result, out int solvedSeed)
    {
        Validate(size, peakHeight);
        if (maxAttempts <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxAttempts));

        var solver = new WaveFunctionCollapse(CreateRules(airWeight));
        result = null;
        solvedSeed = seed;
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            int attemptSeed = unchecked(seed + attempt);
            WFCGrid candidate = CreateGrid(size, peakHeight);
            if (solver.TrySolve(candidate, attemptSeed) && IsConnected(candidate))
            {
                result = candidate;
                solvedSeed = attemptSeed;
                return true;
            }
        }
        return false;
    }
}

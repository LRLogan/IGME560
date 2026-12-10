using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Island-specific rules and initial constraints, separate from the general solver
/// </summary>
public static class IslandShape
{
    // IDs are shared by the rules and the preview renderer. Air also represents
    // empty ocean columns; water is presentation, not another terrain state yet.
    public const int Air = 0;
    public const int Ground = 1;
    public const int Surface = 2;

    /// <summary>
    /// Defines supported solid columns while leaving horizontal shape choices to refinement.
    /// </summary>
    public static WFCRules CreateRules(double airWeight = 1.4)
    {
        var rules = new WFCRules(airWeight, 1, 1);

        // Read these pairs bottom -> top. Every land column is Ground* Surface Air*.
        rules.Allow(Ground, GridDirection.Up, Ground);
        rules.Allow(Ground, GridDirection.Up, Surface);
        rules.Allow(Surface, GridDirection.Up, Air);
        rules.Allow(Air, GridDirection.Up, Air);

        // Ground may face air horizontally: its exposed sides are cliffs. Broader
        // platforms are enforced after WFC instead of forcing stairs at every edge.
        foreach (GridDirection direction in new[] { GridDirection.Right, GridDirection.Forward })
        {
            for (int a = 0; a < 3; a++)
            {
                for (int b = 0; b < 3; b++)
                    rules.Allow(a, direction, b);
            }
        }
        return rules;
    }

    /// <summary>
    /// Rejects grids without enough height or footprint area for the requested terraces
    /// </summary>
    public static void Validate(Vector3Int size, int peakHeight)
    {
        if (size.x < 5 || size.z < 5 || size.y < 2)
            throw new ArgumentOutOfRangeException(nameof(size), "Use at least 5 x 2 x 5 cells (X, Y, Z).");

        // Each requested elevation needs four visible cells, including the beach.
        // A tall tower may fit vertically but cannot supply distinct island layers.
        int footprintArea = 0;
        for (int z = 1; z < size.z - 1; z++)
        {
            for (int x = 1; x < size.x - 1; x++)
                if (InsideFootprint(size, x, z)) footprintArea++;
        }
        int maxPeak = Math.Min(size.y - 1, footprintArea / 4);

        if (peakHeight < 1 || peakHeight > maxPeak)
            throw new ArgumentOutOfRangeException(nameof(peakHeight), $"Peak height must be 1..{maxPeak} for this grid.");
    }

    /// <summary>
    /// Starts a fresh wave with ocean borders, a height ceiling, and a pinned 2x2 summit
    /// </summary>
    public static WFCGrid CreateGrid(Vector3Int size, int peakHeight)
    {
        Validate(size, peakHeight);
        var grid = new WFCGrid(size, 3);

        for (int cell = 0; cell < grid.CellCount; cell++)
        {
            Vector3Int p = grid.GetPosition(cell);
            // This ellipse is only an outer bound, not a precomputed height map.
            // WFC still decides which interior columns exist and how high they rise.
            if (!InsideFootprint(size, p.x, p.z) || p.y >= peakHeight)
                grid.Pin(p, Air);
        }

        // Seed a small summit rather than a single peak. WFC fills around this
        // composition; refinement reserves exposed lower terraces around it.
        for (int z = size.z / 2 - 1; z <= size.z / 2; z++)
            for (int x = size.x / 2 - 1; x <= size.x / 2; x++)
                grid.Pin(new Vector3Int(x, peakHeight - 1, z), Surface);

        return grid;
    }

    /// <summary>
    /// Tests the elliptical land envelope, leaving at least one water cell at the grid border
    /// </summary>
    private static bool InsideFootprint(Vector3Int size, int x, int z)
    {
        if (x <= 0 || z <= 0 || x >= size.x - 1 || z >= size.z - 1)
            return false;

        double dx = (x - (size.x - 1) * 0.5) / ((size.x - 2) * 0.5);
        double dz = (z - (size.z - 1) * 0.5) / ((size.z - 2) * 0.5);

        return dx * dx + dz * dz <= 1;
    }

    /// <summary>
    /// Checks that every land column can reach the first by shared horizontal faces.
    /// Used as a final connectivity check after refinement; requires a fully solved grid.
    /// </summary>
    public static bool IsConnected(WFCGrid grid)
    {
        HashSet<Vector3Int> visited = new HashSet<Vector3Int>();
        Queue<Vector3Int> pending = new Queue<Vector3Int>();
        int landCount = 0;

        for (int z = 0; z < grid.Size.z; z++)
        {
            for (int x = 0; x < grid.Size.x; x++)
            {
                Vector3Int p = new Vector3Int(x, 0, z);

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

        // Vertical rules make columns solid, so a flood at Y=0 is enough to test
        // the whole footprint. Diagonal contacts do not join separate landmasses.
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

    /// <summary>
    /// Runs WFC, terrace refinement, and connectivity checks with successive seeds.
    /// Each retry builds fresh domains; failed partial waves are never reused.
    /// Returns the successful grid and seed, or false after exhausting the attempt budget.
    /// </summary>
    public static bool TryGenerate(Vector3Int size, int peakHeight, double airWeight,
        int seed, int maxAttempts, out WFCGrid result, out int solvedSeed)
    {
        Validate(size, peakHeight);
        if (maxAttempts <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxAttempts));

        WaveFunctionCollapse solver = new WaveFunctionCollapse(CreateRules(airWeight));
        result = null;
        solvedSeed = seed;

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            int attemptSeed = unchecked(seed + attempt);
            WFCGrid candidate = CreateGrid(size, peakHeight);

            if (solver.TrySolve(candidate, attemptSeed)
                && IslandRefinement.TryRefine(candidate, peakHeight, out WFCGrid refined)
                && IsConnected(refined))
            {
                result = refined;
                solvedSeed = attemptSeed;
                return true;
            }
        }
        return false;
    }
}

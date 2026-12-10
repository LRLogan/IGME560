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

    // User-facing dimensions are Width x Layers x Depth. The grid additionally
    // has one empty Y layer for headroom; it no longer spends X/Z cells on a border.
    public const int MinimumExtent = 2;
    public const int MaximumExtent = 10;
    public const int MaximumLayers = 4;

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
    /// Enforces the supported island dimensions separately from the grid's empty ceiling.
    /// </summary>
    public static void Validate(Vector3Int size, int peakHeight)
    {
        if (size.x < MinimumExtent || size.x > MaximumExtent
            || size.z < MinimumExtent || size.z > MaximumExtent
            || peakHeight < 1 || peakHeight > MaximumLayers)
            throw new ArgumentException($"Width and depth must be {MinimumExtent}–{MaximumExtent} tiles. Layers must be 1–{MaximumLayers}.");
        if (size.y <= peakHeight || size.y > MaximumLayers + 1)
            throw new ArgumentException("Grid Y must leave an empty cell above the requested terrain layers (maximum 5 cells).");
    }

    /// <summary>
    /// Starts a fresh wave with an elliptical envelope, empty ceiling, and supported summit.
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

        // Small islands use a two-cell ledge instead of consuming their entire
        // footprint with a 2x2 summit. It also leaves a valid flat pair for a path.
        int summitWidth = 2, summitDepth = 2;
        if (UsesCompactLayers(size, peakHeight))
        {
            summitWidth = size.x >= size.z ? 2 : 1;
            summitDepth = size.x >= size.z ? 1 : 2;
        }
        for (int z = size.z / 2 - summitDepth + 1; z <= size.z / 2; z++)
            for (int x = size.x / 2 - summitWidth + 1; x <= size.x / 2; x++)
                grid.Pin(new Vector3Int(x, peakHeight - 1, z), Surface);

        return grid;
    }

    /// <summary>
    /// Tests the land envelope inside the requested width/depth; ocean can lie outside the grid.
    /// </summary>
    private static bool InsideFootprint(Vector3Int size, int x, int z)
    {
        double dx = (x - (size.x - 1) * 0.5) / (size.x * 0.5);
        double dz = (z - (size.z - 1) * 0.5) / (size.z * 0.5);

        return dx * dx + dz * dz <= 1;
    }

    /// <summary>
    /// Uses smaller ledges when broad four-cell terraces and their aprons would
    /// consume the footprint. The same choice must govern summit pins and refinement.
    /// </summary>
    internal static bool UsesCompactLayers(Vector3Int size, int peakHeight)
    {
        int area = 0;
        for (int z = 0; z < size.z; z++)
            for (int x = 0; x < size.x; x++)
                if (InsideFootprint(size, x, z)) area++;
        return size.x < 5 || size.z < 5 || area < 4 * peakHeight * peakHeight;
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

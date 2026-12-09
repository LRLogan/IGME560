using System;
using System.Collections.Generic;

/// <summary>
/// Simple tiled WFC: weighted Shannon entropy, observation, and adjacency propagation.
/// Based on the algorithm described by Maxim Gumin (see Docs/WFC.md).
/// Knows nothing about islands, prefabs, or scene objects.
/// </summary>
public sealed class WaveFunctionCollapse
{
    private readonly WFCRules rules;

    /// <summary>Uses the supplied model for every solve; all mutable wave state lives in the grid.</summary>
    public WaveFunctionCollapse(WFCRules rules)
    {
        this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
    }

    /// <summary>
    /// Mutates the supplied grid. False means a contradiction (an empty domain).
    /// This small implementation restarts outside the solver instead of backtracking.
    /// </summary>
    public bool TrySolve(WFCGrid grid, int seed)
    {
        if (grid == null)
            throw new ArgumentNullException(nameof(grid));
        if (grid.TileCount != rules.TileCount)
            throw new ArgumentException("Grid and rule tile counts must match.", nameof(grid));

        var random = new Random(seed);
        var pending = new Queue<int>();
        // A changed cell needs at most one pending visit, even if several neighbors change it.
        var queued = new bool[grid.CellCount];

        // Every initial domain must propagate, including pinned cells and cells
        // in a one-tile model. Otherwise invalid fully collapsed inputs could pass.
        for (int cell = 0; cell < grid.CellCount; cell++)
        {
            if (grid.Options(cell).Count == 0)
                return false;
            pending.Enqueue(cell);
            queued[cell] = true;
        }

        while (Propagate(grid, pending, queued))
        {
            int cell = FindLowestEntropy(grid, random);
            if (cell < 0)
                return true; // All domains are singleton and all arcs have been checked.

            List<int> options = grid.Options(cell);
            // Observation commits one uncertain cell. Propagation then removes
            // incompatible options from its neighbors before another observation.
            int chosen = ChooseTile(options, random);
            options.Clear();
            options.Add(chosen);
            pending.Enqueue(cell);
            queued[cell] = true;
        }
        return false;
    }

    /// <summary>Finds the least uncertain unresolved cell, or -1 when all cells are collapsed.</summary>
    private int FindLowestEntropy(WFCGrid grid, Random random)
    {
        int bestCell = -1;
        double bestEntropy = double.PositiveInfinity;
        for (int cell = 0; cell < grid.CellCount; cell++)
        {
            List<int> options = grid.Options(cell);
            if (options.Count <= 1)
                continue;

            double sum = 0;
            double weightedLogs = 0;
            foreach (int tile in options)
            {
                double weight = rules.Weight(tile);
                sum += weight;
                weightedLogs += weight * Math.Log(weight);
            }

            // Shannon entropy H = log(sum(w)) - sum(w * log(w)) / sum(w).
            // Tiny seeded noise breaks equal-entropy ties without a directional bias.
            double entropy = Math.Log(sum) - weightedLogs / sum + random.NextDouble() * 1e-6;
            if (entropy < bestEntropy)
            {
                bestEntropy = entropy;
                bestCell = cell;
            }
        }
        return bestCell;
    }

    /// <summary>Samples the remaining options in proportion to their configured weights.</summary>
    private int ChooseTile(List<int> options, Random random)
    {
        double total = 0;
        foreach (int tile in options)
            total += rules.Weight(tile);

        double sample = random.NextDouble() * total;
        foreach (int tile in options)
        {
            sample -= rules.Weight(tile);
            if (sample < 0)
                return tile;
        }
        return options[options.Count - 1]; // Rounding fallback.
    }

    /// <summary>Prunes unsupported neighbor options until stable; false means a contradiction.</summary>
    private bool Propagate(WFCGrid grid, Queue<int> pending, bool[] queued)
    {
        while (pending.Count > 0)
        {
            int source = pending.Dequeue();
            queued[source] = false;
            var position = grid.GetPosition(source);
            for (int d = 0; d < 6; d++)
            {
                var direction = (GridDirection)d;
                var neighborPosition = position + GridDirections.Offset(direction);
                if (!grid.Contains(neighborPosition))
                    continue; // Boundaries are supplied by the model, not inferred here.

                int neighbor = grid.GetIndex(neighborPosition);
                List<int> candidates = grid.Options(neighbor);
                bool changed = false;
                // A neighbor option survives if ANY remaining source tile supports
                // it. Iterate backward so removing an option cannot skip the next.
                for (int i = candidates.Count - 1; i >= 0; i--)
                {
                    bool supported = false;
                    foreach (int tile in grid.Options(source))
                    {
                        if (rules.Allows(tile, direction, candidates[i]))
                        {
                            supported = true;
                            break;
                        }
                    }
                    if (!supported)
                    {
                        candidates.RemoveAt(i);
                        changed = true;
                    }
                }

                if (candidates.Count == 0)
                    return false;
                // A smaller neighbor domain may invalidate cells beyond this pair,
                // so continue outward until no domain changes remain.
                if (changed && !queued[neighbor])
                {
                    pending.Enqueue(neighbor);
                    queued[neighbor] = true;
                }
            }
        }
        return true;
    }
}

using System;
using UnityEngine;

public enum GridDirection { Right, Left, Up, Down, Forward, Back }

public static class GridDirections
{
    // Opposite directions are consecutive pairs, so toggling bit zero swaps them.
    public static GridDirection Opposite(GridDirection direction) => (GridDirection)((int)direction ^ 1);

    public static Vector3Int Offset(GridDirection direction)
    {
        switch (direction)
        {
            case GridDirection.Right: return new Vector3Int(1, 0, 0);
            case GridDirection.Left: return new Vector3Int(-1, 0, 0);
            case GridDirection.Up: return new Vector3Int(0, 1, 0);
            case GridDirection.Down: return new Vector3Int(0, -1, 0);
            case GridDirection.Forward: return new Vector3Int(0, 0, 1);
            case GridDirection.Back: return new Vector3Int(0, 0, -1);
            default: throw new ArgumentOutOfRangeException(nameof(direction));
        }
    }
}

/// <summary>Explicit six-direction adjacency table and positive selection weights.</summary>
public sealed class WFCRules
{
    private readonly double[] weights;
    private readonly bool[,,] allowed;
    public int TileCount => weights.Length;

    public WFCRules(params double[] weights)
    {
        if (weights == null || weights.Length == 0)
            throw new ArgumentException("Provide at least one tile weight.", nameof(weights));

        this.weights = (double[])weights.Clone();
        double total = 0;
        foreach (double weight in weights)
        {
            if (weight <= 0 || double.IsNaN(weight) || double.IsInfinity(weight))
                throw new ArgumentOutOfRangeException(nameof(weights), "Weights must be finite and positive.");
            total += weight;
        }
        if (double.IsInfinity(total))
            throw new ArgumentOutOfRangeException(nameof(weights), "The total weight must be finite.");

        // Normalizing preserves probabilities and keeps the entropy calculation stable.
        for (int i = 0; i < this.weights.Length; i++)
        {
            this.weights[i] /= total;
            if (this.weights[i] == 0)
                throw new ArgumentOutOfRangeException(nameof(weights), "Weight range is too large.");
        }
        allowed = new bool[TileCount, 6, TileCount];
    }

    public double Weight(int tile) => weights[tile];
    public bool Allows(int tile, GridDirection direction, int neighbor) => allowed[tile, (int)direction, neighbor];

    /// <summary>All pairs start forbidden. A relation always includes its reverse arc.</summary>
    public void Allow(int tile, GridDirection direction, int neighbor)
    {
        allowed[tile, (int)direction, neighbor] = true;
        allowed[neighbor, (int)GridDirections.Opposite(direction), tile] = true;
    }
}

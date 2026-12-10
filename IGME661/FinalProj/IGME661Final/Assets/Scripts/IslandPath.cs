using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A second WFC pass for one path over the finished island. Surface heights and
/// planned ramps define walkable connections; the terrain grid is never modified.
/// </summary>
public static class IslandPath
{
    // Each bit is an exit toward Right, Left, Forward, or Back. Tile zero is empty;
    // the other states have one exit (endpoints) or two exits (straight/corner).
    private static readonly int[] Masks = { 0, 1, 2, 4, 8, 3, 5, 9, 6, 10, 12 };
    private static readonly GridDirection[] Directions =
        { GridDirection.Right, GridDirection.Left, GridDirection.Forward, GridDirection.Back };

    /// <summary>
    /// Returns a single open chain of surface cells, with no branches or loops.
    /// Uses the existing solver; a shortest-route fallback bounds the number of retries.
    /// </summary>
    public static HashSet<Vector3Int> Plan(WFCGrid terrain,
        IReadOnlyDictionary<Vector3Int, GridDirection> ramps, int seed, int maxAttempts = 30)
    {
        if (terrain == null) throw new ArgumentNullException(nameof(terrain));
        if (ramps == null) throw new ArgumentNullException(nameof(ramps));
        if (maxAttempts < 1) throw new ArgumentOutOfRangeException(nameof(maxAttempts));

        Dictionary<Vector3Int, List<Vector3Int>> graph = BuildGraph(terrain, ramps);
        List<Vector3Int> backbone = FindBackbone(graph, ramps);
        if (backbone.Count < 2) return new HashSet<Vector3Int>();

        // One surface per X/Z column lets ordinary face-adjacency WFC describe
        // this route while the graph retains its actual 3D heights and stair links.
        Dictionary<Vector3Int, Vector3Int> columns = new Dictionary<Vector3Int, Vector3Int>();
        foreach (Vector3Int p in graph.Keys) columns.Add(Column(p), p);
        WaveFunctionCollapse solver = new WaveFunctionCollapse(CreateRules());
        Vector3Int start = backbone[0], end = backbone[backbone.Count - 1];
        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            WFCGrid wave = CreateWave(terrain.Size, graph, columns, ramps, start, end);
            if (!solver.TrySolve(wave, unchecked(seed + attempt))) continue;
            HashSet<Vector3Int> path = new HashSet<Vector3Int>();
            foreach (var column in columns)
                if (wave.GetTile(column.Key) != 0) path.Add(column.Value);
            if (IsConnected(path, graph, start)) return path;
        }

        // WFC's local degree rules can also produce a disconnected closed loop.
        // If retries do not remove it, pin the already checked backbone and let
        // the same WFC rules validate its exact exits. No terrain repair is needed.
        HashSet<Vector3Int> fallback = new HashSet<Vector3Int>(backbone);
        WFCGrid pinned = CreateWave(terrain.Size, graph, columns, ramps, start, end);
        for (int cell = 0; cell < pinned.CellCount; cell++)
        {
            Vector3Int column = pinned.GetPosition(cell);
            int mask = 0;
            if (columns.TryGetValue(column, out Vector3Int p) && fallback.Contains(p))
                foreach (Vector3Int neighbor in graph[p])
                    if (fallback.Contains(neighbor)) mask |= Exit(p, neighbor);
            pinned.Restrict(column, tile => Masks[tile] == mask);
        }
        return solver.TrySolve(pinned, seed) ? fallback : new HashSet<Vector3Int>();
    }

    /// <summary>Matches exits and forbids adjacent path tiles that do not connect to one another.</summary>
    private static WFCRules CreateRules()
    {
        double[] weights = new double[Masks.Length];
        for (int i = 0; i < weights.Length; i++) weights[i] = i == 0 ? 4 : 1;
        WFCRules rules = new WFCRules(weights);
        for (int a = 0; a < Masks.Length; a++)
            for (int b = 0; b < Masks.Length; b++)
                for (int d = 0; d < 4; d += 2)
                {
                    // Opposite exits occupy paired bits: Right/Left and Forward/Back.
                    bool exit = (Masks[a] & (1 << d)) != 0;
                    bool opposite = (Masks[b] & (1 << (d ^ 1))) != 0;
                    if (exit == opposite && (exit || a == 0 || b == 0))
                        rules.Allow(a, Directions[d], b);
                }
        return rules;
    }

    /// <summary>Restricts each column to legal exits, two selected endpoints, and straight-through ramps.</summary>
    private static WFCGrid CreateWave(Vector3Int size, Dictionary<Vector3Int, List<Vector3Int>> graph,
        Dictionary<Vector3Int, Vector3Int> columns, IReadOnlyDictionary<Vector3Int, GridDirection> ramps,
        Vector3Int start, Vector3Int end)
    {
        WFCGrid wave = new WFCGrid(new Vector3Int(size.x, 1, size.z), Masks.Length);
        for (int cell = 0; cell < wave.CellCount; cell++)
        {
            Vector3Int column = wave.GetPosition(cell);
            if (!columns.TryGetValue(column, out Vector3Int p)) { wave.Pin(column, 0); continue; }
            int exits = 0;
            foreach (Vector3Int neighbor in graph[p]) exits |= Exit(p, neighbor);
            bool endpoint = p == start || p == end;
            bool ramp = ramps.ContainsKey(p);
            wave.Restrict(column, tile => (Masks[tile] & ~exits) == 0 && (endpoint
                ? IsEndpoint(Masks[tile])
                : Masks[tile] == 0 || (!IsEndpoint(Masks[tile]) && (!ramp || Masks[tile] == exits))));
        }
        return wave;
    }

    /// <summary>Builds exposed-surface connections, allowing elevation changes only through actual stairs.</summary>
    private static Dictionary<Vector3Int, List<Vector3Int>> BuildGraph(WFCGrid terrain,
        IReadOnlyDictionary<Vector3Int, GridDirection> ramps)
    {
        Dictionary<Vector3Int, List<Vector3Int>> graph = new Dictionary<Vector3Int, List<Vector3Int>>();
        for (int cell = 0; cell < terrain.CellCount; cell++)
        {
            Vector3Int p = terrain.GetPosition(cell);
            if (terrain.GetTile(p) == IslandShape.Surface) graph.Add(p, new List<Vector3Int>());
        }
        foreach (Vector3Int p in graph.Keys)
            foreach (GridDirection direction in Directions)
                for (int dy = -1; dy <= 1; dy++)
                {
                    Vector3Int q = p + GridDirections.Offset(direction) + Vector3Int.up * dy;
                    if (graph.ContainsKey(q) && CanJoin(p, q, ramps)) graph[p].Add(q);
                }
        return graph;
    }

    /// <summary>A ramp connects only to its low and high flat landings; flats join at equal heights.</summary>
    private static bool CanJoin(Vector3Int a, Vector3Int b, IReadOnlyDictionary<Vector3Int, GridDirection> ramps)
    {
        bool rampA = ramps.TryGetValue(a, out GridDirection uphillA);
        bool rampB = ramps.TryGetValue(b, out GridDirection uphillB);
        if (rampA && rampB) return false;
        if (rampA)
        {
            Vector3Int step = GridDirections.Offset(uphillA);
            return b == a + step || b == a - step + Vector3Int.down;
        }
        if (rampB)
        {
            Vector3Int step = GridDirections.Offset(uphillB);
            return a == b + step || a == b - step + Vector3Int.down;
        }
        return a.y == b.y;
    }

    /// <summary>Chooses reachable flat endpoints, favoring elevation range, then walking distance.</summary>
    private static List<Vector3Int> FindBackbone(Dictionary<Vector3Int, List<Vector3Int>> graph,
        IReadOnlyDictionary<Vector3Int, GridDirection> ramps)
    {
        List<Vector3Int> best = new List<Vector3Int>();
        int bestRise = -1;
        foreach (Vector3Int start in graph.Keys)
        {
            if (ramps.ContainsKey(start)) continue;
            Dictionary<Vector3Int, Vector3Int> parents = new Dictionary<Vector3Int, Vector3Int>();
            Dictionary<Vector3Int, int> distances = new Dictionary<Vector3Int, int>();
            Queue<Vector3Int> pending = new Queue<Vector3Int>();
            parents.Add(start, start); distances.Add(start, 0); pending.Enqueue(start);
            while (pending.Count > 0)
            {
                Vector3Int p = pending.Dequeue();
                foreach (Vector3Int neighbor in graph[p])
                    if (!parents.ContainsKey(neighbor))
                    {
                        parents.Add(neighbor, p); distances.Add(neighbor, distances[p] + 1); pending.Enqueue(neighbor);
                    }
            }
            foreach (Vector3Int end in graph.Keys)
            {
                if (ramps.ContainsKey(end) || end.y < start.y || !distances.TryGetValue(end, out int distance) || distance < 1) continue;
                int rise = end.y - start.y;
                if (rise < bestRise || (rise == bestRise && distance <= best.Count - 1)) continue;
                List<Vector3Int> route = new List<Vector3Int>();
                for (Vector3Int p = end; p != start; p = parents[p]) route.Add(p);
                route.Add(start); route.Reverse();
                if (!Fits(route)) continue;
                best = route; bestRise = rise;
            }
        }
        return best;
    }

    /// <summary>Rejects side contacts that would visually join the route to a third tile or close a loop.</summary>
    private static bool Fits(List<Vector3Int> route)
    {
        HashSet<Vector3Int> columns = new HashSet<Vector3Int>();
        foreach (Vector3Int p in route) columns.Add(Column(p));
        for (int i = 0; i < route.Count; i++)
        {
            int neighbors = 0;
            foreach (GridDirection direction in Directions)
                if (columns.Contains(Column(route[i]) + GridDirections.Offset(direction))) neighbors++;
            if (neighbors != (i == 0 || i == route.Count - 1 ? 1 : 2)) return false;
        }
        return true;
    }

    /// <summary>Local exit matching does not rule out a separate loop, so check all selected cells are reachable.</summary>
    private static bool IsConnected(HashSet<Vector3Int> path, Dictionary<Vector3Int, List<Vector3Int>> graph, Vector3Int start)
    {
        HashSet<Vector3Int> visited = new HashSet<Vector3Int> { start };
        Queue<Vector3Int> pending = new Queue<Vector3Int>(); pending.Enqueue(start);
        while (pending.Count > 0)
            foreach (Vector3Int neighbor in graph[pending.Dequeue()])
                if (path.Contains(neighbor) && visited.Add(neighbor)) pending.Enqueue(neighbor);
        return visited.Count == path.Count;
    }

    /// <summary>Maps a 3D surface cell to its column in the path wave.</summary>
    private static Vector3Int Column(Vector3Int p) => new Vector3Int(p.x, 0, p.z);

    /// <summary>Returns the horizontal connection bit, including links to a ramp one elevation away.</summary>
    private static int Exit(Vector3Int from, Vector3Int to)
    {
        Vector3Int step = Column(to) - Column(from);
        for (int d = 0; d < Directions.Length; d++)
            if (step == GridDirections.Offset(Directions[d])) return 1 << d;
        return 0;
    }

    /// <summary>Only a nonzero power of two represents exactly one exit.</summary>
    private static bool IsEndpoint(int mask) => mask != 0 && (mask & (mask - 1)) == 0;
}

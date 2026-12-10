using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

/// <summary>
/// Placement categories; each has its own terrain restrictions, density, and seeded random stream
/// </summary>
public enum DecorationKind 
{ 
    Large, 
    Coastal, 
    Tree, 
    Sand, 
    Grass 
}

/// <summary>
/// This is the island decoration layer that executes after the terrain of the island has been generated.
/// Places static decorations after terrain and ramps. Bounds are conservative boxes
/// in island-local space, so models need no special component or physics collider
/// </summary>
public static class IslandDecorations
{
    /// <summary>
    /// A prefab and its combined bounds in prefab-root coordinates, reused during placement attempts.
    /// </summary>
    private struct PrefabInfo
    {
        public GameObject Prefab;
        public Bounds Bounds;
    }

    /// <summary>
    /// Places every category under the island root and returns the total number of accepted props
    /// </summary>
    /// <param name="grid">grid of the island</param>
    /// <param name="parent">root of the island</param>
    /// <param name="settings"></param>
    /// <param name="ramps"></param>
    /// <param name="seed"></param>
    /// <param name="path">Surface cells reserved for the single path, including its air clearance.</param>
    /// <returns></returns>
    public static int Populate(WFCGrid grid, Transform parent, GenSettings settings,
        IReadOnlyDictionary<Vector3Int, GridDirection> ramps, int seed, IEnumerable<Vector3Int> path = null)
    {
        // Keep the stair and flat landings usable by excluding their surface
        // cells before any land decoration category receives its candidate sites.
        HashSet<Vector3Int> reserved = new HashSet<Vector3Int>();
        if (path != null) reserved.UnionWith(path);
        foreach (var ramp in ramps)
        {
            Vector3Int step = GridDirections.Offset(ramp.Value);
            reserved.Add(ramp.Key);
            reserved.Add(ramp.Key + step);
            reserved.Add(ramp.Key - step + Vector3Int.down);
        }

        List<Vector3Int> landCells = new List<Vector3Int>();
        for (int cell = 0; cell < grid.CellCount; cell++)
        {
            Vector3Int p = grid.GetPosition(cell);
            if (!reserved.Contains(p) && HasHeadroom(grid, p)) landCells.Add(p);
        }

        Population population = new Population(grid, parent, settings, seed, path);

        // All passes share collision reservations. Landmarks get first choice,
        // then coastal objects and trees, before small props and dense ground cover.
        // Designating placement logic to helper mothod.
        population.Place(DecorationKind.Large, settings.LargeDecorationPrefabs, landCells, 1, 1, settings.MaxLargeDecorations);

        // Making sure coastal decorations are allowed
        if (settings.MaxCoastalDecorations > 0 && settings.CoastalDecorationPrefabs != null
            && settings.CoastalDecorationPrefabs.Count > 0)
        {
            List<Vector3Int> oceanTiles = new List<Vector3Int>();
            int distance = settings.CoastalDecorationDistance;

            // Check the available tiles that are not occupied and add it to the ocean locations
            for (int z = -distance; z < grid.Size.z + distance; z++)
            {
                for (int x = -distance; x < grid.Size.x + distance; x++)
                {
                    Vector3Int location = new Vector3Int(x, 0, z);
                    if (IsEligible(grid, location, DecorationKind.Coastal, distance)) 
                        oceanTiles.Add(location);
                }
            }

            // Actually place them
            population.Place(DecorationKind.Coastal, settings.CoastalDecorationPrefabs, oceanTiles, 1, 1, settings.MaxCoastalDecorations);
        }

        // We already know the island tiles so just place them so just place them
        population.Place(DecorationKind.Tree, settings.TreeDecorationPrefabs, landCells, settings.TreesPerTile, settings.TreeDecorationChance);
        population.Place(DecorationKind.Sand, settings.SandDecorationPrefabs, landCells, settings.SandDecorationsPerTile, settings.SandDecorationChance);
        population.Place(DecorationKind.Grass, settings.GrassDecorationPrefabs, landCells, settings.MaxDecorationsPerTile, settings.GrassDecorationChance);

        return population.Count;
    }

    /// <summary>
    /// One generation's shared state that holds all the decorations. No global caches or per frame work.
    /// </summary>
    private sealed class Population
    {
        private readonly WFCGrid grid;
        private readonly Transform parent;
        private readonly GenSettings settings;
        private readonly int seed;
        private readonly List<Bounds> placed = new List<Bounds>();
        private Transform root;
        private int spawned;
        public int Count => spawned;

        /// <summary>
        /// Stores one island's placement settings and shared occupied bounds.
        /// </summary>
        public Population(WFCGrid grid, Transform parent, GenSettings settings, int seed, IEnumerable<Vector3Int> path)
        {
            this.grid = grid;
            this.parent = parent;
            this.settings = settings;
            this.seed = seed;
            // Reserve a cell of air above the walkway so props on neighboring
            // tiles cannot extend into it. These boxes are not decoration instances.
            if (path != null)
                foreach (Vector3Int p in path)
                {
                    Vector3 center = new Vector3(p.x - (grid.Size.x - 1) * .5f, p.y + 1.5f,
                        p.z - (grid.Size.z - 1) * .5f) * settings.CellSize;
                    placed.Add(new Bounds(center, Vector3.one * settings.CellSize));
                }
        }

        /// <summary>
        /// Helper method to place decorations. It tries to reach this category's count on each selected tile, 
        /// subject to an optional map-wide cap but adhere to an attempt budget to limit super long attempt loops
        /// </summary>
        public void Place(DecorationKind kind, IReadOnlyList<GameObject> source, List<Vector3Int> sites,
            int perTile, float chance, int mapLimit = int.MaxValue)
        {
            if (source == null || perTile == 0 || chance <= 0 || mapLimit == 0) return;

            // Measure each usable source once per pass rather than once per attempt
            List<PrefabInfo> prefabs = new List<PrefabInfo>();
            foreach (GameObject prefab in source)
            {
                if (prefab == null) continue;
                if (TryGetPrefabBounds(prefab, out Bounds bounds))
                    prefabs.Add(new PrefabInfo { Prefab = prefab, Bounds = bounds });
                else
                    Debug.LogWarning($"Decoration '{prefab.name}' has no renderer or supported collider bounds; skipped.", prefab);
            }
            if (prefabs.Count == 0) return;

            // Separate streams keep each category's random sequence independent
            // Accepted results still depend on earlier categories' occupied space
            // Fisher-Yates shuffling gives each site a fair chance at limited slots
            // Using system.random cuz unity is annoying and likes to give namespace issues
            System.Random random = new System.Random(unchecked(seed ^ (0x4D3C2B1A + (int)kind * 104729)));
            var shuffled = new List<Vector3Int>(sites);
            for (int i = shuffled.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                Vector3Int swap = shuffled[i]; shuffled[i] = shuffled[j]; shuffled[j] = swap;
            }

            int total = 0;
            float cellSize = settings.CellSize;
            foreach (Vector3Int p in shuffled)
            {
                if (total >= mapLimit) break;
                if (!IsEligible(grid, p, kind, settings.CoastalDecorationDistance)
                    || random.NextDouble() >= chance) continue;

                // Chance selects the tile; its configured count is the target,
                // rather than a random count below it. Crowding may still prevent a full tile.
                int target = Math.Min(perTile, mapLimit - total);

                // Give larger targets more chances to fit. Use long arithmetic so
                // multiplying two valid Inspector values cannot overflow the budget.
                long attemptBudget = (long)target * settings.DecorationAttemptsPerTile;
                int count = 0;
                for (long attempt = 0; attempt < attemptBudget && count < target; attempt++)
                {
                    PrefabInfo choice = prefabs[random.Next(prefabs.Count)];
                    // Large landmarks keep their authored facing; other props get random yaw.
                    Quaternion rotation = kind == DecorationKind.Large ? choice.Prefab.transform.localRotation
                        : Quaternion.Euler(0, (float)random.NextDouble() * 360f, 0)
                        * choice.Prefab.transform.localRotation;

                    Vector3 scale = choice.Prefab.transform.localScale * cellSize;
                    Bounds shape = TransformBounds(choice.Bounds, Matrix4x4.TRS(Vector3.zero, rotation, scale));

                    // Avoid degenerate zero-thickness bounds for flat meshes.
                    shape.size = Vector3.Max(shape.size, Vector3.one * (cellSize * 0.001f));

                    float height = kind == DecorationKind.Coastal ? settings.CoastalDecorationHeight : p.y + 1;
                    Vector3 surface = new Vector3(p.x - (grid.Size.x - 1) * 0.5f,
                        height, p.z - (grid.Size.z - 1) * 0.5f) * cellSize;

                    Vector3 offset = kind == DecorationKind.Large ? Vector3.zero
                        : new Vector3((float)random.NextDouble() - 0.5f, 0,
                        (float)random.NextDouble() - 0.5f) * cellSize;

                    // Center large props on the tile; scatter other props within it.
                    // Align the bounds' X/Z center and rest their bottom on the surface.
                    // This works even when the prefab pivot is not at its base.
                    Vector3 position = surface + offset - new Vector3(shape.center.x, shape.min.y, shape.center.z);
                    Bounds candidate = new Bounds(shape.center + position, shape.size);

                    bool clear = kind == DecorationKind.Coastal
                        ? CanPlaceCoastal(grid, p, candidate, placed, cellSize, settings.DecorationSpacing, settings.CoastalDecorationDistance)
                        : CanPlace(grid, p, candidate, placed, cellSize, settings.DecorationSpacing);

                    if (!clear) continue;

                    // Instantiate only accepted candidates; empty passes create no container.
                    if (root == null)
                    {
                        root = new GameObject("Decorations").transform;
                        root.SetParent(parent, false);
                    }

                    GameObject instance = UnityEngine.Object.Instantiate(choice.Prefab, root);
                    instance.name = $"{kind}: {choice.Prefab.name} ({p.x}, {p.y}, {p.z})";
                    instance.transform.localPosition = position;
                    instance.transform.localRotation = rotation;
                    instance.transform.localScale = scale;

                    placed.Add(candidate);
                    spawned++;
                    count++;
                    total++;
                }
            }
        }
    }

    /// <summary>
    /// Checks terrain/category compatibility, or an empty ocean column within coastal range.
    /// </summary>
    public static bool IsEligible(WFCGrid grid, Vector3Int location, DecorationKind kind, int coastalDistance = 3)
    {
        if (kind == DecorationKind.Coastal)
        {
            if (location.y != 0) return false; // Empty ocean columns, not air ABOVE land
            for (int y = 0; y < grid.Size.y; y++)
            {
                var cell = new Vector3Int(location.x, y, location.z);
                if (grid.Contains(cell) && grid.GetTile(cell) != IslandShape.Air) return false;
            }

            // Chebyshev distance counts square grid rings: diagonal and axial
            // neighbors are both one tile away. Props need not touch the shore.
            int nearest = int.MaxValue;
            for (int z = 0; z < grid.Size.z; z++)
            {
                for (int x = 0; x < grid.Size.x; x++)
                {
                    if (grid.GetTile(new Vector3Int(x, 0, z)) != IslandShape.Air)
                        nearest = Math.Min(nearest, Math.Max(Math.Abs(location.x - x), Math.Abs(location.z - z)));
                }
            }
            return nearest >= 1 && nearest <= coastalDistance;
        }
        if (!HasHeadroom(grid, location)) return false;

        // Match Generator's surface rendering: Y=0 is sand, higher surfaces are grass.
        return kind == DecorationKind.Sand ? location.y == 0
            : (kind == DecorationKind.Grass || kind == DecorationKind.Tree || kind == DecorationKind.Large)
                && location.y > 0;
    }

    /// <summary>
    /// A decoration needs an exposed surface and a clear column above it.
    /// </summary>
    public static bool HasHeadroom(WFCGrid grid, Vector3Int p)
    {
        if (!grid.Contains(p) || grid.GetTile(p) != IslandShape.Surface) return false;
        for (int y = p.y + 1; y < grid.Size.y; y++)
            if (grid.GetTile(new Vector3Int(p.x, y, p.z)) != IslandShape.Air) return false;

        return true;
    }

    /// <summary>
    /// Checks the complete bounding box, including neighboring/higher terrain.
    /// A single shared list covers same-tile, neighboring-tile, and larger overlaps.
    /// cellSize and spacing are in the same grid convention as GenSettings.
    /// </summary>
    public static bool CanPlace(WFCGrid grid, Vector3Int surface, Bounds candidate,
        IReadOnlyList<Bounds> placed, float cellSize, float spacing)
    {
        if (!HasHeadroom(grid, surface)) return false;
        float epsilon = cellSize * 0.00001f;
        if (candidate.min.y < (surface.y + 1) * cellSize - epsilon) return false;

        return IsClear(grid, candidate, placed, cellSize, spacing);
    }

    /// <summary>
    /// Checks an offshore site's range and the same shared collisions used for land props.
    /// </summary>
    public static bool CanPlaceCoastal(WFCGrid grid, Vector3Int oceanCell, Bounds candidate,
        IReadOnlyList<Bounds> placed, float cellSize, float spacing, int coastalDistance)
    {
        return IsEligible(grid, oceanCell, DecorationKind.Coastal, coastalDistance)
            && IsClear(grid, candidate, placed, cellSize, spacing);
    }

    /// <summary>
    /// Rejects overlaps with any accepted prop or solid terrain cell in island-local space.
    /// </summary>
    private static bool IsClear(WFCGrid grid, Bounds candidate, IReadOnlyList<Bounds> placed, float cellSize, float spacing)
    {
        float epsilon = cellSize * 0.00001f;
        foreach (Bounds other in placed)
            if (Overlaps(candidate, other, spacing * cellSize, epsilon)) return false;

        // The islands are small: scan occupied cells rather than maintaining a
        // spatial index. This also catches a tall tree clipping a higher terrace.
        for (int cell = 0; cell < grid.CellCount; cell++)
        {
            Vector3Int p = grid.GetPosition(cell);

            if (grid.GetTile(p) == IslandShape.Air) continue;

            Vector3 center = new Vector3(p.x - (grid.Size.x - 1) * 0.5f, p.y + 0.5f,
                p.z - (grid.Size.z - 1) * 0.5f) * cellSize;

            if (Overlaps(candidate, new Bounds(center, Vector3.one * cellSize), 0, epsilon)) return false;
        }
        return true;
    }

    /// <summary>
    /// Tests overlap on all three axes, with optional separation and a small contact tolerance.
    /// </summary>
    private static bool Overlaps(Bounds a, Bounds b, float gap, float epsilon)
    {
        // Strict overlap permits resting on a terrain face without intersecting it
        Vector3 min = a.min, max = a.max, otherMin = b.min, otherMax = b.max;

        return min.x < otherMax.x + gap - epsilon && max.x > otherMin.x - gap + epsilon
            && min.y < otherMax.y + gap - epsilon && max.y > otherMin.y - gap + epsilon
            && min.z < otherMax.z + gap - epsilon && max.z > otherMin.z - gap + epsilon;
    }

    /// <summary>
    /// Combines child renderer/collider bounds in prefab-root space; false means no usable bounds
    /// </summary>
    private static bool TryGetPrefabBounds(GameObject prefab, out Bounds bounds)
    {
        bounds = new Bounds();
        bool found = false;
        // Remove the root transform here; its authored rotation and scale are
        // reapplied together with the sampled yaw when testing each candidate

        Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix;

        foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
        {
            Include(ref bounds, ref found, TransformBounds(renderer.localBounds,
                toRoot * renderer.transform.localToWorldMatrix));
        }

        // Read collider SHAPES instead of Collider.bounds, which can be empty on
        // inactive prefabs. Include these even when they extend beyond the mesh
        foreach (Collider collider in prefab.GetComponentsInChildren<Collider>(true))
        {
            // Sphere/capsule colliders remain round under non-uniform scale; a
            // stretched local box could underestimate their actual physics bounds
            Vector3 scale = collider.transform.lossyScale;
            scale = new Vector3(Math.Abs(scale.x), Math.Abs(scale.y), Math.Abs(scale.z));

            if (collider is SphereCollider sphere)
            {
                float radius = sphere.radius * Math.Max(scale.x, Math.Max(scale.y, scale.z));
                var world = new Bounds(collider.transform.TransformPoint(sphere.center), Vector3.one * radius * 2);

                Include(ref bounds, ref found, TransformBounds(world, toRoot));
                continue;
            }
            if (collider is CapsuleCollider capsule)
            {
                int axis = capsule.direction;
                float radius = capsule.radius * Math.Max(scale[(axis + 1) % 3], scale[(axis + 2) % 3]);

                // A capsule is a line segment plus spherical ends. Project the
                // rotated segment onto each axis, then add the radius on all axes.
                float halfSpine = Math.Max(0, capsule.height * scale[axis] * 0.5f - radius);
                Vector3 direction = collider.transform.rotation * (axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward);
                Vector3 extents = new Vector3(Math.Abs(direction.x), Math.Abs(direction.y), Math.Abs(direction.z)) * halfSpine + Vector3.one * radius;
                var world = new Bounds(collider.transform.TransformPoint(capsule.center), extents * 2);

                Include(ref bounds, ref found, TransformBounds(world, toRoot));
                continue;
            }

            Bounds local;

            if (collider is BoxCollider box) local = new Bounds(box.center, box.size);
            else if (collider is MeshCollider mesh && mesh.sharedMesh != null) 
                local = mesh.sharedMesh.bounds;
            else
            {
                Include(ref bounds, ref found, TransformBounds(collider.bounds, toRoot));
                continue;
            }
            Include(ref bounds, ref found, TransformBounds(local, toRoot * collider.transform.localToWorldMatrix));
        }
        return found;
    }

    /// <summary>
    /// Starts or expands the combined box, ignoring bounds with no extent.
    /// </summary>
    private static void Include(ref Bounds total, ref bool found, Bounds part)
    {
        if (part.size.sqrMagnitude == 0) return;
        if (found) total.Encapsulate(part);
        else 
        { 
            total = part; 
            found = true; 
        }
    }

    /// <summary>
    /// Transforms all eight corners and encloses them in a new axis-aligned box.
    /// </summary>
    private static Bounds TransformBounds(Bounds bounds, Matrix4x4 matrix)
    {
        // Im doing this the slow way, I know I can make this more efficient but for times sake...
        var result = new Bounds(matrix.MultiplyPoint3x4(bounds.min), Vector3.zero);
        for (int x = -1; x <= 1; x += 2)
        {
            for (int y = -1; y <= 1; y += 2)
            {
                for (int z = -1; z <= 1; z += 2)
                {
                    result.Encapsulate(matrix.MultiplyPoint3x4(bounds.center
                        + Vector3.Scale(bounds.extents, new Vector3(x, y, z))));
                }
            }
        }
        return result;
    }
}

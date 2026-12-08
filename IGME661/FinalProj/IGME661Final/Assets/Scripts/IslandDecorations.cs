using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Places static decorations after terrain and ramps. Bounds are conservative boxes
/// in island-local space, so models need no special component or physics collider.
/// </summary>
public static class IslandDecorations
{
    private struct PrefabInfo
    {
        public GameObject Prefab;
        public Bounds Bounds;
    }

    public static int Populate(WFCGrid grid, Transform parent, GenSettings settings,
        IReadOnlyDictionary<Vector3Int, GridDirection> ramps, int seed)
    {
        if (settings.MaxDecorationsPerTile == 0 || settings.DecorationPrefabs == null)
            return 0;
        var prefabs = new List<PrefabInfo>();
        foreach (GameObject prefab in settings.DecorationPrefabs)
        {
            if (prefab == null) continue;
            if (TryGetPrefabBounds(prefab, out Bounds bounds))
                prefabs.Add(new PrefabInfo { Prefab = prefab, Bounds = bounds });
            else
                Debug.LogWarning($"Decoration '{prefab.name}' has no renderer or supported collider bounds; skipped.", prefab);
        }
        if (prefabs.Count == 0) return 0;

        var reserved = new HashSet<Vector3Int>();
        foreach (var ramp in ramps)
        {
            Vector3Int step = GridDirections.Offset(ramp.Value);
            reserved.Add(ramp.Key);
            reserved.Add(ramp.Key + step);
            reserved.Add(ramp.Key - step + Vector3Int.down);
        }

        // A separate random stream keeps decorating from changing terrain or stairs.
        var random = new System.Random(unchecked(seed ^ 0x4D3C2B1A));
        var placed = new List<Bounds>();
        Transform root = new GameObject("Decorations").transform;
        root.SetParent(parent, false);
        float cellSize = settings.CellSize;
        for (int cell = 0; cell < grid.CellCount; cell++)
        {
            Vector3Int p = grid.GetPosition(cell);
            if (reserved.Contains(p) || !HasHeadroom(grid, p)) continue;
            int target = random.Next(settings.MaxDecorationsPerTile + 1);
            int count = 0;
            for (int attempt = 0; attempt < settings.DecorationAttemptsPerTile && count < target; attempt++)
            {
                PrefabInfo choice = prefabs[random.Next(prefabs.Count)];
                Quaternion rotation = Quaternion.Euler(0, (float)random.NextDouble() * 360f, 0)
                    * choice.Prefab.transform.localRotation;
                Vector3 scale = choice.Prefab.transform.localScale * cellSize;
                Bounds shape = TransformBounds(choice.Bounds, Matrix4x4.TRS(Vector3.zero, rotation, scale));
                // Thin flowers/planes still need a nonzero collision envelope.
                shape.size = Vector3.Max(shape.size, Vector3.one * (cellSize * 0.001f));
                Vector3 surface = new Vector3(p.x - (grid.Size.x - 1) * 0.5f,
                    p.y + 1, p.z - (grid.Size.z - 1) * 0.5f) * cellSize;
                Vector3 offset = new Vector3((float)random.NextDouble() - 0.5f, 0,
                    (float)random.NextDouble() - 0.5f) * cellSize;
                // Center the footprint on the chosen point and seat its lowest
                // bound on the surface, independently of the prefab's pivot.
                Vector3 position = surface + offset - new Vector3(shape.center.x, shape.min.y, shape.center.z);
                Bounds candidate = new Bounds(shape.center + position, shape.size);
                if (!CanPlace(grid, p, candidate, placed, cellSize, settings.DecorationSpacing)) continue;

                GameObject instance = UnityEngine.Object.Instantiate(choice.Prefab, root);
                instance.name = $"{choice.Prefab.name} ({p.x}, {p.y}, {p.z})";
                instance.transform.localPosition = position;
                instance.transform.localRotation = rotation;
                instance.transform.localScale = scale;
                placed.Add(candidate);
                count++;
            }
        }
        return placed.Count;
    }

    /// <summary>A decoration needs an exposed surface and a clear column above it.</summary>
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

    private static bool Overlaps(Bounds a, Bounds b, float gap, float epsilon)
    {
        // Strict overlap permits resting on a terrain face without intersecting it.
        Vector3 min = a.min, max = a.max, otherMin = b.min, otherMax = b.max;
        return min.x < otherMax.x + gap - epsilon && max.x > otherMin.x - gap + epsilon
            && min.y < otherMax.y + gap - epsilon && max.y > otherMin.y - gap + epsilon
            && min.z < otherMax.z + gap - epsilon && max.z > otherMin.z - gap + epsilon;
    }

    private static bool TryGetPrefabBounds(GameObject prefab, out Bounds bounds)
    {
        bounds = new Bounds();
        bool found = false;
        Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix;
        foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true))
            Include(ref bounds, ref found, TransformBounds(renderer.localBounds,
                toRoot * renderer.transform.localToWorldMatrix));

        // Read collider SHAPES instead of Collider.bounds, which can be empty on
        // inactive prefabs. Include these even when they extend beyond the mesh.
        foreach (Collider collider in prefab.GetComponentsInChildren<Collider>(true))
        {
            // Sphere/capsule colliders remain round under non-uniform scale; a
            // stretched local box could underestimate their actual physics bounds.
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
                float halfSpine = Math.Max(0, capsule.height * scale[axis] * 0.5f - radius);
                Vector3 direction = collider.transform.rotation * (axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward);
                Vector3 extents = new Vector3(Math.Abs(direction.x), Math.Abs(direction.y), Math.Abs(direction.z)) * halfSpine + Vector3.one * radius;
                var world = new Bounds(collider.transform.TransformPoint(capsule.center), extents * 2);
                Include(ref bounds, ref found, TransformBounds(world, toRoot));
                continue;
            }
            Bounds local;
            if (collider is BoxCollider box) local = new Bounds(box.center, box.size);
            else if (collider is MeshCollider mesh && mesh.sharedMesh != null) local = mesh.sharedMesh.bounds;
            else
            {
                Include(ref bounds, ref found, TransformBounds(collider.bounds, toRoot));
                continue;
            }
            Include(ref bounds, ref found, TransformBounds(local, toRoot * collider.transform.localToWorldMatrix));
        }
        return found;
    }

    private static void Include(ref Bounds total, ref bool found, Bounds part)
    {
        if (part.size.sqrMagnitude == 0) return;
        if (found) total.Encapsulate(part);
        else { total = part; found = true; }
    }

    private static Bounds TransformBounds(Bounds bounds, Matrix4x4 matrix)
    {
        var result = new Bounds(matrix.MultiplyPoint3x4(bounds.min), Vector3.zero);
        for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                    result.Encapsulate(matrix.MultiplyPoint3x4(bounds.center
                        + Vector3.Scale(bounds.extents, new Vector3(x, y, z))));
        return result;
    }
}

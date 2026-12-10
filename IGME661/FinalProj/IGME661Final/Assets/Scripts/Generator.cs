using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Unity entry point: solves and refines one island, renders terrain and stairs,
/// then populates decorations. Owns the generated scene objects, not the WFC rules.
/// </summary>
[RequireComponent(typeof(GenSettings))]
public sealed class Generator : MonoBehaviour
{
    [SerializeField] private bool generateOnStart = true;
    private Transform generatedRoot;

    // SimManager owns startup timing so the scene cannot generate twice.
    public bool GenerateOnStart => generateOnStart;
    public Bounds WorldBounds { get; private set; }
    public Transform GeneratedRoot => generatedRoot;
    // Selected exposed cells; path planning never changes the terrain grid's tile IDs.
    public IReadOnlyCollection<Vector3Int> Path { get; private set; } = Array.Empty<Vector3Int>();

    // the last successfully generated terrain grid, or null after clearing.
    public WFCGrid Grid { get; private set; }

    // The successful retry's terrain seed. Decoration randomness has its own setting.
    public int SolvedSeed { get; private set; }


    /// <summary>
    /// Entry point for generating an island
    /// </summary>
    [ContextMenu("Generate Island")]
    public void Generate()
    {
        if (!TryGenerate(out string error)) Debug.LogWarning(error, this);
    }

    /// <summary>
    /// Reports failures to the UI without replacing a successful previous island.
    /// </summary>
    public bool TryGenerate(out string error, bool startHidden = false)
    {
        error = null;
        if (!Application.isPlaying)
        {
            error = "Enter Play Mode to generate an island.";
            return false;
        }

        GenSettings settings = GetComponent<GenSettings>();
        try
        {
            settings.Validate();
            if (!IslandShape.TryGenerate(settings.Size, settings.PeakHeight, settings.AirWeight,
                settings.Seed, settings.MaxAttempts, out WFCGrid grid, out int solvedSeed))
            {
                error = $"No valid island found after {settings.MaxAttempts} attempts. Try another seed or a larger footprint. Previous output was kept.";
                return false;
            }

            // Plan the stair connections first. The path WFC model uses these
            // exact transitions, including their required flat landings.
            Dictionary<Vector3Int, GridDirection> ramps = IslandRamps.Plan(grid,
                settings.RampPrefab != null || settings.PathRampPrefab != null ? settings.RampsPerLevel : 0);
            HashSet<Vector3Int> path = settings.PathPrefab != null && settings.PathRampPrefab != null
                ? IslandPath.Plan(grid, ramps, unchecked(solvedSeed ^ 0x50415448), settings.MaxAttempts)
                : new HashSet<Vector3Int>();
            if (settings.PathPrefab != null && settings.PathRampPrefab != null && path.Count == 0)
            {
                error = "No single path fits this island. Try another seed or a larger footprint.";
                return false;
            }
            // Without a normal stair prefab, only retain stairs on the path.
            // A path-ramp asset must never paint an extra disconnected path elsewhere.
            if (settings.RampPrefab == null)
                foreach (Vector3Int p in new List<Vector3Int>(ramps.Keys))
                    if (!path.Contains(p)) ramps.Remove(p);

            // Finish all grid solving before replacing the previous scene output.
            Clear();
            Grid = grid;
            Path = path;
            SolvedSeed = solvedSeed;
            generatedRoot = new GameObject("Generated Island").transform;
            generatedRoot.SetParent(transform, false);

            // Tile coordinates already center X/Z; anchor the island's base at world zero.
            generatedRoot.position = Vector3.zero;

            for (int cell = 0; cell < grid.CellCount; cell++)
            {
                Vector3Int p = grid.GetPosition(cell);
                int tile = grid.GetTile(p);
                if (tile == IslandShape.Air)
                    continue;

                bool surface = tile == IslandShape.Surface;
                bool ramp = ramps.TryGetValue(p, out GridDirection uphill);
                bool pathTile = path.Contains(p);

                // Beach surfaces occupy Y=0; all higher surfaces use grass
                // Buried solid cells use the ground prefab regardless of elevation
                GameObject prefab = pathTile ? (ramp ? settings.PathRampPrefab : settings.PathPrefab)
                    : ramp ? settings.RampPrefab : !surface ? settings.GroundPrefab
                    : p.y == 0 ? settings.SandPrefab : settings.SurfacePrefab;

                GameObject instance = Instantiate(prefab, generatedRoot);

                instance.name = $"{(pathTile ? (ramp ? "Path Ramp" : "Path") : ramp ? "Ramp" : surface ? "Surface" : "Ground")} ({p.x}, {p.y}, {p.z})";

                // GridTiles are one-unit blocks with bottom-centered pivots after
                // their authored rotation/scale. Ignore saved scene positions, but
                // preserve those rotations/scales (the source models need -90 X).
                Quaternion facing = Quaternion.identity;

                if (ramp)
                    // Face the planned uphill direction, then correct the prefab's authored forward axis.
                    facing = Quaternion.LookRotation((Vector3)GridDirections.Offset(uphill))
                        * Quaternion.Euler(0, pathTile ? settings.PathRampYawOffset : settings.RampYawOffset, 0);

                instance.transform.localPosition = new Vector3(
                    p.x - (grid.Size.x - 1) * 0.5f, p.y,
                    p.z - (grid.Size.z - 1) * 0.5f) * settings.CellSize
                    + facing * settings.PrefabOffset * settings.CellSize;
                instance.transform.localRotation = facing * prefab.transform.localRotation;
                instance.transform.localScale = prefab.transform.localScale * settings.CellSize;

                Material material = surface ? settings.SurfaceMaterial : settings.GroundMaterial;
                if (material != null && !pathTile)
                {
                    foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
                        renderer.sharedMaterial = material;
                }
            }

            // Decorations share the terrain's coordinates and leave planned stair access clear
            int decorations = IslandDecorations.Populate(grid, generatedRoot, settings, ramps, settings.DecorationSeed, path);

            // Frame generated terrain and decorations, excluding unrelated water and lights
            Bounds bounds = new Bounds(generatedRoot.position, Vector3.zero);
            bool foundBounds = false;

            foreach (Renderer renderer in generatedRoot.GetComponentsInChildren<Renderer>())
            {
                if (foundBounds) bounds.Encapsulate(renderer.bounds);
                else { bounds = renderer.bounds; foundBounds = true; }
            }
            WorldBounds = bounds;

            // Generation is synchronous, so hiding here happens before any frame
            // can render. The reveal uses the cached bounds at their final positions.
            generatedRoot.gameObject.SetActive(!startHidden);
            Debug.Log($"Generated island with seed {SolvedSeed} on a {grid.Size} grid, with {decorations} decorations.", this);

            return true;
        }
        catch (ArgumentException exception)
        {
            error = $"Invalid island settings: {exception.Message}";
            return false;
        }
    }

    /// <summary>
    /// Removes this generator's output and releases its solved grid reference.
    /// </summary>
    [ContextMenu("Clear Island")]
    public void Clear()
    {
        if (generatedRoot != null)
        {
            // Runtime destruction is deferred; hide the old preview immediately.
            generatedRoot.gameObject.SetActive(false);
            Destroy(generatedRoot.gameObject);
            generatedRoot = null;
        }
        Grid = null;
        WorldBounds = default;
        Path = Array.Empty<Vector3Int>();
    }
}

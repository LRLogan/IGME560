using System;
using UnityEngine;

/// <summary>
/// Solves one island and renders the configured ground, sand, grass, and stair prefabs.
/// </summary>
[RequireComponent(typeof(GenSettings))]
public sealed class Generator : MonoBehaviour
{
    [SerializeField] private bool generateOnStart = true;
    private Transform generatedRoot;

    public WFCGrid Grid { get; private set; }
    public int SolvedSeed { get; private set; }

    private void Start()
    {
        if (generateOnStart)
            Generate();
    }

    [ContextMenu("Generate Island")]
    public void Generate()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("Enter Play Mode to generate an island.", this);
            return;
        }
        var settings = GetComponent<GenSettings>();
        try
        {
            settings.Validate();
            if (!IslandShape.TryGenerate(settings.Size, settings.PeakHeight, settings.AirWeight,
                settings.Seed, settings.MaxAttempts, out WFCGrid grid, out int solvedSeed))
            {
                Debug.LogWarning($"Island generation failed after {settings.MaxAttempts} attempts, starting at seed {settings.Seed}. Previous output was kept.", this);
                return;
            }

            Clear();
            Grid = grid;
            SolvedSeed = solvedSeed;
            generatedRoot = new GameObject("Generated Island").transform;
            generatedRoot.SetParent(transform, false);
            // Tile coordinates already center X/Z; anchor the island's base at world zero.
            generatedRoot.position = Vector3.zero;

            var ramps = IslandRamps.Plan(grid, settings.RampPrefab != null ? settings.RampsPerLevel : 0);

            for (int cell = 0; cell < grid.CellCount; cell++)
            {
                Vector3Int p = grid.GetPosition(cell);
                int tile = grid.GetTile(p);
                if (tile == IslandShape.Air)
                    continue;

                bool surface = tile == IslandShape.Surface;
                bool ramp = ramps.TryGetValue(p, out GridDirection uphill);
                GameObject prefab = ramp ? settings.RampPrefab : !surface ? settings.GroundPrefab
                    : p.y == 0 ? settings.SandPrefab : settings.SurfacePrefab;
                GameObject instance = Instantiate(prefab, generatedRoot);
                instance.name = $"{(ramp ? "Ramp" : surface ? "Surface" : "Ground")} ({p.x}, {p.y}, {p.z})";

                // GridTiles are one-unit blocks with bottom-centered pivots after
                // their authored rotation/scale. Ignore saved scene positions, but
                // preserve those rotations/scales (the source models need -90 X).
                Quaternion facing = Quaternion.identity;
                if (ramp)
                    facing = Quaternion.LookRotation((Vector3)GridDirections.Offset(uphill))
                        * Quaternion.Euler(0, settings.RampYawOffset, 0);
                instance.transform.localPosition = new Vector3(
                    p.x - (grid.Size.x - 1) * 0.5f, p.y,
                    p.z - (grid.Size.z - 1) * 0.5f) * settings.CellSize
                    + facing * settings.PrefabOffset * settings.CellSize;
                instance.transform.localRotation = facing * prefab.transform.localRotation;
                instance.transform.localScale = prefab.transform.localScale * settings.CellSize;

                Material material = surface ? settings.SurfaceMaterial : settings.GroundMaterial;
                if (material != null)
                {
                    foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
                        renderer.sharedMaterial = material;
                }
            }
            int decorations = IslandDecorations.Populate(grid, generatedRoot, settings, ramps, SolvedSeed);
            Debug.Log($"Generated island with seed {SolvedSeed} on a {grid.Size} grid, with {decorations} decorations.", this);
        }
        catch (ArgumentException exception)
        {
            Debug.LogError($"Invalid island settings: {exception.Message}", this);
        }
    }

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
    }
}

using System;
using UnityEngine;

/// <summary>
/// Solves one island and turns occupied cells into prefabs (or colored cube placeholders).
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

            for (int cell = 0; cell < grid.CellCount; cell++)
            {
                Vector3Int p = grid.GetPosition(cell);
                int tile = grid.GetTile(p);
                if (tile == IslandShape.Air)
                    continue;

                bool surface = tile == IslandShape.Surface;
                GameObject prefab = surface ? settings.SurfacePrefab : settings.GroundPrefab;
                GameObject instance = prefab != null
                    ? Instantiate(prefab, generatedRoot)
                    : GameObject.CreatePrimitive(PrimitiveType.Cube);
                instance.transform.SetParent(generatedRoot, false);
                instance.name = $"{(surface ? "Surface" : "Ground")} ({p.x}, {p.y}, {p.z})";

                // Cell centers start half a tile above the generator's local XZ plane.
                instance.transform.localPosition = new Vector3(
                    p.x - (grid.Size.x - 1) * 0.5f, p.y + 0.5f,
                    p.z - (grid.Size.z - 1) * 0.5f) * settings.CellSize;
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale *= settings.CellSize;

                Material material = surface ? settings.SurfaceMaterial : settings.GroundMaterial;
                if (material != null)
                {
                    foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
                        renderer.sharedMaterial = material;
                }
                else if (prefab == null)
                {
                    // Property blocks color placeholders without leaking material instances.
                    var properties = new MaterialPropertyBlock();
                    Color color = surface ? new Color(0.35f, 0.65f, 0.22f) : new Color(0.43f, 0.32f, 0.22f);
                    properties.SetColor("_BaseColor", color); // URP
                    properties.SetColor("_Color", color); // Built-in
                    instance.GetComponent<Renderer>().SetPropertyBlock(properties);
                }
            }
            Debug.Log($"Generated island with seed {SolvedSeed} on a {grid.Size} grid.", this);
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

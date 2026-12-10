using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Inspector settings for one small island. Each cell has the same cubic size.
/// </summary>
public sealed class GenSettings : MonoBehaviour
{
    #region Settings
    // PeakHeight counts solid cells, so its highest surface has grid Y=PeakHeight-1.
    // X/Z are the island envelope (2..10); Y includes the empty ceiling (layers+1).
    [Tooltip("X/Z: island width/depth, 2–10 tiles. Y: grid height including one empty ceiling cell, up to 5.")]
    [SerializeField] private Vector3Int size = new Vector3Int(9, 4, 9);
    [SerializeField, Range(1, IslandShape.MaximumLayers)] private int peakHeight = 3;
    [SerializeField, Min(0.01f)] private float cellSize = 1f;
    [SerializeField] private int seed = 12345;
    [SerializeField, Min(1)] private int maxAttempts = 30;
    [Tooltip("Higher values favor empty space. This is a preference, not a land percentage.")]
    [SerializeField, Min(0.01f)] private float airWeight = 1.4f;

    [Header("Grid tile prefabs (unit-sized, pivot at cell floor)")]
    [Tooltip("Solid buried blocks. Uses FlatSandTile until a separate ground tile is available.")]
    [SerializeField] private GameObject groundPrefab;
    [Tooltip("Flat grass on exposed surfaces above beach level.")]
    [SerializeField] private GameObject surfacePrefab;
    [Tooltip("Flat sand on exposed surfaces at the lowest elevation.")]
    [SerializeField] private GameObject sandPrefab;
    [Tooltip("Stairs only: selected exposed cells with clear upper and lower flat landings.")]
    [SerializeField] private GameObject rampPrefab;
    [Tooltip("Maximum connections per elevation. Zero disables ramps.")]
    [SerializeField, Min(0)] private int rampsPerLevel = 1;
    [Tooltip("Yaw correction so the prefab rises toward local +Z. Included stairs rise toward -Z.")]
    [SerializeField] private float rampYawOffset = 180f;
    [Tooltip("Offset from the cell floor for replacement prefabs with a different pivot.")]
    [SerializeField] private Vector3 prefabOffset = Vector3.zero;

    [Header("Single path (assign both prefabs to enable)")]
    [Tooltip("Replaces selected flat surfaces with a single connected path.")]
    [SerializeField] private GameObject pathPrefab;
    [Tooltip("Replaces stairs that belong to the path. Never used for buried cells.")]
    [SerializeField] private GameObject pathRampPrefab;
    [Tooltip("Yaw correction so the path ramp rises toward local +Z.")]
    [SerializeField] private float pathRampYawOffset = 180f;

    [Header("Optional material overrides (empty preserves prefab materials)")]
    [SerializeField] private Material groundMaterial;
    [SerializeField] private Material surfaceMaterial;

    [Header("Decorations")]
    [Tooltip("Controls decoration choices and placement independently of the island shape seed.")]
    [SerializeField] private int decorationSeed = 12345;
    [Tooltip("Dense ground cover, placed only on exposed grass tiles.")]
    [SerializeField] private List<GameObject> grassDecorationPrefabs = new List<GameObject>();
    [Tooltip("Sparse props for exposed sand tiles.")]
    [SerializeField] private List<GameObject> sandDecorationPrefabs = new List<GameObject>();
    [Tooltip("Trees placed only on exposed grass, before ground cover.")]
    [SerializeField] private List<GameObject> treeDecorationPrefabs = new List<GameObject>();
    [Tooltip("Landmarks on exposed grass tiles only. Placed before every other category.")]
    [SerializeField] private List<GameObject> largeDecorationPrefabs = new List<GameObject>();
    // Preserve the original field spelling so Unity keeps existing scene assignments.
    [InspectorName("Coastal Decoration Prefabs")]
    [SerializeField] private List<GameObject> costalDecorationPrefabs = new List<GameObject>();

    [Header("Grass distribution")]
    // Keep the old serialized name so the existing density setting is preserved.
    [InspectorName("Grass Decorations Per Tile")]
    [Tooltip("Target count on each selected grass tile. Placement tries to reach this count without overlaps.")]
    [SerializeField, Min(0)] private int maxDecorationsPerTile = 6;
    [SerializeField, Range(0, 1)] private float grassDecorationChance = 1f;

    [Header("Sand distribution")]
    [Tooltip("Target count on each selected sand tile. Crowded tiles can receive fewer decorations.")]
    [SerializeField, Min(0)] private int sandDecorationsPerTile = 1;
    [SerializeField, Range(0, 1)] private float sandDecorationChance = 0.2f;

    [Header("Tree distribution")]
    [Tooltip("Target count on each selected grass tile. Crowded tiles can receive fewer trees.")]
    [SerializeField, Min(0)] private int treesPerTile = 1;
    [SerializeField, Range(0, 1)] private float treeDecorationChance = 0.25f;

    [Header("Map-wide decoration limits")]
    [SerializeField, Min(0)] private int maxLargeDecorations = 2;
    [SerializeField, Min(0)] private int maxCoastalDecorations = 6;
    [Tooltip("Maximum distance in tiles from land. Includes ocean cells outside the grid.")]
    [SerializeField, Range(1, 12)] private int coastalDecorationDistance = 3;
    [Tooltip("Bottom height of coastal props relative to the island base, in cell units. May be negative.")]
    [SerializeField] private float coastalDecorationHeight = 0f;

    [Header("Shared decoration placement")]
    // Retain the serialized field name; the budget now scales with the tile's target count.
    [InspectorName("Attempts Per Decoration")]
    [Tooltip("Placement tries per requested decoration. Total attempts per tile are this value times its target count.")]
    [SerializeField, Min(1)] private int decorationAttemptsPerTile = 12;
    [Tooltip("Extra space between decoration bounds, in cell-size units.")]
    [SerializeField, Min(0)] private float decorationSpacing = 0.05f;
    #endregion

    #region Properties
    public Vector3Int Size => size;
    public int PeakHeight => peakHeight;
    public float CellSize => cellSize;
    public int Seed => seed;
    public int DecorationSeed => decorationSeed;
    public int MaxAttempts => maxAttempts;
    public double AirWeight => airWeight;
    public GameObject GroundPrefab => groundPrefab;
    public GameObject SurfacePrefab => surfacePrefab;
    public GameObject SandPrefab => sandPrefab;
    public GameObject RampPrefab => rampPrefab;
    public int RampsPerLevel => rampsPerLevel;
    public float RampYawOffset => rampYawOffset;
    public GameObject PathPrefab => pathPrefab;
    public GameObject PathRampPrefab => pathRampPrefab;
    public float PathRampYawOffset => pathRampYawOffset;
    public Vector3 PrefabOffset => prefabOffset;
    public Material GroundMaterial => groundMaterial;
    public Material SurfaceMaterial => surfaceMaterial;
    // Compatibility accessor for callers of the original single-category setup.
    public List<GameObject> DecorationPrefabs => grassDecorationPrefabs;
    public IReadOnlyList<GameObject> GrassDecorationPrefabs => grassDecorationPrefabs;
    public IReadOnlyList<GameObject> SandDecorationPrefabs => sandDecorationPrefabs;
    public IReadOnlyList<GameObject> TreeDecorationPrefabs => treeDecorationPrefabs;
    public IReadOnlyList<GameObject> LargeDecorationPrefabs => largeDecorationPrefabs;
    public IReadOnlyList<GameObject> CoastalDecorationPrefabs => costalDecorationPrefabs;
    public int MaxDecorationsPerTile => maxDecorationsPerTile;
    public float GrassDecorationChance => grassDecorationChance;
    public int SandDecorationsPerTile => sandDecorationsPerTile;
    public float SandDecorationChance => sandDecorationChance;
    public int TreesPerTile => treesPerTile;
    public float TreeDecorationChance => treeDecorationChance;
    public int MaxLargeDecorations => maxLargeDecorations;
    public int MaxCoastalDecorations => maxCoastalDecorations;
    public int CoastalDecorationDistance => coastalDecorationDistance;
    public float CoastalDecorationHeight => coastalDecorationHeight;
    public int DecorationAttemptsPerTile => decorationAttemptsPerTile;
    public float DecorationSpacing => decorationSpacing;
    #endregion

    /// <summary>Applies editable simulation values together, keeping previous values on invalid input.</summary>
    public void Configure(Vector3Int newSize, int layers, int newSeed, float newAirWeight,
        int grassCount, int sandCount, int treeCount, int newDecorationSeed)
    {
        IslandShape.Validate(newSize, layers);
        if (!(newAirWeight > 0) || float.IsInfinity(newAirWeight))
            throw new System.ArgumentException("Air weight must be a finite number greater than zero.");
        if (grassCount < 0 || sandCount < 0 || treeCount < 0)
            throw new System.ArgumentException("Decoration counts must be zero or greater.");
        size = newSize;
        peakHeight = layers;
        seed = newSeed;
        decorationSeed = newDecorationSeed;
        airWeight = newAirWeight;
        maxDecorationsPerTile = grassCount;
        sandDecorationsPerTile = sandCount;
        treesPerTile = treeCount;
    }

    /// <summary>Rejects invalid grid, prefab, and distribution settings before generation changes the scene.</summary>
    public void Validate()
    {
        IslandShape.Validate(size, peakHeight);
        if (cellSize <= 0 || float.IsNaN(cellSize) || float.IsInfinity(cellSize))
            throw new System.ArgumentOutOfRangeException(nameof(cellSize), "Cell size must be finite and positive.");
        if (maxAttempts < 1)
            throw new System.ArgumentOutOfRangeException(nameof(maxAttempts));
        if (airWeight <= 0 || float.IsNaN(airWeight) || float.IsInfinity(airWeight))
            throw new System.ArgumentOutOfRangeException(nameof(airWeight), "Air weight must be finite and positive.");
        if (groundPrefab == null || surfacePrefab == null || sandPrefab == null)
            throw new System.ArgumentException("Assign ground, grass surface, and sand prefabs in GenSettings.");
        if (rampsPerLevel < 0)
            throw new System.ArgumentOutOfRangeException(nameof(rampsPerLevel));
        if (rampPrefab != null && (rampPrefab == groundPrefab || rampPrefab == surfacePrefab || rampPrefab == sandPrefab))
            throw new System.ArgumentException("The ramp must only occupy the ramp slot, never a flat or buried tile slot.");
        // Inspector ranges help manual editing, but code can also assign settings.
        // Counts may be any nonnegative integer; collision checks decide how many fit.
        if (maxDecorationsPerTile < 0 || sandDecorationsPerTile < 0 || treesPerTile < 0)
            throw new System.ArgumentOutOfRangeException(nameof(maxDecorationsPerTile), "Decoration counts must be nonnegative.");
        if (decorationAttemptsPerTile < 1)
            throw new System.ArgumentOutOfRangeException(nameof(decorationAttemptsPerTile), "Use at least one attempt per decoration.");
        // Negated inclusive checks also reject NaN, whose comparisons are always false.
        if (!(grassDecorationChance >= 0 && grassDecorationChance <= 1)
            || !(sandDecorationChance >= 0 && sandDecorationChance <= 1)
            || !(treeDecorationChance >= 0 && treeDecorationChance <= 1))
            throw new System.ArgumentOutOfRangeException(nameof(grassDecorationChance), "Placement chances must be between zero and one.");
        if (maxLargeDecorations < 0 || maxCoastalDecorations < 0 || coastalDecorationDistance < 1 || coastalDecorationDistance > 12)
            throw new System.ArgumentOutOfRangeException(nameof(maxLargeDecorations));
        if (float.IsNaN(coastalDecorationHeight) || float.IsInfinity(coastalDecorationHeight))
            throw new System.ArgumentOutOfRangeException(nameof(coastalDecorationHeight));
        if (decorationSpacing < 0 || float.IsNaN(decorationSpacing) || float.IsInfinity(decorationSpacing))
            throw new System.ArgumentOutOfRangeException(nameof(decorationSpacing));
    }

#if UNITY_EDITOR
    // Reset supplies defaults for newly added components. Existing scene instances
    // keep their serialized choices; the context menu deliberately restores these assets.
    /// <summary>Assigns the supplied terrain prefabs when the component is first added or reset.</summary>
    private void Reset() => UseGridTilesPrefabs();

    /// <summary>Restores the bundled GridTiles choices through an undoable Editor-only action.</summary>
    [ContextMenu("Use GridTiles Prefabs")]
    private void UseGridTilesPrefabs()
    {
        UnityEditor.Undo.RecordObject(this, "Use GridTiles prefabs");
        const string folder = "Assets/Prefabs/GridTiles/";
        groundPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + "FlatSandTile.prefab");
        surfacePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + "FlatGrassTile.prefab");
        sandPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + "FlatSandTile.prefab");
        rampPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + "GrassRampTile.prefab");
        pathPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Flat path.prefab");
        pathRampPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Ramp Path.prefab");
        rampYawOffset = 180f;
        pathRampYawOffset = 180f;
        prefabOffset = Vector3.zero;
        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}

using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Inspector settings for one small island. Each cell has the same cubic size.
/// </summary>
public sealed class GenSettings : MonoBehaviour
{
    [SerializeField] private Vector3Int size = new Vector3Int(9, 4, 9);
    [SerializeField, Min(1)] private int peakHeight = 3;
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

    [Header("Optional material overrides (empty preserves prefab materials)")]
    [SerializeField] private Material groundMaterial;
    [SerializeField] private Material surfaceMaterial;

    [Header("Decorations")]
    [Tooltip("Dense ground cover, placed only on exposed grass tiles.")]
    [SerializeField] private List<GameObject> grassDecorationPrefabs = new List<GameObject>();
    [Tooltip("Sparse props for exposed sand tiles.")]
    [SerializeField] private List<GameObject> sandDecorationPrefabs = new List<GameObject>();
    [Tooltip("Trees placed only on exposed grass, before ground cover.")]
    [SerializeField] private List<GameObject> treeDecorationPrefabs = new List<GameObject>();
    [Tooltip("Landmarks on exposed grass tiles only. Placed before every other category.")]
    [SerializeField] private List<GameObject> largeDecorationPrefabs = new List<GameObject>();
    [InspectorName("Coastal Decoration Prefabs")]
    [SerializeField] private List<GameObject> costalDecorationPrefabs = new List<GameObject>();

    [Header("Grass distribution")]
    // Keep the old serialized name so the existing density setting is preserved.
    [InspectorName("Grass Decorations Per Tile")]
    [SerializeField, Range(0, 12)] private int maxDecorationsPerTile = 6;
    [SerializeField, Range(0, 1)] private float grassDecorationChance = 1f;

    [Header("Sand distribution")]
    [SerializeField, Range(0, 12)] private int sandDecorationsPerTile = 1;
    [SerializeField, Range(0, 1)] private float sandDecorationChance = 0.2f;

    [Header("Tree distribution")]
    [SerializeField, Range(0, 12)] private int treesPerTile = 1;
    [SerializeField, Range(0, 1)] private float treeDecorationChance = 0.25f;

    [Header("Map-wide decoration limits")]
    [SerializeField, Min(0)] private int maxLargeDecorations = 2;
    [SerializeField, Min(0)] private int maxCoastalDecorations = 6;
    [Tooltip("Maximum distance in tiles from land. Includes ocean cells outside the grid.")]
    [SerializeField, Range(1, 12)] private int coastalDecorationDistance = 3;
    [Tooltip("Bottom height of coastal props relative to the island base, in cell units. May be negative.")]
    [SerializeField] private float coastalDecorationHeight = 0f;

    [Header("Shared decoration placement")]
    [Tooltip("Bounded placement tries per tile. Crowded tiles can receive fewer decorations.")]
    [SerializeField, Min(1)] private int decorationAttemptsPerTile = 12;
    [Tooltip("Extra space between decoration bounds, in cell-size units.")]
    [SerializeField, Min(0)] private float decorationSpacing = 0.05f;

    public Vector3Int Size => size;
    public int PeakHeight => peakHeight;
    public float CellSize => cellSize;
    public int Seed => seed;
    public int MaxAttempts => maxAttempts;
    public double AirWeight => airWeight;
    public GameObject GroundPrefab => groundPrefab;
    public GameObject SurfacePrefab => surfacePrefab;
    public GameObject SandPrefab => sandPrefab;
    public GameObject RampPrefab => rampPrefab;
    public int RampsPerLevel => rampsPerLevel;
    public float RampYawOffset => rampYawOffset;
    public Vector3 PrefabOffset => prefabOffset;
    public Material GroundMaterial => groundMaterial;
    public Material SurfaceMaterial => surfaceMaterial;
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
        if (maxDecorationsPerTile < 0 || maxDecorationsPerTile > 12 || decorationAttemptsPerTile < 1
            || sandDecorationsPerTile < 0 || sandDecorationsPerTile > 12 || treesPerTile < 0 || treesPerTile > 12)
            throw new System.ArgumentOutOfRangeException(nameof(maxDecorationsPerTile), "Use 0..12 decorations and at least one attempt per tile.");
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
    private void Reset() => UseGridTilesPrefabs();

    [ContextMenu("Use GridTiles Prefabs")]
    private void UseGridTilesPrefabs()
    {
        UnityEditor.Undo.RecordObject(this, "Use GridTiles prefabs");
        const string folder = "Assets/Prefabs/GridTiles/";
        groundPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + "FlatSandTile.prefab");
        surfacePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + "FlatGrassTile.prefab");
        sandPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + "FlatSandTile.prefab");
        rampPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(folder + "GrassRampTile.prefab");
        rampYawOffset = 180f;
        prefabOffset = Vector3.zero;
        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}

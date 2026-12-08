using UnityEngine;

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
    [Tooltip("Randomly mixed on exposed flat tiles. Empty slots are ignored; an empty list adds nothing.")]
    [SerializeField] private GameObject[] decorationPrefabs = System.Array.Empty<GameObject>();
    [SerializeField, Range(0, 12)] private int maxDecorationsPerTile = 3;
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
    public GameObject[] DecorationPrefabs => decorationPrefabs;
    public int MaxDecorationsPerTile => maxDecorationsPerTile;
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
        if (maxDecorationsPerTile < 0 || maxDecorationsPerTile > 12 || decorationAttemptsPerTile < 1)
            throw new System.ArgumentOutOfRangeException(nameof(maxDecorationsPerTile), "Use 0..12 decorations and at least one attempt per tile.");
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

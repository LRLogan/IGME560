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

    [Header("Optional visuals (unit-sized, centered prefabs)")]
    [SerializeField] private GameObject groundPrefab;
    [SerializeField] private GameObject surfacePrefab;
    [SerializeField] private Material groundMaterial;
    [SerializeField] private Material surfaceMaterial;

    public Vector3Int Size => size;
    public int PeakHeight => peakHeight;
    public float CellSize => cellSize;
    public int Seed => seed;
    public int MaxAttempts => maxAttempts;
    public double AirWeight => airWeight;
    public GameObject GroundPrefab => groundPrefab;
    public GameObject SurfacePrefab => surfacePrefab;
    public Material GroundMaterial => groundMaterial;
    public Material SurfaceMaterial => surfaceMaterial;

    public void Validate()
    {
        IslandShape.Validate(size, peakHeight);
        if (cellSize <= 0 || float.IsNaN(cellSize) || float.IsInfinity(cellSize))
            throw new System.ArgumentOutOfRangeException(nameof(cellSize), "Cell size must be finite and positive.");
        if (maxAttempts < 1)
            throw new System.ArgumentOutOfRangeException(nameof(maxAttempts));
        if (airWeight <= 0 || float.IsNaN(airWeight) || float.IsInfinity(airWeight))
            throw new System.ArgumentOutOfRangeException(nameof(airWeight), "Air weight must be finite and positive.");
    }
}

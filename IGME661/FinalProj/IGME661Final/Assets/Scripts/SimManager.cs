using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Owns simulation commands, validation, startup, and user-facing status.
/// Generator builds the island; IslandUI presents commands; CameraController owns the view.
/// </summary>
[RequireComponent(typeof(IslandCreationAnimation))]
public class SimManager : MonoBehaviour
{
    [SerializeField] private Generator generator;
    [SerializeField] private CameraController viewer;
    private IslandCreationAnimation creationAnimation;

    public GenSettings Settings { get; private set; }
    public bool HasIsland => generator != null && generator.Grid != null;
    public bool IsBusy { get; private set; }
    public bool HasError { get; private set; }
    public string Status { get; private set; } = "Choose your settings, then generate an island.";
    public event Action Changed;

    /// <summary>
    /// Caches assigned scene dependencies before UI Start methods read them.
    /// </summary>
    private void Awake()
    {
        if (generator == null || viewer == null)
        {
            ReportError("Assign the Generator and viewer camera in SimManager.");
            enabled = false;
            return;
        }
        Settings = generator.GetComponent<GenSettings>();
        creationAnimation = GetComponent<IslandCreationAnimation>();
    }

    /// <summary>
    /// Honors the original startup option with one owner of initial generation.
    /// </summary>
    private void Start()
    {
        if (generator.GenerateOnStart) GenerateIsland();
    }

    /// <summary>
    /// Applies UI values without changing the current island until generation succeeds.
    /// </summary>
    public bool TryApplySettings(int width, int depth, int layers, int seed, float airWeight,
        int grass, int sand, int trees, int decorationSeed)
    {
        if (IsBusy || Settings == null) return false;
        try
        {
            if (layers < 1 || layers == int.MaxValue)
                throw new ArgumentException("Use at least one terrain layer.");

            // One extra Y cell supplies the empty ceiling required by the model
            Settings.Configure(new Vector3Int(width, layers + 1, depth), layers, seed, airWeight, grass, sand, trees, decorationSeed);
            return true;
        }
        catch (ArgumentException exception)
        {
            ReportError(exception.Message);
            return false;
        }
    }

    /// <summary>
    /// Creates the first island; rebuilding an existing one is a separate action
    /// </summary>
    public void GenerateIsland()
    {
        if (!IsBusy && !HasIsland && Settings != null) StartCoroutine(BuildIsland());
    }

    /// <summary>
    /// Rebuilds from the current seed and settings, replacing the old island on success.
    /// </summary>
    public void RegenerateIsland()
    {
        if (!IsBusy && Settings != null) StartCoroutine(BuildIsland());
    }

    /// <summary>
    /// Clears the rendered island and restores the initial UI state.
    /// </summary>
    public void ClearIsland()
    {
        if (IsBusy || generator == null) return;
        generator.Clear();
        viewer.ClearIsland();
        SetStatus("Island cleared. Ready to create another.");
    }

    /// <summary>
    /// Suggests an editable island seed; the separate decoration seed is left alone.
    /// </summary>
    public int NewSeed() => UnityEngine.Random.Range(0, int.MaxValue);

    /// <summary>
    /// Frames the entire island, including its decorations.
    /// </summary>
    public void ResetView()
    {
        if (HasIsland && !IsBusy) viewer.FrameIsland(generator.WorldBounds);
    }

    /// <summary>
    /// Reserves the control dock's screen area so the island stays visible beside it.
    /// </summary>
    public void SetViewerInset(float leftFraction)
    {
        if (viewer != null) viewer.SetViewport(new Rect(leftFraction, 0, 1 - leftFraction, 1));
    }

    /// <summary>
    /// Shows input or generation failures without throwing from a UI callback.
    /// </summary>
    public void ReportError(string message) => SetStatus(message, true);

    /// <summary>
    /// Lets the busy state render before synchronous generation begins.
    /// </summary>
    private IEnumerator BuildIsland()
    {
        IsBusy = true;
        SetStatus("Growing your island...");
        yield return null;

        // A failed solve preserves the previous island instead of leaving an empty view.
        bool success = generator.TryGenerate(out string error, startHidden: true);
        if (success)
        {
            viewer.FrameIsland(generator.WorldBounds);
            SetStatus("Assembling your island...");
            creationAnimation.Play(generator.Grid, generator.GeneratedRoot);

            // A stopped Unity coroutine need not release another coroutine yielding
            // its handle. The explicit state also completes when the reveal is disabled.
            while (creationAnimation.IsPlaying) yield return null;
            IsBusy = false;
            SetStatus(ReadyStatus());
        }
        else { IsBusy = false; ReportError(error); }
    }

    /// <summary>
    /// Describes the completed island after either normal animation or an interrupted reveal.
    /// </summary>
    private string ReadyStatus() => $"Island ready\nIsland seed " +
        $"{generator.SolvedSeed}\nDecor seed {Settings.DecorationSeed}\n{Settings.Size.x} x " +
        $"{Settings.Size.z} cells / {Settings.PeakHeight} layers";

    /// <summary>
    /// Releases the busy state and settles any animation if the simulation is disabled
    /// </summary>
    private void OnDisable()
    {
        StopAllCoroutines();
        if (creationAnimation != null) creationAnimation.Finish();
        if (IsBusy)
        {
            IsBusy = false;
            SetStatus(HasIsland ? ReadyStatus() : "Generation stopped.");
        }
    }

    /// <summary>
    /// Publishes infrequent state changes without per-frame UI polling
    /// </summary>
    private void SetStatus(string message, bool error = false)
    {
        Status = message;
        HasError = error;
        Changed?.Invoke();
    }
}

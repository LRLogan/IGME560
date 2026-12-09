using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Presents simulation settings and commands. All generation decisions and status
/// belong to SimManager; this component only reads fields and updates UI state.
/// </summary>
public sealed class IslandUI : MonoBehaviour
{
    [SerializeField] private SimManager simulation;
    [SerializeField] private RectTransform dock;
    [SerializeField] private CanvasGroup settingsGroup;
    [SerializeField] private TMP_InputField width, depth, layers, seed, decorationSeed, airWeight, grass, sand, trees;
    [SerializeField] private UnityEngine.UI.Button generate, regenerate, clear, resetView, newSeed;
    [SerializeField] private TMP_Text status;
    [SerializeField] private Color statusColor = new Color(.19f, .32f, .29f);
    [SerializeField] private Color errorColor = new Color(.65f, .18f, .12f);
    [Tooltip("Optional hook for a button-click sound or other feedback.")]
    [SerializeField] private UnityEvent onAction = new UnityEvent();
    private bool viewportUpdateQueued;

    /// <summary>Registers command listeners once per enable, with matching cleanup on disable.</summary>
    private void OnEnable()
    {
        if (simulation == null) return;
        simulation.Changed += Refresh;
        Canvas.willRenderCanvases += UpdateViewport;
        generate.onClick.AddListener(Generate);
        regenerate.onClick.AddListener(Regenerate);
        clear.onClick.AddListener(Clear);
        resetView.onClick.AddListener(ResetView);
        newSeed.onClick.AddListener(NewSeed);
        QueueViewportUpdate();
    }

    /// <summary>Loads the scene's actual settings after SimManager has cached its dependencies.</summary>
    private void Start()
    {
        if (simulation.Settings == null) { Refresh(); return; }
        GenSettings settings = simulation.Settings;
        width.text = settings.Size.x.ToString(CultureInfo.InvariantCulture);
        depth.text = settings.Size.z.ToString(CultureInfo.InvariantCulture);
        layers.text = settings.PeakHeight.ToString(CultureInfo.InvariantCulture);
        seed.text = settings.Seed.ToString(CultureInfo.InvariantCulture);
        decorationSeed.text = settings.DecorationSeed.ToString(CultureInfo.InvariantCulture);
        airWeight.text = settings.AirWeight.ToString("0.###", CultureInfo.InvariantCulture);
        grass.text = settings.MaxDecorationsPerTile.ToString(CultureInfo.InvariantCulture);
        sand.text = settings.SandDecorationsPerTile.ToString(CultureInfo.InvariantCulture);
        trees.text = settings.TreesPerTile.ToString(CultureInfo.InvariantCulture);
        Refresh();
        QueueViewportUpdate();
    }

    /// <summary>Removes only this presenter's listeners so re-enabling cannot duplicate commands.</summary>
    private void OnDisable()
    {
        if (simulation == null) return;
        simulation.Changed -= Refresh;
        Canvas.willRenderCanvases -= UpdateViewport;
        generate.onClick.RemoveListener(Generate);
        regenerate.onClick.RemoveListener(Regenerate);
        clear.onClick.RemoveListener(Clear);
        resetView.onClick.RemoveListener(ResetView);
        newSeed.onClick.RemoveListener(NewSeed);
        viewportUpdateQueued = false;
    }

    /// <summary>Parses all fields before applying anything, keeping bad input out of generation.</summary>
    private bool ApplyInputs()
    {
        if (!int.TryParse(width.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int w)
            || !int.TryParse(depth.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int d)
            || !int.TryParse(layers.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int h)
            || !int.TryParse(seed.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int s)
            || !int.TryParse(decorationSeed.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ds)
            || !int.TryParse(grass.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int g)
            || !int.TryParse(sand.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int a)
            || !int.TryParse(trees.text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int t))
        {
            simulation.ReportError("Use whole numbers for size, layers, seeds, and decoration counts.");
            return false;
        }
        if (!float.TryParse(airWeight.text, NumberStyles.Float, CultureInfo.InvariantCulture, out float weight))
        {
            simulation.ReportError("Enter a number for air weight, such as 1.4.");
            return false;
        }
        return simulation.TryApplySettings(w, d, h, s, weight, g, a, t, ds);
    }

    /// <summary>Applies the draft values and requests initial generation.</summary>
    private void Generate() { onAction.Invoke(); if (ApplyInputs()) simulation.GenerateIsland(); }

    /// <summary>Applies the draft values and requests replacement of the current island.</summary>
    private void Regenerate() { onAction.Invoke(); if (ApplyInputs()) simulation.RegenerateIsland(); }

    /// <summary>Clears through the simulation owner.</summary>
    private void Clear() { onAction.Invoke(); simulation.ClearIsland(); }

    /// <summary>Restores a framed view without changing terrain or the draft values.</summary>
    private void ResetView() { onAction.Invoke(); simulation.ResetView(); }

    /// <summary>Changes only the draft island seed, leaving the decoration seed independently editable.</summary>
    private void NewSeed() { onAction.Invoke(); seed.text = simulation.NewSeed().ToString(CultureInfo.InvariantCulture); }

    /// <summary>Derives button availability and feedback from the authoritative simulation state.</summary>
    private void Refresh()
    {
        bool ready = !simulation.IsBusy && simulation.Settings != null;
        settingsGroup.interactable = ready;
        generate.interactable = ready && !simulation.HasIsland;
        regenerate.interactable = clear.interactable = resetView.interactable = ready && simulation.HasIsland;
        newSeed.interactable = ready;
        status.text = simulation.Status;
        status.color = simulation.HasError ? errorColor : statusColor;
    }

    /// <summary>Schedules one viewport refresh after a resolution or layout change.</summary>
    private void OnRectTransformDimensionsChange() => QueueViewportUpdate();

    /// <summary>Coalesces resize notifications; Canvas shutdown can also send these callbacks.</summary>
    private void QueueViewportUpdate() => viewportUpdateQueued = true;

    /// <summary>After Canvas scaling, reserves the dock's width once per resize, with no teardown coroutine.</summary>
    private void UpdateViewport()
    {
        if (!viewportUpdateQueued || !Application.isPlaying || dock == null || !gameObject.activeInHierarchy) return;
        viewportUpdateQueued = false;
        Vector3 edge = dock.TransformPoint(new Vector3(dock.rect.xMax, 0, 0));
        float fraction = RectTransformUtility.WorldToScreenPoint(null, edge).x / Mathf.Max(1, Screen.width);
        simulation.SetViewerInset(Mathf.Clamp(fraction, 0, .8f));
    }
}

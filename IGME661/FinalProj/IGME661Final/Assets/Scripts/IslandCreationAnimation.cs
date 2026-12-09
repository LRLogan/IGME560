using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reveals a finished island by dropping its terrain first, then its decorations.
/// Play is the entry point; this component only changes visibility and position.
/// </summary>
[DisallowMultipleComponent]
public sealed class IslandCreationAnimation : MonoBehaviour
{
    [Tooltip("World-space height above each object's final position.")]
    [SerializeField, Min(0)] private float dropHeight = 6f;
    [Tooltip("Average fall speed in world units per second, before applying the curve.")]
    [SerializeField, Min(.01f)] private float fallSpeed = 12f;
    [Tooltip("Time over which starts are staggered in each phase, independent of object count.")]
    [SerializeField, Min(0)] private float cascadeDuration = .6f;
    [Tooltip("Normalized time to landing progress. Values outside 0..1 allow overshoot.")]
    [SerializeField] private AnimationCurve fallCurve = AnimationCurve.EaseInOut(0, 0, 1, 1);

    private readonly List<Drop> tiles = new List<Drop>();
    private readonly List<Drop> decorations = new List<Drop>();
    private Transform root;
    private Coroutine running;
    public bool IsPlaying { get; private set; }

    /// <summary>Preserves the exact landing pose and original visibility of one instance.</summary>
    private readonly struct Drop
    {
        public readonly Transform Target;
        public readonly Vector3 Position;
        public readonly bool WasActive;

        public Drop(Transform target)
        {
            Target = target;
            Position = target.position;
            WasActive = target.gameObject.activeSelf;
        }
    }

    /// <summary>
    /// Animates Generator's completed hierarchy. Terrain instances are direct children
    /// in non-air grid-cell order; any following children are decoration containers.
    /// IsPlaying stays true until both phases finish, or Finish settles the reveal early.
    /// </summary>
    public void Play(WFCGrid grid, Transform islandRoot)
    {
        if (grid == null) throw new ArgumentNullException(nameof(grid));
        if (islandRoot == null) throw new ArgumentNullException(nameof(islandRoot));
        Finish();

        // The renderer and grid share this order (X, then Z, then Y), which also
        // makes lower terrain start first without sorting or parsing object names.
        int tileCount = 0;
        for (int cell = 0; cell < grid.CellCount; cell++)
            if (grid.GetTile(grid.GetPosition(cell)) != IslandShape.Air) tileCount++;
        if (islandRoot.childCount < tileCount)
            throw new ArgumentException("The island root is missing terrain instances.", nameof(islandRoot));

        root = islandRoot;
        for (int i = 0; i < tileCount; i++) tiles.Add(new Drop(root.GetChild(i)));
        for (int i = tileCount; i < root.childCount; i++)
            foreach (Transform decoration in root.GetChild(i)) decorations.Add(new Drop(decoration));

        if (!isActiveAndEnabled) { Restore(); return; }
        // Prepare every instance synchronously before exposing the root. Even
        // a nested coroutine's first frame cannot flash the completed island.
        root.gameObject.SetActive(false);
        Prepare(tiles);
        Prepare(decorations);
        root.gameObject.SetActive(true);
        IsPlaying = true;
        running = StartCoroutine(Sequence());
    }

    /// <summary>Stops a reveal and places every surviving instance at its final pose.</summary>
    public void Finish()
    {
        if (running != null) StopCoroutine(running);
        running = null;
        Restore();
    }

    /// <summary>Hides each instance until its turn, with only its world Y offset changed.</summary>
    private void Prepare(List<Drop> group)
    {
        foreach (Drop drop in group)
        {
            drop.Target.gameObject.SetActive(false);
            drop.Target.position = drop.Position + Vector3.up * dropHeight;
        }
    }

    /// <summary>Waits for all terrain to land before any decoration can become visible.</summary>
    private IEnumerator Sequence()
    {
        try
        {
            yield return Animate(tiles);
            yield return Animate(decorations);
        }
        finally { running = null; Restore(); }
    }

    /// <summary>Runs one staggered phase with a single timeline, rather than one coroutine per prop.</summary>
    private IEnumerator Animate(List<Drop> group)
    {
        if (group.Count == 0) yield break;
        float duration = Mathf.Max(.001f, dropHeight / Mathf.Max(.01f, fallSpeed));
        float spread = group.Count > 1 ? Mathf.Max(0, cascadeDuration) : 0;
        for (float elapsed = 0; elapsed < spread + duration; elapsed += Time.deltaTime)
        {
            for (int i = 0; i < group.Count; i++)
            {
                Drop drop = group[i];
                float start = spread * i / Mathf.Max(1, group.Count - 1);
                if (drop.Target == null || elapsed < start) continue;
                if (drop.WasActive && !drop.Target.gameObject.activeSelf) drop.Target.gameObject.SetActive(true);
                float t = Mathf.Clamp01((elapsed - start) / duration);
                float progress = fallCurve == null ? t : fallCurve.Evaluate(t);
                drop.Target.position = Vector3.LerpUnclamped(drop.Position + Vector3.up * dropHeight, drop.Position, progress);
            }
            yield return null;
        }
        Land(group);
    }

    /// <summary>Snaps precisely to the cached targets, even if a custom curve ends away from one.</summary>
    private static void Land(List<Drop> group)
    {
        foreach (Drop drop in group)
            if (drop.Target != null)
            {
                drop.Target.position = drop.Position;
                drop.Target.gameObject.SetActive(drop.WasActive);
            }
    }

    /// <summary>Idempotent cleanup for normal completion, interruption, and destroyed islands.</summary>
    private void Restore()
    {
        Land(tiles);
        Land(decorations);
        tiles.Clear();
        decorations.Clear();
        if (root != null) root.gameObject.SetActive(true);
        root = null;
        IsPlaying = false;
    }

    /// <summary>Never leaves a partially revealed island when this component or its object is disabled.</summary>
    private void OnDisable() => Finish();
}

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Temporary scene authoring and focused seed-independence checks, removed from Assets afterward.
[InitializeOnLoad]
public static class SeedSceneChecks
{
    const string Folder = "Temp/DecorationSeedChecks/";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static int waitFrame, checks;
    static string terrain, originalDecorations, variedDecorations;
    static int Stage { get => SessionState.GetInt("DecorationSeedChecks.Stage", 0); set => SessionState.SetInt("DecorationSeedChecks.Stage", value); }
    static Scene Scene => SceneManager.GetSceneByPath("Assets/Scenes/Generator.unity");
    static T Find<T>() where T : Component => Scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).Single();

    static SeedSceneChecks()
    {
        EditorApplication.delayCall += Setup;
        EditorApplication.update += Tick;
        Application.logMessageReceived += (message, stack, type) =>
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                File.AppendAllText(Folder + "console-errors.txt", message + "\n" + stack + "\n");
        };
    }

    static void Setup()
    {
        if (!File.Exists(Folder + "setup.request")) return;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += Setup; return; }
        if (EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying = false; EditorApplication.delayCall += Setup; return; }
        try
        {
            Scene previous = SceneManager.GetActiveScene();
            SessionState.SetString("DecorationSeedChecks.PreviousScene", previous.path);
            if (!Scene.isLoaded) EditorSceneManager.OpenScene("Assets/Scenes/Generator.unity", OpenSceneMode.Additive);
            SceneManager.SetActiveScene(Scene);
            if (Scene.isDirty) EditorSceneManager.SaveScene(Scene, Folder + "BeforeSceneUpdate.unity", true);
            IslandUI ui = Find<IslandUI>();
            var serialized = new SerializedObject(ui);
            if (serialized.FindProperty("decorationSeed").objectReferenceValue == null)
            {
                Transform layersGroup = Get<TMP_InputField>(ui, "layers").transform.parent;
                var clone = UnityEngine.Object.Instantiate(layersGroup.gameObject, layersGroup.parent, false);
                clone.name = "DecorationSeedGroup"; clone.transform.SetSiblingIndex(layersGroup.GetSiblingIndex());
                TMP_InputField input = clone.GetComponentInChildren<TMP_InputField>();
                input.name = "DecorationSeedInput";
                TMP_Text caption = clone.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "LayersLabel");
                caption.name = "DecorationSeedLabel"; caption.text = "Decoration seed";
                serialized.FindProperty("decorationSeed").objectReferenceValue = input;
                serialized.ApplyModifiedPropertiesWithoutUndo();

                // Reuse the existing rows: all three dimensions together, then
                // decoration seed beside air weight. The dock keeps its current height.
                layersGroup.SetParent(Get<TMP_InputField>(ui, "width").transform.parent.parent, false);
                layersGroup.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "LayersLabel").text = "Layers";
                ui.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "WidthLabel").text = "Width";
                ui.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "DepthLabel").text = "Depth";
                ui.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "SeedLabel").text = "Island seed";
                ui.GetComponentsInChildren<TMP_Text>().Single(t => t.name == "SeedHint").text = "Same seeds + values = the same island.";

                // One-time migration preserves this scene's existing decoration
                // layout. Future changes to the island seed never update this value.
                GenSettings settings = Find<GenSettings>();
                var values = new SerializedObject(settings);
                values.FindProperty("decorationSeed").intValue = settings.Seed;
                values.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorSceneManager.MarkSceneDirty(Scene); EditorSceneManager.SaveScene(Scene);
            File.Delete(Folder + "setup.request");
            File.WriteAllText(Folder + "setup.json", "{\"saved\":true,\"fieldWired\":true}");
            Stage = 1;
            var gameType = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEditor.GameView")).First(t => t != null);
            EditorWindow.GetWindow(gameType).Focus();
            EditorApplication.isPlaying = true; EditorApplication.isPaused = false;
        }
        catch (Exception error) { Fail(error); }
    }

    static void Tick()
    {
        if (Stage == 0 || EditorApplication.isCompiling) return;
        try
        {
            if (!EditorApplication.isPlaying)
            {
                if (Stage == 6)
                {
                    Scene previous = SceneManager.GetSceneByPath(SessionState.GetString("DecorationSeedChecks.PreviousScene", ""));
                    if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                    File.WriteAllText(Folder + "finished.json", "{\"stoppedPlayMode\":true}"); Stage = 0;
                }
                return;
            }
            EditorApplication.QueuePlayerLoopUpdate();
            var sim = Find<SimManager>(); var ui = Find<IslandUI>(); var generator = Find<Generator>();
            if (sim.Settings == null || sim.IsBusy || Time.frameCount < waitFrame || (Stage == 1 && !sim.HasIsland)) return;
            switch (Stage)
            {
                case 1:
                    Check(Get<TMP_InputField>(ui, "decorationSeed").text == sim.Settings.DecorationSeed.ToString(), "UI did not load decoration seed");
                    terrain = Terrain(generator.Grid); originalDecorations = Decorations(generator);
                    Check(originalDecorations.Length > 0, "No decorations to compare");
                    Get<TMP_InputField>(ui, "decorationSeed").text = int.MinValue.ToString();
                    Click(ui, "regenerate"); Stage = 2; waitFrame = Time.frameCount + 3; break;
                case 2:
                    Check(!sim.HasError && sim.Settings.DecorationSeed == int.MinValue, "UI did not apply a signed decoration seed");
                    Check(Terrain(generator.Grid) == terrain, "Decoration seed changed terrain");
                    variedDecorations = Decorations(generator);
                    Check(variedDecorations != originalDecorations, "Decoration seed did not change placement");
                    Click(ui, "regenerate"); Stage = 3; waitFrame = Time.frameCount + 3; break;
                case 3:
                    Check(Terrain(generator.Grid) == terrain && Decorations(generator) == variedDecorations, "Same seeds were not repeatable");
                    Click(ui, "newSeed");
                    Check(Get<TMP_InputField>(ui, "decorationSeed").text == int.MinValue.ToString(), "New island seed changed decoration seed");
                    Get<TMP_InputField>(ui, "seed").text = sim.Settings.Seed.ToString();
                    WFCGrid previous = generator.Grid;
                    Get<TMP_InputField>(ui, "decorationSeed").text = ""; Click(ui, "regenerate");
                    Check(sim.HasError && generator.Grid == previous && sim.Settings.DecorationSeed == int.MinValue, "Invalid seed replaced the island or settings");
                    Get<TMP_InputField>(ui, "decorationSeed").text = Find<GenSettings>().Seed.ToString();
                    Click(ui, "regenerate"); Stage = 4; waitFrame = Time.frameCount + 3; break;
                case 4:
                    Check(!sim.HasError && Terrain(generator.Grid) == terrain && Decorations(generator) == originalDecorations, "Restoring seeds did not restore the original output");
                    Canvas.ForceUpdateCanvases();
                    foreach (TMP_Text text in ui.GetComponentsInChildren<TMP_Text>())
                        if (text.name != "Value" && text.name != "Placeholder") Check(!text.isTextOverflowing, "UI text overflow: " + text.name);
                    ScreenCapture.CaptureScreenshot(Folder + "decoration-seed-ui.png");
                    Stage = 5; waitFrame = Time.frameCount + 3; break;
                case 5:
                    File.WriteAllText(Folder + "validation.json", "{\"passed\":true,\"checks\":" + checks + ",\"terrainUnchanged\":true,\"decorationsVaried\":true,\"repeatable\":true}");
                    Stage = 6; EditorApplication.isPlaying = false; break;
            }
        }
        catch (Exception error) { Fail(error); }
    }

    static string Terrain(WFCGrid grid) => string.Join(",", Enumerable.Range(0, grid.CellCount).Select(i => grid.GetTile(grid.GetPosition(i))));
    static string Decorations(Generator generator)
    {
        Transform root = generator.transform.Cast<Transform>().Single(t => t.name == "Generated Island" && t.gameObject.activeSelf).Find("Decorations");
        return root == null ? "" : string.Join("\n", root.Cast<Transform>().Select(t => t.name + t.localPosition.ToString("F6") + t.localRotation.ToString("F6") + t.localScale.ToString("F6")));
    }
    static T Get<T>(object target, string field) => (T)target.GetType().GetField(field, Flags).GetValue(target);
    static void Click(IslandUI ui, string field) => Get<UnityEngine.UI.Button>(ui, field).onClick.Invoke();
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
    static void Fail(Exception error)
    {
        File.WriteAllText(Folder + "error.txt", error.ToString()); Stage = 0; EditorApplication.isPlaying = false;
    }
}

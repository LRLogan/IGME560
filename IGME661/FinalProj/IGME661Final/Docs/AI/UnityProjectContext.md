# Unity project context

<!-- unity-onboarding:generated:start -->

Last inspected: December 7, 2026. Project root: `FinalProj/IGME661Final`. Base commit: `0427197` (with existing working-tree changes).

## Confirmed environment

- Unity **6000.3.19f1**, revision `7689f4515d75` (`ProjectSettings/ProjectVersion.txt`).
- Universal Render Pipeline **17.3.0**, with an assigned pipeline asset (`Packages/manifest.json`, `ProjectSettings/GraphicsSettings.asset`).
- Input System **1.19.0**, active input handler 1 (`ProjectSettings/ProjectSettings.asset`). No first-party input behavior yet.
- Unity Test Framework **1.6.0** installed. No first-party test assemblies or CI found. The former parent-directory `Tests/WfcChecks` harness has been removed from the workspace. Refinement was checked with a temporary standalone .NET harness under the ignored `Temp/RefinementChecks` directory.
- Navigation, Timeline, uGUI, Visual Scripting, and Multiplayer Center are installed. No confirmed first-party networking, navigation, persistence, or UI behavior.

## Structure and conventions

- `Assets/Scripts`: originally empty `Generator`, `GenSettings`, `SimManager`, `Utils`, `WFCGrid`, and `WaveFunctionCollapse` starters. The WFC implementation extends these roles with `WFCRules`, `IslandShape`, and now `IslandRefinement`; see `Docs/WFC.md`.
- Scripts use global classes, PascalCase types/methods, braces on separate lines, and XML summaries. New Inspector fields use private `[SerializeField]` fields and read-only properties.
- No first-party assembly definitions found; scripts compile into the default runtime assembly. Existing tutorial editor scripts live under `Assets/TutorialInfo/Scripts/Editor`.
- `Assets/Scenes`: `Generator`, `Tiles`, and `SampleScene`. The current `Generator.unity` has a Generator object with Generator/GenSettings components, a SimManager object, camera, and directional light. Its existing scene changes were preserved. Only `SampleScene` is enabled in `ProjectSettings/EditorBuildSettings.asset`.
- `Assets/Palmov Island` contains imported third-party art and demonstration scenes. Other asset roots include imported models, prefabs, materials, settings, and textures. Avoid treating vendor scenes/scripts as first-party architecture.
- First-party architecture is a small MonoBehaviour bridge around plain C# generation logic. No singleton, framework, scene loader, or composition system was found. `SimManager` and `Utils` are still unused placeholders.
- Generation now runs WFC, grows raised regions into terraces with flat 2×2 cores, rejects diagonal-only coast contacts, rebuilds/validates the 3D wave, and checks connectivity. Horizontal Ground–Air pairs permit cliffs. Refinement rules live in one concrete class with explicit method calls; the generalized solver is unchanged.

## Tooling, validation, and constraints

- Unity CLI is installed. `unity status --format json` reports no Editor with the Pipeline bridge. `com.unity.pipeline` and Unity MCP packages are absent from the manifest; no Unity connector tools are exposed in this session. Running Editor processes exist, so this is a connectivity limitation, not evidence that Unity is closed.
- Installed Editor managed libraries and .NET SDK 10 allow standalone compilation and logic execution. Prefab appearance and Play Mode integration remain unverified until run in Unity.
- On December 7, an existing unrelated edit was present in `Assets/Scenes/Generator.unity`; preserve it. Earlier tile-scene and imported-material edits are no longer pending. No `AGENTS.md` was found in the workspace.
- Keep the implementation small, focused on one detailed island, and independent of unfinished tile art. No packages, project settings, scenes, or imported assets need modification for this foundation.
- Target platform intent and final prefab dimensions/pivots are unknown. The generated solution names StandaloneWindows64, but that is not a declared product requirement.
- Git metadata was inaccessible inside the sandbox; outside-sandbox status and base commit were inspected.

Sources inspected: first-party scripts and their metadata; `Packages/manifest.json` and lockfile; project version, input, graphics, and build settings; scene names and `Generator.unity`; generated project file for compiler/library paths; Unity CLI status. Generated caches and third-party assets were not architecture-audited.

<!-- unity-onboarding:generated:end -->

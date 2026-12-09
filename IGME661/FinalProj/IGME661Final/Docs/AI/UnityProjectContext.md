# Unity project context

<!-- unity-onboarding:generated:start -->

Last inspected: December 8, 2026. Project root: `FinalProj/IGME661Final`. Base commit: `daa0924` (with current working-tree changes).

## Confirmed environment

- Unity **6000.3.19f1**, revision `7689f4515d75` (`ProjectSettings/ProjectVersion.txt`).
- Universal Render Pipeline **17.3.0**, with an assigned pipeline asset (`Packages/manifest.json`, `ProjectSettings/GraphicsSettings.asset`).
- Input System **1.19.0**, active input handler 1 (`ProjectSettings/ProjectSettings.asset`). User-added `Assets/Scripts/CameraController.cs` now uses InputAction callbacks for movement, rotation, and zoom.
- Unity Test Framework **1.6.0** installed. No first-party test assemblies or CI found. The former parent-directory `Tests/WfcChecks` harness has been removed from the workspace. Current layer rules were checked with a temporary standalone .NET harness and geometry renders under ignored `Temp/LayerChecks`; the older `Temp/RefinementChecks` tests describe the previous rules.
- Navigation, Timeline, uGUI, Visual Scripting, and Multiplayer Center are installed. No confirmed first-party networking, navigation, persistence, or UI behavior.

## Structure and conventions

- `Assets/Scripts`: originally empty `Generator`, `GenSettings`, `SimManager`, `Utils`, `WFCGrid`, and `WaveFunctionCollapse` starters. Implementation extends these roles with `WFCRules`, `IslandShape`, `IslandRefinement`, `IslandRamps`, and `IslandDecorations`; see `Docs/WFC.md`. CameraController is separate user code.
- Scripts use global classes, PascalCase types/methods, braces on separate lines, and XML summaries. New Inspector fields use private `[SerializeField]` fields and read-only properties.
- No first-party assembly definitions found; scripts compile into the default runtime assembly. Existing tutorial editor scripts live under `Assets/TutorialInfo/Scripts/Editor`.
- `Assets/Scenes`: `Generator`, `Tiles`, and `SampleScene`. The current `Generator.unity` has a Generator object with Generator/GenSettings components, a SimManager object, camera, and directional light. Its existing scene changes were preserved. Only `SampleScene` is enabled in `ProjectSettings/EditorBuildSettings.asset`.
- `Assets/Palmov Island` contains imported third-party art and demonstration scenes. Other asset roots include imported models, prefabs, materials, settings, and textures. Avoid treating vendor scenes/scripts as first-party architecture.
- First-party architecture is a small MonoBehaviour bridge around plain C# generation logic. No singleton, framework, scene loader, or composition system was found. `SimManager` and `Utils` are still unused placeholders.
- Generation runs WFC then plans distinct nested terraces: a small summit, reserved exposed lower areas, and 2×2 raised landings. Main-landmass cleanup removes detached islets and enclosed pits. Connected upper layers and one-cell aprons prevent deep interior drops; sea-facing cliffs remain allowed. Shape validation, coast topology, 3D model validation, and connectivity precede rendering. Valid layouts remain unchanged on repeated refinement. The generalized solver is unchanged.
- `Assets/Prefabs/GridTiles` now supplies flat grass, flat sand, and stairs. Generator scene settings reference them. Generator preserves authored -90 X / scale 100 transforms and places their bottom-centered unit bounds at cell floors. `IslandRamps` selects exposed one-level connections with flat landings, with at most one per elevation by default. `GenSettings` exposes independent ground/grass/sand/ramp slots, ramp count, yaw correction, and pivot offset. Source prefab materials remain intact unless explicitly overridden.
- Decoration placement follows terrain and stairs, in the order Large, Coastal, Tree, Sand, Grass. GenSettings exposes five prefab lists, independent grass/sand/tree densities, map-wide large/coastal caps, coastal range/height, shared attempt budget, and spacing. Grass and trees use grass tiles; sand props use the lowest sand layer; large props use flat land; coastal props use empty ocean columns, including outside-grid cells within range. Shared bounds reject overlaps across categories and terrain; stairs/landings stay clear. The Generator scene's initially empty category lists were configured from the matching supplied decoration folders through Unity, preserving existing nonempty lists. No prefab assets were modified.

## Tooling, validation, and constraints

- Unity CLI is installed. `unity status --format json` reports no Editor with the Pipeline bridge. `com.unity.pipeline` and Unity MCP packages are absent from the manifest; no Unity connector tools are exposed in this session. Running Editor processes exist, so this is a connectivity limitation, not evidence that Unity is closed.
- Installed Editor managed libraries and .NET SDK 10 allow standalone compilation and logic execution. GridTiles integration was also validated in the running Unity Editor through temporary Editor scripts: the configured scene generated 42 actual prefab tiles and two valid stairs, with correct mesh identities and unit-cell bounds and no recorded errors. The prior active scene was restored. No native CLI bridge was installed; temporary inspection scripts were removed after verification.
- Latest category work modifies GenSettings, IslandDecorations, documentation, and Generator scene category assignments. User prefab moves and additions (including Large/coastal/forest trees/grass/sand folders), Tiles scene edits, camera/input/water setup, and terrain generation are preserved. No `AGENTS.md` was found in the workspace.
- Decoration checks used a temporary .NET harness under ignored `Temp/DecorationChecks`, referencing the installed Unity Input System assembly for CameraController. Forty generated islands passed overlap checks. A temporary Unity helper scene validated actual synthetic renderer/collider bounds, multiple props per tile, and repeatability, then was closed without saving. The helper scripts were removed after validation.
- Category checks under ignored `Temp/CategoryChecks` passed 50 generated islands plus 12 Unity synthetic category layouts. They verified restrictions, density, first-placement priority, caps, offshore positions, collisions, repeatability, and disabling grass independently. The actual scene prefabs also passed a bounds/eligibility check. All temporary helper scripts/scenes were removed; only the intended category references and density defaults were saved in the Generator scene.
- Keep the implementation small, focused on one detailed island, and independent of unfinished tile art. No packages, project settings, scenes, or imported assets need modification for this foundation.
- Target platform intent and final prefab dimensions/pivots are unknown. The generated solution names StandaloneWindows64, but that is not a declared product requirement.
- Git metadata was inaccessible inside the sandbox; outside-sandbox status and base commit were inspected.

Sources inspected: first-party scripts and their metadata; `Packages/manifest.json` and lockfile; project version, input, graphics, and build settings; scene names and `Generator.unity`; generated project file for compiler/library paths; Unity CLI status. Generated caches and third-party assets were not architecture-audited.

<!-- unity-onboarding:generated:end -->

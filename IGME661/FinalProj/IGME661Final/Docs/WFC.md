# Small 3D WFC island foundation

## Run it

1. Open this project in Unity **6000.3.19f1** and open `Assets/Scenes/Generator.unity`.
2. The existing **Generator** object's **GenSettings** component is wired to the assets in `Assets/Prefabs/GridTiles`. For another scene, add **Generator** to an empty object; Unity also adds **GenSettings**, whose Reset callback supplies the included prefabs. For an existing settings component, its context menu **Use GridTiles Prefabs** restores those assignments.
3. Enter Play Mode. SimManager generates and reveals the island, then frames it beside the controls.
4. Change the UI values and press **Regenerate** for another result. Disable **Generate On Start** to begin with an empty view and use **Generate** instead.

The supplied prefabs are used directly; there is no debug cube fallback. SimManager coordinates generation, the viewer, and the creation animation. Generation is synchronous and intended for small grids, not large worlds.

Supported island sizes are **2 × 1 × 2 through 10 × 4 × 10**, in **Width × Layers × Depth** order. Width and depth bound the island's land envelope; they no longer include a mandatory ocean border. The default is 9 × 3 × 9. Internally the grid has one additional empty Y cell, making that default grid 9 × 4 × 9. GenSettings' Size field retains this internal Y convention; Peak Height and the UI's Layers field count occupied terrain levels. A 5 × 3 × 5 island is valid.

The generated island is centered around world X/Z = 0 with its base at world Y = 0, independently of the Generator object's position. All cells are cubes of **Cell Size** local units; keep the generator transform uniformly scaled. Air is empty space, including water columns. Decorations are optional.

**GenSettings** exposes these independent terrain prefab slots:

| Setting | Included asset | Used for |
| --- | --- | --- |
| Ground Prefab | `FlatSandTile` | Solid buried cells; replace when a separate ground tile is available. |
| Surface Prefab | `FlatGrassTile` | Exposed flat surfaces above the beach layer. |
| Sand Prefab | `FlatSandTile` | Exposed flat cells at the lowest elevation. |
| Ramp Prefab | `GrassRampTile` | Exposed one-level stairs outside the path. |
| Path Prefab | `Flat path` | Flat surfaces selected by the path WFC pass. |
| Path Ramp Prefab | `Ramp Path` | Stairs selected by the path WFC pass. |

The supplied GridTiles prefabs occupy a unit cube after their authored **-90° X rotation and scale 100**, with a bottom-centered pivot. The generator preserves those transforms, replaces their saved scene positions, and multiplies their scale by **Cell Size**. It places cells at their floor height, avoiding the half-cell offset used by the old debug cubes. Replacement prefabs should likewise occupy a unit cell at their authored scale. **Prefab Offset** adjusts for another pivot; for example `(0, 0.5, 0)` accommodates a centered unit cube.

The imported prefab materials are preserved unless the optional Ground Material or Surface Material override is set. Surface Material also applies to sand and ordinary stairs. Path tiles always keep their authored materials so their paving remains visible. Clearing an override returns to the prefab's own material slots. Coast corners, decorative tiles, and specialized cliff meshes remain future additions.

## Stair attachment

`IslandRamps.Plan` runs after terrain refinement and before rendering. It selects up to **Ramps Per Level** stairs at each elevation; zero disables them. A stair replaces the **upper** surface cell of a one-level transition. Behind its low end must be a flat landing one level below; ahead of its high end must be a flat surface at the same elevation as the ramp cell. The entire ramp column and both landing columns must be clear above their surfaces. A ramp can never be a buried ground cell or have a tile over it. Stairs are also forbidden in the ground, grass-flat, and sand-flat prefab slots.

The included stair rises toward authored **-Z**. **Ramp Yaw Offset = 180** corrects that to +Z before the generator rotates it toward the selected uphill neighbor. Change this setting when replacing the stair with a differently oriented asset. Authored X rotation is preserved. A first tread one quarter of a cell above the lower landing is intentional for the four-step model.

Ramp selection reserves its upper and lower landings as flat cells, so another ramp cannot replace either. If no valid connection fits, that elevation receives no ramp. This is a small attachment pass, not pathfinding or a guarantee that every terrace is traversable. It changes the visual tile choice without changing the solver's Air/Ground/Surface IDs or the refined terrain's heights.

## Single path

`IslandPath.Plan(terrain, ramps, seed, maxAttempts)` runs after refinement and stair planning. It reuses `WaveFunctionCollapse` and `WFCRules` for a second, smaller wave over the exposed X/Z columns. The original 3D terrain and its Air/Ground/Surface IDs are unchanged; each selected surface is rendered with the flat path or ramp path prefab in place of its ordinary terrain prefab.

The path states are empty, one-exit endpoints, and two-exit straight/corner states. Exits must match across neighboring faces. Two occupied neighboring columns must connect, preventing side contacts that would visually create a branch. Exactly two reachable flat surfaces are chosen as endpoints, preferring elevation range and then walking distance. Other occupied cells must have two connections. Ramps must run straight through their exact low and high flat landings; the path cannot cross an unsupported cliff or end halfway up stairs.

Local degree rules can still admit a separate closed loop. A flood-fill therefore rejects any result containing cells outside the endpoint's component. Retries use **Max Attempts**; if they fail, the pass pins a prechecked shortest route between the endpoints and validates it with the same WFC constraints. This guarantees one open chain when a route fits, with no branches, loops, or disconnected fragments. If no route fits, generation reports failure and preserves the previous island. It does not guarantee visiting every terrace.

Assign both **Path Prefab** and **Path Ramp Prefab** in GenSettings to enable the path; clearing either disables it. The Generator scene has the supplied assets assigned. **Path Ramp Yaw Offset = 180** corrects the supplied ramp's authored -Z uphill direction, independently of the ordinary ramp setting. **Ramps Per Level = 0** keeps the route on one elevation. If the ordinary Ramp Prefab is empty, only stairs belonging to the path are rendered. The route uses the terrain's solved seed, so changing Decoration Seed cannot change it.

Path cells are excluded from all land-decoration sites. A cell of air above each path tile also joins the shared collision reservations, preventing props on neighboring tiles from extending into the walkway. Path instances retain the same direct-child grid order as terrain, so the existing creation animation reveals them normally.

Validated December 9, 2026: the standalone harness passed 330 routes across five grid sizes, peaks 1–4, retry budgets 1 and 10, disabled stairs, and four explicit stair orientations. Checks covered connectivity, two endpoints, at most two neighbors, valid elevation transitions, repeatability, and unchanged terrain. Unity compiled the feature and passed live generation/regeneration checks with the actual prefabs, including authored materials, stair rotation, decoration clearance, unchanged paths after a decoration-seed change, and settled animation poses. Temporary validation artifacts are under ignored `Temp/PathChecks`.

## Decorations

**GenSettings** has five independent prefab lists and distribution controls. The Generator scene is assigned to the corresponding folders under `Assets/Prefabs/Decorations`: `grass`, `sand`, `forest trees`, `Large`, and `coastal`. The new lists were empty while the scene still contained the old combined list; this initial setup was migrated through the Unity Editor. Subsequent Inspector choices are preserved, with no runtime folder lookup or automatic reassignment. Empty entries are ignored; an empty category list disables that category.

| Category | Eligible locations | Default distribution |
| --- | --- | --- |
| Grass | Exposed grass tiles, above the lowest sand layer | Every eligible tile is considered; target 6 props per tile. |
| Sand | Exposed tiles at the lowest elevation | 20% tile chance; at most 1 prop per tile. |
| Tree | Exposed grass tiles only | 25% tile chance; at most 1 tree per tile. |
| Large | Exposed grass tiles only | At most 2 on the entire map; placed first, centered on the tile with authored rotation. |
| Coastal | Empty ocean columns within the configured distance from land | At most 6 on the entire map; adjacency is not required. |

Grass, sand, and tree tile chances and per-tile counts are independent. The grass count retains the serialized name `maxDecorationsPerTile` for compatibility; it controls grass only. The `costalDecorationPrefabs` serialized spelling is likewise retained so existing assignments survive. Once a tile passes its category's chance, placement tries to reach the full configured count. Counts have no fixed upper cap; zero disables that category. Collisions and available space can result in fewer objects.

**Max Large Decorations** and **Max Coastal Decorations** are map-wide caps, not per-tile values. Each of these passes places at most one object in a chosen cell and then moves on. Zero disables the corresponding category. Sites are shuffled to spread selection across the island instead of favoring the first grid rows.

**Coastal Decoration Distance** defaults to 3 tiles, measured as the maximum X/Z axis distance to the nearest land cell. Candidates include cells outside the finite terrain grid, so ocean props may be several tiles offshore. A coastal cell must have no terrain anywhere in its column; an air cell above land is not ocean. **Coastal Decoration Height** sets the bottom of ocean props relative to the island base, in cell units, with default 0. It can be negative for partially submerged objects. Set it to suit the water mesh and prefab art.

**Attempts Per Decoration** defaults to 12 and retains the serialized field name `decorationAttemptsPerTile`. Each tile's attempt budget is its target count multiplied by this value: a target of 25 gets up to 300 attempts. Attempts stop early when the target or map-wide cap is reached. Crowded tiles can receive fewer props, and every tile still has a finite budget. **Decoration Spacing** defaults to 0.05 cell units. All prop dimensions, spacing, and coastal heights scale with Cell Size.

Placement order is **Large → Coastal → Trees → Sand → Grass**. All five passes share one occupied-bounds list, so large objects reserve space before anything else and trees reserve space before abundant ground cover. Path cells, ramp cells, and their flat landing cells remain reserved on land. The terrain and WFC solver are unchanged.

Large decorations use the exact tile center in X/Z and preserve their authored rotation, with no random yaw. Other categories sample a footprint center inside the cell and add random yaw to the authored rotation. Land objects are seated on the tile's top and ocean objects at the coastal height, independently of prefab pivot. Authored scale and source materials are preserved. Prefabs need renderer bounds or supported collider geometry; colliders are optional when a renderer is available.

Each prefab's geometry is measured once per generation, combining child renderer local bounds with Box, Sphere, Capsule, and Mesh collider shapes. Reading the standard collider shapes also works for inactive prefab assets, whose live `Collider.bounds` can be empty. Sphere and capsule envelopes account for their round physics geometry under non-uniform scaling. Other collider types can contribute their live bounds when available. Prefabs with no measurable bounds are skipped with a warning. Very thin geometry receives a small nonzero collision thickness.

Before instantiating, the pass tests the candidate's full rotated bounding box against **every already placed decoration**, not just the objects owned by its current tile. This catches cardinal and diagonal neighbor overlaps, as well as large props extending across several cells. It also tests all occupied terrain cell volumes, preventing a tall tree or wide prop from clipping higher neighboring terrain. Contact with the supporting terrain face is allowed. A tiny cell-relative tolerance handles floating-point contact error.

The bounds tests are conservative: they can reject placements where the actual meshes would fit, such as flowers beneath a wide tree canopy. They do not require Physics overlap queries or terrain colliders. The intended scope is static decorations on the generated island, not moving objects or collisions against unrelated scene objects. Props must have bounds that enclose their visible geometry, including any custom shader deformation.

Accepted instances live in `Generated Island/Decorations` and their names identify the category, so Clear Island and regeneration clean them up with the terrain. **Decoration Seed** in GenSettings supplies decoration randomness independently of the island seed and successful WFC retry seed. Each category derives its own deterministic stream from that decoration seed. Changing only Decoration Seed varies props while reproducing the same terrain and stairs; reproducing the complete scene requires both seeds and the same generation settings. Density changes preserve other categories' random choices, though accepted placements can still change through shared collision reservations. The implementation uses a list of boxes and terrain scans appropriate to small islands, with no pooling framework, spatial-index system, or per-frame work.

Original decoration validation covered multiple objects per tile, neighbor overlaps, headroom, higher terrain, spacing, and supported surface contact. Category validation on December 8, 2026 compiled the runtime scripts and passed 6,822 checks across 50 islands, including surface restrictions, coastal range/outside-grid eligibility, and shared collisions.

A temporary Unity check ran 12 seeded synthetic category layouts, testing prefab-list selection, placement priority, map/per-tile caps, all actual renderer/collider bounds, repeatability, and independent disabling of grass. It produced 596 grass props, 19 sand props, 47 trees, 24 large objects, and 72 coastal objects; 53 coastal objects were more than one tile from land. The configured scene's actual assets were also checked: 36 grass props, 2 sand props, 3 trees, 2 large props, and 6 coastal props fit without detected overlap. Temporary test scenes and scripts were removed. No changes to the supplied prefab assets were required.

## Simulation UI and viewer

Open `Assets/Scenes/Generator.unity` and enter Play Mode. The saved uGUI dock uses TextMesh Pro, the scene's existing Input System EventSystem, and a Canvas Scaler matched to screen height. The sand/sea-green theme and rounded controls are editable in the Canvas hierarchy. TMP Essential Resources were imported from the already installed uGUI package; no package dependency was added.

- **Generate** creates an island when the view is empty. **Regenerate** rebuilds using the draft values; the previous generated root is removed on success. A failed solve preserves the previous island and shows an explanation.
- **Clear island** removes the output. **Reset view** centers and fits the island and all its decorations again.
- Width and depth accept 2–10 tiles, and Layers accepts 1–4 occupied terrain levels. The grid receives one additional empty Y cell. Validation and UI messages use these same limits. Air weight must be finite and positive. Grass, sand, and tree counts are per selected tile, using their existing category chances and collision rules.
- Editing fields does not regenerate immediately. The complete set is parsed and validated before it is applied. **Island seed** controls terrain; **Decoration seed** controls decoration selection and placement. **New seed** changes only the draft island seed. Regenerate applies both fields, and the status card reports the successful terrain seed and decoration seed. Matching both seeds and values reproduces the complete layout.

`SimManager` owns startup, command availability, busy/error status, applying settings, and framing after generation. It honors Generator's existing Generate On Start setting; Generator no longer independently starts a second generation. `IslandUI` only binds controls, parses text, and presents the manager's state. References are explicitly assigned in the scene, without runtime object searches. An optional On Action UnityEvent on IslandUI can play a button sound.

The viewer retains the existing `3DCam` InputAction callbacks: left-drag pans on the horizontal plane, right-drag orbits the island at the authored pitch, and the wheel zooms. Perspective zoom changes camera distance; orthographic zoom changes size. Both are bounded. Framing adapts to the generated bounds and dock viewport, with all island geometry kept beyond the near plane. The original far-plane range is preserved for distant water. Gestures beginning over the UI do not become camera drags when the pointer leaves the dock, and scrolling over the dock does not zoom the scene.

The previous controller changed only orthographic size while the saved camera used perspective projection; that setting has no perspective zoom effect. It also panned along tilted camera-up and rotated around the camera itself. The new controller uses a viewing pivot and ground-plane panning. Relevant Unity 6000.3 documentation: [camera view and clipping planes](https://docs.unity.com/en-us/engine/6000.3/manual/cameras/camera-view/understanding-frustum). Layout and input guidance was read from the installed uGUI `Documentation~` pages: Canvas, Canvas Scaler, Designing UI for Multiple Resolutions, Basic Layout, Rect Transform, Auto Layout, Horizontal/Vertical Layout Groups, Layout Element, Event System, Input Modules, Graphic Raycaster, and the TextMesh Pro overview.

Validation on December 8, 2026: the final runtime and temporary Editor helpers compiled against the installed Unity 6000.3 assemblies. A live Editor pass completed 677 checks covering startup, button availability, invalid text/settings, applying a new footprint and counts above 12, regeneration, clearing, seed repeatability, re-enabling the UI, pointer blocking, framed bounds, and near/far clipping under repeated zoom/pan/orbit poses in both projections. The final pass and exit from Play Mode recorded no new Console errors. Two visual theme/layout reviews at 2560x1440 strengthened the primary color and title, enlarged field labels, and tightened spacing; a final in-context capture checked the closer camera framing. Captures and reports are under ignored `Temp/ViewerChecks`. Temporary authoring and validation scripts were removed from Assets after saving the scene. Existing scene generation values and prefab references were compared against the restore copy and matched.

## Island creation animation

`IslandCreationAnimation` is a single presentation component on the SimManager object. Its entry point is `Play(WFCGrid grid, Transform islandRoot)`. SimManager waits on its explicit completion state after successful generation, including when the reveal is interrupted:

```csharp
creationAnimation.Play(generator.Grid, generator.GeneratedRoot);
while (creationAnimation.IsPlaying) yield return null;
```

The generator first builds and measures the complete island synchronously, then returns it hidden through `TryGenerate(out error, startHidden: true)`. Play caches every landing position, hides and raises each instance before exposing the root, and reveals terrain in grid order (lower layers first). Decorations begin only after every terrain tile has landed. The UI remains busy through both phases. Animation does not consume random numbers or change the grid, rotations, scales, or decoration rules. The original direct Generator context-menu call retains its immediate display behavior.

The component uses Generator's existing hierarchy: direct terrain children appear in non-air grid-cell order, followed by optional decoration containers whose direct children are the decoration instances. It needs no per-tile component, Animator Controller, or tween package.

| Inspector field | Meaning |
| --- | --- |
| Drop Height | World-space Y offset above the cached final position; default 6. |
| Fall Speed | Average world units per second before applying the curve; default 12. |
| Cascade Duration | Window over which starts are staggered within each phase; default 0.6 seconds, independent of object count. |
| Fall Curve | Normalized time to landing progress: 0 is the elevated start, 1 is the destination. Overshoot is supported. |

Each populated phase lasts approximately Drop Height / Fall Speed + Cascade Duration. Empty phases are skipped. Every object is snapped to its exact cached position at completion, even if the curve does not end at one. `Finish()` stops and settles a reveal; disabling the component or simulation does the same, preserving originally inactive prefab instances. Turning the component off displays new islands immediately.

References: Unity 6000.3 [coroutines](https://docs.unity.com/en-us/engine/6000.3/manual/scripting/coroutines-section/coroutines), [AnimationCurve.Evaluate](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/animationcurve/evaluate), and [Vector3.LerpUnclamped](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Vector3.LerpUnclamped.html).

Validated December 9, 2026 in the running Unity Editor with temporary fixtures and the scene's actual prefabs: hidden preparation, terrain-before-decoration ordering, curve evaluation and exact endpoints, preserved X/Z/rotation/scale/visibility, repeatable regeneration, disabling the reveal, disabling SimManager, and subsequent reuse all passed. The interruption check reproduced Unity leaving a coroutine waiting on a stopped coroutine handle; SimManager now watches IsPlaying instead. Terrain, decoration, and completion captures are under ignored `Temp/AnimationChecks`. The final run and exit recorded no new Console errors. The scene's existing generation settings were preserved, and temporary Editor validation scripts were removed.

## Responsibilities

| File | Owns |
| --- | --- |
| `Assets/Scripts/WFCGrid.cs` | Finite 3D coordinates and remaining tile options per cell; initial restrictions and pins. |
| `Assets/Scripts/WFCRules.cs` | Six directions, positive tile weights, explicit adjacency relations. |
| `Assets/Scripts/WaveFunctionCollapse.cs` | General tiled WFC solver; no island or rendering knowledge. |
| `Assets/Scripts/IslandShape.cs` | Island tile IDs, adjacency rules, footprint/summit pins, generation orchestration, connectivity, and retries. |
| `Assets/Scripts/IslandRefinement.cs` | Post-WFC layer planning, exposed ledges, interior transitions, pit cleanup, and coastline validation; rebuilds a separate 3D grid. |
| `Assets/Scripts/IslandRamps.cs` | Pure grid rules for exposed stairs, uphill orientation, and reserved flat landings. |
| `Assets/Scripts/IslandPath.cs` | Surface-path WFC model, endpoint selection, stair connections, and single-chain validation. |
| `Assets/Scripts/IslandDecorations.cs` | Decoration bounds, exposed-tile eligibility, seeded population, and overlap rejection. |
| `Assets/Scripts/GenSettings.cs` | Inspector configuration, replaceable terrain/decor prefab slots, and placement settings. |
| `Assets/Scripts/Generator.cs` | Play Mode entry point and rendering; owns and clears only its generated child objects. |
| `Assets/Scripts/SimManager.cs` | Simulation startup, settings changes, generation/clear commands, busy/error status, and viewer framing. |
| `Assets/Scripts/IslandUI.cs` | uGUI field parsing, button binding, state presentation, and responsive dock inset. |
| `Assets/Scripts/CameraController.cs` | Input-driven orbit, ground-plane pan, projection-aware zoom, framing, clipping protection, and UI gesture exclusion. |
| `Assets/Scripts/IslandCreationAnimation.cs` | Hidden preparation, terrain-then-decoration drop reveal, timing/curve, and settling on interruption. |

The grid, rules, solver, island model, and refinement pass are ordinary C# classes. They use Unity's integer vector value types for coordinates but do not call scene or native engine APIs. There is no singleton, event framework, per-frame generation, or dependency injection layer.

## Solver algorithm

This is a **simple tiled model**, with explicit allowed neighbors, rather than an overlapping model learned from images.

1. Initialize each cell with all tile IDs, then apply model-specific restrictions.
2. Propagate every initial domain through its neighbors. Remove a neighbor candidate if no option remaining in the source cell supports it in that direction. Revisit cells whose domains change until the queue is empty.
3. Select an unresolved cell with minimum weighted Shannon entropy: `H = log(sum(w)) - sum(w * log(w)) / sum(w)`. Seeded tiny noise breaks ties.
4. Randomly select one remaining tile according to its weight and remove the other options.
5. Propagate again. Repeat until every cell has one option, or a cell has none (contradiction).

The solver mutates its input grid. After solving, the island generator runs refinement, validates the rebuilt model, and checks connectivity before rendering. A contradiction or rejected refinement discards the attempt. The next attempt starts a fresh grid at `unchecked(seed + attempt)`, up to **Max Attempts**. If all attempts fail, the component logs a warning and keeps its previous output. **SolvedSeed** records the successful attempt. Reproducibility assumes the same settings, rules, refinement order, and random-number implementation.

Unlike Gumin's optimized implementation, this small solver recalculates entropy and scans neighbor support directly. This is easier to inspect for a few hundred cells and three states. It has no compatibility counters, cached entropy, backtracking, symmetry expansion, image learning, or periodic boundaries. Worst-case support propagation scales with the square of tile count; reconsider these choices if the grid or tile catalog grows substantially.

## Island constraints

Tile IDs are `Air = 0`, `Ground = 1`, and `Surface = 2`.

| Lower tile | Allowed tile directly above |
| --- | --- |
| Ground | Ground, Surface |
| Surface | Air |
| Air | Air |

Consequently, a column is empty or follows `Ground* Surface Air*`: no floating blocks, caves, or buried surface tiles. The model treats land at Y=0 as supported below the grid.

The raw WFC model allows all horizontal pairs, including **Ground–Air**. The refinement pass then limits adjacent **land** columns to a one-cell height difference. Larger drops are allowed where land faces the ocean, producing coastal cliffs without deep drops inside surrounding terrain. The vertical rules still prevent floating blocks. Cliff faces use the existing ground prefab/material.

Cells outside a central ellipse and all layers at or above Peak Height are pinned to air. The ellipse uses the full requested width/depth, and ocean may lie outside the finite grid. A summit at `PeakHeight - 1`, close to the center, anchors the main platform. Broad islands start with a 2×2 summit. Narrow or small envelopes use two adjacent summit cells, retaining a meaningful ledge and a possible flat path without consuming a 2×2 island's whole footprint. Width/depth must be 2–10 and Peak Height 1–4; the internal grid must leave empty headroom. Validation no longer imposes a four-exposed-cells-per-level size limit.

Local adjacency does **not** guarantee a globally connected island. Refinement keeps the landmass connected to the summit and removes stray islets. It closes enclosed water holes and requires connected upper layers without enclosed lower basins. A final connectivity check remains in the generator. These are project shape rules, not global constraints inside the WFC solver. Air Weight influences the raw coastline and height preferences, not a target final water percentage.

## Refinement after WFC

The sequence is **WFC → main landmass/pit cleanup → distinct layer planning → shape validation → 3D model validation → rendering**. The core solver is unchanged. The output is a WFC coastline and height preferences followed by a project-specific terrace planner, rather than an untouched WFC sample.

`IslandRefinement.TryRefine(solved, peakHeight, out result)` reads a temporary XZ array of column heights. This is only an editing view of the solved 3D terrain; the final output is still a full `WFCGrid`. It leaves its input untouched, including on failure.

1. **Preserve good layouts.** If the incoming layout already meets the layer rules, keep it. Running refinement on its own accepted output therefore makes no further changes.
2. **Limit the summit footprint.** On broad islands, start from the pinned 2×2 summit, then allow only a small area of extra cells: `max(4, landArea / (2 * peakHeight))`. Prefer connected, compact growth and use the raw WFC heights to choose among locations. This gives the upper platform a smaller silhouette instead of raising all neighbors to its height.
3. **Reserve visible lower layers.** On broad islands, work downward from the summit. Every elevation, including the beach, retains at least four exposed cells. Each raised elevation also needs an exposed flat 2×2 landing **outside** the tier above it. The lower tier can grow toward its share of the footprint, but its budget reserves space for every remaining lower elevation. Small/narrow islands instead step down one level per shortest land-cell distance from the pinned summit. This produces connected upper layers and gentle interior transitions without requiring four exposed cells or a 2×2 landing at every elevation. A tall, tiny island may have buried lower levels. Actual stairs still require both valid flat landings.
4. **Support interior transitions.** Surround each upper footprint with a one-cell apron wherever underlying island land exists. This guarantees at most a one-level drop between neighboring land columns. Stop the apron at the shoreline so larger sea-facing cliffs remain possible.
5. **Remove enclosed pits.** At every elevation, flood-fill the exterior of the layer. Fill enclosed lower areas during planning, then verify that no such holes remain. Also require the footprint at or above each elevation to be cardinally connected, preventing separate raised outcrops.
6. **Validate the coastline.** Reject any remaining 2×2 checkerboard with land on one diagonal and water on the other. Earlier hole cleanup can resolve some raw checkerboards; the accepted output must contain none.
7. **Rebuild and validate the model.** Reconstruct complete `Ground* Surface Air*` columns, pin them against a fresh copy of the model's initial restrictions, then propagate the fully pinned grid. This verifies boundary pins, summit pins, and adjacency without another random observation. The generator retains its final whole-island connectivity check.

To add another refinement rule, add a focused method in `IslandRefinement` and call it before rebuilding. Keep rule order explicit. A later edit must preserve earlier rules or cause them to be checked again. Keeping these rules in one small class avoids a rule registry or a second general solver.

Compact planning is selected when either horizontal dimension is below 5 or the elliptical envelope has fewer than `4 * peakHeight * peakHeight` cells. It is also a fallback when a sparse WFC landmass cannot fit the broad terrace plan. This keeps the requested height possible across the supported size range. Both plans retain solid columns, connected land/layers, pit rejection, and coastline validation. Broad terrace rules were chosen from the supplied images' smaller upper platforms, exposed ledges, and coastal rock faces. The pass does not preserve raw tile frequencies or every raw elevation. Custom cliff meshes, smooth slopes, waterfalls, and caves remain outside its scope.

Size-range validation on December 9, 2026 passed 3,320 seeded generation cases across all 324 width/depth/layer combinations, including 2 × 1 × 2, the reported 5 × 3 × 5, 10 × 4 × 10, narrow/tall footprints, and air weights 0.01 and 10 at representative bounds. Checks covered support, peak height, connected terrain, one-level land transitions, coastline topology, paths, repeatability, stable refinement, and rejecting out-of-range input. Live Unity checks passed 398 assertions across six valid sizes and invalid inputs through the actual UI buttons, checking displayed status against the generated grid and confirming paths and the completed reveal, with no recorded runtime errors. Scene settings were preserved. The temporary harness and captures are under ignored `Temp/SizeChecks`.

Validation on December 7, 2026 used a temporary .NET harness against the installed Unity managed libraries. All runtime scripts compiled. 600 seed/configuration cases across six sizes and peaks 1–4 passed, each generated twice and refined again. Checks covered reserved area at every elevation, flat landings, one-level interior transitions, connected upper layers, enclosed pits, support, pins, coast topology, coastal cliffs, deterministic generation, and stable repeated refinement. A saturated plateau with an enclosed pit reproduced the reported failure and now refines into distinct layers.

For 100 default starting seeds, average summit coverage fell from **90.7%** of exposed land to **15.6%**. Four before/after diagnostic geometry renders were inspected against the supplied references. These are generated height previews, not Unity screenshots; Play Mode appearance remains unverified. Current checks and comparison images are under the ignored `Temp/LayerChecks` folder. The former `Temp/RefinementChecks` harness tests the previous rules.

The later GridTiles integration was checked separately on December 7, 2026. A temporary harness passed 5,153 assertions across 100 seeded islands and ramp caps 1–3, including all four orientations, clear headroom, correct landings, disabled ramps, deterministic placement, and unchanged terrain. An actual Unity Play Mode check of the configured Generator scene produced 42 prefab tiles: 19 buried blocks, 8 beach cells, 13 grass flats, and 2 stairs. Mesh identity and cell bounds matched the assigned assets, with maximum bounds error below `0.000001` units and no errors recorded by the check. The temporary additive scene check restored the previously active scene afterwards. It did not reposition the scene's game camera or add colliders to the supplied prefabs.

## Extending it

- For a different tileset, construct another `WFCRules`, create a `WFCGrid` with the matching tile count, apply restrictions, then call `new WaveFunctionCollapse(rules).TrySolve(grid, seed)`. Unlisted adjacency pairs are forbidden. `Allow(a, direction, b)` also records the reverse relation for `b` in the opposite direction.
- Add new terrain IDs and adjacency pairs to the island model, then extend the visual mapping in Generator. Treat rotated tiles as separate IDs initially; automatic rotation is unnecessary until the tile catalog requires it.
- Add constraints before solving with `grid.Restrict(position, tile => ...)` or `grid.Pin(position, tile)`. Restrictions only remove options. Contradictory pins become empty domains and fail cleanly.
- Put island-specific rules concerning groups of cells in `IslandRefinement`. Changes to `IslandShape.CreateGrid` are also used as refinement limits, so new model boundary/pinning constraints remain enforced.
- For an archipelago later, generate several independent islands at separated transforms. This implementation intentionally builds one detailed island first.
- Add decoration prefabs to the settings list; their placement pass is separate from the terrain solver and layer refinement. Biome-specific weights, authored buildings, waterfalls, and shore meshes remain future work.

## References and attribution

Implementation written for this project using the standard algorithm described in these sources; it is not a verbatim port of an existing solver. Island constraints, terrace growth, coastline rejection, connectivity rejection, path constraints, and Unity integration are project-specific choices. Original solver sources consulted **December 6, 2026**, with refinement guidance reviewed **December 7, 2026** and Gumin's model/Boris's tips revisited for the path pass **December 9, 2026**:

1. **Maxim Gumin. _WaveFunctionCollapse_ (2016–present).** [Repository and algorithm description](https://github.com/mxgmn/WaveFunctionCollapse). Primary reference for the observation/propagation loop, minimum entropy selection, weighted choices, and simple tiled model. MIT licensed.
2. **Gumin. [`Model.cs`](https://github.com/mxgmn/WaveFunctionCollapse/blob/master/Model.cs).** Reference implementation for weighted Shannon entropy, seeded tie-breaking, collapse, and propagation. This project replaces its cached entropy and support counters with direct scans and extends the neighborhood to six directions.
3. **Gumin. [`SimpleTiledModel.cs`](https://github.com/mxgmn/WaveFunctionCollapse/blob/master/SimpleTiledModel.cs).** Reference for explicit directional tile adjacency and reciprocal relations. This project does not use its XML loader or symmetry system.
4. **Boris the Brave. _Wave Function Collapse Explained_ (April 13, 2020).** [Author's explanation](https://www.boristhebrave.com/2020/04/13/wave-function-collapse-explained/). Conceptual reference for domains, constraints, and propagation. Useful accompanying reading when explaining why local rules can produce coherent results yet still encounter contradictions.
5. **Boris the Brave. _Wave Function Collapse tips and tricks_ (February 8, 2020).** [Author's article](https://www.boristhebrave.com/2020/02/08/wave-function-collapse-tips-and-tricks/). Guidance on fixed tiles, composing generation with other methods, and designing tilesets that encourage larger structures. The specific refinement algorithm here is project code, not an implementation copied from that article.
6. **Unity 6.3. [`Renderer.localBounds`](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Renderer-localBounds.html), [`Collider.bounds`](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Collider-bounds.html), and [`Bounds.Intersects`](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Bounds.Intersects.html).** API references for decoration bounds and contact behavior. The placement pass uses strict overlap with a tolerance so a prop can rest on terrain. The random placement and collision rules are project code.

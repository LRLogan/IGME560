# Small 3D WFC island foundation

## Run it

1. Open this project in Unity **6000.3.19f1** and open `Assets/Scenes/Generator.unity` (or another scene).
2. Add an empty GameObject named `Island` and add the **Generator** component. Unity also adds **GenSettings**.
3. Leave the defaults and enter Play Mode. Colored cubes show a single small terraced island. Select the object and press **F** in the Scene view to frame it; the existing game camera is not repositioned automatically.
4. Change **Seed** for another result. During Play Mode, use the Generator component's context menu **Generate Island** or **Clear Island**. Generation happens on Start by default; disable **Generate On Start** to call `Generate()` yourself.

No prefab, material, scene setup tool, additional package, or manager is required. `SimManager` and `Utils` remain the original unused placeholders. Generation is synchronous and intended for small grids, not large worlds.

The default grid is **9 X × 4 Y × 9 Z**, including its empty border and air above the land. The peak is three occupied cells high. All cells are cubes of **Cell Size** local units; keep the generator transform uniformly scaled. Air is empty space, including water columns. An ocean mesh and decorations are future additions.

Optional **Ground Prefab** and **Surface Prefab** replace the cubes. Prefabs should have centered pivots and a one-unit cubic footprint at their authored root scale. The generator multiplies that scale by Cell Size. Optional materials override every child renderer's shared material; otherwise prefab materials are preserved. Green and brown colors are applied only to fallback cubes. This first model uses full blocks, so coast corners, slopes, rotations, and decorative tiles need additional states and rules later.

## Responsibilities

| File | Owns |
| --- | --- |
| `Assets/Scripts/WFCGrid.cs` | Finite 3D coordinates and remaining tile options per cell; initial restrictions and pins. |
| `Assets/Scripts/WFCRules.cs` | Six directions, positive tile weights, explicit adjacency relations. |
| `Assets/Scripts/WaveFunctionCollapse.cs` | General tiled WFC solver; no island or rendering knowledge. |
| `Assets/Scripts/IslandShape.cs` | Island tile IDs, adjacency rules, footprint/summit pins, generation orchestration, connectivity, and retries. |
| `Assets/Scripts/IslandRefinement.cs` | Post-WFC terrace growth and diagonal coastline rejection; rebuilds and validates a separate 3D grid. |
| `Assets/Scripts/GenSettings.cs` | Inspector configuration and optional visuals for one island. |
| `Assets/Scripts/Generator.cs` | Play Mode entry point and rendering; owns and clears only its generated child objects. |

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

Horizontally, all pairs are allowed, including **Ground–Air**. An exposed ground side forms a cliff, so neighboring columns can differ by more than one cell. The vertical rules still prevent floating terrain. Cliff faces currently use the existing ground prefab/material; no new tile art or decorative cliff system is required.

The XZ border, cells outside a central ellipse, and all layers at or above Peak Height are pinned to air. A 2×2 summit at `PeakHeight - 1`, close to the center, seeds a substantial main platform. Propagation supplies its supporting ground. The ellipse is an outer envelope; WFC chooses the remaining columns before refinement. Peak Height must be between 1 and `Size.y - 1`; cliffs no longer require enough horizontal space for a staircase to the water.

Local adjacency does **not** guarantee a globally connected island. A four-neighbor flood fill of the refined footprint rejects disconnected results and triggers a retry. Vertical support then ensures the whole landmass is connected. This is rejection sampling, not a global WFC connectivity constraint. Small water holes are allowed if they do not introduce the diagonal pattern below. Exact land area is not prescribed, and a valid solution is not guaranteed within a finite attempt budget. Air Weight affects the raw wave; it is not a target water percentage after terrain has been expanded.

## Refinement after WFC

The sequence is **WFC → terrace growth → coastline rejection → 3D model validation → connectivity → rendering**. The core solver is unchanged. The output is constrained WFC followed by project-specific refinement, rather than an untouched WFC sample.

`IslandRefinement.TryRefine(solved, peakHeight, out result)` reads a temporary XZ array of column heights. This is only an editing view of the solved 3D terrain; the final output is still a full `WFCGrid`. It leaves its input untouched, including on failure.

1. **Grow meaningful terraces.** Each cardinally connected region at the same height, above the height-one beach layer, must contain a flat 2×2 core. For a region without one, examine the 2×2 patches touching its cells and select the legal patch requiring the least added height. Raise complete supporting columns to form that platform. If the patch overlaps higher land, join that higher terrace rather than cutting it down. Irregular edges can remain attached to a broad core; every raised cell does not have to be part of a square.
2. **Repeat growth until stable.** A merge can split a lower region, so reassess regions after changes. Growth only raises heights within the fixed footprint and height cap; it cannot oscillate. If no legal patch can incorporate a region, reject the attempt. Height-one beach cells are exempt from the terrace-size rule.
3. **Reject diagonal coastline contacts.** Examine every 2×2 XZ window. Reject exactly the two checkerboard patterns: land on one diagonal and water on the other. This applies even when the land cells connect elsewhere. The rule rejects the result rather than silently filling its water cells.
4. **Rebuild and validate.** Reconstruct complete `Ground* Surface Air*` columns, pin them against a fresh copy of the model's initial restrictions, then run propagation on the fully pinned grid. This reuses the solver to verify boundary pins, summit pins, and adjacency, without making another random observation. The generator then checks whole-island connectivity.

To add another refinement rule, add a focused method in `IslandRefinement` and call it before rebuilding. Keep rule order explicit. A later edit must preserve earlier rules or cause them to be checked again. Keeping these rules in one small class avoids a rule registry or a second general solver.

The current 2×2 minimum is deliberately fixed for this small prototype. It can be exposed as a setting when a different terrace size is actually needed. This pass can add land and merge elevations; it does not preserve exact area, tile frequencies, or every detail of the raw wave. Custom cliff meshes, smooth slopes, erosion, and caves remain outside its scope.

Validation on December 7, 2026 used a temporary .NET harness against the installed Unity managed libraries. All runtime scripts compiled, and 400 seed/configuration cases across four grid sizes passed, with each generated twice. Checks covered terrace cores, support, model pins, connectivity, diagonal coast patterns, cliff preservation, stable repeated refinement, invalid/impossible inputs, and generic six-direction propagation. Play Mode rendering was not verified. The harness lives under the ignored `Temp/RefinementChecks` folder rather than restoring the removed standalone test project.

## Extending it

- For a different tileset, construct another `WFCRules`, create a `WFCGrid` with the matching tile count, apply restrictions, then call `new WaveFunctionCollapse(rules).TrySolve(grid, seed)`. Unlisted adjacency pairs are forbidden. `Allow(a, direction, b)` also records the reverse relation for `b` in the opposite direction.
- Add new terrain IDs and adjacency pairs to the island model, then extend the visual mapping in Generator. Treat rotated tiles as separate IDs initially; automatic rotation is unnecessary until the tile catalog requires it.
- Add constraints before solving with `grid.Restrict(position, tile => ...)` or `grid.Pin(position, tile)`. Restrictions only remove options. Contradictory pins become empty domains and fail cleanly.
- Put island-specific rules concerning groups of cells in `IslandRefinement`. Changes to `IslandShape.CreateGrid` are also used as refinement limits, so new model boundary/pinning constraints remain enforced.
- For an archipelago later, generate several independent islands at separated transforms. This implementation intentionally builds one detailed island first.
- Decorations can later use collapsed surface cells as placement locations. Buildings, vegetation, waterfalls, and shore meshes are outside this first shape pass.

## References and attribution

Implementation written for this project using the standard algorithm described in these sources; it is not a verbatim port of an existing solver. Island constraints, terrace growth, coastline rejection, connectivity rejection, and Unity integration are project-specific choices. Original solver sources consulted **December 6, 2026**, with refinement guidance reviewed **December 7, 2026**:

1. **Maxim Gumin. _WaveFunctionCollapse_ (2016–present).** [Repository and algorithm description](https://github.com/mxgmn/WaveFunctionCollapse). Primary reference for the observation/propagation loop, minimum entropy selection, weighted choices, and simple tiled model. MIT licensed.
2. **Gumin. [`Model.cs`](https://github.com/mxgmn/WaveFunctionCollapse/blob/master/Model.cs).** Reference implementation for weighted Shannon entropy, seeded tie-breaking, collapse, and propagation. This project replaces its cached entropy and support counters with direct scans and extends the neighborhood to six directions.
3. **Gumin. [`SimpleTiledModel.cs`](https://github.com/mxgmn/WaveFunctionCollapse/blob/master/SimpleTiledModel.cs).** Reference for explicit directional tile adjacency and reciprocal relations. This project does not use its XML loader or symmetry system.
4. **Boris the Brave. _Wave Function Collapse Explained_ (April 13, 2020).** [Author's explanation](https://www.boristhebrave.com/2020/04/13/wave-function-collapse-explained/). Conceptual reference for domains, constraints, and propagation. Useful accompanying reading when explaining why local rules can produce coherent results yet still encounter contradictions.
5. **Boris the Brave. _Wave Function Collapse tips and tricks_ (February 8, 2020).** [Author's article](https://www.boristhebrave.com/2020/02/08/wave-function-collapse-tips-and-tricks/). Guidance on fixed tiles, composing generation with other methods, and designing tilesets that encourage larger structures. The specific refinement algorithm here is project code, not an implementation copied from that article.

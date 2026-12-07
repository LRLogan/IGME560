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
| `Assets/Scripts/IslandShape.cs` | Island tile IDs, vertical/horizontal rules, footprint bounds, connectivity check, bounded retries. |
| `Assets/Scripts/GenSettings.cs` | Inspector configuration and optional visuals for one island. |
| `Assets/Scripts/Generator.cs` | Play Mode entry point and rendering; owns and clears only its generated child objects. |

The grid, rules, solver, and island model are ordinary C# classes. They use Unity's `Vector3Int` value type for coordinates but do not call scene or native engine APIs. There is no singleton, event framework, per-frame generation, or dependency injection layer.

## Solver algorithm

This is a **simple tiled model**, with explicit allowed neighbors, rather than an overlapping model learned from images.

1. Initialize each cell with all tile IDs, then apply model-specific restrictions.
2. Propagate every initial domain through its neighbors. Remove a neighbor candidate if no option remaining in the source cell supports it in that direction. Revisit cells whose domains change until the queue is empty.
3. Select an unresolved cell with minimum weighted Shannon entropy: `H = log(sum(w)) - sum(w * log(w)) / sum(w)`. Seeded tiny noise breaks ties.
4. Randomly select one remaining tile according to its weight and remove the other options.
5. Propagate again. Repeat until every cell has one option, or a cell has none (contradiction).

The solver mutates its input grid. On failure, discard that partial wave. The island generator starts a fresh grid at `unchecked(seed + attempt)` and stops after **Max Attempts**. It returns only fully solved, connected islands. If all attempts fail, the component logs a warning and keeps its previous output. **SolvedSeed** records the successful attempt. Reproducibility assumes the same settings, rules, and random-number implementation.

Unlike Gumin's optimized implementation, this small solver recalculates entropy and scans neighbor support directly. This is easier to inspect for a few hundred cells and three states. It has no compatibility counters, cached entropy, backtracking, symmetry expansion, image learning, or periodic boundaries. Worst-case support propagation scales with the square of tile count; reconsider these choices if the grid or tile catalog grows substantially.

## Island constraints

Tile IDs are `Air = 0`, `Ground = 1`, and `Surface = 2`.

| Lower tile | Allowed tile directly above |
| --- | --- |
| Ground | Ground, Surface |
| Surface | Air |
| Air | Air |

Consequently, a column is empty or follows `Ground* Surface Air*`: no floating blocks, caves, or buried surface tiles. The model treats land at Y=0 as supported below the grid.

Horizontally, all pairs are allowed **except Ground–Air**. Since only a surface block can face air, adjacent column heights can differ by at most one cell, including at the coast. This creates stepped elevation without a separate height-map generator.

The XZ border, cells outside a central ellipse, and all layers at or above Peak Height are pinned to air. One central surface cell at `PeakHeight - 1` guarantees a nonempty peak; propagation supplies its supporting ground. The ellipse is an outer envelope. WFC chooses the coastline and remaining elevations inside it. At the maximum feasible peak on very narrow grids, the necessary descending steps can leave little shape variation.

Local adjacency does **not** guarantee a globally connected island. A four-neighbor flood fill of the solved footprint rejects disconnected results and triggers a retry. Vertical support then ensures the whole landmass is connected. This is rejection sampling, not a global WFC connectivity constraint. Small water holes are allowed, exact land area is not prescribed, and a connected solution is not guaranteed within a finite attempt budget. Air Weight affects choices; it is not a target water percentage.

## Extending it

- For a different tileset, construct another `WFCRules`, create a `WFCGrid` with the matching tile count, apply restrictions, then call `new WaveFunctionCollapse(rules).TrySolve(grid, seed)`. Unlisted adjacency pairs are forbidden. `Allow(a, direction, b)` also records the reverse relation for `b` in the opposite direction.
- Add new terrain IDs and adjacency pairs to the island model, then extend the visual mapping in Generator. Treat rotated tiles as separate IDs initially; automatic rotation is unnecessary until the tile catalog requires it.
- Add constraints before solving with `grid.Restrict(position, tile => ...)` or `grid.Pin(position, tile)`. Restrictions only remove options. Contradictory pins become empty domains and fail cleanly.
- For an archipelago later, generate several independent islands at separated transforms. This implementation intentionally builds one detailed island first.
- Decorations can later use collapsed surface cells as placement locations. Buildings, vegetation, waterfalls, and shore meshes are outside this first shape pass.

## References and attribution

Implementation written for this project using the standard algorithm described in these sources; it is not a verbatim port of an existing solver. Island constraints, connectivity rejection, and Unity integration are project-specific choices. Sources consulted **December 6, 2026**:

1. **Maxim Gumin. _WaveFunctionCollapse_ (2016–present).** [Repository and algorithm description](https://github.com/mxgmn/WaveFunctionCollapse). Primary reference for the observation/propagation loop, minimum entropy selection, weighted choices, and simple tiled model. MIT licensed.
2. **Gumin. [`Model.cs`](https://github.com/mxgmn/WaveFunctionCollapse/blob/master/Model.cs).** Reference implementation for weighted Shannon entropy, seeded tie-breaking, collapse, and propagation. This project replaces its cached entropy and support counters with direct scans and extends the neighborhood to six directions.
3. **Gumin. [`SimpleTiledModel.cs`](https://github.com/mxgmn/WaveFunctionCollapse/blob/master/SimpleTiledModel.cs).** Reference for explicit directional tile adjacency and reciprocal relations. This project does not use its XML loader or symmetry system.
4. **Boris the Brave. _Wave Function Collapse Explained_ (April 13, 2020).** [Author's explanation](https://www.boristhebrave.com/2020/04/13/wave-function-collapse-explained/). Conceptual reference for domains, constraints, and propagation. Useful accompanying reading when explaining why local rules can produce coherent results yet still encounter contradictions.

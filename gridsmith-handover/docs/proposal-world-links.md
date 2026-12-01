# Proposal: Phase 11, World links

Status: built (phase 11). Cross-map checks, the World window, world.json and loadWorld, and the tools check_world, link_maps, get_world and set_world_layout all exist; the decisions below were followed.

## Problem
The game joins maps at set points (the end of one road meets another). Gridsmith already lets a map carry `exit` markers with `{to, marker}` properties (design-spec.md, Maps) and `check_map` reports `broken_exit` when the target map or marker is missing (Maps/MapChecks.cs). What is missing is everything that needs two maps considered together, and a view of the whole network.

## Decision: where the line sits
**Gridsmith owns the link data and its validation. The game owns what happens at runtime.**

| Gridsmith | Game |
|---|---|
| Exit markers and their target (existing) | Transition effect: fade, scroll, streaming |
| Reciprocity and seam checks across maps | Locked or conditional exits, quest flags |
| World overview and optional `world.json` | Persistent state, save data |
| MCP tools to wire and lay out regions | Seamless stitching vs. swapping maps |

Reasons: links are authored content and drift out of sync if kept only in game code; only the editor can check two maps' edges against each other; and storing only "this exit leads to that marker" keeps Gridsmith engine-agnostic and consistent with "the game logic stays in the game".

## Scope

### 11a. Cross-map checks (extend `check_map`, add `check_world`)
- **Reciprocal exit** (warning): A's exit to B's marker `m`, but `m` is not an exit (or spawn) pointing back. One-way links can be deliberate, so this is a warning and can be silenced per exit with `oneWay: true`.
- **Seam alignment** (warning): for exits on a map edge, the linked exit on the other map is on the opposite edge, with the same offset along the edge and the same width.
- **Terrain at the seam**: the cells either side of the join are both walkable and share terrain kind (e.g. road meets road). Reported with both cell positions.
- **Edge exit has a landing spot**: the target marker has a walkable cell beside it.
- **Doors** (no edge to align, so seam alignment and terrain checks do not apply): a door's target exists and is a door, exit or spawn marker, the target has a walkable landing cell, and the link is reciprocal (a door into a house has a door back out) unless `oneWay`.
- **Facing**: an exit or door with a `facing` property must not face a blocked cell at its landing spot. A marker with no `facing` is allowed (the game picks).
- **Orphans**: maps no exit leads to and not marked `entry: true`; maps with no exits at all.
- Same check ids and severity shape as the existing map checks, so the UI and MCP treat them alike.

### 11b. World view (app)
- A "World" window in the asset browser: maps as nodes, exits as edges, broken or one-way edges drawn in warning colour, double-click opens the map.
- Node layout is stored in the project (`world.layout`), never exported. It has no effect on game data.
- Selecting an edge shows both markers; "Fix" actions are commands on the bus (create the missing return exit, snap the target marker to the matching edge offset).

### 11c. Export
- `world.json` is always written to the pack, even for one map (empty `links`), so the game can rely on it. Shape: `{ format, maps: [id], links: [{from, marker, to, marker, oneWay, facing}] }`, stable key order, listed in the pack manifest like any other file.
- Loader: `loadWorld(loaded)` returns the graph, and `world.exitsOf(mapId)` / `world.resolve(mapId, markerId)` helpers. No transition code.
- `exit` and `door` markers stay the source of truth, and `world.json` is derived from them on export. It is never hand-edited.

### 11d. MCP tools
- `check_world`: all cross-map checks, one result list.
- `link_maps` (`fromMap`, `fromMarker`, `toMap`, `toMarker`, `twoWay` default true): creates or updates both markers, aligned to the edges. It is a convenience over `set_markers`.
- `get_world`: the graph, for Claude to reason about layout.
- `link_maps` takes an optional `facing` for each end.
- Update mcp-tools.md and the schema for marker properties (`oneWay`, `entry`, `facing`).

## Out of scope
- Runtime transitions, streaming, or any game logic.
- Seamless tile-level stitching of neighbouring maps. If wanted later, it needs size and offset rules and is a separate proposal.
- Non-rectangular or multi-cell exits beyond what marker areas already allow.

## Deliverables
Core: cross-map checks, `link_maps` command (validation, undo, event). App: World window. Mcp: three tools. Loader: `loadWorld`. Docs: design-spec Maps section, mcp-tools.md, export-pack.md, file-formats.md (`world.json`), a help page.

## Acceptance tests
1. Two maps with matching edge exits and road tiles: `check_world` is clean.
2. Move one exit one tile along the edge: seam alignment warning names both markers and the offset.
3. Remove the return exit: reciprocity warning; `oneWay: true` silences it.
4. Road meets water at the seam: terrain warning.
5. `link_maps` on two maps creates both markers aligned, is one undo step, and leaves `check_world` clean.
6. An unreachable map is reported as an orphan unless `entry: true`.
7. Export is deterministic: same project gives byte-identical `world.json`; deleting an exit and republishing removes its link; the app touches only files in its pack manifest.
8. Phaser test page: `loadWorld` on the sample pack resolves the forest-to-village exit to the right marker.

## Decisions
1. Seam checks cover doors as well as edge exits. Doors get the reciprocity, landing and facing checks; alignment and terrain checks apply to edge exits only.
2. `world.json` is always exported.
3. Exits and doors carry an optional `facing` property: the direction the player faces on arrival. Gridsmith stores and validates it and applies no behaviour. Values are the four cardinal directions (`up`, `down`, `left`, `right`); widen to eight only if the game needs diagonals.

## Acceptance tests (additions)
9. A door pair (street to house interior) is clean when reciprocal with walkable landings, and warns when the interior door is missing.
10. A `facing` toward a wall at the landing spot warns; a missing `facing` does not. `facing` round-trips through `world.json`.
11. A project with one map still exports a valid `world.json` with empty `links`.

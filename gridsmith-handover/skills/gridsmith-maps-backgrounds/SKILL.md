---
name: gridsmith-maps-backgrounds
description: Build game maps (terrain, paths, objects, markers, exits, spawns, encounters, links between maps) and side-view battle backgrounds with Gridsmith, and check them for problems a player would hit. Use for any map or scene layout request. Load gridsmith first, and gridsmith-tiles-and-sets if the tileset does not exist yet.
---

# Maps and battle backgrounds

## Maps
A map uses one or more tilesets. Coordinates are **cells** for terrain (`edit_tilemap`) and **pixels** for objects (`place_object`, anchor point) and markers.

### Order of work
1. Make sure the tileset exists (`list_assets`, or `get_state`). If not, generate one first.
2. `create_map {id, size:[w,h], tilesets:[...], fill:"grass"}`. The reference game view is 30x17 cells (480x270); real maps are larger, for example 40x30.
3. Terrain, big shapes first: `edit_tilemap {mapId, ops}` with `terrain_rect`, `terrain_path {terrain, points, width}` for roads and rivers, `terrain_cells`, then `scatter {terrain, density, on, seed}` for natural spots. Edges join automatically. Batches are atomic and one undo step.
4. `paint`/`erase` on a layer for single tiles (detail, walls, overhead).
5. Objects: `place_object {mapId, objects:[{asset, at:[x,y], flipX?}]}`. `at` is the object's anchor (bottom centre of its footprint), so y is its ground line. Footprint, collision and sort line come with the asset.
6. Markers: `set_markers {mapId, markers}` replaces the whole list, so send all of them. Types: spawn, townsfolk, door, exit, trigger, encounter. A marker is a point (`at`) or area (`area`). Exits carry `properties {to: mapId, marker: markerId}`; encounters carry `properties {background: backgroundId}`.
7. **Look**: `preview_map {mapId, rect?, frames:"game"|"max"}` after every batch of edits. The outline shows what the player sees. Zoom into a `rect` of cells to inspect joins.
8. `check_map {mapId}` before finishing: unreachable areas, broken exits, overlapping objects, blocked spawns, missing tiles. Fix all of them or explain each to the user.

### Layout craft
- Give the player a readable route: a path with a branch, a clearing, and a landmark. Not a uniform scatter.
- Cluster objects (trees dense at borders, thin in the middle), vary sizes, keep a clear 2-cell margin around paths and doors.
- Borders: forest or water on the edge, no hard rectangle of grass cut by void.
- Do not scatter rocks and flowers on paths. Use `scatter ... on:"grass"`.
- Exits: place the exit marker at the map edge on the walkable route, and the matching `marker` on the other map so the player lands beside it, not on top of it.
- Reference scene: `generate_sample_map {blueprintId, features:["reference"]}` lays out the approved 30x17 forest scene. Study it before designing something larger.

### Linking maps (world links)
Exit markers name a target map and marker. `check_map` reports broken exits. When you create the target map later, give it the matching marker id. Keep marker ids short and lowercase (`west`, `cave_in`).

## Battle backgrounds
Side-view scenes, 640x360, in layers (sky, distance, middle, ground, foreground). The bottom-centre 480x270 is always visible: **everything important goes there**; the rest can be cropped.
1. `create_background {id, scene:"forest_day"|"forest_dusk"|"cave"|"village"}` for a good start, or `layers:[{id, recipe|documentId|image, scroll:[x,y]}]` for your own. Use `overwrite` only with the user's agreement.
2. `render_preview` it. Check horizon height, contrast between ground and sky, and that nothing busy sits where the party and enemies stand.
3. `set_battle_positions {backgroundId, groundY, party:[[x,y]...], enemies:[[x,y]...]}` sets the ground line and places; the preview shows real sprites with the safe frame. Party on the left (facing e), enemies on the right (facing w). Stagger y by a few pixels for depth.
4. Slow scroll on far layers (small x values), faster near ones. Sky and distance low contrast so characters read.
5. Link it from a map's encounter marker (`properties.background`).

## Mistakes to avoid
- Placing objects by cell numbers: object `at` is pixels.
- Replacing markers with a partial list.
- Maps with unreachable spawn areas: always `check_map`.
- Battle backgrounds with bright detail behind the characters.

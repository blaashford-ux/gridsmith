---
name: gridsmith-tiles-and-sets
description: Make tiles, terrains with auto-joining edges, trees, rocks, flowers, buildings and complete themed sets ("a forest set", "autumn, no water, add a cabin") in Gridsmith using recipes, blueprints, tilesets and autotiles. Use for anything that repeats or tiles on a map. Load gridsmith first.
---

# Tiles, terrain, objects and sets

## Concepts
- A **recipe** (`recipe/1` JSON) is a declarative list of operations on a canvas of material and level values: shapes, textures, forms, shading, finishing, natural-shape ops. Colours come from the theme at the end. Same recipe + seed = same pixels. Read `gridsmith://recipe-format`, and `list_recipe_ops` for the exact arguments and an example for each op.
- A **blueprint** (`blueprint/1`) is a checklist that defines a complete set (shipped: `outdoor_forest`, `interior_house`). Groups of items: terrain, tile, cliff, object, animated_tile, animated_object, canopy.
- A **tileset** holds tiles at fixed slots, terrains (with edges), and objects. Tile positions never move or get reused, so maps stay valid.
- A **terrain** has a material, a draw priority (higher draws over lower) and collision. Its 16 corner edge tiles join automatically on a map.

## Fast path: "make a forest set"
1. `list_blueprints`, `get_blueprint`.
2. Turn the user's wishes into `changes`: `{omitGroups:["water"], omitItems:[...], swapMaterials:{"grass":"foliage"}, addItems:[...]}`. "Autumn, no water, add a cabin" is exactly that.
3. For a kind of set that has no blueprint (a cave, a desert town), write one with `save_blueprint` (format `blueprint/1`: groups of items, each with a recipe) and plan from that.
4. `plan_set {blueprintId, tilesetId?, changes}`. Read the plan: items to make, skipped, **recipes missing**. If a recipe is missing, write it (see below) with `save_recipe` before generating, or tell the user.
5. `checkpoint`, then `generate_set {planId, seed?}` returns a job. Poll `job_status` until done (`cancel_job` stops it and writes nothing). Everything is one undo step.
6. `check_set {blueprintId}`: missing_items, seams, edge_continuity, off_theme_colors, missing_collision, repetition, material_contrast, profile_limits. Fix what it names, usually with `regenerate_item {itemId, seed}` (keeps the tile slot).
7. Show it in use: `generate_sample_map {blueprintId, size:[30,17], seed}` and look at the preview. Do not hand over a set you have not seen on a map.

## Making or changing one asset with recipes
1. `list_recipes {query}` (starter library: grass, oak, pine, bush, rocks, flowers, dirt path, mossy stone) and `list_recipe_ops`. Start from the nearest starter and change its parameters before writing a new one.
2. `run_recipe {id, count:4, seed, into, params}` makes variants and a contact sheet. Look at it. Change `seed` for a different roll, `params` for character (for example `{"moss":0.6}`).
3. If it needs a new look: `save_recipe {recipe}`. It trial-runs and reports bad arguments with the step and field. Use `"$name"` references with a `params` block so the user can tune it. Outline last. Set `tileable: true` for ground tiles.
4. A live recipe layer on a document can be re-tuned later with `set_parameters {documentId, layer, params, seed}` ("make the moss thicker" is one number).
5. `set_style {light, outline, shadeSteps, detail}` sets the project style sheet every recipe reads. Set it once at the start so assets look related; changing it later restyles everything.

### Recipe craft (what makes tiles good)
- Ground tiles: low contrast. If the base tile has strong marks it will look like wallpaper when repeated. Few light-level accents, uneven spacing, 3 to 4 variants. `check_tiles` finds seams.
- Use three to four ramp levels per material. A detail step should differ from the base by one level only.
- Trees and rocks: build shape first (`leaf_clumps`, `conifer_tiers`, `trunk`, `rock_facets`), then light (`light`, `rim_light`), then `moss_cap`/`leaf_dapple`, then `selective_outline` or `outline`. Vary `seed` and size so two trees never match.
- Water: use `water_ripples`, 4 animation frames. Edges of ponds: `terrain_edge` through `build_autotile`.
- Keep recipes small (10 to 25 steps). Reuse with the `call` op instead of copying.

## Terrain edges and walls
- `define_terrain {tilesetId, terrain, material, priority, collision}`.
- `build_autotile {tilesetId, terrain, set:16}` builds the 16 corner edge tiles. `set:47` builds the 47 blob tiles plus faces for walls and cliffs. `source` is a recipe id or default for that terrain.
- Priority decides who draws over whom: water lowest, grass, dirt path above grass, and so on.
- `edit_tileset {action:"add", tiles:[{name, documentId}]}` adds a hand-drawn tile. `set_props` sets animation `ms`. Tiles are never moved.
- `check_tiles {tilesetId}` after any change: seams when repeated, edge borders that do not line up, duplicates, off-theme colours.

## Objects and buildings
- `create_object {tilesetId, id, documentId | recipe, collision?}` registers a multi-tile object (tree, rock, well).
- `set_footprint {objectId, footprint:[w,h in tiles], anchor:[x,y] bottom centre in art pixels, collision:[[x,y,w,h]], sortY, markers, blocksMovement}`. Collision is the **trunk or base, not the canopy**. `sortY` is where a character passes from in front to behind. Flowers: `blocksMovement:false`.
- `assemble_building {tilesetId, id, width, storeys, roof:"gable"|"flat", openings:[{type:"door",x},{type:"window",x,floor}], seed}` builds a house or shop with footprint, collision, sort line and a door marker. Put the door on the ground floor, windows aligned in columns.
- Always preview an object on a map (`place_object` into a scratch map, `preview_map`) to judge scale next to a 16x32 character.

## Mistakes to avoid
- Generating a set before choosing the theme and style: restyle costs a full regenerate.
- Ignoring `check_set` repetition and material_contrast warnings: they predict ugly maps.
- Editing tile art by hand in a generated tileset without telling the user: regeneration can overwrite items. Prefer `regenerate_item` or recipe parameters.
- Collision rectangles covering the whole sprite: players get stuck on leaves.

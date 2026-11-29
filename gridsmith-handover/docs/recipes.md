# Recipes and blueprints

Schema: schemas/recipe.schema.json. A recipe is a list of operations on a canvas of material and level values; colours are looked up in the project theme at the end, so one recipe works under any theme.

## Rules
- `material` names a theme ramp. `level` counts from darkest (0) and is clamped to the ramp length. Ramps of different lengths are sampled proportionally.
- `"$name"` takes a value from `params`.
- `id` names the area a step produced; `mask` limits a later step to it; `into` draws on a named layer.
- All randomness comes from the recipe seed plus the step index plus the variant number.
- If a theme lacks a material, use the nearest ramp by name table, then by colour, and report it.
- Op arguments other than `op`, `id`, `into`, `mask` are validated by the engine per op. Define each op's argument record in code and publish it through list_recipe_ops.

## Operations
| Group | Ops (main arguments) |
| --- | --- |
| Shapes | fill(material,level), rect/ellipse(rect,fill), polygon(points), line, curve(points,width), blob(sides,jitter), combine, subtract(masks) |
| Texture | noise(type,scale,levels), cells(count,gap,gapLevel), scatter(density,stamp), bricks, planks, shingles, grain, speckle(count) |
| Form | mirror(axis), repeat, radial(count), grow, shrink, jitter_edges(amount) |
| Shading | light(direction), ramp_shade, bevel(depth), rim_light, drop_shadow, dither_gradient |
| Finishing | outline(color,inner), selective_outline, palette_map, cleanup |
| Composition | layer, mask, call(recipe,params,at), stamp(image,at) |

## Natural-shape ops, ported from forest.py
| Op | Prototype function | What it does |
| --- | --- | --- |
| grass_tufts | grass | Small V tufts with a lit tip; wraps at tile edges; 4 variants |
| terrain_edge | corner_mask, path_tile, water_tile | 16 corner tiles with wobbled edge, rim and bank shading |
| water_ripples | water_tile | Short moving highlight lines, 4 frames, placed by variant |
| leaf_clumps | clump, oak, bush | Scalloped discs lit from top left, layered back to front |
| leaf_dapple | leaves | Scattered one-step highlights |
| conifer_tiers | pine | Stacked jagged skirts, shaded left to right |
| trunk | trunk | Flared, bark-streaked trunk with roots |
| rock_facets | rock | Irregular polygon split into flat facets around facet seeds |
| moss_cap | rock, log | Ragged moss along top pixels |
| blade_cluster | tallgrass | Leaning blades, dark base to light tip |
| flower_cluster | flower | Small four-petal heads on stems |
| log_body, ring_end | log, stump | Barked cylinder and ringed cut face |

The prototype's weak spots are the first things to improve: same-kind trees look alike, path and pond outlines step visibly, rocks are smooth.

## Style sheet
Per project, overridable per blueprint: light direction, outline treatment, shade steps, detail level. Every op reads it.

## Blueprints
Schema: blueprint. examples/forest.blueprint.json is the shipped forest set. Tile sizes there are starting values.
- plan_set lists what exists, what will be made and which recipe covers each item. Items without a recipe are reported, so Claude can write one with save_recipe before generate_set.
- The app ships recipes for every forest item, so the Generate button works without Claude.
- generate_set is a job: progress, cancel, resume. One checkpoint before it, so the whole set undoes.
- Redoing one item keeps the others and its tile slot.
- check_set returns item id, check name and detail for each problem.

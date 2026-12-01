# Recipes

A **recipe** makes a picture from a short list of steps instead of drawing it: fill a base, add texture, shape a tree crown, light it, outline it. Recipes are plain text (JSON), not programs, and the same recipe with the same **seed** always gives the same pixels. Colours come from the theme at the end, so one recipe works in every theme.

Use recipes for anything you want many of, or want to change by turning a dial: grass and ground tiles, trees, rocks, bushes, flowers, bricks and stone, crates. The starter library has grass, oak, pine, bush, rocks, flowers, dirt path and mossy stone.

## The Recipe editor
Open a recipe from the browser (Recipes folder) or make one with New > Recipe.
- Built-in recipes are **read-only**. **Copy into project** makes your own to change.
- The recipe text is shown and can be edited. **Preview** draws it without saving.
- **Save recipe** stores your changes. The recipe keeps its id (its name): to make another recipe use New > Recipe.
- **Make documents from this recipe** runs it and creates real pictures (tiles, objects) you can use in tilesets and maps. The variants come from different seeds.

## How a recipe works
- **Materials and levels:** a step fills a shape with `material` (a theme ramp such as `grass`) at a `level` (0 darkest). Ramps of different lengths are sampled proportionally.
- **Parameters:** `"$name"` takes a value from the recipe's `params`, so one number ("moss", "variety") changes the look.
- **Seed and variants:** all randomness comes from the seed plus the step and variant number. A different seed is a different roll of the same recipe.
- **Operations**, in groups: Shapes (fill, rect, ellipse, polygon, line, curve, blob), Texture (noise, cells, scatter, bricks, planks, shingles, grain, speckle), Form (mirror, repeat, radial, grow, shrink, jitter edges), Shading (light, shade, bevel, rim light, drop shadow, dither gradient), Finishing (outline, selective outline, palette map, cleanup), Composition (layer, mask, call another recipe, stamp), and **natural shapes** (grass tufts, terrain edges, water ripples, leaf clumps, leaf dapple, conifer tiers, trunks, rock facets, moss caps, blade clusters, flower clusters, logs).
- **Style sheet:** the project's light direction, outline treatment, shade steps and detail level are read by every operation, so pieces look related. Set it once at the start.

## Good recipes
- Ground tiles should be low contrast. A strong mark repeats like wallpaper. Use one or two accents and three or four variants.
- Build the shape first, then light, then detail, then outline last.
- Keep recipes short (10 to 25 steps) and reuse others with the call operation.
- Mark ground tiles `tileable` so edges wrap.

## With Claude
This is where Claude is strongest, because the format is text.
- "Give me eight crate variations." (`run_recipe` with eight seeds and a contact sheet)
- "Make the moss thicker." (`set_parameters`, one number)
- "Write a recipe for a cracked stone floor that tiles."
- "Make the pine trees taller and darker."

Tools: `list_recipe_ops` (every operation with an example), `list_recipes`, `save_recipe` (trial-runs the recipe and reports the step and field of any mistake), `run_recipe`, `set_parameters`, `set_style`. The recipe format is also available to Claude as the resource `gridsmith://recipe-format`. See the [tool reference](tool-reference).

## See also
[Tilesets, terrains and objects](tilesets) (recipes feed whole sets), [Themes](themes), [Sprites](sprites).

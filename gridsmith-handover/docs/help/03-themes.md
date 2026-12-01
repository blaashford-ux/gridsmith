# Themes, profiles and palettes

## The colour theme
A project has one **colour theme**: a set of colours grouped into **materials** (grass, foliage, pine, bark, dirt, water, stone, wood, metal, cloth, skin, hair, red, yellow, white, purple, pink, and an outline colour). Each material is a **ramp** of shades from dark to light, and a colour is named `material.level`, for example `grass.2` or `outline.0`. Level 0 is the darkest.

Because art refers to material and level instead of fixed colours:
- Changing the theme recolours the whole project at once, keeping every shade in its place.
- Recipes, tilesets and characters work in every theme.
- Variants (a red tunic, a blue tunic) are a swap of one ramp for another.

Built-in themes: SNES, Mega Drive, Game Boy, NES, PICO-8, DawnBringer 32, Endesga 32, Resurrect 64, and a custom starter. The colours of the fixed palettes were taken from public listings; their credits are in the About window.

## Changing the theme
Ask Claude (`set_theme`, with a preview first) or, in the app, create the project with the theme you want. Changing it later maps colours by material and level, shows a before and after, and makes a checkpoint first, so you can go back. See [Working with Claude](using-claude).

## Editing colours
- To recolour one thing everywhere (auburn hair instead of brown), change the theme colour (`hair.2`). Every picture using it updates.
- To make a new ramp, give a base colour and the number of steps. Gridsmith builds a dark-to-light ramp with a small hue shift (shadows cooler, lights warmer), which looks better than simply darkening.
- On characters, **swatches** swap a material to another ramp for one character. See [Characters](characters).

## Hardware profiles
A project can follow the limits of a real console:

| Profile | Colours | Palettes | Sizes |
| --- | --- | --- | --- |
| free (default) | 24-bit, about 256 per picture | optional | any; 16x16 tiles, 16x32 characters |
| snes | 15-bit (32,768 colours) | up to 8 sprite palettes of 15 colours plus transparent | sprites 8, 16, 32 or 64 square; tiles 8 or 16 |
| megadrive | 9-bit (512 colours) | 4 palettes of 15 colours plus transparent | sprites 8 to 32 per side in steps of 8; tiles 8 |
| custom | your own | your own | your own |

Breaches show as warnings, with a location and, where possible, a fix. Ask Claude to run `validate_profile` before exporting for hardware.

## Default sizes
Tiles 16x16, characters 16x32 (drawn inside a 48x48 frame), portraits 96x96, game screen 480x270 (the view can grow to 640x360), battle backgrounds 640x360 with the important part in the bottom-centre 480x270. These come from the project and can be changed when you create it.

## With Claude
- "Show me this project in the Endesga 32 theme." (a preview, nothing changes)
- "Make hair.2 a warmer auburn."
- "Make a purple ramp for magic items."
- "Check everything against the Mega Drive profile."

Tools: `list_themes`, `set_theme`, `get_palette`, `edit_palette`, `quantize`, `make_variant`, `validate_profile`. See the [tool reference](tool-reference).

## See also
[Sprites and pixel drawing](sprites), [Converting pictures](convert) (the picture is reduced to the theme's colours), [Exporting and publishing](export) (palettes ship to the game so characters can swap colours).

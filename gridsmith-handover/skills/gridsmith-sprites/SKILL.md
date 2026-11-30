---
name: gridsmith-sprites
description: Make single sprites, icons, items and UI pieces in Gridsmith: convert a photo or drawing to pixel art, draw by hand with the draw tool, fix pixels, recolour with palettes and variants, quantize, and check hardware profile limits. Use for any one-off pixel graphic that is not a tile, a character body, or a map. Load gridsmith first.
---

# Sprites, icons and objects

Two ways to make a sprite: **convert** a source image, or **draw** it. Often both: convert for the shape and colours, then touch up by hand.

## A. From an image (live grid conversion)
Each cell of a grid laid over the picture becomes one pixel in theme colours. The original is never changed, and the conversion stays live: change the grid or sampling later and the result updates, while hand fixes are kept.

Steps:
1. Read `docs/choosing-a-source-image` advice before starting: one subject, plain background, even light, bold flat shapes, full figure filling the frame. A photo gives a **colour-and-shape start**, not a finished sprite. Say this to the user if the source is busy.
2. `import_image {path, outputSize}`. Characters are `[16,32]`, items `[16,16]`, busts and portraits `[96,96]`. For lots of detail convert larger (for example 32x64) and redraw the important parts.
3. `render_preview` with `labels: true` and `scale` 12 to 16.
4. Background: `set_adjustments` with `remove: {method:"flood", seeds:[[x,y]], tolerance:0.1}` (or `color_key`, `lasso`, then `shrink`/`grow` to drop the halo). Then fit the grid to the subject with `set_grid` (origin and cell size in source pixels, fractions allowed) so the figure fills the cells.
5. Contrast: `set_adjustments adjust` `{contrast:0.2..0.4, saturation:0.2..0.4, sharpen:0.3..0.8}` helps features survive averaging.
6. Sampling: default `average`. `set_sampling` with `cells` can set eyes, belts, outlines to `darkest_feature` and glints to `lightest_feature`; `dominant` or `median` for noisy regions.
7. Colour reduction: `set_adjustments quantize {mode:"theme", dither:"none"}` (flat art) or `bayer4` for gradients. `mode:"profile_space"` for SNES/Mega Drive limits.
8. Cleanup: `set_adjustments cleanup {strayPixels:true, smooth:true, outline:"outer", outlineColor:"outline.0"}` removes stray pixels, smooths jaggies and adds an outline.
9. Hand fixes: `read_pixels` to see exact cells with a legend, then `override_cells` for individual pixels. These survive grid changes. `color: null` makes a pixel transparent.
10. Many images that must match: `convert_batch` with one preset, then `preview_contact_sheet`.

Do not keep tweaking the grid for ten rounds. If three rounds of grid/sampling are not enough, switch to hand fixing or redrawing.

## B. Drawing with `draw`
`draw {documentId, layer, frame, ops}`, up to 500 ops, atomic. Read `gridsmith://draw-ops` for the full schema. Ops: `pixels`, `rows`, `line`, `rect`, `ellipse`, `polygon`, `fill`, `replace`, `shade`, `outline`.
- Best for exact small art: the `rows` op takes text art with a legend: `{"op":"rows","at":[4,6],"legend":{"o":"outline.0","g":"grass.2","h":"grass.3",".":null},"rows":[".ooo.","ogggo","oghgo",".ooo."]}`.
- Plan on a 16x16 or 16x32 grid. Draw the silhouette with `outline.*`, fill with mid levels, add one highlight level top-left and one shadow level bottom-right, then `outline` to close gaps.
- Use `symmetry: "h"` on `pixels`/`rows` for symmetrical objects, `"tile"` for wrapping textures.
- Put your marks on a named layer (`manage_layers add`) such as `touchup`, so the user can hide or discard them.
- Work in small batches and `render_preview` (scale 12+, labels on) after each. Fix mistakes with `read_pixels` then `draw` on exact coordinates, not by redrawing everything.
- `select_and_transform` moves, copies, flips, rotates (90/180/270), scales or deletes a rect or all pixels of a colour.
- `manage_frames` adds frames, sets `ms`, and `tag`s ranges for simple animations (`tag {name,from,to}`).
- `set_slices` names pivots, hitboxes, hurtboxes and nine-patch borders on a document. Give UI panels a `ninepatch` slice with `center`.

## Recolours and variants
- `edit_palette changes [{colorId, hex}]` recolours one theme colour everywhere. Use `ramp {material, generate:{base, steps, hueShift}}` to make a good dark-to-light ramp from one colour.
- `make_variant {assetId, newId, swaps:{cloth:"dirt"}}` copies a document with materials swapped level for level. Best way to get red/blue/green versions of an item.
- `quantize {documentId, count, dither}` reduces a document to at most `count` theme colours.
- `set_theme` with `preview: true` shows before and after for a whole project. Apply only after the user agrees.

## Checks before handing over
- `render_preview` at 1x (scale 1) as well as zoomed: it must read at real size.
- `get_palette documentId` for the colour count; keep it modest.
- `validate_profile` for snes/megadrive projects.
- `compare` two frames or a before/after to count changed pixels.
- Export for a quick look: `export {documentId, format:"png", path, scale:4}` (needs the folder approved; `overwrite` to replace).

## Common mistakes
- Converting a dark, busy photo and expecting detail: simplify the source or redraw.
- Anti-aliased soft edges: pixel art has hard edges. If edges look soft, quantize without dither and clean up.
- Using many near-identical colours: stay on theme ramp steps.
- Orphan pixels and one-pixel noise inside flat areas: `cleanup`, or fill them.
- Outline broken at corners: run `draw {op:"outline"}` last.

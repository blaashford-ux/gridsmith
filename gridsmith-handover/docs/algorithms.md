# Methods that need to be exact

## Conversion
1. Apply adjustments to a copy of the source, then the removal mask (removed pixels get alpha 0).
2. Cell (i,j) covers x from originX + i·cellW to originX + (i+1)·cellW, likewise y. Edges may be fractional.
3. Each source pixel is weighted by the area of it inside the cell. Area outside the image counts as transparent.
4. Coverage = Σ(area·alpha) / cell area. Below alphaThreshold (default 0.5) the output is transparent.
5. Colour by method, over covered pixels weighted by area·alpha:
   - average: mean in linear light (sRGB decode, mean, encode, round half up). `linearLight:false` means a plain sRGB mean.
   - median: weighted median of each Oklab channel taken separately, converted back.
   - dominant: group by the top 4 bits of each RGB channel; take the heaviest group's weighted mean; ties go to the darker group.
   - center_weighted: average with extra weight 1 − 0.75·d, d = distance from cell centre divided by half the cell diagonal.
   - darkest/lightest_feature: if pixels with Oklab L at least 0.15 below (above) the cell median L hold ≥ 15% of the weight, average those; else average.
6. Quantise to the document palette by Oklab distance (ties: lower palette index). Dither after sampling, in output-pixel space.
7. Apply overrides last.

The thresholds in 5 are starting values; keep them in one place and tune on real images.

## Terrain edges (16 corner tiles)
Proven in reference/forest/forest.py.
- The map stores one terrain per cell. The picture is drawn on a display layer offset by (−8,−8), (w+1)×(h+1) tiles.
- Display tile (i,j) looks at four cells: TL (i−1,j−1), TR (i,j−1), BL (i−1,j), BR (i,j). Cells outside the map copy the nearest cell.
- For one terrain over another: index = TL·8 + TR·4 + BL·2 + BR (1 = this terrain). 0 draws nothing.
- The mask is a smoothstep blend of the corner values, with a wobble that is zero at tile edges so neighbours meet.
- Several terrains: draw in priority order, each testing "this terrain or higher".
- Interior variation (ripples, specks) comes from a variant chosen by a hash of (i,j,seed). Avoid linear formulas: they show as a grid.
- Walls and cliffs use the 47-tile blob rule on the cell grid (no offset) plus a face of set height.

## Placement and depth
Objects have an anchor (bottom centre of the footprint) and sortY. Draw in order of anchor y. Ground shadows are one darker shade of whatever is underneath (looked up through the theme ramps), not transparency.

## Screen scale (screen.ts)
```
physW = floor(cssW · devicePixelRatio); physH likewise
scale = max(1, min(floor(physW/480), floor(physH/270)))
viewW = min(640, floor(physW/scale)); viewH = min(360, floor(physH/scale))
canvas CSS size = viewW·scale/devicePixelRatio by viewH·scale/devicePixelRatio
```
Centre it with plain borders. Recompute on resize and when devicePixelRatio changes.

## Directions
- Built facings: s, se, e, ne, n. With Has weapon off: sw, w, nw mirror se, e, ne.
- Re-shade after mirroring: keep the mirrored material of each pixel. Within each row, for each unbroken run of one material, reverse the order of the shade levels, so light stays top left. Leave outline pixels and regions marked front-only or back-detail as mirrored. This is a starting method: show the user results before relying on it.
- With Has weapon on: sw, w, nw use the mirrored, re-shaded body; the weapon is placed from its own anchors and draw order; one-sided pieces use their own art for all eight.
- Base body transfer: for each facing, map the user's colour roles onto the base body by part; copy close-fitting details by position within the part; anything outside the silhouette must be an attachment piece.

## Animation
- A motion template moves parts; distances scale by (part size / size at referenceHeight), then snap to whole pixels.
- Order per frame: transform parts, fill hidden areas, composite by draw order, add pieces, rebuild outlines, apply overrides.
- shear slides rows in proportion to their distance from the pivot; lift removes shin rows and raises the foot (see walk.py).
- Flowing pieces (deferred, not in version 1): rows above fixedRows follow the anchor; lower rows are offset by sway scaled by depth, delayed by lagFrames.
- swing moves the lower half of an arm up or down by whole pixels (the front-view arm swing).
- field_walk: examples/field_walk.motion.json transcribes walk.py approximately (the script treats side-view legs as a near and far copy). Improve the side view.
- Battle animations are pure side view. The party stands on the left and faces e; mobs stand on the right and face w. With Has weapon off, w is the mirrored, re-shaded e. Collapse exists in battle only.
- Checks: first/last frame jump, planted-foot slide, holes between parts, stray single pixels, off-palette colours.

## Counts to test against
| Character | Field | Battle |
| --- | --- | --- |
| Player | idle 4×8 + walk 4×8 + tool 5×8 = 104 (65 unique when mirrored) | idle 4 + attack 5 + skill 6 + defend 3 + hurt 3 + collapse 5 = 26 |
| Townsfolk | idle + walk = 64 (40 unique) | none |
| Creature mob | move 4×8 = 32 | idle 4 + attack 5 + hurt 3 + collapse 5 = 17 |

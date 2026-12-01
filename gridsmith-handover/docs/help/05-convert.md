# Converting pictures

Gridsmith turns a photo or drawing into pixel art by laying a **grid** over it: each grid square's average colour becomes one pixel, in your theme's colours. The conversion stays **live**: change the grid, the sampling or the colour reduction later and the result updates, while your hand fixes are kept. The original picture is never changed.

> A photo gives you a colour-and-shape start, not a finished sprite. A 16x32 character is 512 pixels: the whole figure, face included, has to fit in them. Expect to fix some pixels by hand.

## Choose a good source
- One subject, the whole figure (or object), standing straight on and filling the frame.
- A plain or flat background, or one you will remove in a minute.
- Even light. Strong cast shadows turn into dark blobs.
- Bold shapes and flat colour areas. Fine texture (fabric weave, hair strands) averages to mush.
- A 1:2 shape for characters (the sprite is 16x32). If you make a reference for conversion, ask for: flat colours, thick dark outline, simple shading, plain background, full body, front view.

## Start
1. Bring the picture in: New > Source image (import a picture)..., or Image > Import image into the open asset. Imported originals are stored in the project's sources and are never changed or deleted by Gridsmith.
2. Click the source in the browser. The **Source image** page offers **Convert this image into** a sprite, tile, portrait and so on: pick a kind and it makes a blank asset with your picture attached and opens the Convert window.
3. Or open a picture you already converted and choose Image > Open convert workspace.

## The Convert window
The source with its grid is on the left, the pixel result on the right. Hover a pixel and its grid square is highlighted on the source, and the reverse. The **? Help for this window** button is at the top of the tools.

### Tools on the source
- **Move grid:** drag the grid. The mouse wheel zooms the view; Ctrl+wheel scales the grid.
- **Crop box:** drag a box around the part you want; the grid fits to it, whatever its shape.
- **Lasso: remove background:** click points around what to remove. Enter or double-click finishes, Esc cancels.
- **Flood remove** and **Colour key remove:** click a colour region to remove it (or that colour everywhere). The **tolerance** slider sets how similar a colour must be.
- **Erase brush** and **Restore brush:** paint over what to remove, or bring back (size in source pixels).
- **Tighten edge** and **Loosen edge** shrink or grow what is left by one pixel, to drop the halo the lasso leaves. **Bring back whole background** undoes all removal.
- **Fit grid to what is left** makes the figure fill all the grid cells instead of 60 per cent of them. **Detect blocky grid (pixel art)** finds the grid of a picture that is already pixel art. **Fit whole image** and **Reset view** reset the view.

### Settings
- **Sampling:** how each square becomes a colour: average (the default), median, dominant, centre-weighted, darkest feature or lightest feature (the last two keep thin dark lines or glints). You can set a few squares differently, such as the eyes or a belt buckle.
- **Linear-light average:** blends in a way that keeps bright and dark areas truer.
- **Picture adjustments:** contrast (+0.2 to +0.4), saturation (+0.2 to +0.4) and sharpen (0.3 to 0.8) help features survive averaging.
- **Colour reduction:** to the theme, to the hardware profile's colour space, or to a generated palette, with optional **dither** (none, Bayer 2, 4 or 8, Floyd-Steinberg, Atkinson) and a strength.
- **Cleanup:** **Remove stray pixels**, **Smooth jagged edges**, and an outline (outer or inner) in a colour you choose.
- **Fix by hand:** left-click a result pixel to set it to the chosen colour; right-click to give it back to the conversion. Your fixes survive changes to the grid and sampling.
- **Flatten to pixels** ends the conversion and keeps the result as ordinary pixels, ready to touch up in the [sprite editor](sprites).
- **Undo** and **Redo** work inside the window.

## A good order
1. Remove the background and tighten the edge.
2. Fit the grid to what is left.
3. Adjust contrast, saturation and sharpen.
4. Pick the sampling; set difficult squares to darkest or lightest feature.
5. Reduce colours (no dither for flat art, Bayer for gradients), then cleanup.
6. Fix the last pixels by hand. If three rounds of grid and sampling changes do not help, flatten and redraw by hand instead.

## When to use something else
- Faces and busts: convert into a 96x96 portrait document: it keeps about 18 times the pixels.
- Lots of detail: convert to a larger size first (for example 32x64), then redraw the important parts at the real size.
- A character you want in all directions: start from a base body and pieces ([Characters](characters)). A photo gives one view only.

## With Claude
"Turn this photo into a 16x32 villager in the SNES profile." Claude imports the picture, looks, sets the grid, removes the background, chooses sampling and colours, previews, and fixes single pixels. Tools: `import_image`, `set_grid`, `set_sampling`, `set_adjustments`, `override_cells`, `convert_batch` (many pictures with one preset so they match), `render_preview`, `read_pixels`. You can take over in the Convert window at any point. See [Working with Claude](using-claude) and the [tool reference](tool-reference).

## See also
[Sprites and pixel drawing](sprites), [Themes, profiles and palettes](themes), [Portraits](portraits), [Backgrounds](backgrounds) (the same conversion works on whole scenes).

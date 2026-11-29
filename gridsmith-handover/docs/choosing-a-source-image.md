# Choosing and preparing a source image

Photo conversion gives you a **colour-and-shape start**, not a finished sprite. A 16x32 sprite is 512 pixels: the whole
figure, face included, has to fit in them. That is why a photo of a person in front of a busy wall comes out muddy, however
good the conversion maths is (it is checked against an independent reference in `tests/golden`).

## What makes a good source
- **One subject**, full figure (or the whole object), standing straight on, filling the frame.
- **A plain or flat background** (or one you will remove in a minute). Busy backgrounds leak into the edge cells.
- **Even light.** Strong cast shadows turn into dark blobs.
- **Bold shapes and flat colour areas.** Fine texture (fabric weave, hair strands, stone) averages to mush.
- **A 1:2 shape for characters** (the sprite is 16x32). Crop to the figure first; the crop box and "fit / fill / stretch" handle other shapes.
- If you are generating or drawing a reference for conversion, ask for: *flat colours, thick dark outline, simple shading, plain background, full body, front view*.

## Steps in the Convert window
1. **Remove the background** with the lasso, then **Tighten edge** to drop the halo the lasso leaves.
2. **Fit grid to what is left** so the figure fills all 16x32 cells instead of 60% of them.
3. **Picture adjustments:** a little contrast (+0.2 to +0.4), saturation (+0.2 to +0.4) and sharpen (0.3 to 0.8) help features survive averaging.
4. **Sampling:** `average` for the body; set a few cells (eyes, belt buckle, outline) to `darkest feature` or `lightest feature`.
5. **Cleanup:** remove stray pixels, smooth jagged edges, add an outer outline.
6. **Fix by hand:** click result pixels to set them, right-click to give them back to the conversion.

## When to use something else
- **Faces and busts:** convert into a 96x96 portrait document. It keeps about 18 times the pixels.
- **Anything with lots of detail:** convert to a larger size first (for example 32x64), then redraw the important parts at the real size.
- **Characters you want in all directions:** start from a base body and attachment pieces (later phases); a photo gives one view only.

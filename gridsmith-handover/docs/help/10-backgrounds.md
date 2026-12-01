# Battle backgrounds

A battle background is the side-view scenery behind a fight, made of layers that can scroll at different speeds. It is **640x360**, anchored at the bottom centre. The **bottom-centre 480x270 is always visible**, so everything important goes there; the rest can be cropped on a smaller window.

Layers, from far to near: sky, distance, middle, ground and foreground. Each layer is its own transparent picture. A background also has a **ground line** and **positions** for the party (on the left, facing right) and the enemies (on the right, facing left).

## The Background editor
Open a background from the browser, or make one with New > Background.
- The picture shows the scene. **Show safe frame and ground line** overlays the 480x270 safe area (yellow), the ground line (white), and the party (blue) and enemy (red) spots.
- **Layers (farthest first):** select a layer to change it. **Add layer...** makes a new full-size layer from a **recipe**, one of **your pictures**, or an **image file** (the original is never changed), with a scroll speed; it goes in front. **Remove** deletes the selected layer (a background keeps at least one). **Move farther** and **Move nearer** change its place in the stack.
- **Scroll speed** of the selected layer: x and y. 0 stays still, 1 moves with the ground. Far layers are slow, near ones fast.
- **Where they stand:** drag the blue and red spots and the white ground line on the picture, or type the ground line's y. **Add party spot**, **Add enemy spot** and the matching remove buttons change how many stand there (each side keeps at least one).
- **Start over from a scene:** **Regenerate this scene** rebuilds everything from a starting scene (`forest_day`, `forest_dusk`, `cave` or `village`) and a seed. This replaces the layers, so use it for a fresh start.

Every change is one undo step.

## Making a good one
- Keep the area behind the characters calm: low contrast and little detail where the party and enemies stand.
- Make the sky and distance lower in contrast than the ground, so characters read.
- Slow scroll on far layers, faster on near ones.
- Check horizon height: the ground line should sit where the characters' feet will be.
- Link the background from a map's **encounter** marker (property `background`), so the game knows which scene to use. See [Maps](maps).

## With Claude
- "Make a forest dusk battle background."
- "Move the ground line lower and stagger the enemies a little."
- "Make the foreground darker so the party stands out."
- "Add a slow mist layer between the middle and the ground."
- "Build a background from my own layers: this sky picture and a recipe for the hills."

Tools: `create_background` (from a scene, or your own layers made from recipes, documents or imported images, each with a scroll rate), `edit_background` (add, remove, move and tune one layer without remaking the rest), `set_battle_positions` (ground line, party and enemy places, previewed with real sprites), `render_preview`. See the [tool reference](tool-reference).

## See also
[Maps](maps), [Converting pictures](convert) (the same conversion works on a whole scene or one layer), [Exporting and publishing](export) (each layer publishes as a transparent PNG, with scroll rates and positions in the manifest).

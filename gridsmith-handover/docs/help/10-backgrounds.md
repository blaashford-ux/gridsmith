# Battle backgrounds

A battle background is the side-view scenery behind a fight, made of layers that can scroll at different speeds. It is **640x360**, anchored at the bottom centre. The **bottom-centre 480x270 is always visible**, so everything important goes there; the rest can be cropped on a smaller window.

Layers, from far to near: sky, distance, middle, ground and foreground. Each layer is its own transparent picture. A background also has a **ground line** and **positions** for the party (on the left, facing right) and the enemies (on the right, facing left).

## The Background editor
Open a background from the browser, or make one with New > Background.
- The editor shows the scene. **Show safe frame and ground line** overlays the 480x270 safe area and the ground line, with the party and enemy positions.
- **Regenerate this scene** rebuilds the scene from a starting scene: `forest_day`, `forest_dusk`, `cave` or `village`.
- The panel lists the size, the layers, the safe frame and the ground line.

Layers and positions are set through Claude today (below); the editor is for looking at the result and regenerating a scene.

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
- "Build a background from my own layers: this sky picture and a recipe for the hills."

Tools: `create_background` (from a scene, or your own layers made from recipes, documents or imported images, each with a scroll rate), `set_battle_positions` (ground line, party and enemy places, previewed with real sprites), `render_preview`. See the [tool reference](tool-reference).

## See also
[Maps](maps), [Converting pictures](convert) (the same conversion works on a whole scene or one layer), [Exporting and publishing](export) (each layer publishes as a transparent PNG, with scroll rates and positions in the manifest).

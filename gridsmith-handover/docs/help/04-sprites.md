# Sprites and pixel drawing

A sprite is a small picture drawn in the project's theme colours. The same editor opens for sprites, tiles, portraits, canvases and objects: they differ only in their default size and where the game uses them.

| Kind | Default size | Used for |
| --- | --- | --- |
| Sprite | 16x32 (the project's character size) | characters, creatures, items, icons |
| Tile | 16x16 | one square of ground. See [Tilesets](tilesets) |
| Portrait | 96x96 | a face picture drawn by hand. Character portraits have their own editor: [Portraits](portraits) |
| Canvas | your choice | anything else: UI pieces, effects |
| Object | your choice | a tree, rock or building that a map places. See [Tilesets](tilesets) |

## Make one
New > Sprite (or Tile, Portrait, Canvas, Object). A blank picture opens with its size in the title.

## Draw
Tools are on the left and also on the keyboard:
- **Pencil (B):** click or drag to draw with the chosen colour. **Pixel perfect** (on by default) removes the extra corner pixels a quick drag leaves, so lines stay one pixel wide.
- **Eraser (E):** makes pixels transparent.
- **Fill (G):** floods the area under the cursor.
- **Pick (I):** copies the colour under the cursor.
- **Colours** are on the right: the swatches are the theme's ramps, dark to light. Click one to draw with it. There is no free colour wheel on purpose: every pixel is a theme colour, so recolours and theme changes always work.
- **Zoom** with the mouse wheel; View > Fit to window (or the shortcut) fits the picture; View > Toggle grid shows pixel edges.
- **Undo** with Ctrl+Z.

### Layers and frames
- **+ layer** adds a layer. Layers stack: draw shadows or outlines on their own layer so you can change them later. Touch-ups on top of a converted picture belong on their own layer.
- **+ frame** adds a frame (a copy of the previous one). **<** and **>** move between frames. Frames make animations for simple things such as a flickering torch. For characters use the [Animation studio](animation) instead.

### Save and export
Ctrl+S saves the project. File > Export PNG (Ctrl+E) writes the current frame as a PNG. To get a whole game-ready set (sheets, data, loader), see [Exporting and publishing](export).

## Tips for good pixel art
- Draw the **silhouette** first. If the shape does not read at real size, more detail will not help.
- Use **three to five shades** per material. Light from the top left, a darker outline.
- Look at the picture at 1x as well as zoomed in. Game art is seen small.
- Avoid isolated stray pixels and one-pixel noise in flat areas.

## With Claude
Claude draws with the same operations you do and can look at the result. Good requests:
- "Draw a 16x32 villager with brown hair and a blue tunic."
- "Make eight crate variations." (a recipe with eight seeds, see [Recipes](recipes))
- "Make the hair auburn in every picture." (a palette change)
- "Make a red version of this tunic." (`make_variant`)
- "Turn this photo into a 16x32 villager in the SNES profile." (see [Converting pictures](convert))

Tools: `create_document`, `draw`, `render_preview`, `read_pixels`, `select_and_transform`, `manage_layers`, `manage_frames`, `edit_palette`, `make_variant`, `quantize`, `compare`, `set_slices`, `validate_profile`, `export`. Claude previews, reads exact pixels to find positions, then draws; the whole call is one undo step. See the [tool reference](tool-reference) and [Working with Claude](using-claude).

## See also
[Themes, profiles and palettes](themes), [Converting pictures](convert), [Recipes](recipes), [Characters](characters), [Exporting and publishing](export).

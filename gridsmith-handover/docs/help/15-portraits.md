# Portraits

A portrait is a 96x96 bust for dialogue and menus, built in layers: back hair, body, outfit, face, hair and accessories. Each portrait has **six expressions**: neutral, happy, sad, angry, surprised and embarrassed. In the game the face changes by switching the portrait to the frame with that expression's name.

The portrait and the sprite share the item's id: the same hair id gives the same hair in both, so a random character matches in both. Skin, hair and cloth use the same named swatches as the sprite. Portraits have no animation (no blinking).

## The Portrait studio
Open a character portrait from the browser (Character portraits), or make one with New > Character portrait.
- **Expression buttons** at the top switch the big preview between the six faces. A strip shows all six at once.
- **Layers (look only):** a tick box for each layer, to see how it is built.
- **Draw:** choose a piece and paint its portrait art over the bust. The bust is shown as a ghost behind your drawing. Hair and clothes use the swatch colours when exported.
  - **Add portrait art to a piece...** gives a piece a blank 96x96 portrait to paint (starter short hair and tunic already have it).
  - **Add a back layer** adds a second layer behind the shoulders, for long hair. **Back layer / front layer** switches which of a piece's two layers you paint.
- **Make this the default expression** stores the current expression on the character.
- **Checks** list problems in the portrait.
- **Export portraits...** writes the expression sheet and the layer art for the game to a folder. See [Exporting and publishing](export).

## Tips
- A portrait has about 18 times the pixels of a sprite, so draw proper shading and highlights.
- You can start from a photo or drawing: convert it into a 96x96 portrait document ([Converting pictures](convert)). It keeps far more detail than a sprite.
- Male and female busts share one head shape, so hair fits both.

## With Claude
- "Show me the hero's portrait in all six expressions."
- "Give long_hair a back layer and paint it so it falls behind the shoulders."
- "Make the default expression happy."
- "Preview a female character with short hair and the tunic, looking sad."

Tools: `preview_portrait` (a spec of body, items and swatches, one expression or all six), `set_expression`, `add_piece_portrait`, `draw` on `piece:<id>:portrait`, `check_character`. See the [tool reference](tool-reference).

## See also
[Characters](characters), [Bodies and pieces](bodies-and-pieces), [Exporting and publishing](export).

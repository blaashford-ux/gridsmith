# Bodies and pieces

## Bodies
A **body** is the base every character is built on: five drawn facings (south, south-east, east, north-east, north) of a 16x32 figure, each with a **part map** (which pixels are head, torso, hips, near and far arm, left and right leg), a palette with swappable skin and clothing ramps, and anchors for the head, the near hand and the back. The other three facings are mirrors.

Two bodies, male and female, are built in and **read-only**. To change one, copy it first.

### The Body window
Open a body from the browser, or make one with New > Body (it starts as a copy of a built-in body).
- The five facings are shown with the part map.
- **Copy to a new body** makes an editable copy of a built-in body.
- On your own bodies you can **paint pixel by pixel** (a palette character, or erase), **paint parts** (which part a pixel belongs to) and **move anchors** (head, hand, back).
- **Replace from PNGs** imports an 80x32 art PNG plus a part-map PNG (five 16x32 cells: S, SE, E, NE, N; transparent background, feet on the bottom row, east facing right). It first shows which characters and pieces would be rebuilt. A new head shape or position means hair needs refitting.
- Part colours in the part-map PNG: head red (#ff0000), torso green (#00ff00), hips blue (#0000ff), near-left arm yellow (#ffff00), right arm magenta (#ff00ff), left leg cyan (#00ffff), right leg orange (#ff8000).
- Your own bodies can be renamed (F2); everything that uses them follows.

## Pieces
A **piece** is something a character wears or holds. You draw it directly on a ghost of the body, so it sits in the right place from the start.

| Kind | Examples | How it attaches |
| --- | --- | --- |
| Fitted | tunic, trousers, boots, gloves | each pixel joins the body part under it and moves with that limb |
| Rigid | short hair, hats, sword, axe, pickaxe, watering can | one anchor point per facing (head, hand, back); held items also rotate |

Slots: hair, head, face, torso, legs, feet, back, near hand, far hand. Hair maps to the **hair** layer; torso, legs and feet to **outfit**; head, face, back and hands to **accessory**.

### The Piece window
Open a piece from the browser, or make one with New > Piece (a starter piece, or a blank one for a slot).
- **Facing tabs:** draw each facing (S, SE, E, NE, N, and the left three where the piece is one-sided) over a ghost of the body. A facing you have not drawn can start as a copy of its neighbour.
- **Draw tools** are the same as the sprite editor's. Colours are **roles** (main, trim, metal; light to dark), so recolouring and swatches work.
- **Anchor and grip:** place the anchor point for the facing, and its **draw order** (below zero is behind the body). A held item is drawn once; mark the **grip** point and set the **grip angle** per facing.
- **What it hides:** a hat can hide the hair slot. Add a **hide mask** to a facing: pixels you paint on it are cut out of the slots the piece hides.
- **Back layer:** a second drawing behind the body, for hair that falls behind the shoulders. Use **Add back layer / Add hide mask / Remove this layer** under the facing tabs. A mirrored facing uses the layers of the facing it mirrors, so add them to drawn facings.
- **Bodies it is made for**, and **Refit to another body** for fitted pieces (row by row, so they follow that body's outline).
- **Live preview:** all eight facings, updating as you draw.
- **Portrait art:** add a 96x96 portrait for the piece (and a back layer for long hair) so it shows in [portraits](portraits) too. The same piece id gives the same hair in the sprite and the portrait.
- Pieces can be renamed (F2).

### Good pieces
- One piece, five facings, same height, same colours. Hair: the back view is a big shape, the front a fringe.
- Use colour roles, not fixed colours.
- Soften the outline where the piece meets the body.
- Fitted clothing must not show skin through (the character check reports it).

## With Claude
- "Make a cap for the head: a rigid piece with south, east and north facings, and paint it."
- "Copy the male body, call it guard, and make the shoulders broader."
- "Make the sword hang from the left hand on all facings."
- "Refit the tunic to the female body."
- "Give short hair a back layer so it falls behind the shoulders."

Claude paints piece art with `draw` on `piece:<id>:<facing>` (and `.back`, `.hide`, `portrait`), then looks with `preview_piece`. Tools: `create_body`, `import_body`, `edit_body`, `create_piece`, `set_piece`, `set_piece_anchor`, `set_piece_layer`, `add_piece_portrait`, `fit_piece`, `preview_piece`, `rename_character_asset`, `delete_character_asset`. See the [tool reference](tool-reference).

## See also
[Characters](characters), [Animation](animation), [Portraits](portraits), [Rigs](rigs).

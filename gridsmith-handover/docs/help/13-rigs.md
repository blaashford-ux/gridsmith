# Rigs

A **rig** divides an ordinary sprite into movable parts (head, torso, arms, legs) so Gridsmith can turn it to other facings and animate it. Characters made from a body and pieces already have this, so you need a rig only for a sprite you drew or converted yourself: a creature, an unusual shape, or a figure from a picture.

## What a rig holds
- **Parts:** each pixel belongs to a part. Each part has a **pivot** (its joint), a parent, and a **draw order** per facing.
- **Surface rules:** how each colour region behaves when the sprite turns: **wrap** (skin, close-fitting cloth), **front only** (face, buckle) or **back detail** (an emblem, a strap you draw once).
- **Has weapon:** whether the left side is mirrored.

Body types the rig starts from: humanoid, quadruped, bird, blob or object.

## The Rig window
Open a rig from the browser, or make one with New > Rig (pick the sprite).
1. The sprite is divided into parts by body-type proportions and colour regions, shown as a colour-coded part map.
2. **Paint parts** to correct the map, **place pivots**, and set the **draw order** and **wrap rules**.
3. Choose **Make a character with 8 facings** (the sprite's colours are transferred onto a base body, a character is made, and the facings are built), or a **flat spin**.
4. **Review the sheet of facings.** This step is never skipped: one front sprite cannot know what its sides look like. Long hair, cloaks and other things that change the outline need a piece or hand drawing.

Edits to a built facing are kept as overrides when you rebuild.

## Flat spin
For arrows, projectiles and top-down ships, **spin** rotates the sprite in the picture plane at 8, 16 or 32 angles with a RotSprite-style method: no blur and no new colours. It is not for characters.

## With Claude
- "Give this villager a rig and show me the part map."
- "The head part is too small: fix it."
- "Build the eight facings and show me the sheet."
- "Make a 16-angle spinning version of this arrow."

Tools: `suggest_rig` (gives the sprite a rig and returns the part map), `set_parts`, `set_surface_rules`, `set_has_weapon`, `build_directions`, `spin_sprite`. See the [tool reference](tool-reference).

## See also
[Characters](characters), [Bodies and pieces](bodies-and-pieces), [Animation](animation), [Converting pictures](convert).

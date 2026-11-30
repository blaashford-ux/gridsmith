---
name: gridsmith-characters
description: Build game characters in Gridsmith from base bodies and attachment pieces (hair, clothes, held tools): create and paint bodies and pieces, make characters with eight facings, set swatches, make random townsfolk with generation rules, rig an existing sprite, and spin projectiles. Use whenever a character, outfit, hair style, weapon or NPC crowd is requested. Load gridsmith first. For motion and faces, also load gridsmith-animation-portraits.
---

# Characters

A character is **a body + pieces worn + swatches**. The 16x32 body sits in a 48x48 frame, anchored at bottom centre between the feet. Facings: s, se, e, ne, n, nw, w, sw. Bodies draw five (s, se, e, ne, n); with **Has weapon off**, nw/w/sw are the mirrored, re-shaded ne/e/se; with it **on**, all eight are built and a held item stays in the same hand. Turn Has weapon on for anything one-sided (a sword, an eyepatch).

Kinds (`create_character kind`): `player` (130 frames of animation), `woman` and `townsfolk` (64), `mob` (49).

## Path 1: build from parts (best results)
1. `list_bodies`, `list_pieces`. Built-in bodies: `male`, `female` (read-only). Starter pieces: `short_hair`, `sword`, `axe`, `pickaxe`, `watering_can`, `tunic`, `trousers`.
2. `create_character {id, body:"male", kind:"player", hasWeapon:true, pieces:["short_hair","tunic","trousers","sword"], swatches:{hair:"bark"}}` (add each starter piece to the project first with `create_piece {id:"short_hair", from:"starter:short_hair"}`; `list_pieces` shows what the project has).
3. Look at the returned eight facings. Then `check_character {characterId}`: missing_facing, skin_through, stray_pixels, leaves_frame. Fix every item.
4. `build_directions {documentId: characterId}` draws all facings into `<id>_facings` (tags `facing_s` ...). Hand edits on the `overrides` layer survive a rebuild.

### Swatches
`swatches {role: ramp}` swaps a material to another ramp (hair to `bark`, cloth to `red`). Roles are the colour roles of the body and pieces (hair, skin, main, trim...). Edit the colours themselves with `edit_palette`, not by repainting.

## Pieces
Kinds: **fitted** (tunic, trousers, boots: each pixel joins the body part below, follows limbs), **rigid** (hair, hats, tools: one anchor per facing, held items also rotate). Slots: hair, head, face, torso, legs, feet, back, hand_near, hand_far.
- Start from a starter or blank: `create_piece {id, from:"starter:short_hair"}` or `{id, slot, kind, facings:["s","se","e","ne","n"], bodies:[...], portrait?:true}`.
- Paint each facing with `draw` on `documentId: "piece:<id>:<facing>"`, layer `art`, frame 0. Draw over a ghost: first `preview_piece` to see the body, and use `read_pixels`/`render_preview` with labels to place pixels exactly.
- Anchor: `set_piece_anchor {pieceId, facing, point, order, copyFrom}`. Order below 0 is behind the body. Copy a neighbour facing, then adjust.
- Held items: `set_piece {pieceId, gripPoint, gripAngles:{e:-40,...}}`. Draw the item once and let the grip angles turn it.
- Hides: `set_piece {hides:["hair"]}` makes a hat cut the hair under it; `set_piece_layer {pieceId, facing, layer:"hide"}` adds a mask whose painted pixels are cut out of hidden slots; `layer:"back"` adds art drawn behind the body (hair falling behind shoulders), painted at `piece:<id>:<facing>.back` / `.hide`. Mirrored facings use the layers of their source, so add layers to drawn facings.
- Portrait art: `add_piece_portrait {pieceId, back?}`, painted at `piece:<id>:portrait` (and `.portrait.back`). The same piece id gives matching hair in sprite and portrait.
- `fit_piece {pieceId, bodyId}` refits fitted pieces to another body. Rigid pieces need no fitting.
- `preview_piece {pieceId, bodyId, facings}` after each facing you finish; do not draw all five and look once.
- Rename: `rename_character_asset {kind:"piece", id, newId}` (also body and character; it updates everything that refers to them).

### Piece craft
- One piece, five facings, same height and same colours. Hair: the back view (n) is a big shape, the front shows a fringe.
- Use colour **roles** (`set_piece roles {main:{swatch,levels,colors}}`) so recolours and shading work. Hair in hair.* levels, not fixed colours.
- Keep the outline softer where the piece meets the body.
- Fitted clothing must not leave skin showing through: `check_character` reports skin_through.

## Bodies
- Built-in bodies are read-only: `create_body {id, from:"male"}`, then `edit_body {bodyId, facing, pixels:[[x,y,char]], parts:[[x,y,partChar]], anchors:{head:[x,y], hand_near:[x,y], back:[x,y]}}`, one drawn facing at a time.
- Import an 80x32 art PNG plus a part-map PNG (five 16x32 cells: S SE E NE N) with `import_body`. Part colours: head #ff0000, torso #00ff00, hips #0000ff, arm_near_left #ffff00, arm_right #ff00ff, leg_left #00ffff, leg_right #ff8000. A new head shape or position means hair needs refitting. Replacing an existing body needs `replace:true` and rebuilds every character on it; read the reply's before/after to the user.

## Path 2: rig an existing sprite (for creatures and odd shapes)
1. `suggest_rig {documentId, bodyType:"humanoid"|"quadruped"|"bird"|"blob"|"object"}` and look at the colour-coded part map.
2. Correct with `set_parts {parts:[{name, rect|pixels, pivot, order}], facing}`. Mark unseen surfaces with `set_surface_rules {regions:[{color, rule:"wrap"|"front_only"|"back_detail"}]}`.
3. `set_has_weapon`, then `build_directions {documentId}` (for a sprite with a rig it transfers colours onto `bodyId`, default male, makes a character, then builds). **Always review the sheet** before animating. One front sprite cannot know what its sides look like: long hair, cloaks and similar need a piece or hand drawing.
4. A photo gives one view only. For characters in all directions, build from body and pieces, not from a photo.

## Flat spin
`spin_sprite {documentId, angles:8|16|32, id}` rotates in the picture plane with no blur or new colours: arrows, projectiles, top-down ships. Not for characters.

## Random crowds
- `set_generation_rules {kind, rules:{bodies:{male:1,female:1}, slots:{hair:[{id:"short_hair",weight:1},{id:null,weight:0.2}]}, swatches:{hair:["auburn","black"]}}, swatches:{hair:{auburn:[4 hex dark to light]}}}`. Ramps need four hex colours, dark to light.
- `preview_random_characters {kind, count:16, seed:1}` and look for bad combinations (clashing colours, bald plus hat). Adjust weights and swatches, not individual characters. The same seed gives the same character in the app and in Phaser.

## Cleanup
`delete_character_asset {kind, id}` (body, piece, character, rig, motion) is refused while used; read what uses it.

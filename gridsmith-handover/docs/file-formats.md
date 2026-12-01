# Project files

All JSON is UTF-8 with a `format` field `name/major`. Unknown major versions are refused with a clear message; older ones are migrated.

```
MyProject/
  project.json                 schema: project
  theme.json                   schema: theme
  sources/                     imported originals, never changed
  sprites/<id>.doc.json        schema: document (+ sprites/<id>/*.png cels)
  tiles/  portraits/  canvases/  objects/   same shape: one folder per kind of picture
  tilesets/<id>.tileset.json   the tileset; its tile art is tilesets/<id>.doc.json + tilesets/<id>/*.png
  recipes/<id>.recipe.json     schema: recipe
  sounds/<id>.sound.json       schema: sound (recipe, seed, parameters, loop, hand adjustments; the audio is rendered, never stored)
  blueprints/<id>.blueprint.json
  rigs/<id>.rig.json           motion/<id>.motion.json
  bodies/  busts/              user bodies and busts (built-ins ship read-only in the app)
  pieces/<id>.piece.json       schema: piece. Its art is documents named <id>.<facing> (kind piece_art, layer "art") beside it
  characters/<id>.character.json   body, pieces worn, Has weapon, swatches (character/1; no schema yet)
  maps/<id>.map.json           schema: map
  backgrounds/<id>.background.json + PNGs
  characters.json              random generation rules and swatches (characters/1: rules like pack.characters.rules, plus swatches {role:{name:[4 hex]}})
  motion/<character>.<animation>.motion.json   an adjusted motion (schema: motion); without one the shipped template is used
  publish.json                 asset ids, tile slot assignments, last published hashes
  (project.json also holds world.layout: where each map sits in the World window; never published)
  .gridsmith/                  lock file, autosave, history, thumbnails (git-ignored)
```

The folders match the asset browser in the app. Projects made earlier keep pictures in `documents/`; they load as they are and are moved into the new folders the next time the project is saved. A tile that was collected from a document records it in `tiles[].source`.

## Pixels and colour
- Cels are 8-bit indexed PNGs. Index 0 is transparent. Index N means `document.palette[N-1]`, a theme colour id such as `grass.2`.
- Free-mode documents may hold RGBA cels for imports; they are flagged and cannot publish with palette swaps.
- Changing theme remaps ids by material and level, previews the result and sets a checkpoint.
- Ids (documents, assets, colours) are lower_snake_case and never change when art changes.

## Body import
Two PNGs of the same size, 80×32: `<id>_art.png` and `<id>_parts.png`. Five 16×32 cells, left to right S, SE, E, NE, N. Transparent background, feet on the bottom row, E faces right. Examples: reference/bodies/base_male_stand.png with base_male_parts.png.

| Part (key) | Part-map colour |
| --- | --- |
| head (H) | #ff0000 |
| torso (T) | #00ff00 |
| hips (P) | #0000ff |
| arm_near_left (A) | #ffff00 |
| arm_right (B) | #ff00ff |
| leg_left (L) | #00ffff |
| leg_right (R) | #ff8000 |

Every opaque art pixel needs a part colour, and no other colours are allowed in the map. After import the user assigns colour roles (skin, clothing and so on) and places the feet, head, hand and back anchors. The app's body JSON (schemas/base-body.schema.json) is also accepted.

Importing under an existing body id lists the characters and pieces that use it, previews them on the new body and asks before rebuilding. A new id adds a body alongside.

## Notes
- Anchors in body and bust files are pixel positions (body [8,31] is a bottom-row pixel). Project and pack anchors are points on the frame: [24,48] is the bottom edge centre of a 48×48 frame. A 16×32 body sits at (16,16) in that frame.
- A map file is the editable source. Published maps are Tiled JSON built from it (export-pack.md).
- base_bodies.json uses part keys H,T,P,A,B,L,R and has no head, hand or back anchors yet. Add them under each facing's `anchors` in phase 7.
- characters.json, character/1 and publish.json have no schema yet.
- A piece may carry portrait art: documents `<id>.portrait` (and `<id>.portrait.back` for hair behind the shoulders), 96x96, kind piece_art. `portrait.swap` names the colours that take swatches. A character's `expression` is its default face.
- project.json may carry `sound` (profile, brightness, grit, room): the project-wide sound style.
- Schema file names match the files above, plus draw-ops (MCP arguments), pack and palettes (export).

## Validating
`python tools/validate_examples.py` (needs jsonschema). Port the same checks into Core tests so schemas and code cannot drift. Where the code has to differ from a schema, change both in one commit.

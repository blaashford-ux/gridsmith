# 16-bit graphics studio: design spec

Nov 28, 2026 · @Blake Ashford

## Overview

This is a Windows desktop studio that makes 16-bit sprites and tilesets, including from real images through an adjustable grid, and lets Claude drive everything over MCP. Working name: Gridsmith (placeholder, not checked for conflicts). It will be released free. Claude Code builds it from this spec and the handover pack.

Five things make it worth building:

1. **Grid conversion.** Lay a grid over a real image, and each square's average colour becomes one pixel. It stays live and editable.
2. **Recipes.** You describe a graphic, Claude writes a recipe, and the app draws it with ordinary code. No image-generation model is involved.
3. **Direction builder.** One sprite becomes its other facings by code, with your review.
4. **Animation studio.** Pick walk, attack or another set action, press Animate, and code builds the frames.
5. **One command system.** The mouse and Claude use the same actions, so anything you can do, Claude can do and you can undo.

Claude can already drive Aseprite through community MCP servers such as [aseprite-mcp](https://github.com/C0wRat/aseprite-mcp). The reason to build your own is the first four items.

**Not in scope for version 1:** built-in AI image generation, vector illustration, 3D, cloud sync, macOS or Linux builds.

### Key decisions

These are what the rest of the spec is built on.

| Decision | Choice |
| --- | --- |
| What "16-bit" means | Switchable profiles: free style, SNES, Mega Drive |
| First thing it must make art for | Your Phaser 4 browser game: layered characters, portraits, mobs, tiles |
| Colour theme | Chosen in the app for each project; nothing is preset for your game |
| Tech stack | C# on .NET, Avalonia UI, SkiaSharp |
| Recipe format | Declarative JSON only |
| Input | Mouse and keyboard |
| Aseprite | Compatible JSON export; no import in version 1 |
| Release | Free |

## Target game

Your spec for the browser game sets the export format, the animation list and the sizes.

| Item | Requirement |
| --- | --- |
| Engine | 2D browser game in Phaser 4 (4.2) and TypeScript; no Three.js or 3D |
| Views | Top-down exploration (called field below) and side-view JRPG battles |
| Tiles | 16×16 |
| Rendering | Nearest-neighbour, no smoothing |
| Characters | Generated at random from body, hair, outfit and accessory layers, with hair, skin and clothing palette swaps |
| Export | PNG sprite sheets with Aseprite-style JSON: frame rectangles, durations, named animation tags |
| Portraits | Layered, with swappable expressions |
| Sizes (still to be tested) | Characters 16×32, portraits 96×96 |

Character and portrait sizes are project settings. Changing a size does not redraw existing art, so test both before building the piece library.

### Screen resolution

The game's base resolution is **480×270**, for a modern browser on a widescreen monitor. That is 30 by about 17 tiles, a 16×32 character is about an eighth of the screen height, and a 96×96 portrait about a third. It fills 1920×1080 at exactly 4× and 3840×2160 at 8×.

A browser window is rarely exactly 16:9, because tabs and toolbars take height. So the game does not stretch or use part-pixel scales:

- **Scale:** the largest whole number at which 480×270 still fits, measured in physical screen pixels so Windows display scaling does not blur the art.
- **View:** whatever space is left shows more of the scene, up to 640×360, with plain borders beyond that. A 1920×950 window, for example, runs at 3× and shows about 640×317.
- **Art:** battle backgrounds are drawn at 640×360, with everything important inside the bottom-centre 480×270.
- **Editor:** the map and background editors show both frames as overlays.

## Projects and colour themes

All work happens inside a project. One project holds everything for a game: sprites, animations, tilesets, maps, portraits, battle backgrounds, recipes, source images and export settings, all sharing one colour theme.

**Creating a project** asks for a name, a colour theme, any hardware limits and the game folder. Sizes start from this game's defaults (16×16 tiles, 16×32 characters, 96×96 portraits, 480×270 screen) and can be changed.

| Theme choice | Options |
| --- | --- |
| Console style | SNES (from 32,768 colours) or Mega Drive (from 512). Neither console has one fixed palette, so the app supplies a starting set within its colour range |
| Fixed hardware | Game Boy (4 shades), NES (about 54) |
| Known pixel art palettes | PICO-8 (16), DawnBringer 32, Endesga 32, Resurrect 64, with their authors credited |
| Custom | Pick colours, import a palette file, or extract one from an image. A starter is provided, and every theme in this table comes ready to use |

- **Named ramps:** a theme sorts its colours into dark-to-light ramps by material, such as grass, foliage, bark, dirt, stone, water, wood, metal, cloth, skin, hair and outline. The app proposes these and you can edit them.
- **One source of colour:** recipes ask for materials, not colour values, and image conversion matches to the theme. The same forest recipe works under any theme.
- **Small palettes:** the app warns when two materials cannot be told apart.
- **Changing theme:** possible later, with a before-and-after preview and a checkpoint.
- **Limits are separate:** choosing the SNES colours does not force SNES tile and palette limits unless you turn them on.

## Core concepts and 16-bit profiles

Everything is an indexed-colour document checked against a profile, so art stays legal for the look you picked.

- **Project:** a folder holding one colour theme and all its documents, source images, recipes and export settings.
- **Document:** a sprite, portrait, tileset, tile map, battle background or free canvas.
- **Layer:** pixel, conversion (live from a source image), recipe (live from a recipe), tilemap, reference or group.
- **Frame and tag:** frames have durations; tags name animations such as field\_walk\_s.
- **Facing and rig:** a sprite can hold several facings, and a rig describes its movable parts.
- **Palette:** ordered colours split into sub-palettes and named ramps (dark to light), which shading and recipes use.

| Profile | Master colours | Sub-palettes | Usual sprite and tile sizes |
| --- | --- | --- | --- |
| Free 16-bit style (default) | 24-bit, soft cap 256 per document | Optional | Any; 16×16 tiles, 16×32 characters |
| SNES | 15-bit (32,768) | Up to 8 sprite palettes of 15 colours plus transparent | Sprites 8, 16, 32 or 64 square, two of those sizes at a time; tiles 8 or 16 |
| Mega Drive | 9-bit (512) | 4 palettes of 15 colours plus transparent | Sprites 8 to 32 per side in steps of 8; tiles 8 |
| Custom | User-defined | User-defined | User-defined |

A validator panel lists breaches, such as too many colours in a tile, and offers one-click fixes. Breaches warn by default and can be set to block. Larger characters in console profiles are treated as several hardware sprites joined together.

## Image-to-pixel conversion

The source image is never altered: the grid, its settings and your hand fixes are stored on top, and the sprite re-renders live.

### Workflow

1. Drop in, paste or browse for an image (PNG, JPEG, WebP, BMP, GIF).
2. Prepare it: crop, rotate, straighten, flip, brightness, contrast, saturation, sharpen.
3. Remove the background with colour key, flood select, lasso or an erase brush.
4. Place the grid. Set either the output size (say 16×32) or the cell size, then drag, scale and nudge it over the image.
5. Preview the result beside the source, as an overlay, or by holding a key to flip between them.
6. Pick the sampling method and palette.
7. Fix individual cells by hand, then keep the layer live or flatten it.

### Sampling

Average is the default, as you described. It can turn hard edges and faces muddy, so other methods can be chosen for the whole grid or painted onto selected cells.

| Method | What the pixel becomes | Best for |
| --- | --- | --- |
| Average (default) | Area-weighted mean of the square | Photos, soft shading, terrain |
| Median | Middle value, ignoring outliers | Noisy or grainy sources |
| Dominant | Most common colour cluster | Flat art, crisp edges |
| Centre-weighted | Mean favouring the middle | Slightly misaligned art |
| Darkest or lightest feature | Keeps a thin line or highlight if it covers enough | Eyes, outlines, glints |

- Averaging is done in linear light with transparency taken into account. A plain average is a toggle.
- A square becomes transparent when less than 50% of it is opaque (adjustable).
- Cells that only partly overlap the image count the uncovered area as transparent.
- Fractional cell sizes are allowed, so any output size fits any source.

### Colour reduction

- Use a fixed palette, the profile's colour space, or generate one of N colours (median cut or k-means).
- Match colours perceptually (Oklab), with locked colours that must be kept.
- Dithering: none (default), Bayer 2×2, 4×4 or 8×8, Floyd-Steinberg, Atkinson, with a strength slider.
- Optional cleanup: remove stray pixels, smooth jagged edges, add an outer or inner outline.

### Behaviour that needs to be exact

- Hand fixes sit in a separate override layer. If the grid changes, the app asks whether to keep them by position, rescale them or discard them.
- A grid preset (cell size, offset, sampling, palette) can be applied to a batch of images so a set matches.
- Several boxes can be drawn on one sheet of poses, each becoming a frame with a shared palette and anchor point.
- The grid can lock to an image that is already blocky, detecting its cell size and offset.

## Editor features

The editor covers what you would expect from Aseprite-class tools, whose [tilemap modes](https://www.aseprite.org/docs/tilemap/) are a good model for tile editing.

| Area | Features |
| --- | --- |
| Drawing | Pencil with pixel-perfect mode, eraser, line, curve, rectangle, ellipse, polygon, fill (contiguous or global), gradient with dithering, spray, colour replace, shade brush that steps along a ramp, eyedropper |
| Brushes | Square, round, custom from selection, pattern fill, brush spacing |
| Symmetry | Horizontal, vertical, both, diagonal, tiled wrap-around drawing |
| Selection | Rectangle, lasso, wand, by colour; add and subtract; move, copy, flip, rotate (pixel-art aware), scale, skew, outline |
| Layers | Groups, opacity, blend modes, alpha lock, clipping, lock, hide, merge |
| Palette | Edit, sort, ramps, hue-shifted ramp generator, import and export (GPL, PAL, HEX, PNG strip), swap and recolour variants, usage counts |
| Animation | Its own workspace: see Animation studio |
| Tiles | Their own workspace: see Tile studio |
| Game data | Pivot points, named slices, hitboxes and hurtboxes, nine-slice for UI panels |
| Views | 1× actual-size preview, zoom, grid and tile guides, rulers, light and dark checkerboard, CRT filter preview |
| Safety | Unlimited undo with history panel, autosave, crash recovery, remappable shortcuts; designed for a mouse, so no pen pressure |

## Procedural graphics

Claude never draws by guesswork: it writes a recipe, the app renders it the same way every time, and Claude looks at the result and adjusts.

A recipe is a JSON list of steps with named parameters and a seed. It is saved with the project, editable in a form with sliders, and re-runnable without Claude.

| Step type | Operations |
| --- | --- |
| Shapes | Rectangle, ellipse, polygon, line, curve, blob, combine and subtract |
| Texture | Noise (value, Perlin, cellular), scatter, bricks, planks, shingles, grain, speckle |
| Form | Mirror, repeat, radial copy, grow, shrink, jitter edges |
| Shading | Light direction, ramp shading, bevel, rim light, drop shadow, dithered gradient |
| Finishing | Outline, selective outline, palette map, cleanup |
| Composition | Layers, masks, call another recipe, place a hand-drawn stamp |
| Variation | Seeds, parameter ranges, generate N variants, palette swaps |
| Animation | Environment loops such as water, fire and flicker; characters use the Animation studio |

Example for the request "a mossy stone floor tile, lit from the top left":

```json
{
  "format": "recipe/1", "id": "mossy_stone", "size": [16, 16], "seed": 7, "tileable": true,
  "output": {"kind": "tile_variants", "count": 3},
  "steps": [
    {"op": "fill", "material": "stone", "level": 2},
    {"op": "cells", "id": "gaps", "count": 5, "gap": 1, "gapLevel": 0},
    {"op": "bevel", "light": "top_left", "depth": 1},
    {"op": "scatter", "material": "foliage", "level": 2, "mask": "gaps", "density": 0.35}
  ]
}
```

- Version 1 ships a starter library: terrain, walls, water, trees, rocks, crates, potions, weapons, UI panels.
- Characters use a parts template (body, hair, clothing, held item) built from stamps you draw or convert. Pure geometry makes poor faces.
- Recipes expose parameters, so "make the moss thicker" changes one number instead of redrawing.
- Hand edits go on a layer above the recipe, so re-running never overwrites them.
- Scripting with arbitrary code is left out of version 1. It can be added later, off by default.

## Direction builder

This feature produces a sprite's eight facings with code, with no image generation and no 3D rotation, and Claude steers it over MCP. Characters are built on base bodies that are already drawn from each side.

*Diagram:* one front sprite goes through rig and parts, then direction building, then your review, to a sprite sheet.

You review and fix the directions before animating, and the review step is never skipped silently.

### Standard character and facings

The default is a 16×32 character (still to be tested) on 16×16 tiles, with eight facings in the field. A **Has weapon** toggle on each character decides whether the left side is mirrored.

| Setting | Default |
| --- | --- |
| Body, standing | Within 16 wide by 32 tall |
| Frame | 48×48, leaving room for tools and swings |
| Anchor | Bottom centre, between the feet |
| Has weapon off | S, SE, E, NE, N built; SW, W, NW mirrored from SE, E, NE |
| Has weapon on | All eight built, so the weapon stays in the same hand |
| Frame count | Player: 104 field (65 unique when mirrored) and 26 battle. Townsfolk: 64 (40 unique) |

- Mirrored facings are re-shaded so light stays in one direction.
- With a weapon, SW, W and NW reuse the mirrored body, then place the weapon with its own position and draw order.
- Turn Has weapon on for any other one-sided detail, such as an eyepatch, and place that detail like a weapon.
- Changing facing in the game just switches tags, so it adds no frames.
- Weapon trails and effects are a separate overlay layer.
- Photos converted straight to 16×32 lose fine detail, so treat conversion as a colour and shape start.

### Part rig (shared with animation)

- Characters start from a base body, which already has its parts marked.
- Other things start from a template: quadruped, bird, blob or object. The app snaps it to colour regions, and you or Claude paint corrections.
- Each part has a pivot, a parent and a draw order per facing.
- Hidden areas, such as the torso behind an arm, are filled by rule and can be painted over.

### Methods

| Method | How it works | Use for |
| --- | --- | --- |
| Base body transfer | Map colours and close-fitting details from your sprite onto a base body | People |
| Attachment pieces | Hair, skirts, cloaks, hats and weapons, each drawn per facing and fitted to the body | Anything that changes the outline |
| Mirror | Flip the right-side facings to make the left | Characters with Has weapon off, symmetrical things |
| Hand-drawn or imported | Supply any facing yourself; it overrides the built one | Creatures, unusual shapes, fixes |
| Flat spin | Rotate in the picture plane at 8, 16 or 32 angles with a RotSprite-style method | Arrows, projectiles, top-down ships |

### Rules for unseen surfaces

- Each colour region is marked **wrap** (skin, close-fitting cloth), **front only** (face, buckle) or **back detail** (emblem, strap) that you draw once.
- One front sprite cannot show what long hair or a cloak looks like from the side. Pick an attachment piece or draw it.
- Outlines and cleanup are reapplied, and no new colours appear.
- Edits to a built facing are kept as overrides when you rebuild.

### Base bodies

Two bodies, male and female, are baked into the app, and you can create or import more. Claude's draft standing poses are accepted as the working base (base\_bodies.json and a preview image).

- **Contents:** five facings (S, SE, E, NE, N), a part map for each, feet, head, hand and back anchors, a palette with swappable skin and clothing ramps.
- **Poses:** standing is drawn. A four-frame walk has been prototyped from the part maps by code (walk.py). The other animations are still to do.
- **Create:** duplicate a built-in body, or start from a blank guide, then paint pixels and parts in the editor or over MCP.
- **Import:** an 80×32 PNG (five 16×32 cells: S, SE, E, NE, N) plus a matching part-map PNG, or the app's own body JSON. You can do this at any time. The app checks size, facings, parts and anchors. Replacing a body previews every character and piece that uses it before rebuilding; a new head shape or position means refitting hair.
- **Safety:** built-in bodies are read-only; changes are saved as copies.

[RotSprite](https://info.sonicretro.org/RotSprite) was made to avoid the blur and colour damage of ordinary rotation. Claude Code should write its own version: one [Rust implementation](https://lib.rs/crates/rotsprite) is AGPL-licensed, so do not copy it.

## Attachment pieces

You draw a piece directly on a ghosted base body, so it sits in the right place from the start, and the app moves it with the body.

### Three kinds of piece

| Kind | Examples | How it attaches | How it moves |
| --- | --- | --- | --- |
| Fitted | Tunic, trousers, boots, gloves | Each pixel joins the body part under it | With that limb, no extra work |
| Rigid | Short hair, hat, sword, axe, pickaxe, watering can | One anchor point per facing (head, hand, back) | Follows the anchor; held items also rotate |
| Flowing | Long hair, ponytail, skirt, dress, cloak (later, not in version 1) | Anchored at the top, hanging free below | Lower rows sway and lag; optional drawn stride frames |

### Designing a piece

1. Choose a slot: hair, head, face, torso, legs, feet, back or either hand. This sets the kind and sensible defaults.
2. Draw the front facing over the ghost body.
3. Draw SE, E, NE and N. Each can start from a copy of its neighbour, with guide lines holding heights level.
4. Watch it turn and walk in a live preview while you draw.
5. Fix problem frames and save it to the library.

A held item is simpler: draw it once, mark the grip, and set its angle per facing. Any facing can be redrawn by hand.

### What keeps the join clean

- **Front and back layers:** one piece can sit both behind and in front of the body, with order set per facing.
- **Hide masks:** a piece can hide what it covers, such as a hat flattening hair.
- **Colour roles:** you paint with roles (main, trim, metal; light to dark), so recolours and shading work automatically.
- **Outlines:** each layer carries its own outline, softer where it meets the body, so the sheets stack in the game with no extra processing.
- **Overrides:** a touch-up on one frame is kept when the piece or animation is rebuilt.
- **Checks:** warnings for skin showing through, stray pixels, missing facings and pieces leaving the frame.

### Fit, mirroring and MCP

- Hair, hats and held items fit both built-in bodies, which share a head. Hand anchors place items on each.
- Clothing drawn on one body is refitted to the other row by row, then touched up.
- A one-sided piece is marked as such and gets all eight facings drawn or placed; symmetrical layers can still be mirrored.
- Claude can create a piece, paint its facings, set anchors, refit it and preview it through the same commands.

**First set, drawn by you in the software:** short hair; tunic with trousers; sword, axe, pickaxe and watering can. Flowing pieces are not in version 1. We decide on them after you have used the rest.

Slots map onto the game's layers: hair to **hair**; torso, legs and feet together to **outfit**; head, face, back and hands to **accessory**, and a character can wear more than one. Tools such as the pickaxe and watering can are hand accessories, shown by the Use tool animation.

## Animation studio

Animation has its own workspace: pick an action, press **Animate**, and code builds the frames from the part rig, for each facing that animation needs.

*Diagram:* animation list and Animate button on one side, a large preview of all facings, motion settings and a timeline.

### Workflow

1. Open a sprite. If it has no rig or facings, a short wizard builds them.
2. Pick one animation and press Animate.
3. Watch all facings play, then adjust the motion settings.
4. Fix single poses by dragging parts, or paint pixels.
5. Accept and export. **Animate all** does a chosen set in one go.

### The animation set

The set follows your list and is fixed. Frame counts and timings are starting defaults.

| Animation | Frames | ms per frame | Plays | What moves | Used by |
| --- | --- | --- | --- | --- | --- |
| Field idle | 4 | 200 | Loop | Breathing, small head and hair sway, blink | Player, women, townsfolk |
| Field walk | 4 or 8 | 120 | Loop | Legs and arms alternate, body bobs | Player, women, townsfolk |
| Use tool (field) | 5 | 80 to 160 | Once or loop | Raise, act, settle: chop, mine, water, gather | Player |
| Mob move | 4 | 140 | Loop | Step, hop, crawl or float, by template | Mobs |
| Battle idle | 4 | 180 | Loop | Ready stance, breathing | Player, mobs |
| Attack | 5 | 60 to 160 | Once | Wind up, strike, hold, recover, with slash trail | Player, mobs |
| Skill | 6 | 80 to 140 | Once | Gather, release, recover; effect on its own layer | Player |
| Defend | 3 | 80 | Once, holds last | Brace behind arm or weapon | Player |
| Hurt | 3 | 90 | Once | Recoil and flash | Player, mobs |
| Collapse (battle) | 5 | 120 | Once, holds last | Buckle, fall, rest | Player, mobs |

**Facings:** field animations, including Use tool and mob move, use all eight. Battle animations, including Collapse, use a pure side view, with the party on the left facing right, and mobs on the right facing left. The draft side views are weak. You can rework the base bodies later and import replacements.

**Totals:** the player has 130 frames (104 field, 26 battle). Women and townsfolk have 64 field frames. A creature mob has 49 (32 field, 17 battle), on a creature template with its own frame size. Creatures have no base body, so you draw five facings for a symmetrical one, which is mirrored to eight, and all eight for a one-sided one.

### How the motion is made

- Each animation is a motion template per body type: part positions, rotation, squash, draw-order changes and part swaps per key pose.
- Distances scale to the part sizes, so the same walk fits a 32-pixel or 64-pixel character.
- Movement snaps to whole pixels, rotated parts are cleaned, gaps are filled and outlines rebuilt.
- Swappable stamps cover what moving parts cannot: closed eyes, an open hand, a fallen pose.
- The same sprite, rig and settings always give the same frames.

### Editing and checks

- Hand changes are stored as overrides, so changing a setting does not wipe them.
- The timeline keeps per-frame durations, tags, linked cels, onion skin, loop and ping-pong.
- Event markers (hit frame, skill cast, tool impact, footstep) export in the pack manifest for the game to use.
- Warnings flag loop jumps, sliding feet, holes between parts, stray pixels and palette breaches.

Expect clean, readable motion in a classic game style. Expressive, one-off acting still needs hand-drawn frames.

## Portraits

Portraits have their own workspace: stacked layers on a 96×96 canvas, with a switch to try each expression.

- **Layers:** body, outfit, hair, accessory and expression, plus a back layer where hair falls behind the shoulders. All share one canvas size and anchor.
- **Expressions:** each is a named frame in the expression sheet, so the game swaps a face by changing frame. The set is neutral, happy, sad, angry, surprised and embarrassed.
- **Matching sprites:** each hair, outfit and accessory item has one id with two artworks, sprite and portrait. A random character then looks the same in both, though every item needs drawing twice.
- **Colour:** hair, skin and clothing use the same named swatches as the sprites. Portrait ramps can have more shades.
- **Making them:** draw by hand, or convert a reference image through the grid, which keeps far more detail at 96×96 than at sprite size. Male and female base busts, drafted by Claude with all six expressions, are built in. They share one head, so hair fits both.
- **Not included:** portrait animation, such as blinking or lip movement.

## Tile studio

Tilesets have their own workspace for outdoor and indoor art, all on the 16×16 grid, with a ghost character on screen to keep scale honest.

| What you make | Examples | How it is built |
| --- | --- | --- |
| Terrain and floors | Grass, dirt, sand, water, paths, boards, stone, rugs | Seamless tiles, weighted variants and automatic edges |
| Walls and cliffs | Room walls, cave walls, cliff faces, banks | A top, a face of set height and corners, joined automatically |
| Buildings | Houses, shops, barns, towers | A kit of walls, roofs, doors and windows, or one drawing spanning many tiles |
| Objects | Trees, rocks, bushes, fences, furniture | Multi-tile pieces placed as one |
| Animated | Water, torches, fireplaces, swaying grass | Short loops with per-frame timing |

### Terrain and edges

- You draw the centre and a few edge and corner pieces. The app assembles the full 16 or 47 tile set from them, and you can redraw any tile it makes.
- Each terrain has its own transparent edge and a priority, so grass can overlap dirt, sand or stone without a separate set for every pair.
- Drawing wraps at the tile edges, and a repeating preview shows seams and obvious patterns.
- Indoor wall faces default to three tiles high and doors to two, to be checked against the 16×32 character.

### Buildings and objects

Each multi-tile piece is saved with what the game needs to place it:

- **Footprint:** the tiles it stands on.
- **Collision:** which of those block movement, such as a tree's trunk but not its canopy.
- **Sort line:** where a character passes from in front of it to behind it.
- **Markers:** doors, lights and interaction points.

A building assembler takes a width, number of storeys, roof style and door and window positions, and builds the house from the kit. Palette swaps give seasons and roof colours.

### Ways to make the art

- **Draw:** edit one tile and every copy updates; duplicate tiles are detected.
- **Convert:** the same grid conversion as sprites, described below.
- **Recipes:** code draws terrain textures, and seeded variations of trees and rocks.
- **Claude:** all of the above over MCP, for requests such as "a mossy cliff set" or "six pine trees".

### From images

Tiles use the same image-to-pixel conversion as sprites: the source stays untouched, the grid stays live, and sampling methods, palette matching, dithering and hand fixes all work the same way.

- **One tile or many:** convert a single ground tile, or lay a grid several tiles wide over a building, tree or rock.
- **Sets from one image:** draw several boxes on one reference to make variants, edges or a family of objects with a shared palette.
- **Cut out:** remove the background so objects have transparent surrounds.
- **Seamless:** an optional step after conversion blends opposite edges, with a repeating preview.
- **Stays editable:** adjust the grid later and every map using that tile updates.

### Maps

You make the game's maps in the app, and they export with the rest of the pack. They save in [Tiled](https://www.mapeditor.org/)'s JSON format.

- **Painting:** brush, rectangle, fill and stamp, with automatic terrain and wall edges, random variants, copy and paste, and undo.
- **Layers:** ground, ground detail, walls, objects (sorted by depth), overhead, collision and markers.
- **Objects:** place buildings, trees, rocks and furniture; their footprint and collision come with them and can be overridden per placement.
- **Markers:** named points and areas for spawns, townsfolk, doors, exits that link to another map, triggers and encounter zones (with the battle background to use). Each can carry custom properties; the game logic stays in the game.
- **Many maps:** outdoor areas and interiors of any size, with a list showing how they link and warnings for broken exits.
- **Walk test:** walk a character through the map to check scale, collision, what hides what and where doors lead. Until the animation studio exists, it uses the prototype base body walk.
- **Claude:** builds and edits maps over MCP, such as "a village square with a well and four houses", and checks them from a rendered preview.

### Tile export

- One PNG per tileset (such as outdoor or indoor) with Tiled-compatible JSON. The tileset is embedded and uses a single image, because [Phaser's parser does not support image-collection tilesets](https://app.unpkg.com/phaser@4.2.1/files/src/tilemaps/Tilemap.js).
- Buildings and objects export as an image atlas, with footprint, collision, sort line and markers in the pack manifest.
- Tile positions in a sheet never move once published. New tiles take new slots, so saved maps do not break when you republish.
- Tiles are padded with copies of their edge pixels to prevent seams.
- The pack includes the edge-joining rules as TypeScript, in case the game changes terrain while running.

Each map exports as one Tiled JSON file, and the pack's loader loads it by id with its tilesets, objects, collision and markers.

### Complete sets on request

Saying "Create a complete outdoor forest tileset" to Claude produces a finished, editable set in the open project. "Complete" is defined by a blueprint: a checklist of every item, with sizes, variant counts and rules. The forest blueprint is:

| Group | Contents |
| --- | --- |
| Ground | Grass with variants, forest floor, dirt path, with edges between them |
| Water | Shallow and deep, animated, with shores, a bridge and stepping stones |
| Height | Cliff or ledge tops, faces, corners and steps |
| Trees | Three kinds in two sizes, a joining canopy for forest borders, stumps and fallen logs |
| Rocks | Small, medium and large, with variants |
| Plants | Bushes, tall grass, flowers, ferns, mushrooms, reeds, lily pads |
| Props | Fence, signpost, campfire (animated) |

You can edit this blueprint, save your own, or ask for changes in the request, such as "autumn, no water, add a cabin".

**What happens:**

1. Claude reads the project's theme, sizes and existing art.
2. It loads the blueprint, lists what will be made, skips what already exists and sets a checkpoint.
3. The app runs the recipes: terrain and edges, then objects with footprint, collision and sort line, then animation.
4. Checks run for missing items, seams, broken edges, off-theme colours, missing collision and obvious repetition.
5. The app renders a contact sheet and a sample forest map. Claude looks, fixes weak items and checks again.
6. You get a report of what was made and what still looks weak.

**What the app needs for this:**

- **Natural-shape recipe steps:** leaf clumps and canopies, trunks and roots, rock facets, grass tufts, water ripples, ground speckle and terrain edges.
- **Complete outputs:** a recipe can produce a many-tile object with its placement data, or a set of animation frames.
- **A shared style sheet:** light direction, outline treatment, shade steps and level of detail, so the pieces look related.
- **Seeded variety:** the same request and seed give the same set, and any one item can be redone.
- **Sample map builder:** places the new set with spacing rules, to show it in use.

**Without Claude:** the same blueprint runs from a Generate button in the app. Plain-language requests and judging the preview come from Claude.

**Prototype result:** a code-drawn forest scene in Mega Drive colours (forest.py) produced usable grass, path, water, trees, rocks and plants. Its edges use 16 corner-based tiles per terrain on a layer offset by half a tile, a method Claude Code should start from. Weak spots: trees of one kind look alike, and path and pond outlines step visibly. Cliffs, bridges, joining canopy and props are untested, and the console's per-tile palette limits were not applied.

**Quality bar (approved):** you accepted that scene as the standard. The app, driven by recipes and Claude, must produce a forest at least that good under a Mega Drive theme. The scene image (reference/forest/forest\_4x.png) and forest.py are the reference for phases 5 and 6, and the starter recipes should reproduce its grass, path, water, trees, rocks and plants. Its listed weak spots are not blockers.

## Battle backgrounds

Side-view battles get their own scenery, made in a separate workspace as layered scenes rather than top-down tiles.

- **Canvas:** 640×360, anchored bottom centre, with the bottom-centre 480×270 always visible (see Screen resolution).
- **Layers:** sky, distance, middle, ground and foreground. Each can scroll at its own rate or carry a short animation.
- **From images:** the same grid conversion as sprites and tiles, applied to the whole scene or one layer at a time.
- **Other ways:** paint, assemble from objects and side-view tiles, generate with recipes, or ask Claude over MCP.
- **Battle positions:** a ground line and marked places for the party and enemies, previewed with real sprites to check scale and contrast.
- **Export:** a transparent PNG per layer, with scroll rates, animation timing and positions in the pack manifest.

## Sounds

Sounds are made the way graphics are: Claude writes a declarative recipe, the app renders it the same way every time, and Claude looks at the result and adjusts. Details: sounds.md. Schema: sound.

- **Asset:** a `sound/1` recipe (steps on audio buses, a seed, parameters), saved as `sounds/<id>.sound.json`. Output kinds: one-shot, several takes, seamless loop, ambience (bed plus scattered events). Starter library: birdsong, wind, rain, stream, fire, cave drips, crickets, forest ambience, footsteps by surface, pickaxe and axe, rock breaking, door, chest, potion, coin, sword, hit, magic cast, UI sounds, a level-up stinger.
- **Made from:** oscillators, noise, FM, additive, plucked strings, modal banks for struck materials, filters, delay, reverb, distortion, bit-crush, compression, and sub-sounds played at random moments, pitches and levels.
- **Deterministic:** PCG32 seeded from the recipe seed, the step index and the take; all maths in the sample path is the app's own, so the same recipe gives the same samples. No samples and no audio-generation models.
- **Project sound style:** profile (free 44.1 kHz, SNES 32 kHz, Mega Drive 22.05 kHz with 12-bit steps), brightness, grit, room.
- **Claude cannot listen:** it gets measures (level, tone, onsets, loop seam), a list of problems and a waveform and spectrogram, and says "check this by ear". The app plays sounds on request (`play_sound`).
- **Export:** WAV and OGG per take in the pack, with loop, variants, category, volume and pitch jitter in `pack.json`; `audio.ts` plays them.
- **Left for later:** tracker-style music, stereo, a project override of the material table.

## MCP server for Claude

A small set of broad tools drives the running app, and Claude can always see what it made. The server uses stdio, so it works with local clients such as Claude Code and Claude Desktop.

| Group | Tools |
| --- | --- |
| Project | get\_state, list\_themes, create\_project, open\_project, set\_theme, create\_document, save, list\_assets |
| Seeing | render\_preview, preview\_contact\_sheet, read\_pixels, compare, validate\_profile |
| Conversion | import\_image, set\_grid, set\_sampling, set\_adjustments, override\_cells, convert\_batch |
| Editing | draw (batched operations), select\_and\_transform, manage\_layers, manage\_frames |
| Palette | get\_palette, edit\_palette, quantize, make\_variant |
| Recipes | list\_recipe\_ops, list\_recipes, save\_recipe, run\_recipe, set\_parameters, set\_style |
| Sets | list\_blueprints, get\_blueprint, save\_blueprint, plan\_set, generate\_set, job\_status, cancel\_job, regenerate\_item, check\_set, generate\_sample\_map |
| Rig and directions | suggest\_rig, set\_parts, set\_surface\_rules, set\_has\_weapon, build\_directions, spin\_sprite, list\_bodies, create\_body, import\_body, list\_pieces, create\_piece, set\_piece\_anchor, fit\_piece, preview\_piece |
| Animation | list\_animations, animate, set\_motion, adjust\_pose, set\_timing, preview\_animation, check\_animation |
| Portraits and characters | set\_expression, preview\_portrait, set\_generation\_rules, preview\_random\_characters |
| Sounds | list\_sound\_ops, list\_sound\_recipes, save\_sound, render\_sound, set\_sound\_parameters, set\_sound\_style, set\_sound\_loop, preview\_sound, analyze\_sound, check\_sound, compare\_sounds, play\_sound |
| Tiles | edit\_tileset, define\_terrain, build\_autotile, create\_object, set\_footprint, assemble\_building, check\_tiles, set\_slices |
| Maps and backgrounds | create\_map, edit\_tilemap, place\_object, set\_markers, preview\_map, check\_map, create\_background, set\_battle\_positions |
| Output and history | export, link\_game\_folder, publish, export\_pack, import\_pack, pack\_status, undo, redo, checkpoint |

### Rules the server follows

- **Seeing:** previews return an upscaled PNG with optional coordinate labels, plus the 1× image. Capped in size to save tokens.
- **Reading:** pixels can be returned as rows of characters with a colour legend, so Claude can edit exact positions.
- **Batching:** one call carries many drawing operations. All succeed or none do, and the call is one undo step.
- **Live view:** changes appear in the open app, highlighted, with an activity log and a pause button.
- **Headless:** if the app is closed, the same engine runs without a window for batch jobs.
- **Limits:** files only inside the project and approved folders; no code execution; overwriting an export needs an explicit flag.
- **Errors:** messages name the bad field and the valid range, so Claude can correct itself.
- **Help:** the server publishes the recipe format and profile rules as readable resources.

### Directions and animation over MCP

- Claude can set up a rig from a preview: it calls suggest\_rig, looks, then corrects with set\_parts.
- Claude cannot watch playback, so preview\_animation returns a frame strip per facing and an onion-skin overlay.
- check\_animation returns measured problems, such as the loop seam or foot slide, with frame numbers.
- Requests like "heavier walk" or "wider swing" change motion settings. Pixel edits are a last step and kept as overrides.

### Natural language examples

| You say | Claude does |
| --- | --- |
| "Turn this photo into a 16×32 villager in the SNES profile" | import\_image, set\_grid, quantize, render\_preview, then fixes cells |
| "Give me eight crate variations" | save\_recipe, run\_recipe with eight seeds, preview as a sheet |
| "Make the hair auburn in every frame" | edit\_palette on the hair ramp, then compare |
| "Export the walk cycle for the game" | check\_animation, validate\_profile, then export a sheet with JSON data |

## Workspace layout

One window with dockable panels, built around seeing the source and the result together.

*Diagram:* tool bar at the left, source image with grid and pixel result side by side, palette, layers and settings panels at the right.

- Switchable layouts: Convert, Draw, Directions, Pieces, Animate, Portraits, Tiles, Maps, Backgrounds, Recipe.
- Grid handling: drag to move, corner handles to scale, arrow keys to nudge by one source pixel, Shift for fine steps.
- Hovering a pixel highlights its square on the source, and the reverse.
- Command palette (Ctrl+Shift+P), tabs for several documents, dark theme by default, high-DPI aware.

## Architecture, files and export

A UI-free core engine does all the work, which makes it testable and lets MCP run it headless.

*Diagram:* the UI and the MCP server both send commands to one command bus, which drives the core engine and the project files.

When the app is closed, the MCP server process loads the core engine itself.

| Concern | Choice |
| --- | --- |
| Language and UI | C# on .NET 10 (long-term support), Avalonia 12 for the UI, SkiaSharp for drawing |
| MCP | [Official C# SDK](https://github.com/modelcontextprotocol/csharp-sdk/releases), 2.x line |
| Pixel storage | Palette indices per layer and frame; RGBA in free mode where needed |
| Project format | Folder of versioned JSON and PNG files, friendly to git; source images copied in |
| Performance targets | Grid re-render under 50 ms for a 4096×4096 source; painting at 60 fps |
| Packaging | Free installer plus portable zip; works fully offline |

### Import and export

| Direction | Formats |
| --- | --- |
| Import | PNG, JPEG, WebP, BMP, GIF, sprite sheets, palette files (Aseprite files not in version 1) |
| Images | PNG at 1× or integer scales, GIF, APNG, sprite sheets with padding and extrude |
| Data | JSON frame data (Aseprite-compatible layout), CSV or JSON tile maps, Tiled files |
| Engines | Phaser with TypeScript first; presets for Godot, Unity and plain web |
| Hardware | SNES and Mega Drive tile and palette binaries |

Export settings are saved per document, so re-exporting is one click or one MCP call.

**Aseprite compatibility:** exported JSON follows Aseprite's layout. The document model keeps layers, frames, tags, linked cels, slices and palettes, so reading or writing .aseprite files can be added later.

### Releasing it free

- Use only libraries and fonts whose licences allow free redistribution, and ship their notices.
- Everything bundled (base bodies, busts, palettes, starter recipes) must be redistributable, with palette authors credited.
- What people make with the app is theirs to use, including commercially. Say so in the licence.
- The exported loader code is free to use in any game without attribution.

## Game asset packs

The export is an asset pack: a folder of PNG sheets and Aseprite-style JSON that your Phaser game loads through one manifest, and that you can update one asset at a time.

```text
assets/gfx/
  pack.json       every asset: id, type, files, anchor, draw order, markers, hash
  layers/         body/ hair/ outfit/ accessory/ : PNG + JSON per item
  characters/     baked sheets for fixed characters
  mobs/           PNG + JSON per mob
  portraits/      body/ hair/ outfit/ accessory/ expression/
  tiles/          one PNG + Tiled JSON per tileset
  objects/        buildings, trees, rocks, furniture: atlas PNG + JSON
  maps/           one Tiled JSON per map
  backgrounds/    battle scenery: one PNG per layer
  items/   ui/   effects/
  palettes.json   swappable ramps for hair, skin and clothing
  loader.ts       Phaser loader and character composer
  screen.ts       whole-number scaling and view size
  autotile.ts     edge-joining rules for changing maps in the game
  ids.ts          typed asset ids
  README.md       format notes for Claude Code
```

### Updating during development

- Link the project to a folder in your game's repository.
- **Publish** writes one asset, a selection or everything. Only changed files and their manifest entries are rewritten.
- Auto-publish on save is optional, so a running dev server picks changes up.
- Asset ids stay the same when art changes. Renaming or deleting warns you that game code may break.
- Version hashes in the manifest stop the browser serving stale images.
- The app only touches files listed in its own manifest.

### Layered characters

| Rule | What the export does |
| --- | --- |
| One sheet per layer item | Body, hair, outfit and accessory items each get a transparent PNG and its JSON |
| Shared layout | Same frame size (48×48), frame order, tag names, durations and anchor; empty frames are kept and nothing is trimmed |
| Three sheet sets | Field (idle, walk), tool (Use tool) and battle are separate files, so townsfolk load only field frames |
| Tags | field\_idle\_s, field\_walk\_ne, tool\_use\_s, battle\_attack, battle\_collapse and so on |
| Behind the body | Items such as long hair or a cloak add a second, back sheet; the manifest gives the draw order for each facing |
| Hiding | A hat that flattens hair ships a mask sheet, which the loader applies to the hair |
| Palette swaps | Swappable roles export in reserved key colours, distinct for each role even under a small theme; the loader replaces them from palettes.json |
| Anchor | Bottom centre of the frame, between the feet; the loader sets the sprite origin from the manifest |
| Mobs and fixed characters | One baked sheet each |

All field facings are exported already mirrored and re-shaded, so the game never has to flip or relight anything.

**In Phaser:** each PNG and JSON pair is in the form that [Phaser's Aseprite loader](https://newdocs.phaser.io/docs/3.80.0/focus/Phaser.Animations.AnimationManager-createFromAseprite) reads, with animations named by tag. Layer files share tag names on purpose, and Phaser [ignores a second animation with the same key](https://github.com/phaserjs/phaser/issues/6434). The pack's loader therefore draws a character's layers into one texture, applying order, masks and colours, and creates animations under keys unique to that character. The README tells Claude Code to set pixelArt: true in Phaser's render config.

**Random characters:** the manifest lists which items suit which body and which kind of character (player, woman, townsperson), with weights. The same seed always gives the same character, and the app previews a crowd so you can spot bad combinations.

### Moving whole sets

- **Export pack** zips the game files and, if ticked, the editable sources.
- **Import pack** shows what is new, changed or in conflict, and you choose per asset. It needs the editable sources to restore layers, rigs and recipes.
- Over MCP: link\_game\_folder, publish, export\_pack, import\_pack, pack\_status.
- Claude Code, working on the game, can read the manifest and README to wire new assets in.

## Build phases and acceptance tests

Claude Code should build one phase at a time and stop when its test passes. MCP comes early so Claude can help test everything after it.

| Phase | Delivers | Done when |
| --- | --- | --- |
| 1. Core | Projects with colour themes and material ramps, document model, command bus, canvas, pencil, fill, layers, undo, save, PNG export | A project made with a chosen theme survives save and reload unchanged; every action undoes |
| 2. Conversion | Import, grid overlay, sampling, background removal, quantise, dither, overrides | A known test image gives exact expected pixels for each sampling method |
| 3. MCP | stdio server, project, preview, read, draw, conversion tools | Claude creates a project, converts a photo to a 16×32 sprite and edits it unaided |
| 4. Full editor | Remaining tools, selection, symmetry, palettes, profiles, validator, asset packs with Aseprite-style JSON, publish, import and Phaser loader | Each profile catches a deliberately broken document; republishing one sprite changes only its files and manifest entry; a tagged sheet plays in Phaser |
| 5. Recipes | Recipe engine, natural-shape steps, style sheet, parameter panel, variants, starter library, long-running jobs, MCP tools | Same recipe and seed give identical pixels; a grass terrain and a tree you judge usable appear from chat |
| 6. Tiles, maps and backgrounds | Image-to-tile conversion, terrain edges, walls and cliffs, multi-tile objects, building assembler, animated tiles, set blueprints and generation, map editor, battle backgrounds, export, MCP tools | In a new project, "Create a complete outdoor forest tileset" yields every blueprint item, passes checks under two themes and gives a sample map that works in Phaser; you judge it usable. An interior and a battle background load too |
| 7. Rig and directions | Part rig, base bodies with create and import, transfer, piece editor and first piece set, Has weapon and mirroring, flat spin, MCP tools | A male and a female character reach eight facings you judge usable, with and without a weapon; an imported body works |
| 8. Animation studio | Workspace, timeline, field and battle motion templates, creature templates, checks, pose-sheet import, GIF export, layered character export, random composer, MCP tools | A layered player gets all its field and battle animations; a seeded random character plays correctly in Phaser with swapped colours |
| 9. Portraits | Portrait workspace, layers, expressions, shared swatches, export, MCP tools | A random character shows a matching portrait and sprite in Phaser, and its expression can be swapped |
| 10. Release polish | Installer, shortcuts editor, recovery, help, performance pass | Clean install on a fresh Windows machine works end to end |
| 12. Procedural audio | Sound recipes and engine, starter library, measures and checks, pictures, tools, WAV and OGG in the pack, `audio.ts`, Sound window | Claude makes a looping birdsong and a mining-rock sound that you approve by ear and that play in Phaser |

Across all phases, the core has automated tests that run without the UI, with reference images compared pixel by pixel. The handover pack for Claude Code holds this spec, a CLAUDE.md with the architecture rules, notes for each phase, the MCP tool contract, file format schemas and the reference prototypes.

Phases 7 and 8 carry the most risk. Before building them, prototype one layered character through base body transfer, a walk, a side-view battle pose and a portrait, test them in Phaser, and judge the pixels and sizes.

### Still open

None of these blocks phase 1.

- **Name:** Gridsmith is a placeholder and has not been checked.
- **Source code:** free to use is decided; whether the code is also open source is not.
- **Code signing:** Windows warns about unsigned installers. Decide before release whether to pay for a certificate.
- **Sizes:** 16×32 characters and 96×96 portraits still need testing in the game.

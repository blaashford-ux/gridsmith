# Tool reference

These are the tools an assistant uses to drive Gridsmith, grouped by what they are for. You never call them yourself: you ask in plain words and Claude picks the tool. This list helps you know what to ask for, and read what Claude's activity log says it did. Every tool that changes the project is **one undo step** and **all or nothing**: if any part is wrong, nothing is changed.

Each tool's own description on the server includes a worked example, so an assistant does not need this page. See [Working with Claude](using-claude) for how to ask, and [Agent skills](skills) for how to get better results.


## Project and looking
See [Themes, profiles and palettes](themes).

| Tool | What it does |
| --- | --- |
| `get_state` | Shows what is open: the project, its documents (size, frames, layers, palette), the colour theme and whether the user has paused Claude. |
| `list_themes` | Lists the built-in colour themes (SNES, Mega Drive, Game Boy, NES, PICO-8, DawnBringer 32, Endesga 32, Resurrect 64, a custom starter) with their material ramps, dark to light. |
| `create_project` | Creates a new project folder with a colour theme and opens it. |
| `open_project` | Opens an existing project folder (must contain project.json and be inside an approved folder). |
| `set_theme` | Moves the project to another colour theme. |
| `create_document` | Adds an empty document. |
| `save` | Writes the project to disk. |
| `list_assets` | Lists documents and imported source images, optionally filtered by kind or a name fragment. |
| `render_preview` | Returns an upscaled PNG of a document frame (nearest-neighbour, longest side at most 1024 px) and, for small areas, the 1x image. |
| `preview_contact_sheet` | Several documents on one captioned sheet, to compare variants. |
| `read_pixels` | Reads exact pixels as rows of characters with a legend mapping each character to a theme colour id ('.' is transparent). |
| `compare` | Side-by-side of two documents or frames with a difference image and the number of changed pixels. |
| `undo` | Undoes Claude's own recent changes, up to the last change the user made by hand (it will not undo the user's work). |
| `redo` | Redoes changes Claude undid. |
| `checkpoint` | Saves a named restore point of the whole project before a risky change. |

## Drawing and palettes
See [Sprites](sprites).

| Tool | What it does |
| --- | --- |
| `draw` | Draws on a pixel layer with a batch of operations (1 to 500). |
| `select_and_transform` | Selects pixels by rect or by colour and moves, copies, flips, rotates, scales or deletes them. |
| `manage_layers` | Layer actions: add, delete, rename, reorder, merge (down), set. |
| `manage_frames` | Frame actions: add, delete, duplicate, reorder, set_ms, tag, untag. |
| `get_palette` | Shows a document's palette with pixel counts, or the project theme's colours and material ramps. |
| `edit_palette` | Edits colours. |
| `quantize` | Reduces a document (or one layer) to at most count theme colours, optionally dithered. |
| `make_variant` | Copies a document with materials recoloured: swaps maps a material to the ramp that replaces it, level for level. |
| `validate_profile` | Checks documents against the project's hardware profile (free, snes, megadrive, custom): colour space, colours per sprite or tile, sizes, palette count. |
| `set_slices` | Replaces a document's named slices: pivots, hitboxes, hurtboxes, nine-patch borders. |

## Converting pictures
See [Converting pictures](convert).

| Tool | What it does |
| --- | --- |
| `import_image` | Imports a photo or drawing (PNG, JPEG, WebP, BMP, GIF) as a live grid conversion: each grid square's average colour becomes one pixel in the theme's colours. |
| `set_grid` | Moves, scales or resizes the conversion grid over the source image. |
| `set_sampling` | Chooses how each grid square becomes a colour: average (default), median, dominant, center_weighted, darkest_feature or lightest_feature (keeps thin lines or glints). |
| `set_adjustments` | Prepares the source before sampling and sets colour reduction. |
| `override_cells` | Hand-fixes individual output pixels of a conversion. |
| `convert_batch` | Converts several images with one preset so a set matches. |

## Recipes
See [Recipes](recipes).

| Tool | What it does |
| --- | --- |
| `list_recipe_ops` | Lists every recipe operation with a description and an example step, optionally by group (Shapes, Texture, Form, Shading, Finishing, Composition, Natural shapes). |
| `list_recipes` | Lists the starter library (grass, oak, pine, bush, rocks, flowers, dirt path, mossy stone) and the project's own recipes. |
| `save_recipe` | Saves a recipe (format recipe/1, see gridsmith://recipe-format) into the project after a trial run, so bad arguments are reported with the step and field. |
| `run_recipe` | Runs a recipe (by id, or an inline recipe) and makes documents from the result, one per variant, with a contact sheet. |
| `set_parameters` | Changes the parameters or seed of a live recipe layer, so 'make the moss thicker' is one number. |
| `set_style` | Sets the project's style sheet that every recipe op reads: light direction, outline treatment, shade steps, detail, so pieces look related. |

## Tilesets, sets and objects
See [Tilesets](tilesets).

| Tool | What it does |
| --- | --- |
| `list_blueprints` | Lists blueprints: checklists that define a complete set (the shipped outdoor_forest and interior_house, plus the project's own). |
| `get_blueprint` | Returns a blueprint: groups of items (terrain, tile, cliff, object, animated_tile, animated_object, canopy) with sizes, variant counts, over (what a terrain draws over) and collision. |
| `save_blueprint` | Saves your own blueprint (format blueprint/1) into the project. |
| `plan_set` | Plans a complete set from a blueprint without making anything: lists each item, whether it already exists (skipped), which recipe covers it, and recipes that are missing. |
| `generate_set` | Makes everything in a plan: a checkpoint is taken first, then tiles, 16-tile terrain edges, cliffs, animated water and object documents are generated and written as ONE undoable step. |
| `job_status` | Progress of a job from generate_set. |
| `cancel_job` | Cancels a running job; nothing is written to the project. |
| `regenerate_item` | Redraws one item of a set with a new seed, keeping the others and keeping its tile slots. |
| `check_set` | Runs the blueprint's checks on the generated set: missing_items, seams, edge_continuity, off_theme_colors, missing_collision, repetition, material_contrast, profile_limits. |
| `generate_sample_map` | Builds a sample map from a set to show it in use: a wandering path, a pond, a cliff, a forest border, scattered rocks and plants kept apart by spacing rules, a spawn and an exit. |
| `edit_tileset` | Adds hand-drawn tiles to a tileset from documents (action add, tiles [{name, documentId, frame?, frames?}]), removes tiles from its list (remove) or sets animation timing (set_props, tiles [{name, ms}]). |
| `define_terrain` | Defines or edits a terrain: its material, draw priority (higher draws over lower) and whether it blocks movement. |
| `build_autotile` | Builds a terrain's 16 corner edge tiles (set 16) or a wall/cliff's 47 blob tiles plus faces (set 47) from a recipe (source) or the default for that terrain. |
| `create_object` | Registers a multi-tile object (tree, rock, building) in a tileset, from an existing document (documentId) or by running a recipe. |
| `set_footprint` | Sets what the game needs to place an object (blocksMovement false lets characters walk through it, e.g. |
| `assemble_building` | Builds a house or shop from a kit of walls, roof, door and windows as one object with footprint, collision, sort line and a door marker. |
| `check_tiles` | Checks a tileset for seams when tiles repeat, edge tiles whose borders do not line up, duplicate tiles and off-theme colours. |
| `delete_asset` | Deletes one asset: a document, map, tileset, recipe, background or terrain (give tilesetId for a terrain). |

## Maps
See [Maps](maps).

| Tool | What it does |
| --- | --- |
| `create_map` | Creates an empty map filled with one terrain, using the given tilesets. |
| `edit_tilemap` | Edits a map's terrain and tiles with a batch of operations (all or nothing, one undo step; edges join automatically). |
| `place_object` | Places and removes map objects. |
| `set_markers` | Replaces a map's markers: spawn, townsfolk, door, exit, trigger, encounter, each a point (at) or an area. |
| `preview_map` | Renders a map: all of it or a cell rect, chosen layers, with the game view (480x270) or widest view (640x360) outlined. |
| `check_map` | Finds what would trip a player: unreachable areas, broken exits, overlapping objects, blocked spawns, missing tiles. |

## Linking maps: the world
See [Linking maps](world).

| Tool | What it does |
| --- | --- |
| `get_world` | Shows the network of maps: each map (size, whether the player can start there, how many problems it has, where it sits in the World window) and every exit and door link between them. |
| `check_world` | Checks the links between maps, which check_map cannot see: broken exits, a missing way back (one_way), exits on map edges that do not meet (seam_edge, seam_alignment, seam_terrain), landing cells that are blocked, doors facing ... |
| `link_maps` | Joins two maps with an exit or door at each end, as one undo step. |
| `set_world_layout` | Sets where maps sit in the World window: positions {mapId: [x, y]}, or auto true for a tidy layout (maps sit where their exits point). |

## Battle backgrounds
See [Battle backgrounds](backgrounds).

| Tool | What it does |
| --- | --- |
| `create_background` | Makes a 640x360 battle background in layers (sky, distance, middle, ground, foreground) from a scene (forest_day, forest_dusk, cave, village) or from your own layers [{id, recipe/documentId/image, scroll:[x,y]}]. |
| `edit_background` | Changes the layers of a battle background without remaking it. |
| `set_battle_positions` | Sets the ground line and where the party and enemies stand; the preview shows them with the safe frame. |

## Bodies, pieces and characters
See [Bodies and pieces](bodies-and-pieces).

| Tool | What it does |
| --- | --- |
| `list_bodies` | Lists base bodies (built-in male and female, read-only, plus the project's own) with their facings, problems and what uses them, and shows them. |
| `create_body` | Makes an editable copy of a body (built-in bodies are read-only). |
| `import_body` | Imports a body from an 80x32 art PNG plus a part-map PNG (five 16x32 cells: S SE E NE N; part colours head #ff0000, torso #00ff00, hips #0000ff, arm_near_left #ffff00, arm_right #ff00ff, leg_left #00ffff, leg_right #ff8000), or... |
| `edit_body` | Paints one of your own bodies (copy a built-in one first with create_body). |
| `list_pieces` | Lists attachment pieces in the project (hair, tunic, tools...) and the starter pieces you can add: short_hair, sword, axe, pickaxe, watering_can, tunic, trousers. |
| `create_piece` | Makes an attachment piece: either a starter (from "starter:short_hair") or a blank one (slot hair/head/face/torso/legs/feet/back/hand_near/hand_far; kind fitted for clothing, rigid for hair, hats and held items; facings ["s","s... |
| `set_piece` | Changes a piece's settings: name, the bodies it is made for, oneSided, the grip of a held item (gripPoint [x,y] and gripAngles per facing in degrees), the slots it hides (hides), and colour roles ({main:{swatch,levels,colors}}). |
| `set_piece_anchor` | Sets where a piece's art hangs on the body for one facing: point [x,y] in the art, optional draw order (below 0 is behind the body). |
| `set_piece_layer` | Adds (or with remove=true deletes) a second drawing on one facing of a piece: layer "back" is drawn behind the body (hair behind the shoulders), layer "hide" is a mask whose painted pixels are cut out of the slots the piece hides. |
| `fit_piece` | Refits a fitted piece (tunic, trousers, boots) to another body, row by row, so it follows that body's outline. |
| `preview_piece` | Shows a piece worn on a body in the chosen facings (default all eight). |
| `add_piece_portrait` | Gives an existing piece portrait art: a blank 96x96 picture to paint over the bust (draw documentId "piece:<id>:portrait"), or with back=true a second layer behind the shoulders (long hair). |
| `create_character` | Assembles a character: a body, pieces worn, Has weapon, and swatches that swap a material to another ramp (hair: bark). |
| `check_character` | Checks a character in every facing: missing facings, skin showing through clothing, stray pixels, pieces leaving the frame. |
| `set_generation_rules` | Sets how random characters of a kind are made (saved in characters.json and published in the pack): bodies {male:1,female:1}, slots {hair:[{id:"short_hair",weight:1},{id:null,weight:0.2}]} and swatches {hair:["auburn","black"]}. |
| `preview_random_characters` | Shows a crowd of random characters of a kind so bad combinations show up: seeds seed, seed+1 ... |
| `rename_character_asset` | Renames a body of the project, a piece or a character, and everything that refers to it (characters that use the body or wear the piece, the piece's art documents, the character's built animations). |
| `delete_character_asset` | Deletes a body, piece, character, rig or adjusted motion (undoable). |

## Rigs and directions
See [Rigs](rigs).

| Tool | What it does |
| --- | --- |
| `suggest_rig` | Gives a sprite a rig: divides it into movable parts (head, torso, arms, legs...) by body-type proportions and colour regions, saves the rig, and returns a colour-coded part map. |
| `set_parts` | Corrects a rig's part map: parts [{name, pixels [[x,y]...] or rect [x,y,w,h], pivot [x,y]?, order?}] for a facing (default s). |
| `set_surface_rules` | Says how each colour region behaves when the sprite is turned: wrap (skin, close-fitting cloth), front_only (face, buckle) or back_detail (emblem, strap). |
| `set_has_weapon` | Turns Has weapon on or off for a character or sprite. |
| `build_directions` | Builds the eight facings. |
| `spin_sprite` | Rotates a sprite in the picture plane at 8, 16 or 32 angles with a RotSprite-style method (no blur, no new colours) into a new sprite with a frame per angle. |

## Animation
See [Animation](animation).

| Tool | What it does |
| --- | --- |
| `list_animations` | Lists the fixed animation set (field idle 4, field walk 4, use tool 5, mob move 4, battle idle 4, attack 5, skill 6, defend 3, hurt 3, collapse 5 frames) and, for a character, which it uses and has built. |
| `animate` | Builds an animation (or "all" of the character's set) from the part rig: field animations in all eight facings, battle animations in one side view (e for the party, w for mobs). |
| `set_motion` | Changes how an animation moves without redrawing: amplitude (all distances), bob (up-down body bounce), swing (arms), stride (legs); 1 is the shipped template. |
| `adjust_pose` | Moves parts in one frame of one facing: parts {name:{dx,dy,rotate}} (rotate in degrees about the part's joint). |
| `set_timing` | Sets the milliseconds of every frame of an animation (one value per frame, all facings). |
| `preview_animation` | You cannot watch playback, so this returns a frame strip per facing and an onion-skin image (previous frame red, next blue under the current one). |
| `check_animation` | Measures problems in an animation, with facing and frame numbers: loop_jump (first and last frame differ too much), foot_slide, holes between parts, stray_pixels, new_colours, leaves_frame, frame_count. |

## Portraits
See [Portraits](portraits).

| Tool | What it does |
| --- | --- |
| `set_expression` | Sets a character's default portrait expression (neutral, happy, sad, angry, surprised, embarrassed) and shows the portrait. |
| `preview_portrait` | Draws a layered 96x96 portrait for a spec {body, items:{hair,outfit,accessory piece ids}, swatches:{hair,skin,main swatch names}}: back hair, body bust, outfit, the face for the expression, hair, accessories. |

## Sounds
See [Sounds](sounds).

| Tool | What it does |
| --- | --- |
| `list_sound_ops` | Lists every sound operation (sources like osc, noise, fm, modal; filters; effects like reverb and delay; structure like scatter and call) with an example step, the struck materials (stone, wood, metal...) and notes on how a sou... |
| `list_sound_recipes` | Lists the starter sounds (birdsong, wind, rain, footsteps, pickaxe on rock, UI clicks...) and the project's own, each with its kind, length and parameters (name, type, default, range). |
| `save_sound` | Saves a sound into the project: either a copy of a starter or project sound (from) or your own recipe (recipe, format sound/1, see list_sound_ops). |
| `render_sound` | Renders a sound without saving it, so you can try parameters and seeds. |
| `set_sound_parameters` | Changes a saved sound without redrawing it: params (the sound's own parameters, see list_sound_recipes), seed (a different roll of the dice), category, volume and pitchJitter (what the game applies), and hand adjustments gainDb... |
| `set_sound_style` | The project-wide sound style that every sound reads: profile (free 44.1 kHz, snes 32 kHz, megadrive 22.05 kHz 12-bit), brightness -1 to 1, grit 0 to 1 (bit-crush), room 0 to 1 (reverb amount; 0.5 leaves recipes as written). |
| `set_sound_loop` | Sets how a loop or ambience sound joins its end to its start: wrap (events and effects wrap round the end, so the seam is continuous by construction), crossfade (the tail is faded into the head, crossfadeMs 5 to 4000) or none. |
| `preview_sound` | A picture of a sound: waveform (with dB lines) and a log-frequency spectrogram, with time and frequency labels. |
| `analyze_sound` | Measures a sound: length, peak and RMS level in dB, crest factor, clipping, DC offset, spectral centroid over time, onset times, share of energy in four bands, tail level, loop seam ratio, and problems. |
| `check_sound` | Checks saved sounds (or the ids given) for measured problems: silent, clipping, DC offset, too loud or quiet for the category, click at a loop seam, abrupt end, too long. |
| `compare_sounds` | Two sounds side by side: measures for each, the differences (louder, brighter, longer, more onsets) and both spectrograms. |
| `play_sound` | Plays a sound through the user's speakers if the Gridsmith app is open (headless, nothing plays and you are told). |

## Exporting and publishing
See [Exporting and publishing](export).

| Tool | What it does |
| --- | --- |
| `export` | Writes a document to a file inside an approved folder: png, gif, apng, or sheet (PNG plus Aseprite-style JSON next to it). |
| `link_game_folder` | Links the project to the game's repository folder (must be approved by the user). |
| `publish` | Writes assets into the game folder's pack: PNG sheets, Aseprite JSON, pack.json with hashes, loader.ts, screen.ts, ids.ts, palettes.json and a README for Claude Code. |
| `export_pack` | Zips the published game files and, with includeSources, the editable project, to move a whole set. |
| `import_pack` | Reads a pack zip that includes editable sources. |
| `pack_status` | Says which documents are new, changed, current or missing compared with what was published. |

## Resources
Assistants can also read these: `gridsmith://recipe-format`, `gridsmith://sound-format`, `gridsmith://draw-ops` (the drawing operations), `gridsmith://profiles`, `gridsmith://animation-list` and `gridsmith://theme`.

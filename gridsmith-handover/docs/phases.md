# Build phases

Each phase ends when its **Done when** list passes. The one-line version of this table is in design-spec.md.

## 1. Core
Read: file-formats.md. Schemas: project, theme, document.
- Solution layout, PCG32, command bus, undo history, checkpoints, autosave, crash recovery.
- Project create/open/save; theme model with named ramps; Custom theme and the bundled themes in themes/.
- Document model: layers, frames, cels, tags, slices, indexed palette.
- Minimal UI: canvas with zoom, pencil with pixel-perfect mode, eraser, fill, eyedropper, layers, undo, PNG export.

**Done when:** save and reload is lossless (compare every file); every command's undo restores byte-identical state; examples/project.json, forest-test.theme.json and every theme in themes/ load.

## 2. Conversion
Read: algorithms.md (Conversion).
- Import, grid overlay with drag/scale/nudge, all sampling methods, background removal, quantise, dithers, overrides, presets, batch, multi-box.

**Done when:** golden tests give exact pixels for each sampling method; a 4096×4096 source re-renders under 50 ms on grid drag; changing the grid offers keep/rescale/discard for overrides.

## 3. MCP
Read: mcp-tools.md. Schema: draw-ops.
- Server, named pipe to a running app, headless fallback, activity log, pause, highlight of changes.
- Tool groups: Project, Seeing, Conversion, Editing.

**Done when:** from Claude Code, Claude creates a project, converts a photo to a 16×32 sprite, edits it and checks its own preview; every tool has an error-path test.

## 4. Full editor and packs
Read: export-pack.md. Schemas: pack, palettes.
- Remaining drawing tools, selection, symmetry, brushes, palette editor, hardware profiles and validator.
- GIF, APNG, sprite sheet, CSV and Tiled export.
- Asset pack publish/export/import, hashes, Aseprite-style JSON, loader.ts, screen.ts, ids.ts, Phaser test page.
- Palette and Output tool groups.

**Done when:** each profile catches a deliberately broken document; republishing one sprite changes only its files and manifest entry; a tagged sheet plays in Phaser 4; screen.ts gives the right scale and view for 1920×950, 1920×1080, 2560×1440 and 125%/150% display scaling.

## 5. Recipes
Read: recipes.md. Schema: recipe. Reference: reference/forest.
- Recipe engine, operations including the natural-shape ones, style sheet, parameter panel, variants, long-running jobs, Recipes tools.

**Done when:** same recipe and seed give identical pixels; grass, a large rock and an oak made from chat are judged usable beside forest_4x.png.

## 6. Tiles, maps and backgrounds
Read: algorithms.md (Terrain edges), recipes.md (Blueprints). Schemas: blueprint, map, background.
- Terrain (16-tile corner set; 47-tile for walls), cliffs, objects, building assembler, animated tiles, blueprint generation, checks, contact sheet, sample map, map editor with walk test, background editor.

**Done when:** in a new project, "Create a complete outdoor forest tileset" produces every item in examples/forest.blueprint.json, passes checks under forest-test and one other theme, and gives a sample map that runs in Phaser; the user judges it at least as good as forest_4x.png. An interior and a battle background load too.

**Watch:** bridge, cliffs, joining canopy and campfire were never prototyped. Build each early and show it. Break up same-kind trees (shape, size, hue variants).

## Before 7: art test
Take one layered character through base body transfer, a walk, a side-view battle pose and a portrait in Phaser. Show the user. Confirm 16×32 and 96×96 or change them. Use the draft bodies as they are: the user may rework them later and import replacements, so draft body quality does not block this test or phase 7.

## 7. Rig and directions
Read: algorithms.md (Directions). Schemas: rig, base-body, piece. Reference: reference/bodies.
- Rig, part painting, base bodies with anchors (create, import), base body transfer, attachment piece editor with ghost body and live preview, Has weapon, mirroring with re-shade, flat spin, Rig tools.

**Done when:** male and female reach eight usable facings, with and without a weapon; hair drawn once fits both; an imported body works (layout in file-formats.md); replacing a body rebuilds what uses it. Flowing pieces are deferred: build fitted and rigid only, and leave the `flowing` kind and `flow` fields reserved.

## 8. Animation studio
Read: algorithms.md (Animation). Schema: motion.
- Workspace, timeline with onion skin, all templates, creature templates, overrides, checks, pose-sheet import, GIF export, layered export, random composer, Animation tools.

**Done when:** a layered player has every field and battle animation at the frame counts in the spec; a seeded random character plays in Phaser with swapped colours.

## 9. Portraits
Schema: base-bust. Reference: reference/portraits.
- Portrait workspace, layers including back hair, six expressions, shared swatches, sprite/portrait pairing by id, export, tools.

**Done when:** a random character shows matching portrait and sprite in Phaser and the expression can be swapped.

## 10. Release polish
- SNES and Mega Drive binary export, Godot, Unity and plain web presets, CRT preview.
- Installer and portable zip, shortcut editor, help, performance pass, notices, licence screen.

**Done when:** a clean Windows machine installs it, connects Claude over MCP by following the help, and completes one sprite and one map.

## 11. World links
Read: proposal-world-links.md. Schemas: map (marker properties `oneWay`, `entry`, `facing`), new world. Builds on phase 6 exit markers and `check_map`.
- Cross-map checks (reciprocal exits and doors, seam alignment and terrain for edge exits, landing cells, facing, orphans), World window, `world.json` always exported with a `loadWorld` loader helper, tools `check_world`, `link_maps`, `get_world`.

**Done when:** acceptance tests 1 to 11 in the proposal pass; two sample maps joined by a road and a village-to-house door pair load in the Phaser test page and resolve through `loadWorld` to the right markers and facings; the game keeps all transition behaviour.

**Watch:** this adds no game logic. Gridsmith stores and validates links; it never decides what happens when the player uses one.

## 12. Procedural audio
Read: proposal-audio.md, sounds.md. Schema: sound (new); project `sound` style; pack `sound` entries. Builds on phase 4 (packs), phase 5 (recipes, seeds) and phase 11 (the same checks-and-measures habit).
- Sound asset (declarative `sound/1` recipes on audio buses, seeded, deterministic), sources, filters, effects, scatter and call, loops that wrap, a starter library of 31 sounds, project sound style (profiles), measures, checks, waveform and spectrogram pictures, tools `list_sound_ops`, `list_sound_recipes`, `save_sound`, `render_sound`, `set_sound_parameters`, `set_sound_style`, `set_sound_loop`, `preview_sound`, `analyze_sound`, `check_sound`, `compare_sounds`, `play_sound`, WAV and OGG export in the pack, `audio.ts` (`playSound`, `loopSound`, `stopSound`), Sound window with Play.

**Done when:** from a clean project Claude can be asked for a looping birdsong and a mining-rock sound, returns measured results and pictures, the user approves them by ear, and both play (the rock with random takes and pitch, the birdsong as a seamless loop) in the Phaser test page.

**Watch:** Claude cannot hear. Measures and spectrograms catch clipping, silence, seams and level; whether a sound is good is the user's call. This adds no game logic: Gridsmith stores, renders and checks sounds, the game decides when to play them.

## 13. UI kit (menu graphics and fonts)
Read: plan-phase-13.md, proposal-ui-kit.md. Schemas: ui, font (new). Builds on phase 4 (slices, packs), phase 5 (recipes, theme ramps) and phase 11 (derived manifest pattern). Phase 12 (audio) is separate and independent.
- Font asset (bitmap, BMFont XML export, glyph metrics, starter fonts, glyph sheet and BMFont import, TTF import only), UI kit asset (roles for panels, buttons with states, bars, controls, cursors, icons, dialogue box, text styles, theme-token colours), nine-slice renderer, UI recipes, `check_ui` and `check_font`, previews including `preview_ui_screen`, `ui.json`, `ui.ts` loader helpers, UI kit and Font windows.

**Done when:** from a clean project Claude produces a menu kit and a body font that the user approves by eye; the Phaser test page builds a title menu, inventory, dialogue box and HUD bars from `loadUi` alone; a second theme recolours the kit with nothing else edited; every check fires on a broken fixture; `ui.measure` equals the rendered text width.

**Watch:** this adds no game logic. Gridsmith stores, previews and checks UI art and fonts; the game owns layout, navigation and text.

## Build status
Phases 1 to 10 have engine, MCP tools and tests. What is not built, and why it matters for the "Done when" lines:
- **Windows for phases 7 to 9:** built as app windows opened from the asset browser and the New menu: Body, Rig, Piece (ghost body, live preview), Character, Animation studio (timeline, onion skin, motion settings, pose and timing) and Portrait studio. They save as you work and use the same commands as the MCP tools (five tools were added so Claude can do everything a window can: set_piece, edit_body, delete_character_asset, add_piece_portrait, set_piece_layer). A piece's facings can have a back layer and a hide mask, painted in the Piece window (tool: set_piece_layer). Characters, pieces and your own bodies can be renamed (F2 or the Rename button; tool: rename_character_asset), and everything that names them follows. Rigs and built-in bodies cannot be renamed.
- **Help:** 24 pages in docs/help, shown in a searchable help window with links between pages (HelpWindow.Open reuses one window; F1 or the "? Help for this editor" button opens the page for what is being edited). Every asset page has a "With Claude" section, and a test keeps links, tool names and the tool reference true.
- **Phase 11 (world links):** built. World map window (View > World map: maps as boxes with pictures, links as lines, problems with one-click fixes, Link two maps dialog, tidy layout), the Markers tool in the map editor (place, drag, name, point exits and doors at maps and markers, facing, one way, battle backgrounds, entry maps), `world.json` in every pack with `loadWorld`, and the tools `get_world`, `check_world`, `link_maps` and `set_world_layout`. Tested in real Chrome through the Phaser test page.
- **Publishing and backgrounds in the app:** File > Publish to the game... (game folder, status, dry run, publish all or chosen, export and import pack zips) and the background editor (add, remove, move layers, scroll speeds, drag the party and enemy spots and the ground line; tool `edit_background`).
- **Pickers:** every drop-down was replaced by a modal picker with search and preview (the operating system's own file and folder dialogs are still used for files on disk).
- **Phase 10:** the portable zip builds and starts without .NET on PATH (tools/package.ps1); the installer script (installer/gridsmith.iss) is written but needs Inno Setup and has not been run, and no clean Windows machine has been tried. The app is 0BSD (LICENSE); the installer has no licence page because that licence asks nothing of the user.
- **Art:** the base bodies, starter pieces, motions and busts are drafts to be judged by eye; flowing pieces, pose-sheet import beyond the existing multi-box conversion, hide-mask sheets in the layered export, and the command palette are not done.
- **Phase 12 (audio):** engine, tools, tests, export and loader are built, and the Sound window plays through `System.Media.SoundPlayer`. Not done: the tuning-by-ear pass with the user (every starter sound renders clean by the measures, but none has been judged by ear), the sound-kit override file (`sounds/kit.json`; the materials are built in), stereo, tracker-style music, the Claude connector (.mcpb) rebuilt with the new tools, and screenshots in the help topic. OGG is encoded by OggVorbisEncoder (MIT) with 1024 silent samples added, because that library reports the final length 1024 samples short.
- **Phase 12 tuning, round 1:** the first listening pass found pipes, glasses, drums and synth sweeps where rock, wood, steps and hinges were meant. The recipes for mine_rock, axe_chop, rock_break, footstep, door_open, chest_open, drip, cave_drip and hit_impact were rebuilt on two new ops (`impact`, noise-excited and fast-dying; `creak`, stick-slip friction), `check_sound` now reports `tonalityPct` and `too_tonal`, and sounds.md says how to build such sounds. Not yet heard by ear after the change.

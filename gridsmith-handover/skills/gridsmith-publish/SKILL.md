---
name: gridsmith-publish
description: Get Gridsmith assets into a game: link the game folder, publish the asset pack (PNG sheets, Aseprite JSON, Tiled maps, audio, pack.json, loader.ts for Phaser 4), export single files for PNG, GIF, APNG, sprite sheets, SNES, Mega Drive, Godot or Unity, move whole sets with pack zips, and keep published files in sync. Use when the user wants assets in the game or on disk. Load gridsmith first.
---

# Export, publish and packs

## Which output
| Goal | Tool |
| --- | --- |
| A picture to look at or share | `export {documentId, format:"png", path, scale}` |
| An animation preview | `export format:"gif"` or `"apng"` |
| A sheet plus data for any engine | `export format:"sheet"` (PNG plus Aseprite-style JSON; `columns`, `padding`, `extrude`) |
| SNES or Mega Drive hardware files | `export` with `format` snes or megadrive (`.chr` or `.tiles.bin`, `.pal`, `.map`) after `validate_profile` |
| Web, Godot or Unity | `export` with `format:"web"`, `"godot"` (give `resPath`, the res:// folder) or `"unity"`: a sheet plus that engine's data |
| The game's Phaser project | `link_game_folder` then `publish` |
| Move a whole set between machines | `export_pack` / `import_pack` |

Exports go to approved folders only, and replacing a file needs `overwrite:true` (ask the user first).

## Publishing to a Phaser 4 game
1. `link_game_folder {path}` once. The user must approve it in the app (or in config when headless). Assets publish to `<folder>/assets/gfx`, sounds to `audio/`.
2. Before publishing: `check_character`, `check_animation`, `check_map`, `check_world`, `check_set`, `check_tiles`, `check_sound`, `validate_profile` for what you made. Publishing broken assets just moves the problem.
3. `publish {ids?, all?, dryRun:true}` first: it lists the files that would change. Then publish for real. Only changed files are rewritten, and only files listed in `pack.json` are ever touched (the app never deletes or edits the game's other files).
4. `pack_status` tells you which documents are new, changed, current or missing compared with what was published. Use it after edits and before reporting "it's in the game".
5. What the pack holds: PNG sheets and Aseprite JSON, `pack.json` with hashes, `world.json` (the maps and their links, made from the exit and door markers), `loader.ts`, `screen.ts`, `ids.ts`, `palettes.json`, Tiled maps with embedded tilesets, audio WAV and OGG, and a `README.md` written for the coding assistant working on the game. Tell the user to read that README (or read it yourself if you are also working on the game code).

### Game-side facts worth knowing
- Phaser 4 with `render: { pixelArt: true }`. Check Phaser calls against the 4.2 docs, not Phaser 3 habits.
- `loadPack(scene, baseUrl)` queues everything with `?v=<hash>`. `composeCharacter(scene, spec)` builds layered characters (drawOrder per facing, hide masks, swatch colours) into one texture and creates animations keyed `<charKey>:field_walk_s`. Compose once and cache; do not recolour per frame. `randomCharacter(kind, seed)` and `portraitFor(spec, expression)` give the same results as the app. `loadMap(scene, id)` gives tilemap, objects, collision and markers. `loadWorld(scene, loaded)` gives the links between maps: `exitsOf(mapId)` and `resolve(mapId, markerId)` (the map, marker and facing the player arrives at). What happens on the way (a fade, loading) is the game's.
- Facings are baked: the game never flips or relights. Switching facing means switching tags (`field_walk_s`, `battle_attack` ...).
- Character frames are 48x48 and never trimmed. Tilesets have a 1 px extrude (margin 1, spacing 2). Slot numbers never move.
- Sounds: `playSound`, `loopSound`, `stopSound`, `soundInfo`. Audio only starts after a user click or key press.
- Game screen is 480x270, scaled in whole numbers; the view can reveal up to 640x360.

The user can also do all of this in the app: **File > Publish to the game...** links the game folder, lists what is new or changed, does a dry run, publishes everything or chosen assets, and exports and imports pack zips. Tell them so if they would rather click.

## Sets and packs
- `export_pack {path, includeSources:true, overwrite}` zips the published files and, with sources, the editable project.
- `import_pack {path}` with no `choices` only reports each document as new, changed, conflict or same. Show that to the user; apply `choices:{id:"take"|"keep"}` only as they decide.

## Habits
- Ask before publishing the first time and before any overwrite.
- Report exactly which files changed (from `publish`) rather than saying "done".
- Keep `save` and `publish` separate: save the project, then publish the assets.
- If the user says "export the walk cycle for the game": `check_animation`, then `validate_profile` if needed, then `publish` or `export format:"sheet"`.

# Exporting and publishing

There are three ways to get your art out of Gridsmith, from simplest to most complete.

| You want | Use |
| --- | --- |
| One picture as a PNG | **File > Export PNG** (Ctrl+E) in the app |
| The sheets and data of a character or its portraits | **Export layers...** in the Character window, **Export portraits...** in the Portrait studio |
| Everything your game needs, kept up to date | **Publish** a game asset pack, through Claude |
| Another engine or a console format | **Export** through Claude: Godot, Unity, web, SNES, Mega Drive |

## In the app
- **File > Export PNG...** writes the current frame of the picture you are editing as a PNG, at its real size.
- **Character > Export layers...** writes the layered sheets and data for the game to a folder you choose.
- **Portrait studio > Export portraits...** writes the expression sheet and layer art to a folder.
- Replacing files asks first.

## Publishing a game asset pack (through Claude)
The app does not have a Publish button yet: publishing, linking a game folder, and packs are done by asking Claude (they are MCP tools). Claude shows you what will change before it writes anything.

1. **Link your game folder.** "Link my game folder at C:/games/forest." You approve the folder in the app (Claude > Approve a folder for Claude...). Assets go to `<folder>/assets/gfx`, sounds to `audio/`.
2. **Check before you publish.** Ask Claude to run the checks for what you made (characters, animations, maps, sets, sounds, hardware profile). Publishing broken assets only moves the problem.
3. **Publish.** "Publish everything" or "publish the hero". Claude first does a **dry run** that lists the files that would change. Only changed files are rewritten, and Gridsmith only ever touches files listed in its own `pack.json`: your other game files are safe.
4. **Keep going.** Edit, publish again. `pack_status` shows which assets are new, changed, current or missing compared with what you published. Asset ids stay the same when art changes. Renaming or deleting a published asset warns you that game code may break.

### What is in the pack
```text
assets/gfx/
  pack.json         every asset: id, type, files, anchor, draw order, markers, hash
  layers/           character layers: body, hair, outfit, accessory (PNG + JSON each)
  characters/ mobs/ baked sheets for fixed characters and mobs
  portraits/        body, hair, outfit, accessory and expression sheets
  tiles/            one PNG + Tiled JSON per tileset
  objects/          trees, rocks, buildings: atlas PNG + JSON
  maps/             one Tiled JSON per map
  backgrounds/      one transparent PNG per layer
  audio/            WAV and OGG per sound take
  palettes.json     swappable colour ramps for hair, skin and clothing
  loader.ts  screen.ts  autotile.ts  ids.ts   game-side helpers for Phaser 4
  README.md         notes for the person (or Claude Code) wiring it into the game
```
- **Sheets** are a PNG plus JSON in the Aseprite "array" layout, with animation **tags** (`field_walk_s`, `battle_attack`). Character frames are 48x48, never trimmed, and every layer of a character shares the same frame order, tags and durations.
- **All field facings are baked**: the game never flips or relights anything. Changing facing means switching tags.
- **Tilesets** are one image per tileset with a 1-pixel extrude, and each map is Tiled JSON with ground, detail, collision, objects and markers layers.
- **Hashes** in the manifest stop the browser serving stale images.

### In Phaser 4
Set `render: { pixelArt: true }`. The loader gives you `loadPack(scene, baseUrl)`, `composeCharacter(scene, spec)` (layers, hide masks and swatches drawn into one texture; compose once and cache), `randomCharacter(kind, seed)` and `portraitFor(spec, expression)` (same results as the app), `loadMap(scene, id)` (tilemap, objects, collision, markers) and the sound functions. The pack's `README.md` lists everything for your game.

## Other formats (through Claude)
`export` writes one picture or sheet: **png**, **gif**, **apng**, **sheet** (PNG plus Aseprite-style JSON, with columns, padding and extrude), and engine formats **web**, **godot** (give the `res://` folder), **unity**, and the hardware formats **snes** and **megadrive** (`.chr` or `.tiles.bin`, `.pal` and `.map`; run the profile check first). The Godot and Unity outputs are new: check them in your engine and tell us what is off.

## Moving a whole set
`export_pack` zips the published files and, if you ask, the editable project (sources, rigs, recipes). `import_pack` reads one, shows each asset as new, changed, conflict or same, and applies only what you choose.

## With Claude
- "Link my game folder at C:/games/forest."
- "Publish everything, dry run first."
- "What has changed since I last published?"
- "Export the walk cycle as a sheet for the game."
- "Export the hero as a GIF at 4x."
- "Zip the whole project so I can move it."

Tools: `link_game_folder`, `publish`, `pack_status`, `export`, `export_pack`, `import_pack`, `validate_profile`, `undo`. See the [tool reference](tool-reference) and [Working with Claude](using-claude).

## See also
[Characters](characters), [Maps](maps), [Sounds](sounds), [Themes, profiles and palettes](themes).

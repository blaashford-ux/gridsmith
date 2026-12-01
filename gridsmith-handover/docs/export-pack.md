# Asset pack and Phaser

Folder layout, publish rules and layer rules are in design-spec.md (Game asset packs). Schemas: pack, palettes. Example: examples/pack.json (hashes there are dummies).

## Sheets
- PNG plus JSON in Aseprite "array" layout: `frames[]` with `filename`, `frame{x,y,w,h}`, `rotated:false`, `trimmed:false`, `spriteSourceSize`, `sourceSize`, `duration`; `meta` with `image`, `size`, `scale:"1"`, `frameTags[{name,from,to,direction}]`.
- Character frames are 48×48, never trimmed. Every layer of a sheet set has the same frame order, tags and durations.
- Tags: field_idle_<dir>, field_walk_<dir>, tool_use_<dir>, mob_move_<dir> for s,se,e,ne,n,nw,w,sw; battle_idle, battle_attack, battle_skill, battle_defend, battle_hurt, battle_collapse.
- All field facings are baked; the game never flips or relights.
- Event frames (hit, cast, impact, footstep) are in the manifest `events`.

## Tiles and maps
- One image per tileset, embedded tileset in each map's Tiled JSON, 1 px extrude (margin 1, spacing 2).
- Slot numbers are stored in publish.json and never reused or moved.
- Map layers: ground, one display layer per terrain (offsetx −8, offsety −8, one tile wider and taller), ground_detail, walls, overhead, collision (tile layer), objects and markers (object layers with custom properties).
- Placed buildings and objects are object-layer entries with `name` = asset id and no gid; the loader creates sprites from the object atlas, sets origin, depth from sortY and collision bodies.
- Animated tiles use Tiled's `animation` array. Verify that the loader plays them; Phaser does not necessarily do so by itself.

## loader.ts
- `loadPack(scene, baseUrl)`: reads pack.json, queues files with `?v=<hash>`.
- `composeCharacter(scene, spec)`: draws layers into one texture in drawOrder per facing, applies hide masks, replaces key colours with the chosen swatches, creates animations under keys unique to the character (`<charKey>:field_walk_s`).
- `randomCharacter(kind, seed)`: from manifest rules; same seed, same result.
- `portraitFor(spec, expression)`: layered portrait for the same item ids.
- `loadMap(scene, id)`: tilemap, objects, collision, markers.
- Compose once and cache; do not recolour per frame.

## Phaser 4
Set `render: { pixelArt: true }`. Check each Phaser call against the 4.2 documentation or source, not Phaser 3 habits. loader/ holds a test page that exercises every loader function against a published sample pack; it is part of the phase 4, 6, 8 and 9 tests.

## screen.ts
See algorithms.md (Screen scale).

## ids.ts and autotile.ts
ids.ts: typed asset ids and tag names. autotile.ts (phase 6): the corner and 47-tile rules from algorithms.md.

## README.md in the pack
Generated: lists asset ids, tags, anchors, config needed and how to call the loader, written for Claude Code working on the game.

## world.json
Always written, even with one map. `{ format: "world/1", maps: [id], entries: [id], links: [{from, marker, kind, to, target, oneWay?, facing?}] }`, stable order. It is derived from the exit and door markers every publish and never hand-edited; a link whose target map or marker does not exist is not written (`check_world` reports it). pack.json names it as `world: {path, hash}`. The loader's `loadWorld(scene, loaded)` returns `{maps, entries, links, exitsOf(mapId), resolve(mapId, markerId)}`; `resolve` gives `{map, marker, facing}`. No transition code: what the player sees when a link is taken is the game's.

## Sounds
- `audio/<id>.wav` and `audio/<id>.ogg` per take (`<id>_1`, `<id>_2` when there are several). WAV is mono 16-bit at the project's sound rate; OGG is Vorbis, quality 0.5, from the same samples.
- `pack.json` asset `type: "sound"` with `sound {variants[{wav,ogg,durationMs}], loop {mode,startMs,endMs}?, category, volume?, pitchJitter?, durationMs (the longest variant), sampleRate}`.
- `audio.ts`: `playSound(scene, loaded, id, options?)` (random take, pitch jitter), `loopSound`, `stopSound`, `soundInfo`; `loadPack` queues the files with `?v=<hash>`. Loops load the WAV first (exact length, no gap), one-shots the OGG first.
- Browsers start audio only after a click or key press; the README says so.

# MCP tool contract

stdio server using the official C# SDK. It talks to the running app over a named pipe (current user only), or loads Core itself when the app is closed. A project must not be written by both at once: take a lock file.

## Conventions
- Names are snake_case. `?` marks optional. `Id` is a string id; `Rect` [x,y,w,h]; `Pt` [x,y]; `Color` a theme colour id or null; `Facing` s|se|e|ne|n|nw|w|sw.
- Target defaults to the open project. Document tools take `documentId`.
- Success returns structured JSON, with `changed` (ids touched) and `warnings` for anything that edits.
- Errors: `{code, message, field?, allowed?}`. Codes: not_found, invalid_argument, out_of_range, no_project, locked, paused_by_user, needs_overwrite, profile_violation, not_ready.
- Every editing call is one undo step and all-or-nothing.
- Images return as PNG content: an upscaled view (longest side ≤ 1024 px, optional coordinate labels) and, when small, the 1× image.
- Tool descriptions must say what the tool is for and give an example, since Claude chooses tools from them.
- Resources: gridsmith://recipe-format, gridsmith://profiles, gridsmith://animation-list, gridsmith://theme (current).
- Tools for later phases are not listed until built.

## Project (phase 3)
| Tool | Arguments | Returns |
| --- | --- | --- |
| get_state | — | project, open documents, selection, theme summary, running jobs |
| list_themes | — | built-in and custom themes with ramps |
| create_project | name, path, themeId, profile?, sizes?, gameFolder? | projectId |
| open_project | path | state |
| set_theme | themeId, preview? | remap report; preview image |
| create_document | kind, id, size? | documentId |
| save | — | files written |
| list_assets | kind?, query? | ids, kinds, sizes, published state |

## Seeing (phase 3)
| Tool | Arguments | Returns |
| --- | --- | --- |
| render_preview | documentId, frame?, layers?, scale?, labels?, rect?, crt? | images (crt: scanlines, phosphor mask and bloom, for looking only) |
| preview_contact_sheet | ids[], columns? | image |
| read_pixels | documentId, layer?, frame?, rect? | legend and rows (≤ 64×64 per call) |
| compare | a{documentId,frame?}, b{…} | side-by-side, difference image, changed count |
| validate_profile (from phase 4) | ids?[] | breaches with location and suggested fix |

## Conversion (phase 3, using phase 2)
| Tool | Arguments | Returns |
| --- | --- | --- |
| import_image | path, documentId?, outputSize? | documentId, layerId, source size |
| set_grid | documentId, layerId, originX?, originY?, cellW?, cellH?, cols?, rows?, keepOverrides? (position/rescale/discard) | preview |
| set_sampling | documentId, layerId, method, cells?[], linearLight?, alphaThreshold? | preview |
| set_adjustments | documentId, layerId, adjust?, remove? {method, seeds, tolerance}, quantize? | preview |
| override_cells | documentId, layerId, cells[{x,y,color}] | preview |
| convert_batch | paths[], preset | documentIds, contact sheet |

## Editing (phase 3; full set phase 4)
| Tool | Arguments |
| --- | --- |
| draw | see schemas/draw-ops.schema.json |
| select_and_transform | documentId, layer, frame, rect or color, action (move/copy/flip_h/flip_v/rotate/scale/delete), amount |
| manage_layers | documentId, action (add/delete/rename/reorder/merge/set), layer, props |
| manage_frames | documentId, action (add/delete/duplicate/reorder/set_ms/tag/untag), frame, props |

## Palette (phase 4)
| Tool | Arguments |
| --- | --- |
| get_palette | documentId? |
| edit_palette | changes[{colorId, hex}] or ramp edits; scope (theme/document) |
| quantize | documentId, layer?, count?, dither? |
| make_variant | assetId, newId, swaps{material: ramp} |

## Recipes (phase 5)
| Tool | Arguments |
| --- | --- |
| list_recipe_ops | group? → ops with argument records and examples |
| list_recipes | query? |
| save_recipe | recipe (schema: recipe), overwrite? |
| run_recipe | id or recipe, seed?, params?, count?, into? → documentIds, preview |
| set_parameters | documentId, layer, params, seed? |
| set_style | light?, outline?, shadeSteps?, detail? |

## Sets (phase 6)
| Tool | Arguments |
| --- | --- |
| list_blueprints / get_blueprint | — / id |
| save_blueprint | blueprint, overwrite? |
| plan_set | blueprintId, changes? → items to make, skipped, missing recipes |
| generate_set | planId → jobId |
| job_status / cancel_job | jobId |
| regenerate_item | itemId, seed?, params? |
| check_set | blueprintId → problems |
| generate_sample_map | blueprintId, size?, seed? → mapId, preview |

Natural requests such as "autumn, no water, add a cabin" are Claude's job: it expresses them as `changes` (omit groups, swap materials, add items) to plan_set.

## Rig, directions and pieces (phase 7)
| Tool | Arguments |
| --- | --- |
| suggest_rig | documentId, bodyType? → saves the rig, returns it and a colour-coded part map |
| set_parts | documentId, parts[{name, pixels or rect, pivot?, order?}], facing? |
| set_surface_rules | documentId, regions[{color, rule: wrap/front_only/back_detail}] |
| set_has_weapon | documentId (character or sprite), value |
| build_directions | documentId, facings?, bodyId?, into? → a character id: draws all facings into `<id>_facings`. A sprite with a rig: transfers its colours onto bodyId (default male), makes `<id>_body` and a character, then builds. Returns a sheet to review |
| spin_sprite | documentId, angles (8/16/32), id? |
| list_bodies / create_body / import_body | — / id, from? / id, artPath+partsPath or jsonPath, replace? |
| list_pieces / create_piece | slot? / id, from? ("starter:<name>") or slot, kind?, facings?, size?, bodies?, oneSided? |
| set_piece_anchor | pieceId, facing, point?, order?, copyFrom? |
| add_piece_portrait | pieceId, back? |
| set_piece_layer | pieceId, facing, layer (back, hide), remove? |
| rename_character_asset | kind (body, piece, character), id, newId |
| set_piece | pieceId, name?, bodies?, oneSided?, gripPoint?, gripAngles?, hides?, roles? |
| edit_body | bodyId, facing, pixels?, parts?, anchors? |
| delete_character_asset | kind (body, piece, character, rig, motion), id |
| fit_piece | pieceId, bodyId |
| preview_piece | pieceId, bodyId, facings?, animation? |
| create_character | id, body?, kind?, hasWeapon?, pieces?, swatches?, replace? |
| check_character | characterId → missing_facing, skin_through, stray_pixels, leaves_frame |

Piece art is painted with draw, using `documentId: "piece:<id>:<facing>"`, layer "art", frame 0.
`create_character` and `check_character` are additions: a character (body, pieces worn, swatches) is the thing the directions and animations are built for. Starter pieces: short_hair, sword, axe, pickaxe, watering_can, tunic, trousers.

## Animation (phase 8)
`documentId` is a character id (see create_character). Each animation is built into the sprite `<character>.<animation>`: a frame per facing and animation frame, tags `field_walk_s` … (battle: `battle_attack`), events in the sprite info. Hand edits go on its `overrides` layer and survive a rebuild.

| Tool | Arguments |
| --- | --- |
| list_animations | documentId? → the fixed set, frame counts, and what this character has built |
| animate | documentId, animation or "all", facings?, params? |
| set_motion | documentId, animation, params (amplitude, bob, swing, stride; 1 is the template) |
| adjust_pose | documentId, animation, facing, frame, parts{name:{dx,dy,rotate}} |
| set_timing | documentId, animation, ms[] |
| preview_animation | documentId, animation, facings?, frame? → frame strips and an onion-skin image |
| check_animation | documentId, animation, facings? → problems with frame numbers (loop_jump, foot_slide, holes, stray_pixels, new_colours, leaves_frame, frame_count) |

## Portraits and characters (phase 9; rules and random preview from phase 8)
| Tool | Arguments |
| --- | --- |
| set_expression | documentId (a character), expression → sets its default expression, shows it |
| preview_portrait | spec{body, items, swatches}, expression? → all six expressions when omitted |
| set_generation_rules | kind, rules{bodies, slots, swatches}, swatches? {role:{name:[4 hex]}} → characters.json |
| preview_random_characters | kind, count, seed → image, specs (seed, seed+1 ...) |

## Tiles (phase 6)
| Tool | Arguments |
| --- | --- |
| edit_tileset | tilesetId, action (add/remove/set_props), tiles |
| define_terrain | tilesetId, terrain, material, priority, collision? |
| build_autotile | tilesetId, terrain, set (16/47), source? |
| create_object | id, documentId or recipe |
| set_footprint | objectId, footprint, anchor, collision, sortY, markers, blocksMovement |
| assemble_building | id, kit, width, storeys, roof, openings[] |
| check_tiles | tilesetId → seams, edges, duplicates |
| set_slices | documentId, slices[] |

## Maps and backgrounds (phase 6)
| Tool | Arguments |
| --- | --- |
| create_map | id, size, tilesets[], fill? |
| edit_tilemap | mapId, ops[] (terrain_rect, terrain_cells, terrain_path, paint, erase, scatter) |
| place_object | mapId, objects[{asset, at, flipX?}], remove?[] |
| set_markers | mapId, markers[] |
| preview_map | mapId, rect?, layers?, frames(game/max)? |
| check_map | mapId → unreachable areas, broken exits, overlaps, missing tiles |
| create_background | id, layers[] (image, document or recipe), scroll |
| edit_background | backgroundId, action (add_layer, remove_layer, move_layer, set_layer), layer, recipe or documentId or image, scroll?, index?, frames?, ms?, seed? |
| set_battle_positions | backgroundId, groundY, party[], enemies[] |
| delete_asset | kind (document, map, tileset, recipe, background, terrain, sound), id, tilesetId? (terrain only). Refused while something uses it; one undo step |

## World links (phase 11)
Exits and doors are markers with `to` and `marker` properties; these tools check and wire them across maps. `check_map` still checks one map.

| Tool | Arguments | Returns |
| --- | --- | --- |
| get_world | none | maps (size, entry, problems, layout), links (from, marker, kind, to, target, oneWay, facing), problem count |
| check_world | none | cross-map problems: broken_exit, no_target_marker, bad_target, one_way, seam_edge, seam_alignment, seam_terrain, blocked_landing, facing_blocked, bad_facing, orphan, each with map, marker and detail |
| link_maps | fromMap, fromMarker, toMap, toMarker, twoWay? (default true), and for each end: Type?, At? or Area? (pixels) or Edge? (n, s, e, w) with Offset? and Length? (cells), Facing? | created, updated and replaced markers, and the problems left on the two maps. One undo step; an end with no place is put on the opposite edge, in line with the other |
| set_world_layout | positions {mapId: [x, y]} or auto: true | where maps sit in the World window. Editor-only: never published |

## Sounds (phase 12)
Claude cannot listen. Every tool returns what it can read: measures, problems, a waveform and a spectrogram. The user judges by ear; `play_sound` plays in the open app. Read docs/sounds.md or the resource gridsmith://sound-format.

| Tool | Arguments | Returns |
| --- | --- | --- |
| list_sound_ops | group? | ops with arguments and an example step, materials, notes |
| list_sound_recipes | query? | starter and project sounds with kind, length, parameters (name, type, default, range) |
| save_sound | from (copy a starter or project sound) or recipe (sound/1), id?, seed?, params?, category?, overwrite? | report (measures, problems), image. Params and seed are baked in as the new defaults |
| render_sound | id or recipe, seed?, params?, count?, view? | per variant: measures, problems, image. Saves nothing |
| set_sound_parameters | id, params?, seed?, category?, volume?, pitchJitter?, gainDb?, trimStartMs?, trimEndMs? | report, image. Hand adjustments survive regeneration |
| set_sound_style | profile? (free, snes, megadrive), brightness?, grit?, room?, previewId? | style, sample rate, preview report |
| set_sound_loop | id, mode (none, wrap, crossfade), crossfadeMs? | report with the loop seam measure |
| preview_sound | id or recipe, variant?, view? (both, waveform, spectrogram), from?, to? | image, zoomed to a time range |
| analyze_sound | id or recipe, variant? | length, peak and RMS dB, crest, clipping, DC, centroid over time, onsets, band shares, tail, loop seam, problems |
| check_sound | ids? | problems with id, variant, check name and detail |
| compare_sounds | a, b (ids or {id, variant}) | both measures, differences, both spectrograms |
| play_sound | id, variant?, loop?, stop? | plays in the open app; headless it says nothing played |

Sounds are published with `publish` (WAV and OGG per variant, plus a `sound` entry in pack.json) and removed with `delete_asset` kind sound.

## Output and history (phase 4)
| Tool | Arguments |
| --- | --- |
| export | documentId, format (png, gif, apng, sheet; snes and megadrive write `<name>.chr` or `.tiles.bin`, `.pal` and `.map`; web, godot and unity write a sheet and that engine's data), path, scale?, overwrite?, resPath? (Godot res:// folder) |
| link_game_folder | path (the user must approve in the app, or in config when headless) |
| publish | ids?[] or all, dryRun? → files that changed |
| export_pack | path, includeSources?, overwrite? |
| import_pack | path, choices? → new, changed, conflicts |
| pack_status | — |
| undo / redo | steps? |
| checkpoint | name |

MCP undo only reverses steps back to the last change the user made by hand; beyond that it asks the user.

---
name: gridsmith-animation-portraits
description: Animate Gridsmith characters (field idle, walk, tool use, mob move, battle idle, attack, skill, defend, hurt, collapse) by changing motion settings, poses and timing instead of redrawing, check animations for measured problems, and make layered 96x96 portraits with six expressions. Use after a character exists. Load gridsmith and gridsmith-characters first.
---

# Animation and portraits

You cannot watch playback. You work from **frame strips, onion skins and measured checks**, and the user watches in the app.

## The animation set (fixed)
field idle 4, field walk 4, use tool 5, mob move 4, battle idle 4, attack 5, skill 6, defend 3, hurt 3, collapse 5 frames. Field animations are built in all eight facings; battle animations in one side view (`e` for the party, `w` for mobs). Totals: player 130 frames, woman and townsfolk 64, mob 49. `list_animations {documentId}` shows what a character uses and has built; `gridsmith://animation-list` gives the full set.

Each animation is built into the sprite `<character>.<animation>` with tags like `field_walk_s`, `battle_attack`, and event frames (hit, cast, impact, footstep) in the sprite info.

## Workflow
1. The character must pass `check_character` first. A bad body or piece produces a bad animation in every frame.
2. `animate {documentId, animation:"field_walk"}` (or `"all"`). Look at the returned strip.
3. `preview_animation {documentId, animation, facings:["s","e"], frame}`: a strip per facing and an onion skin (previous frame red, next blue under the current one). Check at least s, e and n for field animations.
4. `check_animation {documentId, animation, facings?}`: `loop_jump` (first and last frame differ too much), `foot_slide`, `holes` between parts, `stray_pixels`, `new_colours`, `leaves_frame`, `frame_count`. Fix everything it reports, with frame and facing numbers.
5. Show the user and ask them to play it in the Animation studio.

## Changing motion without redrawing
"Heavier walk", "wider swing", "snappier attack" are **parameter changes**:
- `set_motion {documentId, animation, params:{amplitude, bob, swing, stride}}`. 1 is the shipped template. Heavier walk: `{"stride":1.3,"bob":1.5}`. Lighter or sneakier: lower `bob`. Bigger swing: `swing` above 1. Everything bigger: `amplitude`. It rebuilds the animation if built.
- `set_timing {documentId, animation, ms:[...]}`: one value per frame, same for all facings. Attacks read best with a short anticipation, a very short hit frame and a long recovery: `[140,100,60,200,100]`. Anything under about 50 ms is hard to see.
- `adjust_pose {documentId, animation, facing, frame, parts:{name:{dx,dy,rotate}}}` moves parts on one frame (rotate in degrees about the part's joint). It is stored in the motion and survives rebuilds.
- Pixel touch-ups go on the `overrides` layer of the built sprite and survive rebuilds too. They are the last resort.

## Craft
- Keep the loop seamless: last frame leads into the first. `loop_jump` is a real defect.
- Feet planted when on the ground (`foot_slide`). A walk with more `stride` and no more `amplitude` often slides.
- Attack: anticipation (pull back), contact (fast), follow-through (slow). Hurt and collapse need clear silhouette change.
- Only change one setting at a time, then re-preview.
- Do not rebuild the whole `"all"` set for a one-animation tweak.

## Portraits
96x96 busts built in layers: back hair, body bust, outfit, face (expression), hair, accessories. Six expressions, each a named frame: neutral, happy, sad, angry, surprised, embarrassed. In game the face changes by swapping the portrait frame to the expression name.
- `preview_portrait {spec:{body, items:{hair, outfit, accessory}, swatches:{hair, skin, main}}, expression?}`: without an expression, all six show.
- Items need portrait art. Starters `short_hair` and `tunic` have it. For any other piece: `add_piece_portrait {pieceId, back?}` (back for long hair), then paint with `draw` on `piece:<id>:portrait` layer `art`, frame 0. Look at the result over the bust with `preview_portrait`.
- `set_expression {documentId: characterId, expression}` sets the default.
- The same piece id gives the same hair in sprite and portrait. Skin, hair and cloth use the same swatches as the sprite.
- Portrait art has far more pixels than a sprite (about 18 times), so draw proper shading and highlights; use a converted reference (`import_image` at `[96,96]`) as a starting point only.
- Check with `check_character`; the Portrait studio has its own checks.

## Mistakes to avoid
- Redrawing frames to change feel: change `set_motion` or `set_timing`.
- Declaring an animation done without looking at the n and e facings.
- Animating a character whose pieces leave the 48x48 frame.

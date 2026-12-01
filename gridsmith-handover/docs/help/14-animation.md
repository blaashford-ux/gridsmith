# Animation

Characters are animated from their parts, not redrawn frame by frame. You choose an animation, press Animate, and Gridsmith builds every frame in every facing from the body and pieces. You then change how it moves with a few settings, and fix single frames if you must.

## The animations
| Animation | Frames | Facings |
| --- | --- | --- |
| Field idle | 4 | all eight |
| Field walk | 4 | all eight |
| Use tool | 5 | all eight |
| Mob move | 4 | all eight |
| Battle idle | 4 | one side view |
| Attack | 5 | one side view |
| Skill | 6 | one side view |
| Defend | 3 | one side view |
| Hurt | 3 | one side view |
| Collapse | 5 | one side view |

A player has 130 frames in all, a woman or townsperson 64, a mob 49. In battle, the party faces east and mobs face west. Each animation is built into a sprite named `<character>.<animation>`, with tags such as `field_walk_s` or `battle_attack`, and with **event frames** (hit, cast, impact, footstep) that your game can use to time effects.

## The Animation studio
Open an animation from the browser (the Animations folder), or make one with New > Animation.
- **Pick an animation** and press **Animate**. Every facing plays with an **onion skin** (previous frame red, next frame blue under the current one).
- **Motion settings:** **amplitude** (all distances), **bob** (up-and-down body bounce), **swing** (arms), **stride** (legs). 1 is the shipped template. Heavier walk: more stride and bob. Lighter: less bob. The animation is rebuilt as you change them.
- **Timing:** change the length of a frame in milliseconds. An attack reads well with a short anticipation, a very short hit frame and a long recovery, for example 140, 100, 60, 200, 100. Frames under about 50 ms are hard to see.
- **Pose:** move a part on one frame of one facing (dx, dy, and rotation in degrees about its joint). Your changes are stored with the motion and survive a rebuild.
- **Checks:** `loop_jump` (the first and last frame differ too much), `foot_slide`, `holes` between parts, `stray_pixels`, `new_colours`, `leaves_frame` and `frame_count`, with frame and facing numbers. Fix everything it reports.
- **Touch up frames** opens the built frames in the pixel editor. Paint on the **overrides** layer: a rebuild keeps it. This is a last resort.

Picture animations (a sprite with several frames or named tags, such as a flickering torch) open in a simpler **animation viewer** that plays the clip.

## Good animation
- Keep the loop seamless: the last frame must lead into the first.
- Keep feet planted while on the ground. More stride without more amplitude often makes feet slide.
- Attack: pull back, strike fast, follow through slowly. Hurt and collapse need a clear change of silhouette.
- Change one setting at a time and look again.
- Check the east and north facings as well as south.
- The character must pass its checks first ([Characters](characters)): a bad piece repeats in every frame.

## With Claude
Claude cannot watch playback, so it works from frame strips, onion skins and measured checks, then asks you to watch it in the Animation studio.
- "Animate the hero's walk and show me the strips."
- "Make the walk heavier." (changes bob and stride, no redrawing)
- "Make the attack snappier." (timing)
- "Move the right arm up a bit on frame 3 of the attack."
- "Check all the hero's animations."

Tools: `list_animations`, `animate` (one animation or "all"), `set_motion`, `set_timing`, `adjust_pose`, `preview_animation`, `check_animation`, `manage_frames` (tags for picture animations). See the [tool reference](tool-reference).

## See also
[Characters](characters), [Bodies and pieces](bodies-and-pieces), [Portraits](portraits), [Exporting and publishing](export) (sheets and tags).

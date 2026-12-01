# Linking maps: the world

A game is usually many maps joined together: the end of a road leads to another map, a door leads into a house. Gridsmith keeps those links on the maps themselves, draws them as a **world map**, checks them, and publishes them as `world.json` for your game. **What happens when the player takes a link** (a fade, a scroll, loading the next map) is your game's job: Gridsmith never decides that.

## The World map window
Open it with **View > World map**, or the **Open the world map** button in the map editor's Markers tool. (The ? Help button at the top right opens this page.)

- Every map is a **box** with a small picture of it, its size, and how many problems its links have.
- Every **line** is one or more exits and doors between two maps. An arrow shows which way each link leads: arrows at both ends mean the way back exists. Green is fine, orange has a warning, red dashed is broken (the target does not exist).
- **Drag a box** to move it. **Double-click** a map to open it. **Click a line** to see the links it stands for and their problems. The wheel zooms and the middle button drags the view.
- **Tidy layout** places maps where their exits point (an exit on the east edge puts its target to the east; a door puts its target below). Where the boxes sit is only for you: it is saved with the project but never reaches the game.
- With nothing selected the side panel lists every problem in the world. Click a map or line to see just its own.

### Fixing problems
Each problem comes with what it means and, where Gridsmith can do it for you, a button:
- **Add the way back:** the other end does not lead back here (`one_way`). The button makes it lead back.
- **Line it up with it:** the two ends of a road do not meet (`seam_edge`, `seam_alignment`). The button moves the other end to the opposite edge, in line with this one.
- **The player can start here:** nothing leads to this map (`orphan`). If it is somewhere the player can start (a title screen, a test map), mark it as an entry map.
- **Open the map** goes to the map so you can fix the rest by hand: a blocked landing cell, a door facing a wall, a road that meets water.

Every fix is one undo step.

### Linking two maps
**Link two maps...** joins two maps with an exit or door at each end, as one undo step.
1. Choose the **From** map and name its marker (for example `east`). Choose **An exit along a map edge** (which edge, the first cell along it, how many cells long) or **A door at one cell**.
2. Choose the **To** map and marker name. Leave it on **Keep it, or place it automatically** and the other end goes on the opposite edge, in line with the first. Or place it yourself.
3. Tick **Both ways** so the other end leads back (recommended). Optionally say which way the player **faces on arriving**.

If a marker with that name already exists it keeps its place and its other settings. If it already led somewhere else, you are told what it was replaced by.

## How a link works
A link is a **marker** on a map:
- An **exit** is an area (usually along the edge of the map) that takes the player to another map.
- A **door** is a point where the player goes in or out of a building.
- Its settings say where it leads: the **map** it goes to and the **marker** the player arrives at there (an exit, a door, or a spawn).
- **One way** says there is deliberately no way back, so the missing return is not a problem.
- **Facing** (up, down, left or right) is the way the player faces on arriving at a marker. It must not face a wall.
- An **entry map** is a map the player can start in, so it is not reported as unreachable.

You can set all of these in the map editor's **Markers** tool ([Maps](maps)) without using the dialog.

## The checks
Press **Check map** in a map for one map's own problems (unreachable areas, overlapping objects, a broken exit). The world checks look at several maps at once:

| Check | Means |
| --- | --- |
| `broken_exit` | an exit or door leads to a map or marker that does not exist |
| `no_target_marker`, `bad_target` | it names a map but no arrival marker, or arrives at something that is not an exit, door or spawn |
| `one_way` | the other end does not lead back (warning; set one way if that is on purpose) |
| `seam_edge`, `seam_alignment` | the two ends of a road are on the wrong edges, or cover different cells |
| `seam_terrain` | the road meets water or a different ground at the join |
| `blocked_landing` | the arrival marker sits on a blocked cell, so the player would be stuck |
| `facing_blocked` | the player would arrive facing a wall |
| `bad_facing` | a facing that is not up, down, left or right |
| `orphan` | nothing leads to this map and it is not an entry map |

## In your game
Publishing always writes **`world.json`** into the pack (even with one map, and with no links). It lists every map, the entry maps, and every link that resolves. It is made from the markers every time you publish and is never edited by hand: delete an exit and publish again and its link is gone. The pack's loader reads it:

```ts
const world = loadWorld(scene, loaded);
world.exitsOf('village');              // the links that leave the village
world.resolve('village', 'east');      // { map: 'forest', marker: 'west', facing: 'right' }
```
You decide what to do with the answer: load the map, play a fade, place the player at the marker and face them as told.

## Tips
- Put the exit and its arrival at the same offset along the edge, so the road lines up between maps. The dialog does this for you.
- Put the arrival one step inside the new map, not on top of the exit, so the player does not bounce straight back.
- Give every house door a door back out.
- Decide which maps the player can start in and mark them as entry maps.
- Keep marker names short and lowercase (`west`, `cave_in`).

## With Claude
- "Join the village and the forest with a road on the east and west edges, lined up."
- "Add a door from the village to the cottage interior and a door back out, facing down on arrival."
- "Check the world and fix the problems."
- "Which exits are broken?" / "Which maps can the player not reach?"
- "Tidy the world layout."

Tools: `get_world` (maps, links, problems), `check_world`, `link_maps` (both ends, one undo step), `set_world_layout` (where the boxes sit, or `auto`), and `set_markers`/`check_map` for single maps. See the [tool reference](tool-reference).

## See also
[Maps](maps), [Exporting and publishing](export), [Working with Claude](using-claude).

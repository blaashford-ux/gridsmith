# Linking maps: the world

A game is usually many maps joined together: the end of a road leads to another map, a door leads into a house. Gridsmith stores those links on the maps themselves, and checks them. **What happens when the player uses a link** (a fade, a scroll, loading) is your game's job: Gridsmith never decides that.

> **Not available yet:** a World window that draws all maps as a graph, the tools `check_world`, `link_maps` and `get_world`, and `world.json` in the published pack are planned but are not in this version. This page covers what works today: links made with markers, and the single-map checks. When the World window arrives this page will describe it.

## How a link works today
A link is a **marker** on a map:
- An **exit** is an area (usually on the edge of the map) that takes the player to another map.
- A **door** is a point where the player goes in or out (a house door).
- The marker's properties say where it leads: `to` is the id of the other map, and `marker` is the id of the marker the player arrives at on that map. An arrival marker is usually a **spawn**, a door or an exit.

For example a road leaving the village to the east:
- On `village`: an exit marker `east` over the road at the right edge, with properties `to: forest`, `marker: west`.
- On `forest`: a marker called `west` where the player should appear, and an exit back to `village` / `east`.

Optional properties on a link marker, stored and checked but never acted on by Gridsmith:
- `oneWay: true` says the link is deliberately one-way (so a missing return exit is not a problem).
- `entry: true` marks a map as a place the player can start, so it is not reported as unreachable.
- `facing` (`up`, `down`, `left` or `right`) is the direction the player faces on arrival. It must not face a wall at the landing spot.

## Making links
- **With Claude:** "Add an exit on the east edge of the village that leads to the west edge of the forest, and the matching exit back." Claude uses `set_markers` on both maps. Remember it replaces a map's whole marker list, so Claude sends every marker of that map each time.
- Markers are shown when you walk into them in the map editor's Walk test ("Standing in exit 'east'").

## Checking links
**Check map** (the map editor button, or `check_map` through Claude) reports for each exit: a missing destination map, or a destination marker that does not exist (`broken_exit`). Fix it by correcting the names or by making the missing map or marker.

Before publishing, ask Claude to check every map and tell you which exits are broken. Keep marker ids short and lowercase (`west`, `cave_in`).

## Tips
- Put the exit and its arrival at the same offset along the edge, so the road lines up between maps.
- Put the arrival marker one step inside the new map, not on top of the exit, so the player does not bounce straight back.
- Give every house door a door back out.
- Decide which maps the player can start in (`entry: true`).

## With Claude
- "List every exit in the project and say where it leads."
- "Which exits are broken?"
- "Join the village and the forest with a road on the east and west edges, lined up."

## See also
[Maps](maps), [Exporting and publishing](export), [Working with Claude](using-claude).

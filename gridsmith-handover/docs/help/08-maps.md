# Maps

A map is a grid of terrain and tiles with objects on top and markers for the game (where the player starts, where exits are). The map editor draws the game's screen frames over the map: the game sees 480x270, and up to 640x360 on a bigger window.

## Make a map
1. You need a tileset. Ask Claude "Create a complete outdoor forest tileset", or make one yourself ([Tilesets](tilesets)).
2. New > Map. Pick the tileset and a size in tiles (30x17 is one screen).
3. Open the map and paint.

## The Map editor
- **Tilesets used by this map:** add more with **Add tileset** (a map can use several).
- **Paint terrain:** choose a terrain in **Terrain to paint with**, then drag. Edges and corners join automatically between grass, dirt, water and the rest. **Rectangle** fills a block.
- **Paint tiles:** pick a tile in the **Tile palette**, then drag to stamp it. Choose the **Tile layer**: ground (the ground itself, under everything), detail (small things on the ground: flowers, cracks, puddles) or overhead (drawn over characters: treetops, roofs, arches). **Erase tiles** clears the cells you drag over.
- **Place object:** choose an **Object to place** and click: its anchor goes at the bottom centre of the cell. Collision and depth order come with it, so a character walks behind a tree and is stopped by its trunk. **Remove object** deletes one.
- **Selected object:** click an object to see its settings. **Does it block walking?** can follow the object's own setting (trees block, flowers do not), or be set to walk-through or blocked for this one placement.
- **Show blocked cells** overlays where characters cannot walk.
- **Walk test:** a draft character you move with the arrow keys. Blocked cells and object collision stop it, and objects hide it as it walks behind them. It shows what you are standing in ("Standing in exit 'east'"). Pick **Female body** to try the other body. Use it to judge scale, collision and depth. "Walk through" turns collision off.
- **Check map:** looks for what would trip a player: areas that cannot be reached, exits that lead nowhere, overlapping objects, a blocked spawn, missing tiles. It says "No problems found" when everything can be reached and exits lead somewhere.
- **Undo** and **Redo** buttons, **Fit to window**. The mouse wheel zooms and the middle button drags the view.

## Markers
Markers carry what the game needs: **spawn** (where the player starts), **townsfolk**, **door**, **exit**, **trigger** and **encounter**. A marker is a point or an area. Exits and doors say where they lead; encounters say which battle background to use. Today markers are set through Claude (see below) and shown when you walk into them in the Walk test. How exits join maps is on the page [Linking maps: the world](world).

## Layout tips
- Give the player a readable route: a path with a branch, a clearing, a landmark. Not an even scatter.
- Dense trees at the border, thin in the middle. Keep a clear space around paths and doors.
- Do not scatter rocks and flowers on paths.
- Look at the Walk test at game size before calling a map done.

## With Claude
- "Create a 40x30 village map with a dirt road across the middle, a pond in the corner and a forest border."
- "Add a cottage near the road and put a spawn in front of it."
- "Add an exit on the east edge to the forest map."
- "Check the map and fix the problems."

Claude builds in big shapes first, previews after every batch, and checks at the end. Tools: `create_map`, `edit_tilemap` (terrain rectangles, paths and cells, painting, erasing, scatter), `place_object`, `set_markers` (replaces the whole marker list), `preview_map`, `check_map`, `generate_sample_map` (shows a set in use, including the approved reference forest scene). See the [tool reference](tool-reference).

## See also
[Tilesets](tilesets), [Linking maps: the world](world), [Battle backgrounds](backgrounds), [Exporting and publishing](export) (a map publishes as one Tiled JSON file).

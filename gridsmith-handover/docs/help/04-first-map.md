# Your first map

1. Ask Claude: "Create a complete outdoor forest tileset", or use the forest blueprint from the New menu. A tileset with grass, a path, a pond, cliffs, trees, rocks, plants and props is generated and checked.
2. New > Map, pick the tileset and a size (for example 30x17 tiles, one screen).
3. Paint terrain with the map tools. Edges between grass, dirt and water join by themselves. Place trees and rocks: their collision and depth order come with them.
4. Add markers for the player spawn and exits.
5. Press Walk test to run a character around: it stops at water, trunks and walls.
6. Publish. The map becomes one Tiled JSON file plus the tileset image; the Phaser loader (`loadMap`) builds it with collision and markers.

The screen is 480x270 and shows up to 640x360: the map editor draws both frames as overlays.

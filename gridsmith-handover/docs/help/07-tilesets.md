# Tilesets, terrains and objects

A **tileset** is everything a map is painted from: tiles, terrains that blend into each other, and objects such as trees and houses. Tile positions inside a tileset never move or get reused, so maps painted with it stay valid however much you add.

## The pieces
- **Tiles:** 16x16 pictures (variants of grass, a flower, a crack). You collect them from tile documents.
- **Terrains:** a kind of ground made from tiles (grass, dirt path, water). A terrain has a **material** (its colour family, used by map checks), a draw **priority** (higher draws over lower), and whether it is **solid** (characters cannot walk on water or walls).
- **Transition tiles:** where two terrains meet, soft edge tiles join them. You never draw along an edge: sixteen transition tiles are built for you, and edges and corners on a map join by themselves. You can instead provide your own 16-frame sheet (frame number = corner combination, frame 0 empty).
- **Objects:** pictures placed on top of the ground: trees, rocks, houses, wells. Each has a footprint, an anchor, a collision shape, a sort line (where a character passes from in front to behind) and whether it **blocks movement**.
- **Animated tiles:** water ripples and similar, with a frame time.

## The Tileset editor
Open a tileset from the browser, or make one with New > Tileset.
- **Add tiles...** copies tile documents (or tile-sized pictures) into the set. A document that is tile-sized becomes a tile; an Object-kind document becomes an object.
- Click a tile to select it. **Ctrl+click** adds to the selection, **Shift+click** selects a run.
- **Rename selected tile...** and **Remove selected tiles** (refused, with the users listed, if a terrain or map uses one).
- **Make terrain from selected tiles** turns the chosen variants of one ground into a terrain you can paint with. The first terrain in a set is the **base ground** that later terrains blend into. For later ones, blends into the one below are made automatically.
- **Make terrain from pictures...** makes the tiles and the terrain in one go, from pictures such as an animated water canvas and, if you drew one, a 16-frame edge sheet.
- **Edges...** rebuilds the automatic transition tiles, or uses a 16-frame document you drew.
- **Terrains** and **Objects** lists let you rename, delete, and set **Blocks movement** and **Casts a ground shadow** (a soft shadow under trees and rocks).
- **Add object...** uses a picture (tree, rock, house) as a placeable object. Its footprint and anchor come from the picture's size.
- In the asset browser, **Add to Tileset** puts a tile or object picture into a tileset without opening it.

## Making the art
- Draw tiles by hand in the [sprite editor](sprites) (New > Tile).
- Make them with a [recipe](recipes): "Make documents from this recipe" gives you variants.
- Convert a picture ([Converting pictures](convert)).
- Or generate a whole set in one go (below).

## Complete sets on request
A **blueprint** is a checklist that defines a complete set. Two ship with Gridsmith: `outdoor_forest` and `interior_house`. Generating one makes every tile, terrain edge, cliff, animated water and object, checks them, and is **one undo step**.

In the app you can ask for this from the New menu starting points; with Claude it is one sentence: "Create a complete outdoor forest tileset", or "Autumn, no water, add a cabin" (Claude omits the water, swaps the grass colours and adds a cabin). Claude plans first, shows what will be made and which recipes are missing, then generates.

The checks (`check_set`) look for missing items, seams when tiles repeat, edges that do not line up, off-theme colours, missing collision, repetition and weak material contrast.

## Buildings
Claude can assemble a house or shop from a kit of walls, roof, door and windows (`assemble_building`): you choose the width, number of storeys, roof (gable or flat) and where the doors and windows go. The result is one object with its footprint, collision, sort line and a door marker.

## With Claude
- "Create a complete outdoor forest tileset."
- "Add a sand terrain that blends into grass."
- "Make the oak trees fuller and add three more kinds of rock."
- "Check the tileset for problems."
- "Make a cottage, five wide, two storeys, a door in the middle."

Tools: `list_blueprints`, `get_blueprint`, `save_blueprint`, `plan_set`, `generate_set`, `job_status`, `cancel_job`, `regenerate_item`, `check_set`, `generate_sample_map`, `edit_tileset`, `define_terrain`, `build_autotile`, `create_object`, `set_footprint`, `assemble_building`, `check_tiles`, `set_slices`, `delete_asset`. See the [tool reference](tool-reference).

## See also
[Maps](maps) (where tilesets are used), [Recipes](recipes), [Exporting and publishing](export) (tilesets publish as an image plus Tiled data).

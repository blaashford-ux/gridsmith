using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Gridsmith.Mcp;

// Phase 6: sets, tilesets, maps and battle backgrounds.
public sealed partial class GridsmithTools
{
    [McpServerTool(Name = "list_blueprints", ReadOnly = true), Description("Lists blueprints: checklists that define a complete set (the shipped outdoor_forest and interior_house, plus the project's own). Example: {}")]
    public CallToolResult ListBlueprints() => Go("list_blueprints", A());

    [McpServerTool(Name = "get_blueprint", ReadOnly = true), Description("Returns a blueprint: groups of items (terrain, tile, cliff, object, animated_tile, animated_object, canopy) with sizes, variant counts, over (what a terrain draws over) and collision. Example: {\"blueprintId\":\"outdoor_forest\"}")]
    public CallToolResult GetBlueprint(string blueprintId) => Go("get_blueprint", A(("blueprintId", blueprintId)));

    [McpServerTool(Name = "save_blueprint"), Description("Saves your own blueprint (format blueprint/1) into the project. Example: {\"blueprint\":{\"format\":\"blueprint/1\",\"id\":\"cave\",\"name\":\"Cave\",\"tileSize\":16,\"groups\":[{\"id\":\"ground\",\"items\":[{\"id\":\"cave_floor\",\"kind\":\"terrain\",\"recipe\":\"mossy_stone\"}]}],\"checks\":[\"missing_items\"]}}")]
    public CallToolResult SaveBlueprint(JsonElement blueprint, bool? overwrite = null) => Go("save_blueprint", A(("blueprint", blueprint), ("overwrite", overwrite)));

    [McpServerTool(Name = "plan_set"), Description("Plans a complete set from a blueprint without making anything: lists each item, whether it already exists (skipped), which recipe covers it, and recipes that are missing. Natural requests become changes: {omitGroups, omitItems, swapMaterials: {grass: \"foliage\"}, addItems: [...]}. 'Autumn, no water, add a cabin' is omitGroups [water], swapMaterials, addItems. Example: {\"blueprintId\":\"outdoor_forest\",\"changes\":{\"omitGroups\":[\"water\"]}}")]
    public CallToolResult PlanSet(string blueprintId, string? tilesetId = null, JsonElement? changes = null) => Go("plan_set", A(("blueprintId", blueprintId), ("tilesetId", tilesetId), ("changes", changes)));

    [McpServerTool(Name = "generate_set"), Description("Makes everything in a plan: a checkpoint is taken first, then tiles, 16-tile terrain edges, cliffs, animated water and object documents are generated and written as ONE undoable step. Returns a job id; call job_status to follow it. Example: {\"planId\":\"plan1\"}")]
    public CallToolResult GenerateSet(string planId, long? seed = null, bool? allowMissing = null) => Go("generate_set", A(("planId", planId), ("seed", seed.HasValue ? (double?)seed.Value : null), ("allowMissing", allowMissing)));

    [McpServerTool(Name = "job_status", ReadOnly = true), Description("Progress of a job from generate_set. When status is done the result lists what was created, skipped and failed. Example: {\"jobId\":\"job1\"}")]
    public CallToolResult JobStatus(string jobId) => Go("job_status", A(("jobId", jobId)));

    [McpServerTool(Name = "cancel_job"), Description("Cancels a running job; nothing is written to the project. Example: {\"jobId\":\"job1\"}")]
    public CallToolResult CancelJob(string jobId) => Go("cancel_job", A(("jobId", jobId)));

    [McpServerTool(Name = "regenerate_item"), Description("Redraws one item of a set with a new seed, keeping the others and keeping its tile slots. Example: {\"blueprintId\":\"outdoor_forest\",\"itemId\":\"oak_large\",\"seed\":5}")]
    public CallToolResult RegenerateItem(string blueprintId, string itemId, long? seed = null, string? tilesetId = null) => Go("regenerate_item", A(("blueprintId", blueprintId), ("itemId", itemId), ("seed", seed.HasValue ? (double?)seed.Value : null), ("tilesetId", tilesetId)));

    [McpServerTool(Name = "check_set", ReadOnly = true), Description("Runs the blueprint's checks on the generated set: missing_items, seams, edge_continuity, off_theme_colors, missing_collision, repetition, material_contrast, profile_limits. Returns item, check and detail for each problem. Example: {\"blueprintId\":\"outdoor_forest\"}")]
    public CallToolResult CheckSet(string blueprintId, string? tilesetId = null) => Go("check_set", A(("blueprintId", blueprintId), ("tilesetId", tilesetId)));

    [McpServerTool(Name = "generate_sample_map"), Description("Builds a sample map from a set to show it in use: a wandering path, a pond, a cliff, a forest border, scattered rocks and plants kept apart by spacing rules, a spawn and an exit. features [\"reference\"] lays out the approved reference forest scene instead (path with a branch, pond with lily pads, dense tree border, rocks, bushes, log, stump, mushrooms, flowers; size is ignored, 30x17). Returns the map id and a preview. Example: {\"blueprintId\":\"outdoor_forest\",\"size\":[30,17],\"seed\":4}")]
    public CallToolResult GenerateSampleMap(string blueprintId, JsonElement? size = null, long? seed = null, JsonElement? features = null, string? tilesetId = null, string? mapId = null)
        => Go("generate_sample_map", A(("blueprintId", blueprintId), ("size", size), ("seed", seed.HasValue ? (double?)seed.Value : null), ("features", features), ("tilesetId", tilesetId), ("mapId", mapId)));

    [McpServerTool(Name = "edit_tileset"), Description("Adds hand-drawn tiles to a tileset from documents (action add, tiles [{name, documentId, frame?, frames?}]), removes tiles from its list (remove) or sets animation timing (set_props, tiles [{name, ms}]). Tile positions never move. Example: {\"tilesetId\":\"forest_ground\",\"action\":\"add\",\"tiles\":[{\"name\":\"moss_1\",\"documentId\":\"moss\"}]}")]
    public CallToolResult EditTileset(string tilesetId, [Description("add|remove|set_props")] string action, JsonElement tiles) => Go("edit_tileset", A(("tilesetId", tilesetId), ("action", action), ("tiles", tiles)));

    [McpServerTool(Name = "define_terrain"), Description("Defines or edits a terrain: its material, draw priority (higher draws over lower) and whether it blocks movement. Example: {\"tilesetId\":\"forest_ground\",\"terrain\":\"sand\",\"material\":\"dirt\",\"priority\":2,\"collision\":\"none\"}")]
    public CallToolResult DefineTerrain(string tilesetId, string terrain, string material, int? priority = null, [Description("none|full")] string? collision = null)
        => Go("define_terrain", A(("tilesetId", tilesetId), ("terrain", terrain), ("material", material), ("priority", priority), ("collision", collision)));

    [McpServerTool(Name = "build_autotile"), Description("Builds a terrain's 16 corner edge tiles (set 16) or a wall/cliff's 47 blob tiles plus faces (set 47) from a recipe (source) or the default for that terrain. Example: {\"tilesetId\":\"forest_ground\",\"terrain\":\"dirt_path\",\"set\":16}")]
    public CallToolResult BuildAutotile(string tilesetId, string terrain, int? set = null, string? source = null) => Go("build_autotile", A(("tilesetId", tilesetId), ("terrain", terrain), ("set", set), ("source", source)));

    [McpServerTool(Name = "create_object"), Description("Registers a multi-tile object (tree, rock, building) in a tileset, from an existing document (documentId) or by running a recipe. Placement data comes from the recipe or sensible defaults. Example: {\"tilesetId\":\"forest_ground\",\"id\":\"well\",\"documentId\":\"well_art\"}")]
    public CallToolResult CreateObject(string tilesetId, string id, string? documentId = null, string? recipe = null, [Description("none|base|full|custom")] string? collision = null)
        => Go("create_object", A(("tilesetId", tilesetId), ("id", id), ("documentId", documentId), ("recipe", recipe), ("collision", collision)));

    [McpServerTool(Name = "set_footprint"), Description("Sets what the game needs to place an object (blocksMovement false lets characters walk through it, e.g. flowers): footprint in tiles, anchor (bottom centre of the footprint, in art pixels), collision rectangles [x,y,w,h] in art pixels, sortY (where a character passes from in front to behind) and markers (doors, lights). Example: {\"objectId\":\"oak_large_0\",\"footprint\":[3,4],\"anchor\":[24,61],\"collision\":[[19,52,10,9]],\"sortY\":60}")]
    public CallToolResult SetFootprint(string objectId, JsonElement? footprint = null, JsonElement? anchor = null, JsonElement? collision = null, int? sortY = null, JsonElement? markers = null, bool? blocksMovement = null)
        => Go("set_footprint", A(("objectId", objectId), ("footprint", footprint), ("anchor", anchor), ("collision", collision), ("sortY", sortY), ("markers", markers), ("blocksMovement", blocksMovement)));

    [McpServerTool(Name = "assemble_building"), Description("Builds a house or shop from a kit of walls, roof, door and windows as one object with footprint, collision, sort line and a door marker. roof is gable or flat. Example: {\"tilesetId\":\"forest_ground\",\"id\":\"cottage\",\"width\":5,\"storeys\":2,\"roof\":\"gable\",\"openings\":[{\"type\":\"door\",\"x\":2},{\"type\":\"window\",\"x\":0,\"floor\":1},{\"type\":\"window\",\"x\":4,\"floor\":1}]}")]
    public CallToolResult AssembleBuilding(string tilesetId, string id, int width, int? storeys = null, string? roof = null, JsonElement? openings = null, string? kit = null, long? seed = null)
        => Go("assemble_building", A(("tilesetId", tilesetId), ("id", id), ("width", width), ("storeys", storeys), ("roof", roof), ("openings", openings), ("kit", kit), ("seed", seed.HasValue ? (double?)seed.Value : null)));

    [McpServerTool(Name = "check_tiles", ReadOnly = true), Description("Checks a tileset for seams when tiles repeat, edge tiles whose borders do not line up, duplicate tiles and off-theme colours. Example: {\"tilesetId\":\"forest_ground\"}")]
    public CallToolResult CheckTiles(string tilesetId) => Go("check_tiles", A(("tilesetId", tilesetId)));

    [McpServerTool(Name = "set_slices"), Description("Replaces a document's named slices: pivots, hitboxes, hurtboxes, nine-patch borders. slices [{name, rect:[x,y,w,h], kind, pivot?, center?}]. Example: {\"documentId\":\"panel\",\"slices\":[{\"name\":\"frame\",\"rect\":[0,0,48,32],\"kind\":\"ninepatch\",\"center\":[8,8,32,16]}]}")]
    public CallToolResult SetSlices(string documentId, JsonElement slices) => Go("set_slices", A(("documentId", documentId), ("slices", slices)));

    [McpServerTool(Name = "create_map"), Description("Creates an empty map filled with one terrain, using the given tilesets. Size is in cells. Example: {\"id\":\"village\",\"size\":[40,30],\"tilesets\":[\"forest_ground\"],\"fill\":\"grass\"}")]
    public CallToolResult CreateMap(string id, JsonElement size, JsonElement tilesets, string? fill = null, long? seed = null)
        => Go("create_map", A(("id", id), ("size", size), ("tilesets", tilesets), ("fill", fill), ("seed", seed.HasValue ? (double?)seed.Value : null)));

    [McpServerTool(Name = "edit_tilemap"), Description("Edits a map's terrain and tiles with a batch of operations (all or nothing, one undo step; edges join automatically). Ops: terrain_rect{terrain,rect:[x,y,w,h],outlineOnly?}, terrain_cells{terrain,cells},terrain_path{terrain,points,width?}, paint{layer,tile,cells}, erase{layer,cells}, scatter{terrain,density,on?,seed?}. Coordinates are cells. Example: {\"mapId\":\"village\",\"ops\":[{\"op\":\"terrain_path\",\"terrain\":\"dirt_path\",\"points\":[[0,15],[39,15]],\"width\":2}]}")]
    public CallToolResult EditTilemap(string mapId, JsonElement ops) => Go("edit_tilemap", A(("mapId", mapId), ("ops", ops)));

    [McpServerTool(Name = "place_object"), Description("Places and removes map objects. objects [{asset, at:[x,y] in pixels (the anchor), flipX?, id?}], remove [ids]. Footprint, collision and sort line come with the asset. Example: {\"mapId\":\"village\",\"objects\":[{\"asset\":\"cottage\",\"at\":[200,150]}]}")]
    public CallToolResult PlaceObject(string mapId, JsonElement? objects = null, JsonElement? remove = null) => Go("place_object", A(("mapId", mapId), ("objects", objects), ("remove", remove)));

    [McpServerTool(Name = "set_markers"), Description("Replaces a map's markers: spawn, townsfolk, door, exit, trigger, encounter, each a point (at) or an area. Exits carry properties {to, marker}; encounters {background}. Example: {\"mapId\":\"village\",\"markers\":[{\"id\":\"start\",\"type\":\"spawn\",\"at\":[160,120]},{\"id\":\"east\",\"type\":\"exit\",\"area\":[624,120,16,16],\"properties\":{\"to\":\"forest\",\"marker\":\"west\"}}]}")]
    public CallToolResult SetMarkers(string mapId, JsonElement markers) => Go("set_markers", A(("mapId", mapId), ("markers", markers)));

    [McpServerTool(Name = "preview_map", ReadOnly = true), Description("Renders a map: all of it or a cell rect, chosen layers, with the game view (480x270) or widest view (640x360) outlined. Look at it after every edit. Example: {\"mapId\":\"village\",\"rect\":[0,0,20,12],\"frames\":\"game\"}")]
    public CallToolResult PreviewMap(string mapId, JsonElement? rect = null, JsonElement? layers = null, [Description("game|max")] string? frames = null, int? scale = null)
        => Go("preview_map", A(("mapId", mapId), ("rect", rect), ("layers", layers), ("frames", frames), ("scale", scale)));

    [McpServerTool(Name = "check_map", ReadOnly = true), Description("Finds what would trip a player: unreachable areas, broken exits, overlapping objects, blocked spawns, missing tiles. Example: {\"mapId\":\"village\"}")]
    public CallToolResult CheckMap(string mapId) => Go("check_map", A(("mapId", mapId)));

    [McpServerTool(Name = "create_background"), Description("Makes a 640x360 battle background in layers (sky, distance, middle, ground, foreground) from a scene (forest_day, forest_dusk, cave, village) or from your own layers [{id, recipe|documentId|image, scroll:[x,y]}]. The bottom-centre 480x270 is the safe area. Example: {\"id\":\"forest_day\",\"scene\":\"forest_day\"}")]
    public CallToolResult CreateBackground(string id, string? scene = null, JsonElement? layers = null, long? seed = null, JsonElement? size = null, bool? overwrite = null)
        => Go("create_background", A(("id", id), ("scene", scene), ("layers", layers), ("seed", seed.HasValue ? (double?)seed.Value : null), ("size", size), ("overwrite", overwrite)));

    [McpServerTool(Name = "set_battle_positions"), Description("Sets the ground line and where the party and enemies stand; the preview shows them with the safe frame. Example: {\"backgroundId\":\"forest_day\",\"groundY\":300,\"party\":[[200,300],[160,312]],\"enemies\":[[460,300],[510,318]]}")]
    public CallToolResult SetBattlePositions(string backgroundId, int groundY, JsonElement party, JsonElement enemies) => Go("set_battle_positions", A(("backgroundId", backgroundId), ("groundY", groundY), ("party", party), ("enemies", enemies)));

    [McpServerTool(Name = "delete_asset", Destructive = true), Description("Deletes one asset: a document, map, tileset, recipe, background or terrain (give tilesetId for a terrain). Refused while something still uses it (a map using a tileset, a tileset object using a document), and the message says what. One undo step, so `undo` brings it back. Example: {\"kind\":\"document\",\"id\":\"old_draft\"}")]
    public CallToolResult DeleteAsset([Description("document|map|tileset|recipe|background|terrain")] string kind, string id, [Description("Only for kind terrain: the tileset it belongs to")] string? tilesetId = null)
        => Go("delete_asset", A(("kind", kind), ("id", id), ("tilesetId", tilesetId)));

    [McpServerTool(Name = "get_world", ReadOnly = true), Description("Shows the network of maps: each map (size, whether the player can start there, how many problems it has, where it sits in the World window) and every exit and door link between them. Call it before wiring maps together. Example: {}")]
    public CallToolResult GetWorld() => Go("get_world", A());

    [McpServerTool(Name = "check_world", ReadOnly = true), Description("Checks the links between maps, which check_map cannot see: broken exits, a missing way back (one_way), exits on map edges that do not meet (seam_edge, seam_alignment, seam_terrain), landing cells that are blocked, doors facing a wall, and maps nothing leads to (orphan). Fix each, or mark a link oneWay or a map entry on purpose. Example: {}")]
    public CallToolResult CheckWorld() => Go("check_world", A());

    [McpServerTool(Name = "link_maps"), Description("Joins two maps with an exit or door at each end, as one undo step. Give a position for at least one end (fromAt or fromArea in pixels, or fromEdge n|s|e|w with fromOffset and fromLength in cells); the other end is put on the opposite edge in line with it. twoWay (default true) makes both ends lead to each other; false makes the second a spawn to arrive at. fromFacing and toFacing say which way the player faces on arrival (up, down, left, right). Existing markers keep their other properties. Example: {\"fromMap\":\"village\",\"fromMarker\":\"east\",\"fromEdge\":\"e\",\"fromOffset\":14,\"fromLength\":2,\"toMap\":\"forest\",\"toMarker\":\"west\"}")]
    public CallToolResult LinkMaps(string fromMap, string fromMarker, string toMap, string toMarker, bool? twoWay = null, string? fromType = null, JsonElement? fromAt = null, JsonElement? fromArea = null, [Description("n|s|e|w")] string? fromEdge = null, int? fromOffset = null, int? fromLength = null, string? fromFacing = null,
        string? toType = null, JsonElement? toAt = null, JsonElement? toArea = null, [Description("n|s|e|w")] string? toEdge = null, int? toOffset = null, int? toLength = null, string? toFacing = null)
        => Go("link_maps", A(("fromMap", fromMap), ("fromMarker", fromMarker), ("toMap", toMap), ("toMarker", toMarker), ("twoWay", twoWay), ("fromType", fromType), ("fromAt", fromAt), ("fromArea", fromArea), ("fromEdge", fromEdge), ("fromOffset", fromOffset), ("fromLength", fromLength), ("fromFacing", fromFacing),
            ("toType", toType), ("toAt", toAt), ("toArea", toArea), ("toEdge", toEdge), ("toOffset", toOffset), ("toLength", toLength), ("toFacing", toFacing)));

    [McpServerTool(Name = "set_world_layout"), Description("Sets where maps sit in the World window: positions {mapId: [x, y]}, or auto true for a tidy layout (maps sit where their exits point). Only for the picture people look at; it never reaches the game. Example: {\"auto\":true}")]
    public CallToolResult SetWorldLayout(JsonElement? positions = null, bool? auto = null) => Go("set_world_layout", A(("positions", positions), ("auto", auto)));

    [McpServerTool(Name = "edit_background"), Description("Changes the layers of a battle background without remaking it. action add_layer (layer id plus one of recipe, documentId or image, optional scroll [x,y], index, frames, ms, seed), remove_layer, move_layer (index, 0 is the farthest layer), set_layer (scroll, frames, ms). Example: {\"backgroundId\":\"forest_day\",\"action\":\"add_layer\",\"layer\":\"mist\",\"recipe\":\"bg_sky_dusk\",\"scroll\":[0.3,0],\"index\":2}")]
    public CallToolResult EditBackground(string backgroundId, [Description("add_layer|remove_layer|move_layer|set_layer")] string action, string layer, string? recipe = null, string? documentId = null, string? image = null, JsonElement? scroll = null, int? index = null, int? frames = null, int? ms = null, long? seed = null)
        => Go("edit_background", A(("backgroundId", backgroundId), ("action", action), ("layer", layer), ("recipe", recipe), ("documentId", documentId), ("image", image), ("scroll", scroll), ("index", index), ("frames", frames), ("ms", ms), ("seed", seed.HasValue ? (double?)seed.Value : null)));
}

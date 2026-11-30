using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Gridsmith.Mcp;

// Phase 7: rig, directions, bodies, pieces and characters.
public sealed partial class GridsmithTools
{
    [McpServerTool(Name = "suggest_rig"), Description("Gives a sprite a rig: divides it into movable parts (head, torso, arms, legs...) by body-type proportions and colour regions, saves the rig, and returns a colour-coded part map. Look at it, then correct with set_parts. bodyType humanoid (default), quadruped, bird, blob or object. Example: {\"documentId\":\"villager\",\"bodyType\":\"humanoid\"}")]
    public CallToolResult SuggestRig(string documentId, [Description("humanoid|quadruped|bird|blob|object")] string? bodyType = null) => Go("suggest_rig", A(("documentId", documentId), ("bodyType", bodyType)));

    [McpServerTool(Name = "set_parts"), Description("Corrects a rig's part map: parts [{name, pixels [[x,y]...] or rect [x,y,w,h], pivot [x,y]?, order?}] for a facing (default s). Only drawn pixels change. Example: {\"documentId\":\"villager\",\"parts\":[{\"name\":\"head\",\"rect\":[3,2,10,11],\"pivot\":[8,12]}]}")]
    public CallToolResult SetParts(string documentId, JsonElement parts, string? facing = null) => Go("set_parts", A(("documentId", documentId), ("parts", parts), ("facing", facing)));

    [McpServerTool(Name = "set_surface_rules"), Description("Says how each colour region behaves when the sprite is turned: wrap (skin, close-fitting cloth), front_only (face, buckle) or back_detail (emblem, strap). Example: {\"documentId\":\"villager\",\"regions\":[{\"color\":\"metal.3\",\"rule\":\"front_only\"}]}")]
    public CallToolResult SetSurfaceRules(string documentId, JsonElement regions) => Go("set_surface_rules", A(("documentId", documentId), ("regions", regions)));

    [McpServerTool(Name = "set_has_weapon"), Description("Turns Has weapon on or off for a character or sprite. Off: SW, W and NW are the mirrored, re-shaded SE, E and NE. On: all eight facings are built and a held item is placed from its own anchors. Example: {\"documentId\":\"hero\",\"value\":true}")]
    public CallToolResult SetHasWeapon(string documentId, bool value) => Go("set_has_weapon", A(("documentId", documentId), ("value", value)));

    [McpServerTool(Name = "build_directions"), Description("Builds the eight facings. For a character id: draws it in every facing (body + pieces + swatches) into the sprite <id>_facings, one frame and one tag (facing_s ...) each. For a sprite document with a rig: first transfers its colours onto a base body (bodyId, default male) to make <id>_body and a character, then builds. Hand edits on the 'overrides' layer survive a rebuild. Returns a sheet of all facings to review. Example: {\"documentId\":\"hero\"}")]
    public CallToolResult BuildDirections(string documentId, JsonElement? facings = null, string? bodyId = null, string? into = null) => Go("build_directions", A(("documentId", documentId), ("facings", facings), ("bodyId", bodyId), ("into", into)));

    [McpServerTool(Name = "spin_sprite"), Description("Rotates a sprite in the picture plane at 8, 16 or 32 angles with a RotSprite-style method (no blur, no new colours) into a new sprite with a frame per angle. For arrows, projectiles, top-down ships. Example: {\"documentId\":\"arrow\",\"angles\":16}")]
    public CallToolResult SpinSprite(string documentId, int angles, string? id = null) => Go("spin_sprite", A(("documentId", documentId), ("angles", angles), ("id", id)));

    [McpServerTool(Name = "list_bodies", ReadOnly = true), Description("Lists base bodies (built-in male and female, read-only, plus the project's own) with their facings, problems and what uses them, and shows them. Example: {}")]
    public CallToolResult ListBodies() => Go("list_bodies", A());

    [McpServerTool(Name = "create_body"), Description("Makes an editable copy of a body (built-in bodies are read-only). Example: {\"id\":\"guard\",\"from\":\"male\"}")]
    public CallToolResult CreateBody(string id, string? from = null) => Go("create_body", A(("id", id), ("from", from)));

    [McpServerTool(Name = "import_body"), Description("Imports a body from an 80x32 art PNG plus a part-map PNG (five 16x32 cells: S SE E NE N; part colours head #ff0000, torso #00ff00, hips #0000ff, arm_near_left #ffff00, arm_right #ff00ff, leg_left #00ffff, leg_right #ff8000), or from a body JSON (jsonPath). A new id adds a body. An existing id needs replace:true and then rebuilds every character on it; the reply shows before and after. Example: {\"id\":\"guard\",\"artPath\":\"C:/art/guard_art.png\",\"partsPath\":\"C:/art/guard_parts.png\"}")]
    public CallToolResult ImportBody(string id, string? artPath = null, string? partsPath = null, string? jsonPath = null, bool? replace = null) => Go("import_body", A(("id", id), ("artPath", artPath), ("partsPath", partsPath), ("jsonPath", jsonPath), ("replace", replace)));

    [McpServerTool(Name = "list_pieces", ReadOnly = true), Description("Lists attachment pieces in the project (hair, tunic, tools...) and the starter pieces you can add: short_hair, sword, axe, pickaxe, watering_can, tunic, trousers. Example: {\"slot\":\"hair\"}")]
    public CallToolResult ListPieces(string? slot = null) => Go("list_pieces", A(("slot", slot)));

    [McpServerTool(Name = "create_piece"), Description("Makes an attachment piece: either a starter (from \"starter:short_hair\") or a blank one (slot hair|head|face|torso|legs|feet|back|hand_near|hand_far; kind fitted for clothing, rigid for hair, hats and held items; facings [\"s\",\"se\"...] or [\"all\"]). Paint its art with draw using documentId \"piece:<id>:<facing>\", layer \"art\", frame 0. Rigid art is placed by an anchor point; a held item drawn once is turned to each facing by grip angles. portrait:true also makes the 96x96 portrait art (piece:<id>:portrait, and :portrait.back behind the shoulders for hair), so the item shows in portraits too. Example: {\"id\":\"cap\",\"slot\":\"head\",\"kind\":\"rigid\",\"facings\":[\"s\",\"e\",\"n\"],\"portrait\":true}")]
    public CallToolResult CreatePiece(string id, string? from = null, string? slot = null, string? kind = null, JsonElement? facings = null, JsonElement? size = null, JsonElement? bodies = null, bool? oneSided = null, string? name = null, bool? portrait = null)
        => Go("create_piece", A(("id", id), ("from", from), ("slot", slot), ("kind", kind), ("facings", facings), ("size", size), ("bodies", bodies), ("oneSided", oneSided), ("name", name), ("portrait", portrait)));

    [McpServerTool(Name = "set_piece_anchor"), Description("Sets where a piece's art hangs on the body for one facing: point [x,y] in the art, optional draw order (below 0 is behind the body). A facing that does not exist yet is added, optionally as a copy of another (copyFrom). Example: {\"pieceId\":\"cap\",\"facing\":\"e\",\"point\":[8,2],\"copyFrom\":\"s\"}")]
    public CallToolResult SetPieceAnchor(string pieceId, string facing, JsonElement? point = null, int? order = null, string? copyFrom = null) => Go("set_piece_anchor", A(("pieceId", pieceId), ("facing", facing), ("point", point), ("order", order), ("copyFrom", copyFrom)));

    [McpServerTool(Name = "fit_piece"), Description("Refits a fitted piece (tunic, trousers, boots) to another body, row by row, so it follows that body's outline. Rigid pieces hang from anchors and need no fitting. Example: {\"pieceId\":\"tunic\",\"bodyId\":\"female\"}")]
    public CallToolResult FitPiece(string pieceId, string bodyId) => Go("fit_piece", A(("pieceId", pieceId), ("bodyId", bodyId)));

    [McpServerTool(Name = "set_piece"), Description("Changes a piece's settings: name, the bodies it is made for, oneSided, the grip of a held item (gripPoint [x,y] and gripAngles per facing in degrees), the slots it hides (hides), and colour roles ({main:{swatch,levels,colors}}). The art is painted with draw on \"piece:<id>:<facing>\". Example: {\"pieceId\":\"sword\",\"gripPoint\":[3,10],\"gripAngles\":{\"e\":-40},\"hides\":[\"hair\"]}")]
    public CallToolResult SetPiece(string pieceId, string? name = null, JsonElement? bodies = null, bool? oneSided = null, JsonElement? gripPoint = null, JsonElement? gripAngles = null, JsonElement? hides = null, JsonElement? roles = null)
        => Go("set_piece", A(("pieceId", pieceId), ("name", name), ("bodies", bodies), ("oneSided", oneSided), ("gripPoint", gripPoint), ("gripAngles", gripAngles), ("hides", hides), ("roles", roles)));

    [McpServerTool(Name = "edit_body"), Description("Paints one of your own bodies (copy a built-in one first with create_body). One drawn facing at a time (s, se, e, ne, n; the other three are mirrors). pixels: [[x,y,char]] with a palette character or '.' to erase, optionally a fourth part character; parts: [[x,y,partChar]]; anchors: {head:[x,y], hand_near:[x,y], back:[x,y]}. Example: {\"bodyId\":\"guard\",\"facing\":\"s\",\"pixels\":[[7,3,\"a\"]],\"anchors\":{\"head\":[8,6]}}")]
    public CallToolResult EditBody(string bodyId, string facing, JsonElement? pixels = null, JsonElement? parts = null, JsonElement? anchors = null)
        => Go("edit_body", A(("bodyId", bodyId), ("facing", facing), ("pixels", pixels), ("parts", parts), ("anchors", anchors)));

    [McpServerTool(Name = "delete_character_asset"), Description("Deletes a body, piece, character, rig or adjusted motion (undoable). Refused while something still uses it, and the reply says what. Example: {\"kind\":\"piece\",\"id\":\"old_hat\"}")]
    public CallToolResult DeleteCharacterAsset(string kind, string id) => Go("delete_character_asset", A(("kind", kind), ("id", id)));

    [McpServerTool(Name = "add_piece_portrait"), Description("Gives an existing piece portrait art: a blank 96x96 picture to paint over the bust (draw documentId \"piece:<id>:portrait\"), or with back=true a second layer behind the shoulders (long hair). Example: {\"pieceId\":\"short_hair\"}")]
    public CallToolResult AddPiecePortrait(string pieceId, bool? back = null) => Go("add_piece_portrait", A(("pieceId", pieceId), ("back", back)));

    [McpServerTool(Name = "set_piece_layer"), Description("Adds (or with remove=true deletes) a second drawing on one facing of a piece: layer \"back\" is drawn behind the body (hair behind the shoulders), layer \"hide\" is a mask whose painted pixels are cut out of the slots the piece hides. The new drawing is blank; paint it with draw documentId \"piece:<id>:<facing>.back\" or \".hide\". A mirrored facing uses the layers of the facing it mirrors. Example: {\"pieceId\":\"short_hair\",\"facing\":\"s\",\"layer\":\"back\"}")]
    public CallToolResult SetPieceLayer(string pieceId, string facing, string layer, bool? remove = null) => Go("set_piece_layer", A(("pieceId", pieceId), ("facing", facing), ("layer", layer), ("remove", remove)));

    [McpServerTool(Name = "rename_character_asset"), Description("Renames a body of the project, a piece or a character, and everything that refers to it (characters that use the body or wear the piece, the piece's art documents, the character's built animations). Built-in bodies cannot be renamed. kind is body, piece or character. Example: {\"kind\":\"piece\",\"id\":\"short_hair\",\"newId\":\"crop\"}")]
    public CallToolResult RenameCharacterAsset(string kind, string id, string newId) => Go("rename_character_asset", A(("kind", kind), ("id", id), ("newId", newId)));

    [McpServerTool(Name = "preview_piece", ReadOnly = true), Description("Shows a piece worn on a body in the chosen facings (default all eight). Example: {\"pieceId\":\"sword\",\"bodyId\":\"female\",\"facings\":[\"s\",\"e\",\"w\"]}")]
    public CallToolResult PreviewPiece(string pieceId, string bodyId, JsonElement? facings = null, string? animation = null) => Go("preview_piece", A(("pieceId", pieceId), ("bodyId", bodyId), ("facings", facings), ("animation", animation)));

    [McpServerTool(Name = "create_character"), Description("Assembles a character: a body, pieces worn, Has weapon, and swatches that swap a material to another ramp (hair: bark). kind player|woman|townsfolk|mob. Shows all eight facings. Example: {\"id\":\"hero\",\"body\":\"male\",\"pieces\":[\"short_hair\",\"tunic\",\"sword\"],\"hasWeapon\":true,\"swatches\":{\"hair\":\"bark\"}}")]
    public CallToolResult CreateCharacter(string id, string? body = null, string? kind = null, bool? hasWeapon = null, JsonElement? pieces = null, JsonElement? swatches = null, bool? replace = null)
        => Go("create_character", A(("id", id), ("body", body), ("kind", kind), ("hasWeapon", hasWeapon), ("pieces", pieces), ("swatches", swatches), ("replace", replace)));

    [McpServerTool(Name = "check_character", ReadOnly = true), Description("Checks a character in every facing: missing facings, skin showing through clothing, stray pixels, pieces leaving the frame. Example: {\"characterId\":\"hero\"}")]
    public CallToolResult CheckCharacter(string characterId) => Go("check_character", A(("characterId", characterId)));
}

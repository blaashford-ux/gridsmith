using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Gridsmith.Mcp;

/// <summary>
/// The tool surface Claude sees. Each method only shapes arguments and forwards to the shared engine (ToolHost),
/// so the same call behaves identically with the app open or closed.
/// </summary>
[McpServerToolType]
public sealed partial class GridsmithTools(Backend backend)
{
    private static JsonObject A(params (string Key, object? Value)[] kv)
    {
        var o = new JsonObject();
        foreach (var (k, v) in kv)
        {
            if (v == null) continue;
            o[k] = v switch
            {
                JsonElement e => e.ValueKind == JsonValueKind.Undefined ? null : JsonNode.Parse(e.GetRawText()),
                string[] sa => new JsonArray(sa.Select(s => (JsonNode?)s).ToArray()),
                int[] ia => new JsonArray(ia.Select(i => (JsonNode?)i).ToArray()),
                string s => s, int i => i, double d => d, bool b => b,
                _ => throw new ArgumentException("unsupported argument type for " + k),
            };
        }
        return o;
    }
    private CallToolResult Go(string tool, JsonObject args) => backend.Run(tool, args);

    // ---------- project ----------

    [McpServerTool(Name = "get_state", ReadOnly = true), Description("Shows what is open: the project, its documents (size, frames, layers, palette), the colour theme and whether the user has paused Claude. Call this first. Example: {}")]
    public CallToolResult GetState() => Go("get_state", A());

    [McpServerTool(Name = "list_themes", ReadOnly = true), Description("Lists the built-in colour themes (SNES, Mega Drive, Game Boy, NES, PICO-8, DawnBringer 32, Endesga 32, Resurrect 64, a custom starter) with their material ramps, dark to light. Example: {}")]
    public CallToolResult ListThemes() => Go("list_themes", A());

    [McpServerTool(Name = "create_project"), Description("Creates a new project folder with a colour theme and opens it. The folder must be new or empty and inside a folder the user approved. Example: {\"name\":\"Forest Game\",\"path\":\"C:/games/forest/art\",\"themeId\":\"megadrive\",\"profile\":{\"id\":\"free\"}}")]
    public CallToolResult CreateProject(
        [Description("Display name")] string name,
        [Description("Project folder path")] string path,
        [Description("Built-in theme id from list_themes, e.g. megadrive")] string themeId,
        [Description("Optional {id: free|snes|megadrive|custom, enforce: warn|block}")] JsonElement? profile = null,
        [Description("Optional sizes: {tile:16, character:[16,32], frame:[48,48], portrait:[96,96]}")] JsonElement? sizes = null,
        [Description("Optional game folder to publish to later")] string? gameFolder = null)
        => Go("create_project", A(("name", name), ("path", path), ("themeId", themeId), ("profile", profile), ("sizes", sizes), ("gameFolder", gameFolder)));

    [McpServerTool(Name = "open_project"), Description("Opens an existing project folder (must contain project.json and be inside an approved folder). Example: {\"path\":\"C:/games/forest/art\"}")]
    public CallToolResult OpenProject([Description("Project folder")] string path) => Go("open_project", A(("path", path)));

    [McpServerTool(Name = "set_theme"), Description("Moves the project to another colour theme. Colours map by material and ramp level. With preview true nothing changes and you get a before/after image; without it a checkpoint is made first, then the change is applied. Example: {\"themeId\":\"endesga32\",\"preview\":true}")]
    public CallToolResult SetTheme([Description("Built-in theme id")] string themeId, [Description("Only show what would change")] bool? preview = null)
        => Go("set_theme", A(("themeId", themeId), ("preview", preview)));

    [McpServerTool(Name = "create_document"), Description("Adds an empty document. kind is sprite, portrait, tileset, map_object, background or canvas. Size defaults to the project's size for that kind. Example: {\"kind\":\"sprite\",\"id\":\"hero\",\"size\":[16,32]}")]
    public CallToolResult CreateDocument([Description("sprite|portrait|tileset|map_object|background|canvas")] string kind, [Description("lower_snake_case id")] string id, [Description("[width, height]")] int[]? size = null)
        => Go("create_document", A(("kind", kind), ("id", id), ("size", size)));

    [McpServerTool(Name = "save"), Description("Writes the project to disk. Example: {}")]
    public CallToolResult Save() => Go("save", A());

    [McpServerTool(Name = "list_assets", ReadOnly = true), Description("Lists documents and imported source images, optionally filtered by kind or a name fragment. Example: {\"kind\":\"sprite\",\"query\":\"vill\"}")]
    public CallToolResult ListAssets([Description("sprite, portrait, tileset, background, canvas, map_object or source")] string? kind = null, [Description("Name fragment")] string? query = null)
        => Go("list_assets", A(("kind", kind), ("query", query)));

    // ---------- seeing ----------

    [McpServerTool(Name = "render_preview", ReadOnly = true), Description("Returns an upscaled PNG of a document frame (nearest-neighbour, longest side at most 1024 px) and, for small areas, the 1x image. labels true adds coordinate labels so you can place pixels exactly. Example: {\"documentId\":\"hero\",\"frame\":0,\"scale\":12,\"labels\":true}")]
    public CallToolResult RenderPreview([Description("Document id")] string documentId, int? frame = null, [Description("Layer ids to show; default all visible")] string[]? layers = null, int? scale = null, bool? labels = null, [Description("[x,y,w,h] area")] int[]? rect = null, [Description("CRT look: scanlines, phosphor mask, bloom (for looking only)")] bool? crt = null)
        => Go("render_preview", A(("documentId", documentId), ("frame", frame), ("layers", layers), ("scale", scale), ("labels", labels), ("rect", rect), ("crt", crt)));

    [McpServerTool(Name = "preview_contact_sheet", ReadOnly = true), Description("Several documents on one captioned sheet, to compare variants. Example: {\"ids\":[\"hero\",\"villager\"],\"columns\":2}")]
    public CallToolResult PreviewContactSheet([Description("Document ids")] string[] ids, int? columns = null)
        => Go("preview_contact_sheet", A(("ids", ids), ("columns", columns)));

    [McpServerTool(Name = "read_pixels", ReadOnly = true), Description("Reads exact pixels as rows of characters with a legend mapping each character to a theme colour id ('.' is transparent). At most 64x64 per call. Use it to find positions before draw. Example: {\"documentId\":\"hero\",\"layer\":\"photo\",\"rect\":[0,0,16,32]}")]
    public CallToolResult ReadPixels([Description("Document id")] string documentId, [Description("One layer; default is the flattened result")] string? layer = null, int? frame = null, [Description("[x,y,w,h]")] int[]? rect = null)
        => Go("read_pixels", A(("documentId", documentId), ("layer", layer), ("frame", frame), ("rect", rect)));

    [McpServerTool(Name = "compare", ReadOnly = true), Description("Side-by-side of two documents or frames with a difference image and the number of changed pixels. Example: {\"a\":{\"documentId\":\"hero\",\"frame\":0},\"b\":{\"documentId\":\"hero\",\"frame\":1}}")]
    public CallToolResult Compare([Description("{documentId, frame?}")] JsonElement a, [Description("{documentId, frame?}")] JsonElement b)
        => Go("compare", A(("a", a), ("b", b)));

    // ---------- conversion ----------

    [McpServerTool(Name = "import_image"), Description("Imports a photo or drawing (PNG, JPEG, WebP, BMP, GIF) as a live grid conversion: each grid square's average colour becomes one pixel in the theme's colours. The original is never changed. Creates a document unless documentId is given. Example: {\"path\":\"C:/art/villager.jpg\",\"outputSize\":[16,32]}")]
    public CallToolResult ImportImage([Description("Image file inside an approved folder")] string path, [Description("Existing document to add a conversion layer to")] string? documentId = null, [Description("[cols, rows] of output pixels")] int[]? outputSize = null)
        => Go("import_image", A(("path", path), ("documentId", documentId), ("outputSize", outputSize)));

    [McpServerTool(Name = "set_grid"), Description("Moves, scales or resizes the conversion grid over the source image. originX/originY/cellW/cellH are in source pixels and may be fractional. keepOverrides (position, rescale or discard) says what to do with hand fixes if cols/rows change. Example: {\"documentId\":\"villager\",\"layerId\":\"photo\",\"originX\":12,\"cellW\":18.5,\"cellH\":18.5}")]
    public CallToolResult SetGrid(string documentId, string layerId, double? originX = null, double? originY = null, double? cellW = null, double? cellH = null, int? cols = null, int? rows = null, [Description("position|rescale|discard")] string? keepOverrides = null, [Description("Place the grid over any part of the image whatever its aspect ratio: {rect:[x,y,w,h] in source pixels (default whole image) or keptArea:true to fit the part left after background removal, mode: fit|fill|stretch}")] JsonElement? fit = null)
        => Go("set_grid", A(("fit", fit), ("documentId", documentId), ("layerId", layerId), ("originX", originX), ("originY", originY), ("cellW", cellW), ("cellH", cellH), ("cols", cols), ("rows", rows), ("keepOverrides", keepOverrides)));

    [McpServerTool(Name = "set_sampling"), Description("Chooses how each grid square becomes a colour: average (default), median, dominant, center_weighted, darkest_feature or lightest_feature (keeps thin lines or glints). With cells it applies only to those squares. Example: {\"documentId\":\"villager\",\"layerId\":\"photo\",\"method\":\"darkest_feature\",\"cells\":[{\"x\":6,\"y\":7},{\"x\":9,\"y\":7}]}")]
    public CallToolResult SetSampling(string documentId, string layerId, string? method = null, [Description("[{x,y}] squares; omit for the whole grid")] JsonElement? cells = null, bool? linearLight = null, double? alphaThreshold = null)
        => Go("set_sampling", A(("documentId", documentId), ("layerId", layerId), ("method", method), ("cells", cells), ("linearLight", linearLight), ("alphaThreshold", alphaThreshold)));

    [McpServerTool(Name = "set_adjustments"), Description("Prepares the source before sampling and sets colour reduction. adjust: {crop:[x,y,w,h], rotate, flipX, flipY, brightness, contrast, saturation, sharpen}. remove: {method: color_key|flood|lasso|grow|shrink|clear, amount for grow/shrink, seeds:[[x,y] or \"#rrggbb\"], tolerance 0-1, points for lasso} removes a background without touching the original. quantize: {mode: theme|profile_space|generate, count?, dither: none|bayer2|bayer4|bayer8|floyd_steinberg|atkinson, strength 0-1}. Example: {\"documentId\":\"villager\",\"layerId\":\"photo\",\"remove\":{\"method\":\"flood\",\"seeds\":[[2,2]],\"tolerance\":0.1}}")]
    public CallToolResult SetAdjustments(string documentId, string layerId, JsonElement? adjust = null, JsonElement? remove = null, JsonElement? quantize = null, [Description("{strayPixels, smooth, outline: outer|inner, outlineColor}: tidy the result after colour reduction")] JsonElement? cleanup = null)
        => Go("set_adjustments", A(("documentId", documentId), ("layerId", layerId), ("adjust", adjust), ("remove", remove), ("quantize", quantize), ("cleanup", cleanup)));

    [McpServerTool(Name = "override_cells"), Description("Hand-fixes individual output pixels of a conversion. They survive grid and sampling changes. color is a theme colour id, or null for transparent. Example: {\"documentId\":\"villager\",\"layerId\":\"photo\",\"cells\":[{\"x\":6,\"y\":7,\"color\":\"outline.0\"},{\"x\":0,\"y\":0,\"color\":null}]}")]
    public CallToolResult OverrideCells(string documentId, string layerId, [Description("[{x,y,color}]")] JsonElement cells)
        => Go("override_cells", A(("documentId", documentId), ("layerId", layerId), ("cells", cells)));

    [McpServerTool(Name = "convert_batch"), Description("Converts several images with one preset so a set matches. preset: {outputSize:[16,32], kind, cellScale, offsetXCells, offsetYCells, sampling, linearLight, alphaThreshold, quantize:{...}, adjust:{...}}. Returns the new document ids and a contact sheet. Example: {\"paths\":[\"C:/art/a.png\",\"C:/art/b.png\"],\"preset\":{\"outputSize\":[16,32],\"sampling\":\"dominant\"}}")]
    public CallToolResult ConvertBatch(string[] paths, [Description("Preset object")] JsonElement preset)
        => Go("convert_batch", A(("paths", paths), ("preset", preset)));

    // ---------- editing ----------

    [McpServerTool(Name = "draw"), Description("Draws on a pixel layer with a batch of operations (1 to 500). All succeed or none do, and the whole call is one undo step. Operations: pixels{points,color}, rows{at,legend,rows} (text art with a character-to-colour legend), line{from,to,color,width?,pixelPerfect?}, rect{rect,color,fill?}, ellipse{rect,color,fill?}, polygon{points,color,fill?}, fill{at,color,contiguous?}, replace{from,to,rect?}, shade{points,steps}, outline{color,inner?}. Colours are theme colour ids such as grass.2, or null to erase. Example: {\"documentId\":\"villager\",\"layer\":\"touchup\",\"frame\":0,\"ops\":[{\"op\":\"rows\",\"at\":[5,7],\"legend\":{\"o\":\"outline.0\",\".\":null},\"rows\":[\"o..o\",\"o..o\"]}]}")]
    public CallToolResult Draw(string documentId, [Description("Pixel layer id")] string layer, int frame, [Description("Array of operations")] JsonElement ops)
        => Go("draw", A(("documentId", documentId), ("layer", layer), ("frame", frame), ("ops", ops)));

    [McpServerTool(Name = "select_and_transform"), Description("Selects pixels by rect or by colour and moves, copies, flips, rotates, scales or deletes them. amount: [dx,dy] for move/copy, [90|180|270] for rotate, [factor] for scale. Example: {\"documentId\":\"hero\",\"layer\":\"layer_1\",\"frame\":0,\"rect\":[0,0,8,8],\"action\":\"flip_h\"}")]
    public CallToolResult SelectAndTransform(string documentId, string layer, int frame, [Description("move|copy|flip_h|flip_v|rotate|scale|delete")] string action, int[]? rect = null, [Description("Theme colour id to select by")] string? color = null, JsonElement? amount = null)
        => Go("select_and_transform", A(("documentId", documentId), ("layer", layer), ("frame", frame), ("action", action), ("rect", rect), ("color", color), ("amount", amount)));

    [McpServerTool(Name = "manage_layers"), Description("Layer actions: add, delete, rename, reorder, merge (down), set. props for add: {name,type,index,parent}; rename: {name}; reorder: {index} (0 is the bottom); set: {name,visible,locked,opacity}. Example: {\"documentId\":\"hero\",\"action\":\"add\",\"layer\":\"touchup\",\"props\":{\"name\":\"Touch-up\"}}")]
    public CallToolResult ManageLayers(string documentId, [Description("add|delete|rename|reorder|merge|set")] string action, string layer, JsonElement? props = null)
        => Go("manage_layers", A(("documentId", documentId), ("action", action), ("layer", layer), ("props", props)));

    [McpServerTool(Name = "manage_frames"), Description("Frame actions: add, delete, duplicate, reorder, set_ms, tag, untag. props: add {index,ms,copyPrevious}; reorder {to}; set_ms {ms}; tag {name,from,to,direction}; untag {name}. Example: {\"documentId\":\"hero\",\"action\":\"tag\",\"props\":{\"name\":\"field_idle_s\",\"from\":0,\"to\":3}}")]
    public CallToolResult ManageFrames(string documentId, [Description("add|delete|duplicate|reorder|set_ms|tag|untag")] string action, int? frame = null, JsonElement? props = null)
        => Go("manage_frames", A(("documentId", documentId), ("action", action), ("frame", frame), ("props", props)));

    // ---------- palette (phase 4) ----------

    [McpServerTool(Name = "get_palette", ReadOnly = true), Description("Shows a document's palette with pixel counts, or the project theme's colours and material ramps. export writes a GPL, PAL, HEX or PNG-strip file. Example: {\"documentId\":\"hero\"}")]
    public CallToolResult GetPalette(string? documentId = null, [Description("{format: gpl|pal|hex|png, path, overwrite?}")] JsonElement? export = null)
        => Go("get_palette", A(("documentId", documentId), ("export", export)));

    [McpServerTool(Name = "edit_palette"), Description("Edits colours. changes: [{colorId, hex}] recolours theme colours everywhere (e.g. auburn hair). ramp: {material, colors:[ids]} or {material, generate:{base:\"#rrggbb\", steps, hueShift}} makes a hue-shifted dark-to-light ramp. sort: luminance|hue|usage|name sorts a document's palette. import: {path, format, id?, name?} replaces the theme with a palette file. Example: {\"changes\":[{\"colorId\":\"hair.2\",\"hex\":\"#96592c\"}]}")]
    public CallToolResult EditPalette(JsonElement? changes = null, JsonElement? ramp = null, string? sort = null, string? documentId = null, JsonElement? import = null, [Description("theme (default) or document")] string? scope = null)
        => Go("edit_palette", A(("changes", changes), ("ramp", ramp), ("sort", sort), ("documentId", documentId), ("import", import), ("scope", scope)));

    [McpServerTool(Name = "quantize"), Description("Reduces a document (or one layer) to at most count theme colours, optionally dithered. Example: {\"documentId\":\"hero\",\"count\":15,\"dither\":\"bayer4\"}")]
    public CallToolResult Quantize(string documentId, int count, string? layer = null, string? dither = null)
        => Go("quantize", A(("documentId", documentId), ("count", count), ("layer", layer), ("dither", dither)));

    [McpServerTool(Name = "make_variant"), Description("Copies a document with materials recoloured: swaps maps a material to the ramp that replaces it, level for level. Example: {\"assetId\":\"hero\",\"newId\":\"hero_red\",\"swaps\":{\"cloth\":\"dirt\"}}")]
    public CallToolResult MakeVariant(string assetId, string newId, JsonElement swaps)
        => Go("make_variant", A(("assetId", assetId), ("newId", newId), ("swaps", swaps)));

    [McpServerTool(Name = "validate_profile", ReadOnly = true), Description("Checks documents against the project's hardware profile (free, snes, megadrive, custom): colour space, colours per sprite or tile, sizes, palette count. Each breach has a location and, when possible, a one-click fix; pass applyFixes with breach indexes to apply them. Example: {\"ids\":[\"hero\"],\"applyFixes\":[0]}")]
    public CallToolResult ValidateProfile(string[]? ids = null, int[]? applyFixes = null)
        => Go("validate_profile", A(("ids", ids), ("applyFixes", applyFixes)));

    // ---------- output and history (phase 4) ----------

    [McpServerTool(Name = "export"), Description("Writes a document to a file inside an approved folder: png, gif, apng, or sheet (PNG plus Aseprite-style JSON next to it). Replacing a file needs overwrite true. Example: {\"documentId\":\"hero\",\"format\":\"sheet\",\"path\":\"C:/out/hero.png\"}")]
    public CallToolResult Export(string documentId, [Description("png|gif|apng|sheet|snes|megadrive|web|godot|unity")] string format, string path, int? scale = null, bool? overwrite = null, int? columns = null, int? padding = null, int? extrude = null, int? frame = null, [Description("Godot: the res:// folder the PNG will live in")] string? resPath = null)
        => Go("export", A(("documentId", documentId), ("format", format), ("path", path), ("scale", scale), ("overwrite", overwrite), ("columns", columns), ("padding", padding), ("extrude", extrude), ("frame", frame), ("resPath", resPath)));

    [McpServerTool(Name = "link_game_folder"), Description("Links the project to the game's repository folder (must be approved by the user). Assets publish to <folder>/assets/gfx. Example: {\"path\":\"C:/games/forest\"}")]
    public CallToolResult LinkGameFolder(string path) => Go("link_game_folder", A(("path", path)));

    [McpServerTool(Name = "publish"), Description("Writes assets into the game folder's pack: PNG sheets, Aseprite JSON, pack.json with hashes, loader.ts, screen.ts, ids.ts, palettes.json and a README for Claude Code. Only changed files are rewritten, and only files listed in pack.json are ever touched. Example: {\"ids\":[\"hero\"]} or {\"all\":true,\"dryRun\":true}")]
    public CallToolResult Publish(string[]? ids = null, bool? all = null, bool? dryRun = null)
        => Go("publish", A(("ids", ids), ("all", all), ("dryRun", dryRun)));

    [McpServerTool(Name = "export_pack"), Description("Zips the published game files and, with includeSources, the editable project, to move a whole set. Example: {\"path\":\"C:/out/pack.zip\",\"includeSources\":true}")]
    public CallToolResult ExportPack(string path, bool? includeSources = null, bool? overwrite = null)
        => Go("export_pack", A(("path", path), ("includeSources", includeSources), ("overwrite", overwrite)));

    [McpServerTool(Name = "import_pack"), Description("Reads a pack zip that includes editable sources. Without choices it only reports each document as new, changed, conflict or same; with choices {id: take|keep} it applies them. Example: {\"path\":\"C:/in/pack.zip\",\"choices\":{\"hero\":\"take\"}}")]
    public CallToolResult ImportPack(string path, JsonElement? choices = null) => Go("import_pack", A(("path", path), ("choices", choices)));

    [McpServerTool(Name = "pack_status", ReadOnly = true), Description("Says which documents are new, changed, current or missing compared with what was published. Example: {}")]
    public CallToolResult PackStatus() => Go("pack_status", A());

    [McpServerTool(Name = "undo"), Description("Undoes Claude's own recent changes, up to the last change the user made by hand (it will not undo the user's work). Example: {\"steps\":1}")]
    public CallToolResult Undo(int? steps = null) => Go("undo", A(("steps", steps)));

    [McpServerTool(Name = "redo"), Description("Redoes changes Claude undid. Example: {\"steps\":1}")]
    public CallToolResult Redo(int? steps = null) => Go("redo", A(("steps", steps)));

    [McpServerTool(Name = "checkpoint"), Description("Saves a named restore point of the whole project before a risky change. Example: {\"name\":\"before_recolour\"}")]
    public CallToolResult Checkpoint(string name) => Go("checkpoint", A(("name", name)));

    // ---------- recipes (phase 5) ----------

    [McpServerTool(Name = "list_recipe_ops", ReadOnly = true), Description("Lists every recipe operation with a description and an example step, optionally by group (Shapes, Texture, Form, Shading, Finishing, Composition, Natural shapes). Recipes are declarative JSON; the app draws them with ordinary code, the same way every time. Example: {\"group\":\"Natural shapes\"}")]
    public CallToolResult ListRecipeOps(string? group = null) => Go("list_recipe_ops", A(("group", group)));

    [McpServerTool(Name = "list_recipes", ReadOnly = true), Description("Lists the starter library (grass, oak, pine, bush, rocks, flowers, dirt path, mossy stone) and the project's own recipes. Example: {\"query\":\"rock\"}")]
    public CallToolResult ListRecipes(string? query = null) => Go("list_recipes", A(("query", query)));

    [McpServerTool(Name = "save_recipe"), Description("Saves a recipe (format recipe/1, see gridsmith://recipe-format) into the project after a trial run, so bad arguments are reported with the step and field. Example: {\"recipe\":{\"format\":\"recipe/1\",\"id\":\"mossy_stone\",\"size\":[16,16],\"seed\":7,\"tileable\":true,\"output\":{\"kind\":\"tile_variants\",\"count\":3},\"steps\":[{\"op\":\"fill\",\"material\":\"stone\",\"level\":2},{\"op\":\"cells\",\"id\":\"gaps\",\"count\":5,\"gap\":1,\"gapLevel\":0}]}}")]
    public CallToolResult SaveRecipe([Description("A recipe/1 object")] JsonElement recipe, bool? overwrite = null) => Go("save_recipe", A(("recipe", recipe), ("overwrite", overwrite)));

    [McpServerTool(Name = "run_recipe"), Description("Runs a recipe (by id, or an inline recipe) and makes documents from the result, one per variant, with a contact sheet. The same recipe and seed always give identical pixels. Colours come from the project theme at the end, so the recipe works under any theme. Example: {\"id\":\"oak\",\"count\":4,\"seed\":12,\"into\":\"oak\",\"params\":{\"variety\":0.8}}")]
    public CallToolResult RunRecipe(string? id = null, JsonElement? recipe = null, long? seed = null, JsonElement? @params = null, int? count = null, string? into = null)
        => Go("run_recipe", A(("id", id), ("recipe", recipe), ("seed", seed.HasValue ? (double?)seed.Value : null), ("params", @params), ("count", count), ("into", into)));

    [McpServerTool(Name = "set_parameters"), Description("Changes the parameters or seed of a live recipe layer, so 'make the moss thicker' is one number. Example: {\"documentId\":\"floor\",\"layer\":\"base\",\"params\":{\"moss\":0.6}}")]
    public CallToolResult SetParameters(string documentId, string layer, JsonElement? @params = null, long? seed = null)
        => Go("set_parameters", A(("documentId", documentId), ("layer", layer), ("params", @params), ("seed", seed.HasValue ? (double?)seed.Value : null)));

    [McpServerTool(Name = "set_style"), Description("Sets the project's style sheet that every recipe op reads: light direction, outline treatment, shade steps, detail, so pieces look related. Example: {\"light\":\"top_left\",\"outline\":\"selective\"}")]
    public CallToolResult SetStyle(string? light = null, string? outline = null, int? shadeSteps = null, string? detail = null)
        => Go("set_style", A(("light", light), ("outline", outline), ("shadeSteps", shadeSteps), ("detail", detail)));
}

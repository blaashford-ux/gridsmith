using Gridsmith.Core.Commands;
using Gridsmith.Core.Conversion;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Tiles;

/// <summary>One tile (a name plus one or more animation frames) as theme colour ids, ready to be written into a tileset document.</summary>
public sealed record TileImage(string Name, List<string?[]> Frames, int Ms, string? Source = null);

/// <summary>
/// Writes tiles into a tileset: a document with one frame per tile frame, plus tileset metadata. Frames are only appended, never moved,
/// so a tile keeps its slot when it is redrawn.
/// </summary>
public sealed class UpsertTilesCommand(string tilesetId, int tileSize, IReadOnlyList<TileImage> images, Action<TilesetFile>? metaEdit = null) : Command
{
    private string? _oldMeta; private string? _oldDocDef; private Dictionary<(string, int), byte[]>? _oldCels; private bool _created;
    public override string Name => $"Update tileset {tilesetId}";
    public override string? DocumentId => tilesetId;
    public override void Validate(Project p)
    {
        Ids.Require(tilesetId, "tilesetId");
        foreach (var t in images)
        {
            if (!Ids.IsValid(t.Name)) throw new CommandException($"tiles: '{t.Name}' is not a valid tile name.");
            foreach (var f in t.Frames) if (f.Length != tileSize * tileSize) throw new CommandException($"tiles: '{t.Name}' has a frame of {f.Length} pixels; {tileSize}x{tileSize} tiles need {tileSize * tileSize}.");
        }
        if (p.Documents.TryGetValue(tilesetId, out var d) && (d.Width != tileSize || d.Height != tileSize))
            throw new CommandException($"tilesetId: '{tilesetId}' exists as a {d.Width}x{d.Height} document; tiles here are {tileSize}x{tileSize}.");
    }
    public override void Apply(Project p)
    {
        _oldMeta = p.Tilesets.TryGetValue(tilesetId, out var tm) ? System.Text.Json.JsonSerializer.Serialize(tm, GsJson.Options) : null;
        _created = !p.Documents.ContainsKey(tilesetId);
        if (_created)
        {
            var def = new DocumentFile { Id = tilesetId, Kind = "tileset", Size = [tileSize, tileSize] };
            def.Layers.Add(new LayerDef { Id = "layer_1", Name = "Tiles", Type = "pixel" });
            p.Documents[tilesetId] = new Document(def);
        }
        var d = p.Documents[tilesetId];
        _oldDocDef = System.Text.Json.JsonSerializer.Serialize(d.Def, GsJson.Options);
        _oldCels = d.Cels.ToDictionary(kv => kv.Key, kv => (byte[])kv.Value.Pixels.Clone());
        if (!p.Tilesets.TryGetValue(tilesetId, out var meta)) p.Tilesets[tilesetId] = meta = new TilesetFile { Id = tilesetId, TileSize = tileSize };
        // a tileset's first frame is the document's initial empty frame, which stays as slot 0 (the empty tile)
        if (d.Def.Frames.Count == 0) d.Def.Frames.Add(new FrameDef { Ms = 100 });
        foreach (var img in images)
        {
            var tile = meta.Tiles.Find(t => t.Name == img.Name);
            if (tile == null || tile.Frames.Count != img.Frames.Count)
            {
                tile ??= new TileDef { Name = img.Name }; if (!meta.Tiles.Contains(tile)) meta.Tiles.Add(tile);
                tile.Frames = [];
                for (int k = 0; k < img.Frames.Count; k++) { d.Def.Frames.Add(new FrameDef { Ms = img.Ms }); tile.Frames.Add(d.Def.Frames.Count - 1); }
            }
            tile.Ms = img.Frames.Count > 1 ? img.Ms : null; if (img.Source != null) tile.Source = img.Source;
            for (int k = 0; k < img.Frames.Count; k++)
            {
                int f = tile.Frames[k]; d.Def.Frames[f].Ms = img.Ms;
                var cel = new Cel(tileSize, tileSize);
                for (int i = 0; i < cel.Pixels.Length; i++)
                {
                    var c = img.Frames[k][i]; if (c == null) continue;
                    int idx = d.Def.Palette.IndexOf(c); if (idx < 0) { if (d.Def.Palette.Count >= 255) throw new CommandException("palette: a tileset holds at most 255 colours."); d.Def.Palette.Add(c); idx = d.Def.Palette.Count - 1; }
                    cel.Pixels[i] = (byte)(idx + 1);
                }
                d.Cels[("layer_1", f)] = cel;
            }
        }
        metaEdit?.Invoke(meta);
    }
    public override void Undo(Project p)
    {
        if (_created) p.Documents.Remove(tilesetId);
        else
        {
            var d = p.Documents[tilesetId];
            var def = GsJson.Read<DocumentFile>(System.Text.Encoding.UTF8.GetBytes(_oldDocDef!), "document", 1, "snapshot");
            d.Def.Frames.Clear(); d.Def.Frames.AddRange(def.Frames); d.Def.Palette.Clear(); d.Def.Palette.AddRange(def.Palette);
            d.Cels.Clear(); foreach (var (k, v) in _oldCels!) d.Cels[k] = new Cel((byte[])v.Clone());
        }
        if (_oldMeta == null) p.Tilesets.Remove(tilesetId);
        else p.Tilesets[tilesetId] = GsJson.Read<TilesetFile>(System.Text.Encoding.UTF8.GetBytes(_oldMeta), "tileset", 1, "snapshot");
    }
}

/// <summary>Edits tileset metadata only (terrain properties, object footprints).</summary>
public sealed class EditTilesetMetaCommand(string tilesetId, string name, Action<TilesetFile, Project> edit) : Command
{
    private string? _old;
    public override string Name => name;
    public override string? DocumentId => tilesetId;
    public override void Validate(Project p) { if (!p.Tilesets.ContainsKey(tilesetId)) throw new CommandException($"tilesetId: tileset '{tilesetId}' does not exist. Tilesets: {string.Join(", ", p.Tilesets.Keys)}."); }
    public override void Apply(Project p) { var t = p.Tilesets[tilesetId]; _old = System.Text.Json.JsonSerializer.Serialize(t, GsJson.Options); edit(t, p); }
    public override void Undo(Project p) => p.Tilesets[tilesetId] = GsJson.Read<TilesetFile>(System.Text.Encoding.UTF8.GetBytes(_old!), "tileset", 1, "snapshot");
}

public sealed class ItemBuild
{
    public string ItemId = "";
    public List<TileImage> Tiles = [];
    public Action<TilesetFile>? Meta;
    public List<(ObjectDef Def, string DocId, RecipeResult Art)> Objects = [];
    public List<string> Warnings = [];
}

/// <summary>Turns one blueprint item into tiles, terrain edges, cliff sets or object documents by running recipes. Pure: nothing is written here.</summary>
public static class TilesetBuilder
{
    /// <summary>Trees, rocks, bushes, logs and stumps stand on a shadow; flat things like flowers and grass do not.</summary>
    public static bool CastsShadow(string id)
    {
        var words = id.ToLowerInvariant().Split('_');
        return words.Any(w => w is "oak" or "pine" or "birch" or "tree" or "rock" or "boulder" or "bush" or "shrub" or "stump" or "log" or "house" or "hut" or "tent" or "statue" or "well" or "barrel" or "crate");
    }

    public static readonly string[] Kinds = ["terrain", "tile", "cliff", "object", "animated_tile", "animated_object", "canopy"];

    private static readonly Dictionary<string, string> MaterialOf = new()
    {
        ["grass"] = "grass", ["forest_floor"] = "dirt", ["dirt_path"] = "dirt", ["shallow_water"] = "water", ["deep_water"] = "water", ["sand"] = "dirt", ["snow"] = "stone",
    };

    public static ItemBuild Build(Project p, BlueprintItem item, long seedOffset = 0, string tilesetId = "")
    {
        var b = new ItemBuild { ItemId = item.Id };
        RecipeFile? Find(string id) => p.FindRecipe(id);
        RecipeResult Run(RecipeFile r, int? count) { var res = RecipeEngine.Run(r, p.Theme, p.Info.Style, r.Seed + seedOffset, null, count, Find); foreach (var w in res.Warnings) b.Warnings.Add($"{item.Id}: {w}"); return res; }
        string baseRecipe = item.Recipe ?? item.Id;
        switch (item.Kind)
        {
            case "terrain": BuildTerrain(p, item, b, Find, Run, baseRecipe); break;
            case "tile" or "animated_tile" or "canopy":
            {
                var r = Find(baseRecipe) ?? throw Missing(item, baseRecipe);
                var res = Run(r, item.Variants);
                AddVariantTiles(b, item.Id, r, res);
                break;
            }
            case "object" or "animated_object": BuildObjects(p, item, b, Find, Run, baseRecipe); break;
            case "cliff": BuildCliff(p, item, b, Find, Run); break;
            default: throw new CommandException($"kind: '{item.Kind}' must be one of {string.Join(", ", Kinds)}.");
        }
        return b;
    }

    private static CommandException Missing(BlueprintItem item, string recipe) => new($"recipe: item '{item.Id}' needs recipe '{recipe}', which does not exist. Save one with save_recipe.");

    private static void AddVariantTiles(ItemBuild b, string id, RecipeFile r, RecipeResult res)
    {
        int frames = Math.Max(1, r.Output.Frames ?? 1), variants = res.Variants.Count / frames;
        for (int v = 0; v < variants; v++)
            b.Tiles.Add(new TileImage(variants == 1 && frames == 1 ? id : $"{id}_{v}", Enumerable.Range(0, frames).Select(f => res.Variants[v * frames + f].Colors).ToList(), r.Output.Ms ?? 100));
    }

    private static void BuildTerrain(Project p, BlueprintItem item, ItemBuild b, Func<string, RecipeFile?> find, Func<RecipeFile, int?, RecipeResult> run, string baseRecipe)
    {
        var r = find(baseRecipe) ?? throw Missing(item, baseRecipe);
        if (item.Frames is > 1) r = TileJson.CloneRecipe(r, rr => rr.Output.Frames = item.Frames);
        var res = run(r, item.Variants);
        int frames = Math.Max(1, r.Output.Frames ?? 1), variants = res.Variants.Count / frames;
        var baseNames = new List<string>();
        for (int v = 0; v < variants; v++) { string n = $"{item.Id}_{v}"; baseNames.Add(n); b.Tiles.Add(new TileImage(n, Enumerable.Range(0, frames).Select(f => res.Variants[v * frames + f].Colors).ToList(), r.Output.Ms ?? 120)); }

        List<string>? edgeNames = null;
        if (item.Over is { Count: > 0 })
        {
            var er = find(item.Id + "_edge");
            if (er == null)
            {
                string mat = MaterialOf.TryGetValue(item.Id, out var m) ? m : p.Theme.File.Ramps.ContainsKey(item.Id) ? item.Id : "dirt";
                er = RecipeJson.Parse($"{{\"format\":\"recipe/1\",\"id\":\"{item.Id}_edge\",\"size\":[{r.Size[0]},{r.Size[1]}],\"seed\":3,\"output\":{{\"kind\":\"terrain16\"}},\"steps\":[{{\"op\":\"terrain_edge\",\"material\":\"{mat}\",\"level\":2}}]}}");
                b.Warnings.Add($"{item.Id}: no recipe '{item.Id}_edge'; used a plain {mat} edge.");
            }
            if (frames > 1 && (er.Output.Frames ?? 1) != frames) er = TileJson.CloneRecipe(er, rr => rr.Output.Frames = frames);
            var eres = run(er, null);
            int ef = Math.Max(1, er.Output.Frames ?? 1); edgeNames = [];
            for (int n = 0; n < 16; n++)
            {
                if (n == 0) { edgeNames.Add(""); continue; }
                string name = $"{item.Id}_edge_{n}"; edgeNames.Add(name);
                b.Tiles.Add(new TileImage(name, Enumerable.Range(0, ef).Select(f => eres.Variants[n * ef + f].Colors).ToList(), er.Output.Ms ?? 120));
            }
        }
        string id = item.Id; var over = item.Over; string material = MaterialOf.TryGetValue(id, out var mm) ? mm : id; string? coll = item.Collision;
        b.Meta = t =>
        {
            var def = t.Terrains.Find(x => x.Id == id);
            if (def == null) { def = new TerrainDef { Id = id }; t.Terrains.Add(def); }
            def.Material = material; def.Base = baseNames; def.Edges = edgeNames; def.Over = over; def.Collision = coll;
            if (over != null) def.Priority = Math.Max(def.Priority, over.Select(o => t.Terrains.Find(x => x.Id == o)?.Priority ?? -1).DefaultIfEmpty(-1).Max() + 1);
            else if (!t.Terrains.Any(x => x != def)) def.Priority = 0;
        };
    }

    private static void BuildObjects(Project p, BlueprintItem item, ItemBuild b, Func<string, RecipeFile?> find, Func<RecipeFile, int?, RecipeResult> run, string baseRecipe)
    {
        var r = find(baseRecipe) ?? throw Missing(item, baseRecipe);
        var res = run(r, item.Variants);
        int ts = p.Info.Tile.Size;
        bool frames = r.Output.Kind == "frames"; int n = frames ? 1 : res.Variants.Count;
        for (int v = 0; v < n; v++)
        {
            string docId = n == 1 ? item.Id : $"{item.Id}_{v}";
            var one = new RecipeResult { Recipe = r };
            if (frames) foreach (var x in res.Variants) one.Variants.Add(x); else one.Variants.Add(res.Variants[v]);
            var w = one.Variants[0].W; var h = one.Variants[0].H;
            var pl = r.Placement;
            int[] footprint = item.Size != null ? [(int)Math.Ceiling(item.Size[0] / (double)ts), (int)Math.Ceiling(item.Size[1] / (double)ts)] : pl?.Footprint ?? [(int)Math.Ceiling(w / (double)ts), (int)Math.Ceiling(h / (double)ts)];
            var def = new ObjectDef { Id = docId, Document = docId, Footprint = footprint, Anchor = pl?.Anchor is { Length: 2 } a && (a[0] != 0 || a[1] != 0) ? a : [w / 2, h - 1], SortY = pl?.SortY ?? h - 2 };
            def.Collision = item.Collision switch
            {
                "none" => null,
                "full" => [[0, 0, w, h]],
                "custom" or "base" or null => pl?.Collision is { Count: > 0 } ? pl.Collision : item.Collision == null ? null : [[w / 4, h - Math.Max(3, h / 4), Math.Max(2, w / 2), Math.Max(3, h / 4)]],
                _ => null,
            };
            def.Blocks = def.Collision is { Count: > 0 }; if (CastsShadow(docId)) def.Shadow = true;
            if (pl?.Markers is { Count: > 0 }) def.Markers = pl.Markers.Select(m => new PlacementMarkerDef { Name = m.Name, At = m.At }).ToList();
            b.Objects.Add((def, docId, one));
        }
        var defs = b.Objects.Select(o => o.Def).ToList();
        b.Meta = t => { foreach (var d in defs) { t.Objects.RemoveAll(o => o.Id == d.Id); t.Objects.Add(d); } };
    }

    // ---------- cliffs: 47 blob tops and three-piece faces, built from two recipes plus edge shading ----------

    private static void BuildCliff(Project p, BlueprintItem item, ItemBuild b, Func<string, RecipeFile?> find, Func<RecipeFile, int?, RecipeResult> run)
    {
        var topR = find("cliff_top") ?? throw Missing(item, "cliff_top"); var faceR = find("cliff_face") ?? throw Missing(item, "cliff_face");
        var top = run(topR, 1).Variants[0].Colors; var faces = run(faceR, 3);
        int T = topR.Size[0];
        string? Darker(string? c) => c == null ? null : DrawOps.StepAlongRamp(p, c, -1) ?? c;
        string? Lighter(string? c) => c == null ? null : DrawOps.StepAlongRamp(p, c, 1) ?? c;
        var topNames = new List<string>();
        for (int idx = 0; idx < 47; idx++)
        {
            int m = Autotile.Blob47Masks[idx]; var px = (string?[])top.Clone();
            bool open(int bit) => (m & bit) == 0;
            for (int y = 0; y < T; y++) for (int x = 0; x < T; x++)
            {
                bool edgeN = open(Autotile.N) && y == 0, edgeS = open(Autotile.S) && y == T - 1, edgeW = open(Autotile.W) && x == 0, edgeE = open(Autotile.E) && x == T - 1;
                int i = y * T + x;
                if (edgeS || edgeE) px[i] = Darker(Darker(px[i]));
                else if (edgeN || edgeW) px[i] = Lighter(px[i]);
                // outer corners are cut one pixel; inner corners (corner open while both sides present) get a dark notch
                if ((open(Autotile.N) && open(Autotile.W) && x == 0 && y == 0) || (open(Autotile.N) && open(Autotile.E) && x == T - 1 && y == 0) ||
                    (open(Autotile.S) && open(Autotile.W) && x == 0 && y == T - 1) || (open(Autotile.S) && open(Autotile.E) && x == T - 1 && y == T - 1)) px[i] = null;
                if ((m & Autotile.N) != 0 && (m & Autotile.W) != 0 && open(Autotile.NW) && x < 2 && y < 2) px[i] = Darker(px[i]);
                if ((m & Autotile.N) != 0 && (m & Autotile.E) != 0 && open(Autotile.NE) && x >= T - 2 && y < 2) px[i] = Darker(px[i]);
                if ((m & Autotile.S) != 0 && (m & Autotile.W) != 0 && open(Autotile.SW) && x < 2 && y >= T - 2) px[i] = Darker(px[i]);
                if ((m & Autotile.S) != 0 && (m & Autotile.E) != 0 && open(Autotile.SE) && x >= T - 2 && y >= T - 2) px[i] = Darker(px[i]);
            }
            string name = $"{item.Id}_top_{idx}"; topNames.Add(name); b.Tiles.Add(new TileImage(name, [px], 100));
        }
        var faceNames = new List<string>();
        int fh = 2;
        foreach (var side in new[] { "left", "mid", "right" })
            for (int row = 0; row < fh; row++)
            {
                var px = (string?[])faces.Variants[side == "mid" ? 1 : side == "left" ? 0 : 2].Colors.Clone();
                for (int y = 0; y < T; y++) for (int x = 0; x < T; x++)
                {
                    int i = y * T + x;
                    if (row == fh - 1 && y >= T - 3) px[i] = Darker(Darker(px[i]));              // shadow at the foot
                    if (row == 0 && y < 2) px[i] = Lighter(px[i]);                                 // lit lip under the top
                    if (side == "left" && x < 2) px[i] = Darker(px[i]);
                    if (side == "right" && x >= T - 2) px[i] = Darker(px[i]);
                }
                string name = $"{item.Id}_face_{side}{row}"; faceNames.Add(name); b.Tiles.Add(new TileImage(name, [px], 100));
            }
        string id = item.Id; string? coll = item.Collision ?? "full";
        b.Meta = t =>
        {
            t.Cliffs.RemoveAll(c => c.Id == id);
            t.Cliffs.Add(new CliffDef { Id = id, Top = topNames, Faces = faceNames, FaceHeight = fh, Collision = coll });
        };
    }
}

public static class TileJsonRecipeExt { }

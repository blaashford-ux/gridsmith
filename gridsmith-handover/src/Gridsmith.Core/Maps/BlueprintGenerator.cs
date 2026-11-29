using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Conversion;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Maps;

public sealed record PlanItem(string Id, string Group, string Kind, string Status, string Recipe, bool RecipeExists, string? Note = null);
public sealed record PlanResult(string BlueprintId, string TilesetId, List<PlanItem> Items, List<string> MissingRecipes, List<string> Skipped)
{
    public int ToMake => Items.Count(i => i.Status == "new" || i.Status == "redo");
}
public sealed record SetProblem(string Item, string Check, string Detail);

/// <summary>"Changes" to a blueprint from a natural-language request: omit groups or items, swap materials, add items.</summary>
public sealed class BlueprintChanges
{
    public List<string> OmitGroups { get; set; } = [];
    public List<string> OmitItems { get; set; } = [];
    public Dictionary<string, string> SwapMaterials { get; set; } = [];
    public List<BlueprintItem> AddItems { get; set; } = [];
    public string? AddToGroup { get; set; }

    public static BlueprintChanges From(JsonObject? o)
    {
        var c = new BlueprintChanges(); if (o == null) return c;
        foreach (var k in o.Select(kv => kv.Key)) if (k is not ("omitGroups" or "omitItems" or "swapMaterials" or "addItems" or "addToGroup")) throw new CommandException($"changes.{k}: unknown. Use omitGroups, omitItems, swapMaterials, addItems, addToGroup.");
        if (o["omitGroups"] is JsonArray g) c.OmitGroups = g.Select(x => x!.GetValue<string>()).ToList();
        if (o["omitItems"] is JsonArray i) c.OmitItems = i.Select(x => x!.GetValue<string>()).ToList();
        if (o["swapMaterials"] is JsonObject s) c.SwapMaterials = s.ToDictionary(kv => kv.Key, kv => kv.Value!.GetValue<string>());
        if (o["addItems"] is JsonArray a) c.AddItems = a.Select(x => System.Text.Json.JsonSerializer.Deserialize<BlueprintItem>(x!.ToJsonString(), Formats.GsJson.Options)!).ToList();
        c.AddToGroup = o["addToGroup"]?.GetValue<string>();
        return c;
    }
}

public static class BlueprintGenerator
{
    public static BlueprintFile Effective(BlueprintFile bp, BlueprintChanges? ch)
    {
        var e = TileJson.Clone(bp); if (ch == null) return e;
        foreach (var g in ch.OmitGroups) if (!e.Groups.Any(x => x.Id == g)) throw new CommandException($"changes.omitGroups: group '{g}' is not in blueprint '{bp.Id}'. Groups: {string.Join(", ", e.Groups.Select(x => x.Id))}.");
        e.Groups.RemoveAll(g => ch.OmitGroups.Contains(g.Id));
        foreach (var g in e.Groups) g.Items.RemoveAll(i => ch.OmitItems.Contains(i.Id));
        if (ch.AddItems.Count > 0)
        {
            var grp = ch.AddToGroup != null ? e.Groups.Find(g => g.Id == ch.AddToGroup) ?? throw new CommandException($"changes.addToGroup: group '{ch.AddToGroup}' does not exist.") : e.Groups.Find(g => g.Id == "extras") ?? AddGroup(e, "extras");
            foreach (var i in ch.AddItems) { if (e.Groups.SelectMany(g => g.Items).Any(x => x.Id == i.Id)) throw new CommandException($"changes.addItems: item '{i.Id}' already exists."); grp.Items.Add(i); }
        }
        e.Groups.RemoveAll(g => g.Items.Count == 0);
        return e;
    }
    private static BlueprintGroup AddGroup(BlueprintFile e, string id) { var g = new BlueprintGroup { Id = id }; e.Groups.Add(g); return g; }

    private static bool Exists(Project p, string tilesetId, BlueprintItem i)
    {
        if (!p.Tilesets.TryGetValue(tilesetId, out var t)) return false;
        return i.Kind switch
        {
            "terrain" => t.Terrains.Any(x => x.Id == i.Id),
            "cliff" => t.Cliffs.Any(x => x.Id == i.Id),
            "object" or "animated_object" => t.Objects.Any(x => x.Id == i.Id || x.Id.StartsWith(i.Id + "_") && x.Id[(i.Id.Length + 1)..].All(char.IsDigit)),
            _ => t.Tiles.Any(x => x.Name == i.Id || x.Name.StartsWith(i.Id + "_") && x.Name[(i.Id.Length + 1)..].All(char.IsDigit)),
        };
    }

    public static PlanResult Plan(Project p, BlueprintFile bp, string tilesetId, BlueprintChanges? ch = null)
    {
        var e = Effective(bp, ch); var items = new List<PlanItem>(); var missing = new List<string>(); var skipped = new List<string>();
        foreach (var g in e.Groups) foreach (var i in g.Items)
        {
            // a cliff is assembled from two recipes; everything else from the recipe named by the item (or its id)
            string r = i.Kind == "cliff" ? (p.FindRecipe("cliff_top") == null ? "cliff_top" : "cliff_face") : i.Recipe ?? i.Id;
            bool has = i.Kind == "cliff" ? p.FindRecipe("cliff_top") != null && p.FindRecipe("cliff_face") != null : p.FindRecipe(r) != null;
            string status = Exists(p, tilesetId, i) ? "exists" : "new";
            if (!has) { missing.Add(r); status = status == "exists" ? "exists" : "blocked"; }
            if (status == "exists") skipped.Add(i.Id);
            items.Add(new PlanItem(i.Id, g.Id, i.Kind, status, r, has, status == "blocked" ? $"recipe '{r}' is missing: save one with save_recipe" : null));
        }
        return new PlanResult(bp.Id, tilesetId, items, missing.Distinct().ToList(), skipped);
    }

    /// <summary>The command that writes one item's tiles, edges, cliff set or object documents into a tileset.</summary>
    public static Command ToCommand(Project p, string tilesetId, ItemBuild b)
    {
        var cmds = new List<Command> { new UpsertTilesCommand(tilesetId, p.Info.Tile.Size, b.Tiles, b.Meta) };
        foreach (var (_, docId, art) in b.Objects)
            cmds.Add(new WriteObjectDocCommand(docId, new RecipeResultView(art.Variants[0].W, art.Variants[0].H, art.Variants.Select(v => v.Colors).ToList(), art.Variants[0].DurationMs)));
        return cmds.Count == 1 ? cmds[0] : new BatchCommand($"Item {b.ItemId}", cmds);
    }

    private static IEnumerable<Recipes.RecipeFile> Swapped(Func<string, Recipes.RecipeFile?> find, string id, Dictionary<string, string> swap, out Recipes.RecipeFile? r)
    {
        r = find(id);
        if (r != null && swap.Count > 0)
        {
            var map = new JsonObject(); foreach (var (a, b) in swap) map[a] = b;
            r = TileJson.CloneRecipe(r, rr => rr.Steps.Add(new JsonObject { ["op"] = "palette_map", ["map"] = map }));
        }
        return [];
    }

    /// <summary>
    /// Builds every wanted item (reading recipes only), then writes them all in one undoable step. Items that already exist are skipped
    /// unless force is set. The caller takes the checkpoint first.
    /// </summary>
    public static (ProjectCommandResult Result, Command? Apply) Generate(Project p, BlueprintFile effective, string tilesetId, ISet<string>? only, bool force, long seedOffset,
        CancellationToken ct, IProgress<double>? progress, Dictionary<string, string>? swapMaterials = null)
    {
        var items = effective.Groups.SelectMany(g => g.Items).Where(i => only == null || only.Contains(i.Id)).ToList();
        var result = new ProjectCommandResult(); var cmds = new List<Command>();
        // a project view whose recipes come back with the requested material swaps already applied
        var swapProject = swapMaterials is { Count: > 0 } ? new SwapView(p, swapMaterials) : null;
        int n = 0;
        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            if (!force && Exists(p, tilesetId, item)) { result.Skipped.Add(item.Id); progress?.Report(++n / (double)items.Count); continue; }
            try
            {
                var b = swapProject != null ? swapProject.Build(item, seedOffset, tilesetId) : TilesetBuilder.Build(p, item, seedOffset, tilesetId);
                cmds.Add(ToCommand(p, tilesetId, b)); result.Created.Add(item.Id); result.Warnings.AddRange(b.Warnings);
            }
            catch (CommandException e) { result.Failed.Add((item.Id, e.Message)); }
            progress?.Report(++n / (double)items.Count);
        }
        return (result, cmds.Count == 0 ? null : new BatchCommand($"Generate {effective.Name}", cmds));
    }

    private sealed class SwapView(Project p, Dictionary<string, string> swap)
    {
        public ItemBuild Build(BlueprintItem item, long seedOffset, string tilesetId)
        {
            // add the swapped recipes to a temporary copy of the project's recipe table, so the builder finds them
            var saved = new Dictionary<string, Recipes.RecipeFile?>();
            var ids = new HashSet<string> { item.Recipe ?? item.Id, item.Id + "_edge", "cliff_top", "cliff_face" };
            foreach (var id in ids)
            {
                var orig = p.FindRecipe(id); if (orig == null) continue;
                saved[id] = p.Recipes.GetValueOrDefault(id);
                var map = new JsonObject(); foreach (var (a, b) in swap) map[a] = b;
                p.Recipes[id] = TileJson.CloneRecipe(orig, rr => rr.Steps.Add(new JsonObject { ["op"] = "palette_map", ["map"] = map }));
            }
            try { return TilesetBuilder.Build(p, item, seedOffset, tilesetId); }
            finally { foreach (var (id, old) in saved) { if (old == null) p.Recipes.Remove(id); else p.Recipes[id] = old; } }
        }
    }

    // ---------- checks ----------

    public static List<SetProblem> Check(Project p, BlueprintFile bp, string tilesetId, IReadOnlyCollection<string>? only = null)
    {
        var probs = new List<SetProblem>(); bool Want(string c) => only == null || only.Count == 0 || only.Contains(c);
        var items = bp.Groups.SelectMany(g => g.Items).ToList();
        p.Tilesets.TryGetValue(tilesetId, out var ts);
        var art = new Maps.TileArt(p);
        if (Want("missing_items"))
            foreach (var i in items) if (!Exists(p, tilesetId, i)) probs.Add(new(i.Id, "missing_items", $"{i.Kind} '{i.Id}' is in the blueprint but not in tileset '{tilesetId}'." + (p.FindRecipe(i.Recipe ?? i.Id) == null ? $" Recipe '{i.Recipe ?? i.Id}' does not exist." : "")));
        if (ts == null) return probs;
        var doc = p.Documents.GetValueOrDefault(tilesetId);

        if (Want("seams") && doc != null)
            foreach (var t in ts.Terrains) foreach (var name in t.Base)
            {
                var d = ts.Tiles.Find(x => x.Name == name); if (d == null || d.Frames.Count == 0) continue;
                var cel = doc.GetCel("layer_1", d.Frames[0]); if (cel == null) continue; int T = ts.TileSize;
                double L(int x, int y) { int v = cel.Pixels[y * T + x]; if (v == 0) return -1; var c = p.Theme.Resolve(doc.Def.Palette[v - 1]); return ColorMath.ToOklab(c.R, c.G, c.B).L; }
                double wrapX = 0, inX = 0, wrapY = 0, inY = 0;
                for (int k = 0; k < T; k++) { wrapX += Math.Abs(L(0, k) - L(T - 1, k)); wrapY += Math.Abs(L(k, 0) - L(k, T - 1)); }
                for (int x = 0; x < T - 1; x++) for (int y = 0; y < T; y++) inX += Math.Abs(L(x, y) - L(x + 1, y)); inX /= (T - 1);
                for (int y = 0; y < T - 1; y++) for (int x = 0; x < T; x++) inY += Math.Abs(L(x, y) - L(x, y + 1)); inY /= (T - 1);
                if (wrapX > inX * 2 + 0.6 || wrapY > inY * 2 + 0.6) probs.Add(new(t.Id, "seams", $"tile '{name}' shows a seam when repeated (wrap-around edges differ much more than neighbouring pixels do)."));
            }
        if (Want("edge_continuity") && doc != null)
            foreach (var t in ts.Terrains.Where(t => t.Edges != null))
            {
                bool[] Occ(int idx, string side)
                {
                    int T = ts.TileSize; var name = t.Edges![idx]; var o = new bool[T];
                    if (string.IsNullOrEmpty(name)) return o;
                    var d = ts.Tiles.Find(x => x.Name == name); var cel = d == null ? null : doc.GetCel("layer_1", d.Frames[0]); if (cel == null) return o;
                    for (int k = 0; k < T; k++) o[k] = side switch { "R" => cel.Pixels[k * T + T - 1] != 0, "L" => cel.Pixels[k * T] != 0, "B" => cel.Pixels[(T - 1) * T + k] != 0, _ => cel.Pixels[k] != 0 };
                    return o;
                }
                for (int a = 0; a < 16; a++) for (int b = 0; b < 16; b++)
                {
                    bool aTR = (a & 4) != 0, aBR = (a & 1) != 0, bTL = (b & 8) != 0, bBL = (b & 2) != 0;   // a is left of b
                    if (aTR == bTL && aBR == bBL && !Occ(a, "R").SequenceEqual(Occ(b, "L"))) { probs.Add(new(t.Id, "edge_continuity", $"edge tiles {a} and {b} meet side by side but their shared border does not line up.")); a = 16; break; }
                }
                for (int a = 0; a < 16; a++) for (int b = 0; b < 16; b++)
                {
                    bool aBL = (a & 2) != 0, aBR = (a & 1) != 0, bTL = (b & 8) != 0, bTR = (b & 4) != 0;   // a is above b
                    if (aBL == bTL && aBR == bTR && !Occ(a, "B").SequenceEqual(Occ(b, "T"))) { probs.Add(new(t.Id, "edge_continuity", $"edge tiles {a} and {b} meet top to bottom but their shared border does not line up.")); a = 16; break; }
                }
            }
        if (Want("off_theme_colors") && doc != null)
            foreach (var c in doc.Def.Palette) if (!p.Theme.Has(c)) probs.Add(new(tilesetId, "off_theme_colors", $"colour '{c}' is not in theme '{p.Theme.Id}'."));
        if (Want("missing_collision"))
            foreach (var i in items.Where(i => i.Kind is "object" or "animated_object" && i.Collision is "base" or "full" or "custom"))
                foreach (var o in ts.Objects.Where(o => o.Id == i.Id || o.Id.StartsWith(i.Id + "_")))
                    if (o.Collision == null || o.Collision.Count == 0) probs.Add(new(o.Id, "missing_collision", $"'{o.Id}' should block movement ({i.Collision}) but has no collision rectangles."));
        if (Want("repetition") && doc != null)
        {
            var seen = new Dictionary<string, string>();
            foreach (var t in ts.Tiles)
            {
                if (t.Name.Contains("_edge_") || t.Name.Contains("_top_") || t.Name.Contains("_face_")) continue;
                var cel = doc.GetCel("layer_1", t.Frames[0]); if (cel == null || cel.IsEmpty) continue;
                string h = Convert.ToHexString(cel.Pixels);
                if (seen.TryGetValue(h, out var other) && other.Split('_')[0] == t.Name.Split('_')[0]) probs.Add(new(t.Name, "repetition", $"tile '{t.Name}' is identical to '{other}': variants should differ."));
                else seen[h] = t.Name;
            }
            foreach (var g in ts.Objects.GroupBy(o => o.Id.Contains('_') && o.Id[(o.Id.LastIndexOf('_') + 1)..].All(char.IsDigit) ? o.Id[..o.Id.LastIndexOf('_')] : o.Id).Where(g => g.Count() > 1))
            {
                var hashes = g.Select(o => p.Documents.TryGetValue(o.Document, out var od) ? Convert.ToHexString(od.GetCel("layer_1", 0)?.Pixels ?? []) : "").ToList();
                if (hashes.Distinct().Count() < hashes.Count) probs.Add(new(g.Key, "repetition", $"two variants of '{g.Key}' are pixel-identical."));
            }
        }
        if (Want("material_contrast"))
            foreach (var (a, b) in p.Theme.IndistinguishableMaterials().Where(x => (bp.Materials ?? []).Contains(x.A) && (bp.Materials ?? []).Contains(x.B)))
                probs.Add(new(bp.Id, "material_contrast", $"materials '{a}' and '{b}' look the same in theme '{p.Theme.Id}', so items made from them cannot be told apart."));
        if (Want("profile_limits"))
        {
            var ids = new List<string> { tilesetId }; ids.AddRange(ts.Objects.Select(o => o.Document).Where(p.Documents.ContainsKey));
            foreach (var b in Projects.Validator.Validate(p, ids)) probs.Add(new(b.DocumentId, "profile_limits", b.Message));
        }
        return probs;
    }
}

public sealed class ProjectCommandResult
{
    public List<string> Created { get; } = [];
    public List<string> Skipped { get; } = [];
    public List<(string Item, string Error)> Failed { get; } = [];
    public List<string> Warnings { get; } = [];
}

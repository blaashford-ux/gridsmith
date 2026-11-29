using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Maps;

public sealed class CreateMapCommand(MapFile map) : Command
{
    public override string Name => $"Create map {map.Id}";
    public override string? DocumentId => map.Id;
    public override void Validate(Project p)
    {
        Ids.Require(map.Id, "id");
        if (p.Maps.ContainsKey(map.Id)) throw new CommandException($"id: map '{map.Id}' already exists.");
        if (map.Size.Length != 2 || map.Size[0] < 1 || map.Size[1] < 1 || map.Size[0] > 512 || map.Size[1] > 512) throw new CommandException($"size: {string.Join("x", map.Size)} must be 1 to 512 cells each way.");
        if (map.Tilesets.Count == 0) throw new CommandException("tilesets: a map needs at least one tileset id.");
        foreach (var t in map.Tilesets) if (!p.Tilesets.ContainsKey(t)) throw new CommandException($"tilesets: tileset '{t}' does not exist. Tilesets: {(p.Tilesets.Count == 0 ? "(none)" : string.Join(", ", p.Tilesets.Keys))}.");
    }
    public override void Apply(Project p) => p.Maps[map.Id] = map;
    public override void Undo(Project p) => p.Maps.Remove(map.Id);
}

public sealed class DeleteMapCommand(string id) : Command
{
    private MapFile? _old;
    public override string Name => $"Delete map {id}";
    public override void Validate(Project p) { if (!p.Maps.ContainsKey(id)) throw new CommandException($"mapId: map '{id}' does not exist."); }
    public override void Apply(Project p) { _old = p.Maps[id]; p.Maps.Remove(id); }
    public override void Undo(Project p) => p.Maps[id] = _old!;
}

/// <summary>Edits one map. The previous version is kept as JSON so undo is exact.</summary>
public sealed class EditMapCommand(string mapId, string name, Action<MapFile, Project> mutate) : Command
{
    private string? _old;
    public override string Name => name;
    public override string? DocumentId => mapId;
    public static MapFile Get(Project p, string id) => p.Maps.TryGetValue(id, out var m) ? m : throw new CommandException($"mapId: map '{id}' does not exist. Maps: {(p.Maps.Count == 0 ? "(none)" : string.Join(", ", p.Maps.Keys))}.");
    public override void Validate(Project p)
    {
        var trial = TileJson.Clone(Get(p, mapId)); mutate(trial, p);
        if (trial.Terrain.Rows.Count != trial.Size[1] || trial.Terrain.Rows.Any(r => r.Length != trial.Size[0])) throw new CommandException("terrain: rows must match the map size.");
    }
    public override void Apply(Project p) { var m = Get(p, mapId); _old = JsonSerializer.Serialize(m, GsJson.Options); mutate(m, p); }
    public override void Undo(Project p) => p.Maps[mapId] = TileJson.ReadMap(System.Text.Encoding.UTF8.GetBytes(_old!), "snapshot");
}

public sealed class SaveBlueprintCommand(BlueprintFile bp, bool overwrite) : Command
{
    private BlueprintFile? _old;
    public override string Name => $"Save blueprint {bp.Id}";
    public override void Validate(Project p)
    {
        Ids.Require(bp.Id, "id");
        if (p.Blueprints.ContainsKey(bp.Id) && !overwrite) throw new CommandException($"needs overwrite: blueprint '{bp.Id}' already exists. Pass overwrite: true to replace it.");
        if (bp.Groups.Count == 0) throw new CommandException("groups: a blueprint needs at least one group.");
        var seen = new HashSet<string>();
        foreach (var g in bp.Groups) { Ids.Require(g.Id, "groups.id"); foreach (var i in g.Items) { Ids.Require(i.Id, "items.id"); if (!seen.Add(i.Id)) throw new CommandException($"groups: item id '{i.Id}' appears twice."); if (!TilesetBuilder.Kinds.Contains(i.Kind)) throw new CommandException($"items.{i.Id}.kind: '{i.Kind}' must be one of {string.Join(", ", TilesetBuilder.Kinds)}."); } }
    }
    public override void Apply(Project p) { p.Blueprints.TryGetValue(bp.Id, out _old); p.Blueprints[bp.Id] = bp; }
    public override void Undo(Project p) { if (_old == null) p.Blueprints.Remove(bp.Id); else p.Blueprints[bp.Id] = _old; }
}

/// <summary>Writes (or overwrites) a map_object document from recipe output. The same id keeps the same document.</summary>
public sealed class WriteObjectDocCommand(string docId, RecipeResultView art) : Command
{
    private string? _oldDef; private Dictionary<(string, int), byte[]>? _oldCels; private bool _created;
    public override string Name => $"Write object {docId}";
    public override string? DocumentId => docId;
    public override void Validate(Project p) => Ids.Require(docId, "docId");
    public override void Apply(Project p)
    {
        _created = !p.Documents.TryGetValue(docId, out var old);
        _oldDef = old == null ? null : JsonSerializer.Serialize(old.Def, GsJson.Options); _oldCels = old?.Cels.ToDictionary(kv => kv.Key, kv => (byte[])kv.Value.Pixels.Clone());
        var def = new DocumentFile { Id = docId, Kind = "map_object", Size = [art.W, art.H] };
        def.Layers.Add(new LayerDef { Id = "layer_1", Name = "Art", Type = "pixel" });
        foreach (var f in art.Frames) def.Frames.Add(new FrameDef { Ms = art.Ms });
        var d = new Document(def);
        for (int f = 0; f < art.Frames.Count; f++)
        {
            var cel = new Cel(art.W, art.H);
            for (int i = 0; i < cel.Pixels.Length; i++)
            {
                var c = art.Frames[f][i]; if (c == null) continue;
                int idx = def.Palette.IndexOf(c); if (idx < 0) { def.Palette.Add(c); idx = def.Palette.Count - 1; }
                cel.Pixels[i] = (byte)(idx + 1);
            }
            d.Cels[("layer_1", f)] = cel;
        }
        p.Documents[docId] = d;
    }
    public override void Undo(Project p)
    {
        if (_created) { p.Documents.Remove(docId); return; }
        var d = new Document(GsJson.Read<DocumentFile>(System.Text.Encoding.UTF8.GetBytes(_oldDef!), "document", 1, "snapshot"));
        foreach (var (k, v) in _oldCels!) d.Cels[k] = new Cel((byte[])v.Clone());
        p.Documents[docId] = d;
    }
}
public sealed record RecipeResultView(int W, int H, List<string?[]> Frames, int Ms);

/// <summary>Terrain and tile edits shared by the editor and MCP: rectangles, cells, paths, painted tiles, scatter.</summary>
public static class MapOps
{
    public static readonly string[] Names = ["terrain_rect", "terrain_cells", "terrain_path", "paint", "erase", "scatter"];

    /// <summary>The legend character for a terrain id, adding one if the map has not used it yet.</summary>
    public static char LegendChar(MapFile m, string terrain)
    {
        foreach (var (k, v) in m.Terrain.Legend) if (v == terrain) return k[0];
        string pool = new string(terrain.Where(char.IsLetter).ToArray()) + "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        foreach (char c in pool) if (!m.Terrain.Legend.ContainsKey(c.ToString())) { m.Terrain.Legend[c.ToString()] = terrain; return c; }
        throw new CommandException("legend: more than 62 terrains in one map.");
    }

    public static void SetCell(MapFile m, int x, int y, char c)
    {
        if (x < 0 || y < 0 || x >= m.Size[0] || y >= m.Size[1]) return;
        var row = m.Terrain.Rows[y].ToCharArray(); row[x] = c; m.Terrain.Rows[y] = new string(row);
    }

    private static void CheckTerrain(Project p, string t, string field)
    {
        if (p.Tilesets.Values.Any(ts => ts.Terrains.Any(x => x.Id == t) || ts.Cliffs.Any(x => x.Id == t))) return;
        var all = p.Tilesets.Values.SelectMany(ts => ts.Terrains.Select(x => x.Id).Concat(ts.Cliffs.Select(c => c.Id))).Distinct().ToList();
        throw new CommandException($"{field}: terrain '{t}' is not defined. Terrains: {string.Join(", ", all)}.");
    }

    private static int[] Pt(JsonNode? n, string field, MapFile m)
    {
        if (n is not JsonArray a || a.Count != 2) throw new CommandException($"{field}: must be [x, y].");
        int x = (int)a[0]!.AsNum(), y = (int)a[1]!.AsNum();
        if (x < 0 || y < 0 || x >= m.Size[0] || y >= m.Size[1]) throw new CommandException($"{field}: ({x},{y}) is outside the {m.Size[0]}x{m.Size[1]} map (x 0 to {m.Size[0] - 1}, y 0 to {m.Size[1] - 1}).");
        return [x, y];
    }

    public static void Apply(Project p, MapFile m, JsonObject op, int index)
    {
        string name = op["op"]?.GetValue<string>() ?? throw new CommandException($"ops[{index}].op: required. One of {string.Join(", ", Names)}.");
        string F(string f) => $"ops[{index}].{f}";
        switch (name)
        {
            case "terrain_rect":
            {
                string t = op["terrain"]?.GetValue<string>() ?? throw new CommandException($"{F("terrain")}: required."); CheckTerrain(p, t, F("terrain"));
                if (op["rect"] is not JsonArray r || r.Count != 4) throw new CommandException($"{F("rect")}: must be [x, y, w, h] in cells.");
                int x0 = (int)r[0]!.AsNum(), y0 = (int)r[1]!.AsNum(), w = (int)r[2]!.AsNum(), h = (int)r[3]!.AsNum();
                if (w < 1 || h < 1 || x0 < 0 || y0 < 0 || x0 + w > m.Size[0] || y0 + h > m.Size[1]) throw new CommandException($"{F("rect")}: [{x0},{y0},{w},{h}] must lie inside the {m.Size[0]}x{m.Size[1]} map.");
                char c = LegendChar(m, t); bool outline = op["outlineOnly"]?.GetValue<bool>() ?? false;
                for (int y = y0; y < y0 + h; y++) for (int x = x0; x < x0 + w; x++) if (!outline || x == x0 || y == y0 || x == x0 + w - 1 || y == y0 + h - 1) SetCell(m, x, y, c);
                break;
            }
            case "terrain_cells":
            {
                string t = op["terrain"]?.GetValue<string>() ?? throw new CommandException($"{F("terrain")}: required."); CheckTerrain(p, t, F("terrain")); char c = LegendChar(m, t);
                var cells = op["cells"] as JsonArray ?? throw new CommandException($"{F("cells")}: required, an array of [x, y].");
                for (int i = 0; i < cells.Count; i++) { var q = Pt(cells[i], $"{F("cells")}[{i}]", m); SetCell(m, q[0], q[1], c); }
                break;
            }
            case "terrain_path":
            {
                string t = op["terrain"]?.GetValue<string>() ?? throw new CommandException($"{F("terrain")}: required."); CheckTerrain(p, t, F("terrain")); char c = LegendChar(m, t);
                var pts = op["points"] as JsonArray ?? throw new CommandException($"{F("points")}: required, an array of at least 2 [x, y] cells."); if (pts.Count < 2) throw new CommandException($"{F("points")}: needs at least 2 points.");
                int width = op["width"] is { } wn ? (int)wn.AsNum() : 1; if (width < 1 || width > 16) throw new CommandException($"{F("width")}: {width} must be 1 to 16.");
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    var a = Pt(pts[i], $"{F("points")}[{i}]", m); var b = Pt(pts[i + 1], $"{F("points")}[{i + 1}]", m);
                    foreach (var q in Raster.Line(a[0], a[1], b[0], b[1])) for (int dy = 0; dy < width; dy++) for (int dx = 0; dx < width; dx++) SetCell(m, q.X + dx - (width - 1) / 2, q.Y + dy - (width - 1) / 2, c);
                }
                break;
            }
            case "paint" or "erase":
            {
                string layerId = op["layer"]?.GetValue<string>() ?? "ground_detail";
                var layer = m.Layers.Find(l => l.Id == layerId) ?? throw new CommandException($"{F("layer")}: layer '{layerId}' does not exist. Layers: {string.Join(", ", m.Layers.Select(l => l.Id))}.");
                if (layer.Kind == "collision") throw new CommandException($"{F("layer")}: the collision layer is derived from terrain and objects; it cannot be painted.");
                var cells = op["cells"] as JsonArray ?? throw new CommandException($"{F("cells")}: required, an array of [x, y].");
                string tile = name == "paint" ? op["tile"]?.GetValue<string>() ?? throw new CommandException($"{F("tile")}: required.") : "";
                if (name == "paint" && !p.Tilesets.Values.Any(ts => ts.Tiles.Any(t => t.Name == tile))) throw new CommandException($"{F("tile")}: tile '{tile}' does not exist in any tileset.");
                layer.Tiles ??= [];
                for (int i = 0; i < cells.Count; i++)
                {
                    var q = Pt(cells[i], $"{F("cells")}[{i}]", m); layer.Tiles.RemoveAll(t => t.X == q[0] && t.Y == q[1]);
                    if (name == "paint") layer.Tiles.Add(new MapTile { X = q[0], Y = q[1], Tile = tile });
                }
                if (layer.Tiles.Count == 0) layer.Tiles = null; else layer.Tiles = layer.Tiles.OrderBy(t => t.Y).ThenBy(t => t.X).ToList();
                break;
            }
            case "scatter":
            {
                string t = op["terrain"]?.GetValue<string>() ?? throw new CommandException($"{F("terrain")}: required."); CheckTerrain(p, t, F("terrain")); char c = LegendChar(m, t);
                double density = op["density"] is { } dn ? dn.AsNum() : 0.1; if (density is <= 0 or > 1) throw new CommandException($"{F("density")}: {density} must be above 0 and at most 1.");
                string? only = op["on"]?.GetValue<string>(); char? onC = only == null ? null : m.Terrain.Legend.FirstOrDefault(kv => kv.Value == only).Key?[0];
                if (only != null && onC == null) throw new CommandException($"{F("on")}: this map has no '{only}' cells.");
                var rng = new Pcg32((ulong)(op["seed"] is { } sn ? sn.AsNum() : 1)); var rect = op["rect"] is JsonArray ra && ra.Count == 4 ? ra.Select(x => (int)x!.AsNum()).ToArray() : [0, 0, m.Size[0], m.Size[1]];
                for (int y = rect[1]; y < Math.Min(m.Size[1], rect[1] + rect[3]); y++) for (int x = rect[0]; x < Math.Min(m.Size[0], rect[0] + rect[2]); x++)
                    if (rng.NextDouble() < density && (onC == null || m.Terrain.Rows[y][x] == onC)) SetCell(m, x, y, c);
                break;
            }
            default: throw new CommandException($"{F("op")}: '{name}' must be one of {string.Join(", ", Names)}.");
        }
    }
}

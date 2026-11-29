using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Tiles;

/// <summary>
/// Makes the transition tiles between two terrains by itself, so painting grass next to dirt needs no drawing along the border.
/// Sixteen tiles, one for every combination of which of a tile's four corners belong to the upper terrain (index = TL*8 + TR*4 + BL*2 + BR).
/// Each is the two terrains' own tiles joined along a soft, slightly wobbly line with a darker rim on the upper terrain.
/// Neighbouring tiles agree along their shared edge, so there are no seams. The same inputs always give the same pixels.
/// </summary>
public static class AutoEdges
{
    public static string EdgeName(string terrain, int index) => $"{terrain}_edge_{index}";

    /// <summary>Looks per transition tile: the tile itself plus extra variants, so a long border does not repeat every tile.</summary>
    public const int Variants = 3;
    public static string EdgeName(string terrain, int index, int variant) => variant == 0 ? EdgeName(terrain, index) : $"{terrain}_edge_{index}_v{variant}";
    public static List<string> AltNames(string terrain) => [.. Enumerable.Range(1, 14).SelectMany(i => Enumerable.Range(1, Variants - 1).Select(v => EdgeName(terrain, i, v)))];

    // a small periodic wobble of at most one pixel, zero at both tile edges so neighbouring tiles meet
    private static readonly int[] Wob = [0, 0, 1, 1, 1, 0, 0, -1, -1, 0, 1, 1, 0, -1, 0, 0];
    private static int Wobble(int i, int T, int shift) => i > 0 && i < T - 1 ? Wob[(i + shift) % 16] : 0;

    public static List<TileImage> Build(Project p, TilesetFile ts, TerrainDef over, TerrainDef under)
    {
        int T = ts.TileSize; var theme = p.Theme; var images = new List<TileImage>();
        var overTiles = over.Base.Select(n => Flat(p, ts, n)).ToList(); var underTiles = under.Base.Select(n => Flat(p, ts, n)).ToList();
        int ms = ts.Tiles.Find(t => t.Name == over.Base[0])?.Ms ?? ts.Tiles.Find(t => t.Name == under.Base[0])?.Ms ?? 100;
        if (overTiles.Count == 0 || underTiles.Count == 0) throw new CommandException("edges: both terrains need at least one tile.");
        uint seed = Hash((uint)over.Id.GetHashCode32(), (uint)under.Id.GetHashCode32(), 7);
        for (int variant = 0; variant < Variants; variant++)
            for (int idx = 1; idx <= 14; idx++)
            {
                var aFrames = overTiles[(idx + variant) % overTiles.Count]; var bFrames = underTiles[(idx + variant) % underTiles.Count];
                bool tl = (idx & 8) != 0, tr = (idx & 4) != 0, bl = (idx & 2) != 0, br = (idx & 1) != 0;
                int sx = (int)(Hash(seed, (uint)idx, (uint)variant) % 16), sy = (int)(Hash(seed, (uint)idx, (uint)variant + 11) % 16);
                var isOver = new bool[T * T];
                for (int y = 0; y < T; y++)
                    for (int x = 0; x < T; x++)
                    {
                        double u = Math.Clamp((x + 0.5 + Wobble(y, T, sx)) / T, 0, 1), v = Math.Clamp((y + 0.5 + Wobble(x, T, sy)) / T, 0, 1);
                        double su = u * u * (3 - 2 * u), sv = v * v * (3 - 2 * v);
                        double f = ((tl ? 1 - su : 0) + (tr ? su : 0)) * (1 - sv) + ((bl ? 1 - su : 0) + (br ? su : 0)) * sv;
                        isOver[y * T + x] = f > 0.5 || (f == 0.5 && x < T / 2);
                    }
                // sampling beyond the tile clamps to its border, so rims and shading do not appear along tile seams
                bool Ext(int x, int y) => isOver[Math.Clamp(y, 0, T - 1) * T + Math.Clamp(x, 0, T - 1)];
                int nf = Math.Max(aFrames.Count, bFrames.Count); var frames = new List<string?[]>();
                for (int fr = 0; fr < nf; fr++)
                {
                var a = aFrames[fr % aFrames.Count]; var b = bFrames[fr % bFrames.Count];
                var px = new string?[T * T];
                for (int y = 0; y < T; y++)
                    for (int x = 0; x < T; x++)
                    {
                        int i = y * T + x; bool me = isOver[i];
                        bool next = Ext(x + 1, y) != me || Ext(x - 1, y) != me || Ext(x, y + 1) != me || Ext(x, y - 1) != me;
                        if (!me) { px[i] = next && b[i] != null ? Shift(theme, under.Material, b[i]!, -1) : b[i]; continue; }     // the lower terrain's rim against the bank
                        string? c = a[i]; if (c == null) continue;
                        bool rim = next || !Ext(x + 1, y + 1) || !Ext(x - 1, y - 1) || !Ext(x + 1, y - 1) || !Ext(x - 1, y + 1);
                        if (rim || !Ext(x, y - 2)) c = Shift(theme, over.Material, c, -1);      // dark rim, and a shadow along the top edge
                        else if (!Ext(x, y + 2)) c = Shift(theme, over.Material, c, +1);        // a highlight along the bottom edge
                        px[i] = c;
                    }
                frames.Add(px);
                }
                images.Add(new TileImage(EdgeName(over.Id, idx, variant), frames, ms));
            }
        return images;
    }

    /// <summary>The tile's pixels per frame (one entry for a still tile).</summary>
    private static List<string?[]> Flat(Project p, TilesetFile ts, string name)
    {
        var tile = ts.Tiles.Find(t => t.Name == name) ?? throw new CommandException($"tiles: '{name}' is not in tileset '{ts.Id}'.");
        var doc = p.Documents.TryGetValue(ts.Id, out var d) ? d : throw new CommandException($"tileset '{ts.Id}' has no art.");
        return tile.Frames.Select(f => TilesetOps.FromDocument(doc, name, f, 1).Frames[0]).ToList();
    }

    /// <summary>The colour one step darker (-1) or lighter (+1) in the terrain's material ramp; the same colour if the ramp has no such step.</summary>
    private static string Shift(Theme t, string material, string id, int by)
    {
        var ramp = t.Materials.Contains(material) ? t.Ramp(material) : null; int k = ramp == null ? -1 : ramp.ToList().IndexOf(id);
        if (k >= 0) return ramp![Math.Clamp(k + by, 0, ramp.Count - 1)];
        int dot = id.LastIndexOf('.'); if (dot < 0 || !int.TryParse(id[(dot + 1)..], out int level)) return id;
        string other = id[..dot] + "." + (level + by); return level + by >= 0 && t.Has(other) ? other : id;
    }

    private static uint Hash(uint a, uint b, uint c) { uint h = a * 374761393u ^ b * 668265263u ^ c * 2246822519u; h = (h ^ (h >> 13)) * 1274126177u; return h ^ (h >> 16); }
    private static int GetHashCode32(this string s) { uint h = 2166136261; foreach (char c in s) h = (h ^ c) * 16777619; return (int)h; }
}

/// <summary>Terrains: named ground types the map editor paints. Built from tiles, with their transitions made automatically.</summary>
public static class TerrainOps
{
    /// <summary>Problems with a choice of tiles for one terrain: empty tiles, animated tiles, tiles that look like different ground.</summary>
    public static List<string> Check(Project p, TilesetFile ts, IEnumerable<string> tiles)
    {
        var problems = new List<string>(); var means = new List<(string Name, double R, double G, double B)>();
        p.Documents.TryGetValue(ts.Id, out var doc);
        foreach (var name in tiles)
        {
            var t = ts.Tiles.Find(x => x.Name == name); if (t == null || doc == null) { problems.Add($"'{name}' is not in this tileset."); continue; }
            if (t.Frames.Count == 16) { problems.Add($"'{name}' has 16 frames, which looks like an edge sheet rather than a ground tile. Use Edges... for those."); continue; }
            var px = TilesetOps.FromDocument(doc, name, t.Frames[0], 1).Frames[0]; var opaque = px.Where(c => c != null).Select(c => p.Theme.Resolve(c!)).ToList();
            if (opaque.Count < px.Length * 0.9) { problems.Add($"'{name}' is empty or mostly transparent; ground tiles must fill the whole tile."); continue; }
            means.Add((name, opaque.Average(c => (double)c.R), opaque.Average(c => (double)c.G), opaque.Average(c => (double)c.B)));
        }
        if (means.Count > 1)
        {
            var first = means[0];
            foreach (var m in means.Skip(1)) if (Math.Sqrt((m.R - first.R) * (m.R - first.R) + (m.G - first.G) * (m.G - first.G) + (m.B - first.B) * (m.B - first.B)) > 55)
                problems.Add($"'{m.Name}' looks like a different kind of ground from '{first.Name}' (different colour). A terrain should be variants of one thing, e.g. four grass tiles.");
        }
        return problems;
    }

    private static TerrainDef? LowestBelow(TilesetFile ts, int priority, string exceptId) =>
        ts.Terrains.Where(t => t.Id != exceptId && t.Base.Count > 0 && t.Priority < priority).OrderBy(t => t.Priority).FirstOrDefault();

    /// <summary>
    /// Makes or updates a terrain from tiles. If the tileset already has a terrain underneath, the transition tiles are made too, so the map
    /// editor blends the two wherever they touch. One undo step.
    /// </summary>
    public static Command MakeTerrain(Project p, string tilesetId, string terrainId, string material, bool solid, IReadOnlyList<string> baseTiles, bool autoEdges = true)
    {
        var ts = p.Tilesets.TryGetValue(tilesetId, out var t0) ? t0 : throw new CommandException($"tilesetId: tileset '{tilesetId}' does not exist.");
        Ids.Require(terrainId, "terrain");
        if (!p.Theme.File.Ramps.ContainsKey(material)) throw new CommandException($"material: '{material}' is not in theme '{p.Theme.Id}'. Materials: {string.Join(", ", p.Theme.Materials)}.");
        if (baseTiles.Count == 0) throw new CommandException("tiles: pick at least one tile for the terrain.");
        var bad = Check(p, ts, baseTiles).Where(x => !x.Contains("different kind")).ToList();
        if (bad.Count > 0) throw new CommandException(bad[0]);
        if (ts.Cliffs.Any(c => c.Id == terrainId)) throw new CommandException($"terrain: '{terrainId}' is already a cliff set.");

        var existing = ts.Terrains.Find(x => x.Id == terrainId);
        int priority = existing?.Priority ?? (ts.Terrains.Count == 0 ? 0 : ts.Terrains.Max(x => x.Priority) + 1);
        var under = LowestBelow(ts, priority, terrainId);
        var draft = new TerrainDef { Id = terrainId, Material = material, Priority = priority, Base = baseTiles.ToList(), Collision = solid ? "full" : "none" };
        List<TileImage> images = [];
        if (under != null && autoEdges) images = AutoEdges.Build(p, ts, draft, under);
        return new UpsertTilesCommand(tilesetId, ts.TileSize, images, meta =>
        {
            var d = meta.Terrains.Find(x => x.Id == terrainId);
            if (d == null) { d = new TerrainDef { Id = terrainId, Priority = priority }; meta.Terrains.Add(d); }
            d.Material = material; d.Base = baseTiles.ToList(); d.Collision = solid ? "full" : "none";
            if (under != null && autoEdges)
            {
                d.Over = [under.Id];
                d.Edges = ["", .. Enumerable.Range(1, 14).Select(i => AutoEdges.EdgeName(terrainId, i)), baseTiles[0]];
                d.Alts = AutoEdges.AltNames(terrainId);
            }
        });
    }

    /// <summary>Makes the transition tiles again (after the terrain's or the underlying terrain's tiles changed).</summary>
    public static Command RebuildEdges(Project p, string tilesetId, string terrainId)
    {
        var ts = p.Tilesets[tilesetId]; var t = ts.Terrains.Find(x => x.Id == terrainId) ?? throw new CommandException($"terrain: '{terrainId}' does not exist in '{tilesetId}'.");
        return MakeTerrain(p, tilesetId, terrainId, t.Material, t.Collision == "full", t.Base);
    }

    /// <summary>Uses a document with 16 frames (frame number = corner combination, frame 0 empty) as the terrain's transition tiles instead of the automatic ones.</summary>
    public static Command SetEdgesFromDocument(Project p, string tilesetId, string terrainId, string documentId)
    {
        var ts = p.Tilesets[tilesetId]; var t = ts.Terrains.Find(x => x.Id == terrainId) ?? throw new CommandException($"terrain: '{terrainId}' does not exist in '{tilesetId}'.");
        var d = p.Documents.TryGetValue(documentId, out var dd) ? dd : throw new CommandException($"document: '{documentId}' does not exist.");
        if (d.FrameCount != 16 || d.Width != ts.TileSize || d.Height != ts.TileSize) throw new CommandException($"document: '{documentId}' must have exactly 16 frames of {ts.TileSize}x{ts.TileSize} (one per corner combination).");
        var under = LowestBelow(ts, t.Priority, terrainId) ?? throw new CommandException("edges: this is the lowest terrain, so there is nothing for it to blend into.");
        var images = Enumerable.Range(1, 14).Select(i => new TileImage(AutoEdges.EdgeName(terrainId, i), TilesetOps.FromDocument(d, "x", i, 1).Frames, 100, documentId)).ToList();
        return new UpsertTilesCommand(tilesetId, ts.TileSize, images, meta =>
        {
            var m = meta.Terrains.Find(x => x.Id == terrainId)!; m.Over = [under.Id];
            m.Edges = ["", .. Enumerable.Range(1, 14).Select(i => AutoEdges.EdgeName(terrainId, i)), t.Base[0]]; m.Alts = null;
        });
    }
}

/// <summary>Removes a terrain and the transition tiles that were made for it. Refused while a map is painted with it.</summary>
public sealed class RemoveTerrainCommand(string tilesetId, string terrainId) : Command
{
    private string? _old;
    public override string Name => $"Remove terrain {terrainId}";
    public override string? DocumentId => tilesetId;
    public override void Validate(Project p)
    {
        var ts = p.Tilesets.TryGetValue(tilesetId, out var t) ? t : throw new CommandException($"tilesetId: tileset '{tilesetId}' does not exist.");
        if (!ts.Terrains.Any(x => x.Id == terrainId)) throw new CommandException($"terrain: '{terrainId}' does not exist in '{tilesetId}'.");
        var users = p.Maps.Values.Where(m => m.Terrain.Rows.Any(r => r.Any(ch => m.Terrain.Legend.TryGetValue(ch.ToString(), out var tt) && tt == terrainId))).Select(m => m.Id).ToList();
        if (users.Count > 0) throw new CommandException($"terrain: maps are still painted with '{terrainId}': {string.Join(", ", users)}. Repaint those areas first.");
        var over = ts.Terrains.Where(x => x.Over?.Contains(terrainId) == true).Select(x => x.Id).ToList();
        if (over.Count > 0) throw new CommandException($"terrain: '{string.Join("', '", over)}' blends into '{terrainId}'. Remove that terrain first.");
    }
    public override void Apply(Project p)
    {
        var ts = p.Tilesets[tilesetId]; _old = System.Text.Json.JsonSerializer.Serialize(ts, GsJson.Options);
        ts.Terrains.RemoveAll(x => x.Id == terrainId);
        ts.Tiles.RemoveAll(x => x.Name.StartsWith(terrainId + "_edge_"));
    }
    public override void Undo(Project p) => p.Tilesets[tilesetId] = GsJson.Read<TilesetFile>(System.Text.Encoding.UTF8.GetBytes(_old!), "tileset", 1, "snapshot");
}

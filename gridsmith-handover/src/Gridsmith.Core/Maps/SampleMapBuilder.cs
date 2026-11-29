using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Maps;

/// <summary>
/// Lays a generated set out as a small forest map to show it in use: a wandering path, a pond, a cliff, a border of trees,
/// and scattered rocks and plants kept apart by spacing rules. The same seed always makes the same map.
/// </summary>
public static class SampleMapBuilder
{
    public static readonly string[] Features = ["path", "pond", "forest_border", "clearing", "cliff", "plants", "reference"];

    public static MapFile Build(Project p, string tilesetId, string mapId, int w, int h, long seed, IEnumerable<string>? features = null)
    {
        var ts = p.Tilesets.TryGetValue(tilesetId, out var t) ? t : throw new CommandException($"tilesetId: tileset '{tilesetId}' does not exist.");
        var feats = (features ?? Features.Where(f => f != "reference")).ToHashSet();
        if (feats.Contains("reference")) return ReferenceScene.Build(p, tilesetId, mapId, seed);
        foreach (var f in feats) if (!Features.Contains(f)) throw new CommandException($"features: '{f}' must be one of {string.Join(", ", Features)}.");
        if (w < 8 || h < 6 || w > 128 || h > 128) throw new CommandException($"size: {w}x{h} must be at least 8x6 and at most 128x128.");
        var terr = ts.Terrains.OrderBy(x => x.Priority).ToList();
        if (terr.Count == 0) throw new CommandException("tileset: it has no terrains yet. Generate the set first.");
        var rng = new Pcg32((ulong)seed);
        var m = new MapFile { Id = mapId, Name = mapId, Size = [w, h], TileSize = ts.TileSize, Tilesets = [tilesetId], Seed = seed };
        string baseT = terr[0].Id; char bc = MapOps.LegendChar(m, baseT);
        for (int y = 0; y < h; y++) m.Terrain.Rows.Add(new string(bc, w));
        m.Layers.Add(new MapLayer { Id = "ground", Kind = "ground" }); m.Layers.Add(new MapLayer { Id = "ground_detail", Kind = "ground_detail" });
        m.Layers.Add(new MapLayer { Id = "overhead", Kind = "overhead" }); m.Layers.Add(new MapLayer { Id = "collision", Kind = "collision" });
        TerrainDef? Get(string id) => terr.Find(x => x.Id == id);
        var occupied = new bool[w, h];                        // cells taken by objects or kept clear
        char Cell(int x, int y) => m.Terrain.Rows[y][x];

        // forest floor under the trees, if the set has it
        var floor = Get("forest_floor");
        if (floor != null && feats.Contains("forest_border"))
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                if (x < 4 || y < 3 || x >= w - 4 || y >= h - 2) MapOps.SetCell(m, x, y, MapOps.LegendChar(m, floor.Id));
        // cliff: a raised block in the north-east corner of the interior
        var cliff = ts.Cliffs.FirstOrDefault();
        if (cliff != null && feats.Contains("cliff") && w >= 14 && h >= 10)
        {
            int cx = w - 9, cy = 3, cw = 5, ch = 3; char cc = MapOps.LegendChar(m, cliff.Id);
            for (int y = cy; y < cy + ch; y++) for (int x = cx; x < cx + cw; x++) { MapOps.SetCell(m, x, y, cc); occupied[x, y] = true; }
            for (int k = 0; k < cliff.FaceHeight; k++) for (int x = cx; x < cx + cw; x++) if (cy + ch + k < h) occupied[x, cy + ch + k] = true;
        }
        // pond: a blob of shallow water with a deep middle
        var shallow = Get("shallow_water") ?? terr.FirstOrDefault(x => x.Material == "water");
        if (shallow != null && feats.Contains("pond"))
        {
            int px = w / 4 + rng.NextInt(-1, 1), py = h * 2 / 3 + rng.NextInt(-1, 0), rx = Math.Max(2, w / 9), ry = Math.Max(2, h / 7);
            var deep = Get("deep_water");
            for (int y = py - ry; y <= py + ry; y++) for (int x = px - rx; x <= px + rx; x++)
            {
                if (x < 5 || y < 4 || x >= w - 5 || y >= h - 3) continue;
                double d = Math.Pow((x - px) / (double)rx, 2) + Math.Pow((y - py) / (double)ry, 2) + (rng.NextDouble() - 0.5) * 0.35;
                if (d <= 1.0) { bool core = d < 0.3 && deep != null; MapOps.SetCell(m, x, y, MapOps.LegendChar(m, core ? deep!.Id : shallow.Id)); occupied[x, y] = true; }
            }
        }
        // path: a wandering line from the west edge to the east edge
        var path = Get("dirt_path");
        var pathCells = new List<(int X, int Y)>();
        if (path != null && feats.Contains("path"))
        {
            int y = h / 2 + rng.NextInt(-1, 1); char pc = MapOps.LegendChar(m, path.Id);
            for (int x = 0; x < w; x++)
            {
                if (rng.NextInt(0, 3) == 0) y = Math.Clamp(y + rng.NextInt(-1, 1), 3, h - 4);
                if (Cell(x, y) != MapOps.LegendChar(m, shallow?.Id ?? "") || shallow == null) { MapOps.SetCell(m, x, y, pc); pathCells.Add((x, y)); }
                if (x % 3 == 0 && y + 1 < h - 2 && Cell(x, y + 1) != (shallow == null ? '\0' : MapOps.LegendChar(m, shallow.Id))) MapOps.SetCell(m, x, y + 1, pc);
            }
        }
        // clearing: keep the centre free of objects
        int clx = w / 2, cly = h / 2, clr = feats.Contains("clearing") ? Math.Max(2, Math.Min(w, h) / 6) : 0;
        bool Clear(int x, int y) => clr > 0 && Math.Abs(x - clx) <= clr && Math.Abs(y - cly) <= clr / 2 + 1;

        // objects
        var objs = ts.Objects;
        bool Walkable(int x, int y) { var tid = m.Terrain.Legend.GetValueOrDefault(Cell(x, y).ToString(), ""); var td = Get(tid); return td == null ? false : td.Collision != "full" && tid != (path?.Id ?? "~"); }
        bool Place(ObjectDef? o, int cellX, int cellY, int pad = 1)
        {
            if (o == null) return false; int fx = Math.Max(1, o.Footprint[0]), fy = Math.Max(1, o.Footprint[1]);
            int x0 = cellX - fx / 2, y0 = cellY - fy + 1;
            for (int y = y0 - pad; y < y0 + fy + pad; y++) for (int x = x0 - pad; x < x0 + fx + pad; x++)
                if (x >= 0 && y >= 0 && x < w && y < h && occupied[x, y]) return false;
            for (int y = Math.Max(0, y0); y < Math.Min(h, y0 + fy); y++) for (int x = Math.Max(0, x0); x < Math.Min(w, x0 + fx); x++) { if (!Walkable(x, y)) return false; }
            for (int y = Math.Max(0, y0); y < Math.Min(h, y0 + fy); y++) for (int x = Math.Max(0, x0); x < Math.Min(w, x0 + fx); x++) occupied[x, y] = true;
            m.Objects.Add(new MapObject { Id = $"{o.Id}_{m.Objects.Count + 1}", Asset = o.Id, At = [cellX * ts.TileSize + ts.TileSize / 2, (cellY + 1) * ts.TileSize - 1], FlipX = rng.NextInt(0, 1) == 1 && o.Id.Contains("rock") ? true : null });
            return true;
        }
        ObjectDef? Pick(params string[] prefixes)
        {
            var c = objs.Where(o => prefixes.Any(pr => o.Id == pr || o.Id.StartsWith(pr + "_") && o.Id[(pr.Length + 1)..].All(char.IsDigit))).ToList();
            return c.Count == 0 ? null : c[rng.NextInt(0, c.Count - 1)];
        }
        // keep path cells free
        foreach (var (x, y) in pathCells) occupied[x, y] = true;

        if (feats.Contains("forest_border"))
        {
            for (int attempt = 0; attempt < w * h * 3; attempt++)
            {
                int x = rng.NextInt(0, w - 1), y = rng.NextInt(1, h - 1);
                bool border = x < 3 || x >= w - 3 || y < 3 || y >= h - 2; if (!border || Clear(x, y)) continue;
                var o = rng.NextInt(0, 2) switch { 0 => Pick("oak_large", "oak_small"), 1 => Pick("pine_large", "pine_small"), _ => Pick("birch_large", "birch_small", "oak_large") };
                Place(o, x, y, 0);
            }
            var canopy = ts.Tiles.Where(tl => tl.Name.StartsWith("canopy_border")).ToList(); var overhead = m.Layers.First(l => l.Id == "overhead"); overhead.Tiles = [];
            if (canopy.Count > 0) for (int x = 0; x < w; x++) overhead.Tiles.Add(new MapTile { X = x, Y = 0, Tile = canopy[(int)(MapRenderer.Hash(x, 0, seed) % (uint)canopy.Count)].Name });
        }
        // interior trees (a few), rocks, stumps, logs
        for (int attempt = 0; attempt < 400; attempt++)
        {
            int x = rng.NextInt(2, w - 3), y = rng.NextInt(3, h - 2); if (Clear(x, y)) continue;
            var o = Pick("oak_large", "pine_large", "birch_large"); if (m.Objects.Count(q => q.Asset.StartsWith("oak") || q.Asset.StartsWith("pine") || q.Asset.StartsWith("birch")) < Math.Max(4, w * h / 60)) Place(o, x, y, 1);
        }
        foreach (var kind in new[] { new[] { "rock_large", "rock_medium" }, new[] { "rock_small" }, new[] { "stump" }, new[] { "fallen_log" }, new[] { "signpost" }, new[] { "fence" }, new[] { "campfire" } })
        {
            int want = kind[0] is "rock_small" ? 4 : kind[0] is "campfire" or "signpost" ? 1 : 2;
            for (int attempt = 0; attempt < 120 && want > 0; attempt++)
            {
                int x = rng.NextInt(2, w - 3), y = rng.NextInt(3, h - 2);
                if (kind[0] is "campfire" or "signpost") { x = clx + rng.NextInt(-clr, clr); y = cly + rng.NextInt(-1, 1); if (x < 1 || y < 1 || x >= w - 1 || y >= h - 1) continue; }
                else if (Clear(x, y)) continue;
                if (Place(Pick(kind), x, y, 1)) want--;
            }
        }
        if (feats.Contains("plants"))
            foreach (var kind in new[] { "bush", "bush_berry", "tall_grass", "flowers", "fern", "mushrooms" })
                for (int k = 0, want = kind is "bush" ? 4 : kind is "bush_berry" ? 2 : 6; k < 200 && want > 0; k++)
                {
                    int x = rng.NextInt(1, w - 2), y = rng.NextInt(2, h - 2);
                    if (Place(Pick(kind), x, y, 0)) want--;
                }
        // reeds and lily pads on the shore and water
        if (shallow != null && feats.Contains("pond"))
        {
            char sc = MapOps.LegendChar(m, shallow.Id);
            for (int attempt = 0; attempt < 200 && m.Objects.Count(q => q.Asset == "reeds" || q.Asset == "lily_pads") < 4; attempt++)
            {
                int x = rng.NextInt(1, w - 2), y = rng.NextInt(2, h - 2); var o = Pick(rng.NextInt(0, 1) == 0 ? "reeds" : "lily_pads"); if (o == null || Cell(x, y) != sc) continue;
                m.Objects.Add(new MapObject { Id = $"{o.Id}_{m.Objects.Count + 1}", Asset = o.Id, At = [x * ts.TileSize + ts.TileSize / 2, (y + 1) * ts.TileSize - 1] });
            }
        }
        // spawn in the clearing, exit at the east end of the path
        m.Markers.Add(new MapMarker { Id = "start", Type = "spawn", At = [clx * ts.TileSize + ts.TileSize / 2, cly * ts.TileSize + ts.TileSize / 2] });
        (int X, int Y) east = pathCells.Count > 0 ? pathCells[^1] : (w - 1, h / 2);
        m.Markers.Add(new MapMarker { Id = "east", Type = "exit", Area = [(w - 1) * ts.TileSize, east.Y * ts.TileSize, ts.TileSize, ts.TileSize], Properties = new() { ["to"] = System.Text.Json.JsonSerializer.SerializeToElement("village"), ["marker"] = System.Text.Json.JsonSerializer.SerializeToElement("west") } });
        if (feats.Contains("clearing")) m.Markers.Add(new MapMarker { Id = "forest_fight", Type = "encounter", Area = [(clx - 2) * ts.TileSize, (cly - 1) * ts.TileSize, 4 * ts.TileSize, 2 * ts.TileSize], Properties = new() { ["background"] = System.Text.Json.JsonSerializer.SerializeToElement("forest_day") } });
        return m;
    }
}

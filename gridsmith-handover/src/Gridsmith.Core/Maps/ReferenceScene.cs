using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Maps;

/// <summary>
/// The approved forest scene (reference/forest/forest.py: 480x270, a wandering path with a branch, a pond with lily pads, a dense border of oaks and pines,
/// rocks, bushes, a log, a stump, mushrooms, tall grass and flowers) laid out on a map from a generated set. It is the yardstick for the set:
/// a set that can make this map, and have it look like the reference, is complete enough.
/// </summary>
public static class ReferenceScene
{
    public static MapFile Build(Project p, string tilesetId, string mapId, long seed = 4)
    {
        var ts = p.Tilesets.TryGetValue(tilesetId, out var t) ? t : throw new CommandException($"tilesetId: tileset '{tilesetId}' does not exist.");
        var terr = ts.Terrains.OrderBy(x => x.Priority).ToList();
        var grass = terr.FirstOrDefault(x => x.Id == "grass") ?? terr.FirstOrDefault() ?? throw new CommandException("tileset: it has no terrains yet. Generate the set first.");
        var dirt = terr.FirstOrDefault(x => x.Id == "dirt_path"); var water = terr.FirstOrDefault(x => x.Id == "shallow_water"); var deep = terr.FirstOrDefault(x => x.Id == "deep_water");
        const int W = 30, H = 17; int T = ts.TileSize;
        var m = new MapFile { Id = mapId, Name = mapId, Size = [W, H], TileSize = T, Tilesets = [tilesetId], Seed = seed };
        char gc = MapOps.LegendChar(m, grass.Id), pc = dirt != null ? MapOps.LegendChar(m, dirt.Id) : gc, wc = water != null ? MapOps.LegendChar(m, water.Id) : gc, dc = deep != null ? MapOps.LegendChar(m, deep.Id) : wc;
        foreach (var k in new[] { "ground", "ground_detail", "overhead", "collision" }) m.Layers.Add(new MapLayer { Id = k, Kind = k });

        double PathY(double x) => 9.3 + 1.7 * Math.Sin(x * 0.28 + 0.6);
        bool Pond(int x, int y) => Math.Pow((x - 23.2) / 4.6, 2) + Math.Pow((y - 10.6) / 3.1, 2) <= 1 || Math.Pow((x - 25.8) / 2.6, 2) + Math.Pow((y - 12.2) / 2.2, 2) <= 1;
        bool OnPath(int x, int y)
        {
            double c = PathY(x);
            return (x <= 17 && Math.Abs(y - c) <= 1.1) || (x is >= 13 and <= 15 && y <= c) || (x is >= 16 and <= 19 && Math.Abs(y - (PathY(17) - (x - 17) * 0.6)) <= 1.0);
        }
        for (int y = 0; y < H; y++)
        {
            var row = new char[W];
            for (int x = 0; x < W; x++) row[x] = Pond(x, y) ? (Pond(x - 1, y) && Pond(x + 1, y) && Pond(x, y - 1) && Pond(x, y + 1) ? dc : wc) : OnPath(x, y) ? pc : gc;
            m.Terrain.Rows.Add(new string(row));
        }

        var rng = new Pcg32((ulong)seed);
        ObjectDef? Obj(string id) => ts.Objects.Find(o => o.Id == id);
        string? Variant(string stem, int k) { var all = ts.Objects.Where(o => o.Id.StartsWith(stem + "_") && o.Id[(stem.Length + 1)..].All(char.IsDigit)).Select(o => o.Id).OrderBy(x => x, StringComparer.Ordinal).ToList(); return all.Count == 0 ? (Obj(stem) != null ? stem : null) : all[((k % all.Count) + all.Count) % all.Count]; }
        void Place(string? id, int x, int y)
        {
            if (id == null || Obj(id) == null) return;
            m.Objects.Add(new MapObject { Id = $"{id}_{m.Objects.Count + 1}", Asset = id, At = [x, y - 1] });
        }
        string? Oak(int k) => Variant("oak_large", k); string? Pine(int k) => Variant("pine_large", k); string? Sap() => Variant("pine_small", 0);
        string? Mix(int k, bool pineFirst) => (k + (pineFirst ? 1 : 0)) % 2 == 0 ? Oak(k) : Pine(k);

        // forest border: a back row, a front row, then the hand-placed trees at the sides and corners
        for (int x = 4; x < 490; x += 27) { if (x is > 190 and < 250) continue; Place(Mix(rng.NextInt(0, 99), false), x + rng.NextInt(-4, 4), 30 + rng.NextInt(-4, 4)); }
        for (int x = 16; x < 490; x += 31) { if (x is > 185 and < 255) continue; Place(Mix(rng.NextInt(0, 99), true), x + rng.NextInt(-5, 5), 54 + rng.NextInt(-5, 5)); }
        foreach (var (x, y, kind, k) in new (int, int, char, int)[] {
            (10, 92, 'o', 0), (36, 116, 'p', 0), (8, 142, 'o', 2), (470, 96, 'p', 1), (450, 122, 'o', 1), (472, 150, 'p', 0),
            (8, 232, 'o', 1), (40, 258, 'p', 1), (10, 288, 'o', 0), (66, 292, 'o', 2), (470, 236, 'o', 0), (446, 276, 'p', 0), (478, 292, 'o', 2), (408, 292, 'p', 1),
            (112, 100, 'o', 1), (296, 98, 'o', 0), (168, 248, 'o', 2), (262, 266, 'p', 0), (330, 98, 's', 0), (134, 252, 's', 0), (76, 110, 's', 0) })
            Place(kind == 'o' ? Oak(k) : kind == 'p' ? Pine(k) : Sap(), x, y);

        string? Rock(int size) => size >= 24 ? Variant("rock_large", 0) : size >= 14 ? Variant("rock_medium", 0) : Variant("rock_small", 0);
        foreach (var (x, y, size) in new[] { (150, 112, 26), (172, 116, 13), (432, 212, 32), (300, 238, 18), (318, 242, 9), (98, 214, 22), (398, 138, 12) }) Place(Rock(size), x, y);
        int b = 0;
        foreach (var (x, y, berries) in new[] { (80, 128, false), (100, 132, true), (270, 102, false), (420, 100, true), (226, 246, false), (66, 214, true), (378, 252, false), (54, 98, false) })
            Place(berries ? Variant("bush_berry", b++) : Variant("bush", b++), x, y);
        Place(Variant("fallen_log", 0), 130, 222); Place(Variant("stump", 0), 270, 222);
        foreach (var (x, y) in new[] { (120, 230), (66, 136), (286, 226) }) Place(Variant("mushrooms", x), x, y);
        foreach (var (cx, cy, n) in new[] { (296, 168, 5), (446, 186, 6), (190, 226, 4), (60, 168, 5), (352, 112, 3) })
            for (int i = 0; i < n; i++) Place(Variant("tall_grass", rng.NextInt(0, 9)), cx + rng.NextInt(-18, 18), cy + rng.NextInt(-8, 10));
        int f = 0;
        foreach (var (x, y) in new[] { (124, 120), (138, 128), (250, 106), (262, 112), (86, 190), (96, 196), (214, 208), (344, 246), (358, 238), (180, 128), (40, 188) }) Place(Variant("flowers", f++), x, y);
        foreach (var (x, y) in new[] { (356, 168), (368, 180), (398, 158), (404, 186) }) Place(Variant("lily_pads", x), x, y + 4);
        m.Markers.Add(new MapMarker { Id = "start", Type = "spawn", At = [216, 168] });
        return m;
    }
}

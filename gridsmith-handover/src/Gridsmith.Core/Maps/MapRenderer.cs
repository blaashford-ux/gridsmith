using Gridsmith.Core.Conversion;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Maps;

/// <summary>Tile and object art of a project's tilesets, as RGBA, looked up by name.</summary>
public sealed class TileArt
{
    private readonly Project _p;
    private readonly Dictionary<(string Tileset, int Frame), byte[]> _frames = new();
    public TileArt(Project p) { _p = p; }

    public TileDef? Tile(string name, out string tilesetId)
    {
        foreach (var (id, t) in _p.Tilesets) { var d = t.Tiles.Find(x => x.Name == name); if (d != null) { tilesetId = id; return d; } }
        tilesetId = ""; return null;
    }

    public byte[]? Rgba(string tileName, int animFrame)
    {
        var def = Tile(tileName, out var ts); if (def == null || def.Frames.Count == 0) return null;
        int f = def.Frames[animFrame % def.Frames.Count];
        if (_frames.TryGetValue((ts, f), out var hit)) return hit;
        return _frames[(ts, f)] = Compositor.Render(_p.Documents[ts], f, _p.Theme, null, _p);
    }
}

public sealed class MapRender
{
    public int W { get; init; }
    public int H { get; init; }
    public byte[] Rgba { get; init; } = [];
    public bool[] Blocked { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
}

/// <summary>
/// Which tile goes where, before any pixels or gids: the ground, each terrain's display layer (offset half a tile, (w+1) x (h+1)),
/// the walls layer (cliff tops and faces) and the hand-placed layers. The renderer and the Tiled exporter both read this, so they cannot disagree.
/// </summary>
public sealed class MapLayers
{
    public int W, H;
    public string?[] Ground = [];
    public List<(string TerrainId, string?[] Tiles)> Display = [];
    public string?[] Walls = [];
    public Dictionary<string, string?[]> Hand = new();
    public bool[] Blocked = [];
    public List<string> Warnings = [];

    private static string PickEdge(TerrainDef t, int idx, int i, int j, long seed)
    {
        string e = t.Edges![idx]; if (t.Alts == null || e.Length == 0) return e;
        var all = new List<string> { e }; foreach (var a in t.Alts) if (a.StartsWith(e + "_v")) all.Add(a);
        return all[(int)(Hash(i, j, seed + 13) % (uint)all.Count)];
    }

    public static uint Hash(int x, int y, long seed)
    {
        uint h = (uint)(x * 374761393) ^ (uint)(y * 668265263) ^ (uint)seed * 2246822519u; h = (h ^ (h >> 13)) * 1274126177u; return h ^ (h >> 16);
    }

    public static string[,] Cells(MapFile m)
    {
        int w = m.Size[0], h = m.Size[1]; var g = new string[w, h];
        for (int y = 0; y < h; y++)
        {
            string row = y < m.Terrain.Rows.Count ? m.Terrain.Rows[y] : "";
            for (int x = 0; x < w; x++) g[x, y] = x < row.Length && m.Terrain.Legend.TryGetValue(row[x].ToString(), out var t) ? t : "";
        }
        return g;
    }

    public static MapLayers Compute(Project p, MapFile m)
    {
        int w = m.Size[0], h = m.Size[1]; long seed = m.Seed ?? 0;
        var L = new MapLayers { W = w, H = h, Ground = new string?[w * h], Walls = new string?[w * h], Blocked = new bool[w * h] };
        var cells = Cells(m);
        var terrains = p.Tilesets.Values.SelectMany(t => t.Terrains).GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
        var cliffs = p.Tilesets.Values.SelectMany(t => t.Cliffs).GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());
        int Pri(int x, int y) => terrains.TryGetValue(cells[x, y], out var t) ? t.Priority : -1;

        // ground: the lowest terrain's base tile under every cell; the variant comes from a hash of the cell, never a linear formula
        var lowest = terrains.Values.Where(t => t.Base.Count > 0).OrderBy(t => t.Priority).FirstOrDefault();
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            string c = cells[x, y];
            if (c.Length > 0 && !terrains.ContainsKey(c) && !cliffs.ContainsKey(c)) L.Warnings.Add($"cell ({x},{y}): terrain '{c}' is not defined in any tileset");
            if (terrains.TryGetValue(c, out var t) && t.Collision == "full") L.Blocked[y * w + x] = true;
            if (lowest != null) L.Ground[y * w + x] = lowest.Base[(int)(Hash(x, y, seed) % (uint)lowest.Base.Count)];
            // a terrain made by hand from plain tiles has no edge tiles: it shows its own tiles, with hard edges
            if (terrains.TryGetValue(c, out var flat) && flat != lowest && flat.Edges == null && flat.Base.Count > 0) L.Ground[y * w + x] = flat.Base[(int)(Hash(x, y, seed + 3) % (uint)flat.Base.Count)];
        }
        // every other terrain, lowest priority first: a full corner index shows the terrain's own base tile, anything else its edge tile
        foreach (var t in terrains.Values.Where(t => t != lowest && t.Edges != null).OrderBy(t => t.Priority))
        {
            var tiles = new string?[(w + 1) * (h + 1)]; bool any = false;
            for (int j = 0; j <= h; j++) for (int i = 0; i <= w; i++)
            {
                int idx = Autotile.CornerIndexAt(i, j, w, h, Pri, t.Priority); if (idx == 0) continue;
                string? name = idx == 15 && t.Base.Count > 0 ? t.Base[(int)(Hash(i, j, seed + 7) % (uint)t.Base.Count)] : PickEdge(t, idx, i, j, seed);
                if (string.IsNullOrEmpty(name)) continue; tiles[j * (w + 1) + i] = name; any = true;
            }
            if (any) L.Display.Add((t.Id, tiles));
        }
        // cliffs: 47 blob tops on the cell grid and a face of set height under every open south edge
        foreach (var c in cliffs.Values)
        {
            bool Same(int a, int b) => a >= 0 && b >= 0 && a < w && b < h && cells[a, b] == c.Id;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                if (!Same(x, y)) continue;
                L.Walls[y * w + x] = c.Top[Autotile.Blob47Index(Autotile.NeighbourMask(x, y, Same))]; L.Blocked[y * w + x] = true;
                if (Same(x, y + 1)) continue;
                string side = !Same(x - 1, y) && Same(x + 1, y) ? "left" : !Same(x + 1, y) && Same(x - 1, y) ? "right" : "mid";
                for (int row = 0; row < c.FaceHeight && y + 1 + row < h; row++) { L.Walls[(y + 1 + row) * w + x] = $"{c.Id}_face_{side}{row}"; L.Blocked[(y + 1 + row) * w + x] = true; }
            }
        }
        foreach (var layer in m.Layers.Where(l => l.Tiles != null && l.Kind is "ground_detail" or "walls" or "overhead"))
        {
            var a = new string?[w * h];
            foreach (var t in layer.Tiles!) if (t.X >= 0 && t.Y >= 0 && t.X < w && t.Y < h) a[t.Y * w + t.X] = t.Tile;
            L.Hand[layer.Id] = a;
        }
        return L;
    }
}

/// <summary>Draws a map to RGBA with the same layer order the exported Tiled map uses.</summary>
public static class MapRenderer
{
    public static uint Hash(int x, int y, long seed) => MapLayers.Hash(x, y, seed);
    public static string[,] Cells(MapFile m) => MapLayers.Cells(m);

    public static MapRender Render(Project p, MapFile m, int animFrame = 0, bool objects = true, TileArt? art = null, IReadOnlyList<Actor>? actors = null)
    {
        art ??= new TileArt(p);
        var L = MapLayers.Compute(p, m);
        int T = m.TileSize, w = m.Size[0], h = m.Size[1], W = w * T, H = h * T;
        var px = new byte[W * H * 4]; var res = new MapRender { W = W, H = H, Rgba = px, Blocked = L.Blocked, Warnings = L.Warnings };

        void Blit(string? name, int ox, int oy)
        {
            var tile = name == null ? null : art.Rgba(name, animFrame); if (tile == null) return;
            for (int y = 0; y < T; y++) for (int x = 0; x < T; x++)
            {
                int dx = ox + x, dy = oy + y; if (dx < 0 || dy < 0 || dx >= W || dy >= H) continue;
                int s = (y * T + x) * 4; if (tile[s + 3] == 0) continue;
                Buffer.BlockCopy(tile, s, px, (dy * W + dx) * 4, 4);
            }
        }
        for (int i = 0; i < L.Ground.Length; i++) Blit(L.Ground[i], i % w * T, i / w * T);
        foreach (var (_, tiles) in L.Display) for (int i = 0; i < tiles.Length; i++) Blit(tiles[i], i % (w + 1) * T - T / 2, i / (w + 1) * T - T / 2);
        for (int i = 0; i < L.Walls.Length; i++) Blit(L.Walls[i], i % w * T, i / w * T);
        foreach (var layer in m.Layers.Where(l => L.Hand.ContainsKey(l.Id) && l.Kind != "overhead")) for (int i = 0; i < w * h; i++) Blit(L.Hand[layer.Id][i], i % w * T, i / w * T);
        if (objects) DrawObjects(p, m, px, W, H, animFrame, res.Warnings, actors);
        foreach (var layer in m.Layers.Where(l => L.Hand.ContainsKey(l.Id) && l.Kind == "overhead")) for (int i = 0; i < w * h; i++) Blit(L.Hand[layer.Id][i], i % w * T, i / w * T);
        return res;
    }

    private static void DrawObjects(Project p, MapFile m, byte[] px, int W, int H, int animFrame, List<string> warnings, IReadOnlyList<Actor>? actors)
    {
        // soft ground shadows first, so every object stands on top of all of them
        var shade = new HashSet<(int, int)>();
        foreach (var o in m.Objects)
        {
            var (sdef, sdoc) = ObjectLookup(p, o.Asset); if (sdef == null || !ObjectOps.CastsShadow(sdef) || sdoc == null) continue;
            double rx = sdoc.Width > 16 ? sdoc.Width * 0.42 : 8, ry = Math.Max(3, rx * 0.34); int x = o.At[0], y = o.At[1];
            for (int j = (int)(y - ry - 3); j < (int)(y + ry); j++) for (int i = (int)(x - rx); i < (int)(x + rx + 4); i++)
                if (Math.Pow((i - x - 2) / rx, 2) + Math.Pow((j - y + 3) / ry, 2) <= 1) shade.Add((i, j));
        }
        foreach (var (sx, sy) in shade)
        {
            if (sx < 0 || sy < 0 || sx >= W || sy >= H) continue; int k = (sy * W + sx) * 4; if (px[k + 3] == 0) continue;
            px[k] = (byte)(px[k] * 0.70); px[k + 1] = (byte)(px[k + 1] * 0.72); px[k + 2] = (byte)(px[k + 2] * 0.78);
        }
        // objects and actors share one back-to-front order, by the height of their anchor
        var order = m.Objects.Select(o => (Key: o.At[1], Obj: (MapObject?)o, Act: (Actor?)null)).Concat((actors ?? []).Select(a => (Key: a.Y, Obj: (MapObject?)null, Act: (Actor?)a))).OrderBy(t => t.Key).ThenBy(t => t.Obj?.At[0] ?? t.Act!.X).ToList();
        foreach (var (_, o, act) in order)
        {
            if (act != null)
            {
                int ax = act.X - act.AnchorX, ay = act.Y - act.AnchorY;
                for (int y = 0; y < act.H; y++) for (int x = 0; x < act.W; x++) { int s = (y * act.W + x) * 4; if (act.Rgba[s + 3] == 0) continue; int dx = ax + x, dy = ay + y; if (dx < 0 || dy < 0 || dx >= W || dy >= H) continue; Buffer.BlockCopy(act.Rgba, s, px, (dy * W + dx) * 4, 4); }
                continue;
            }
            if (o == null) continue;
            var (def, doc) = ObjectLookup(p, o.Asset); if (def == null || doc == null) { warnings.Add($"object '{o.Id}': asset '{o.Asset}' does not exist"); continue; }
            var rgba = Compositor.Render(doc, animFrame % doc.FrameCount, p.Theme, null, p);
            int ox = o.At[0] - def.Anchor[0], oy = o.At[1] - def.Anchor[1];
            for (int y = 0; y < doc.Height; y++) for (int x = 0; x < doc.Width; x++)
            {
                int sx = o.FlipX == true ? doc.Width - 1 - x : x, s = (y * doc.Width + sx) * 4; if (rgba[s + 3] == 0) continue;
                int dx = ox + x, dy = oy + y; if (dx < 0 || dy < 0 || dx >= W || dy >= H) continue;
                Buffer.BlockCopy(rgba, s, px, (dy * W + dx) * 4, 4);
            }
        }
    }

    public static (ObjectDef? Def, Document? Doc) ObjectLookup(Project p, string asset)
    {
        foreach (var ts in p.Tilesets.Values) { var o = ts.Objects.Find(x => x.Id == asset); if (o != null && p.Documents.TryGetValue(o.Document, out var d)) return (o, d); }
        return (null, null);
    }

    /// <summary>Cells blocked by terrain plus pixel rectangles blocked by objects (their own collision, or the map's override).</summary>
    public static (bool[] Cells, List<(int X, int Y, int W, int H, string Object)> Rects) Collision(Project p, MapFile m)
    {
        var L = MapLayers.Compute(p, m); var rects = new List<(int, int, int, int, string)>();
        foreach (var o in m.Objects)
        {
            var (def, odoc) = ObjectLookup(p, o.Asset); if (def == null || odoc == null) continue;
            var coll = ObjectOps.Collision(def, odoc.Width, odoc.Height, m.TileSize, o); if (coll == null) continue;
            foreach (var c in coll) rects.Add((o.At[0] - def.Anchor[0] + c[0], o.At[1] - def.Anchor[1] + c[1], c[2], c[3], o.Id));
        }
        return (L.Blocked, rects);
    }
}

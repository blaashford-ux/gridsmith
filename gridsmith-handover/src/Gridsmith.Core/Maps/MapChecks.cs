using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
namespace Gridsmith.Core.Maps;

public sealed record MapProblem(string Check, string Detail, int? X = null, int? Y = null);

/// <summary>Checks a map the way a player would run into trouble: blocked starts, cut-off areas, broken exits, overlapping objects, missing art.</summary>
public static class MapChecks
{
    public static List<MapProblem> Check(Project p, MapFile m)
    {
        var res = new List<MapProblem>(); int w = m.Size[0], h = m.Size[1], T = m.TileSize;
        var L = MapLayers.Compute(p, m); foreach (var wmsg in L.Warnings.Take(20)) res.Add(new("missing_tiles", wmsg));
        // tiles named in hand-placed layers must exist
        var art = new TileArt(p);
        foreach (var layer in m.Layers.Where(l => l.Tiles != null)) foreach (var t in layer.Tiles!) if (art.Tile(t.Tile, out _) == null) res.Add(new("missing_tiles", $"layer '{layer.Id}': tile '{t.Tile}' at ({t.X},{t.Y}) does not exist", t.X, t.Y));
        foreach (var o in m.Objects) if (MapRenderer.ObjectLookup(p, o.Asset).Def == null) res.Add(new("missing_tiles", $"object '{o.Id}': asset '{o.Asset}' does not exist", o.At[0] / T, o.At[1] / T));

        res.AddRange(TerrainColourProblems(p, m, art));

        var (blocked, rects) = MapRenderer.Collision(p, m);
        // objects whose collision overlaps
        for (int i = 0; i < rects.Count; i++) for (int j = i + 1; j < rects.Count; j++)
        {
            var a = rects[i]; var b = rects[j]; if (a.Object == b.Object) continue;
            if (a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H) res.Add(new("overlaps", $"'{a.Object}' and '{b.Object}' collide with each other", a.X / T, a.Y / T));
        }
        // pixel-block cells from objects, for reachability
        var solid = SolidCells(blocked, rects, w, h, T);
        // markers
        foreach (var mk in m.Markers)
        {
            int cx = mk.At != null ? mk.At[0] / T : mk.Area != null ? (mk.Area[0] + mk.Area[2] / 2) / T : 0, cy = mk.At != null ? mk.At[1] / T : mk.Area != null ? (mk.Area[1] + mk.Area[3] / 2) / T : 0;
            if (mk.At == null && mk.Area == null) res.Add(new("markers", $"marker '{mk.Id}' has neither a point nor an area"));
            else if (cx < 0 || cy < 0 || cx >= w || cy >= h) res.Add(new("markers", $"marker '{mk.Id}' is outside the map", cx, cy));
            else if (mk.Type == "spawn" && solid[cy * w + cx]) res.Add(new("blocked_start", $"spawn '{mk.Id}' sits on a blocked cell", cx, cy));
            if (mk.Type == "exit")
            {
                string? to = mk.Properties != null && mk.Properties.TryGetValue("to", out var tv) ? tv.ToString() : null;
                if (to == null) res.Add(new("broken_exit", $"exit '{mk.Id}' has no 'to' map"));
                else if (!p.Maps.ContainsKey(to)) res.Add(new("broken_exit", $"exit '{mk.Id}' leads to map '{to}', which does not exist in this project"));
                else if (mk.Properties!.TryGetValue("marker", out var mv) && !p.Maps[to].Markers.Any(x => x.Id == mv.ToString())) res.Add(new("broken_exit", $"exit '{mk.Id}' leads to marker '{mv}' in '{to}', which does not exist"));
            }
        }
        // unreachable areas: flood fill from the first spawn
        var spawn = m.Markers.FirstOrDefault(x => x.Type == "spawn" && x.At != null);
        if (spawn != null)
        {
            int sx = Math.Clamp(spawn.At![0] / T, 0, w - 1), sy = Math.Clamp(spawn.At[1] / T, 0, h - 1);
            var seen = new bool[w * h]; var q = new Queue<(int, int)>();
            if (!solid[sy * w + sx]) { q.Enqueue((sx, sy)); seen[sy * w + sx] = true; }
            while (q.Count > 0) { var (x, y) = q.Dequeue(); foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= w || ny >= h || seen[ny * w + nx] || solid[ny * w + nx]) continue; seen[ny * w + nx] = true; q.Enqueue((nx, ny)); } }
            int open = 0, reached = 0; for (int i = 0; i < w * h; i++) if (!solid[i]) { open++; if (seen[i]) reached++; }
            if (open > 0 && reached < open)
            {
                // report the first cut-off cell of each region
                var done = new bool[w * h]; int regions = 0;
                for (int i = 0; i < w * h && regions < 5; i++)
                {
                    if (solid[i] || seen[i] || done[i]) continue;
                    regions++; int size = 0; var qq = new Queue<int>(); qq.Enqueue(i); done[i] = true;
                    while (qq.Count > 0) { int c = qq.Dequeue(); size++; int x = c % w, y = c / w; foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { int nx = x + dx, ny = y + dy; if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue; int ni = ny * w + nx; if (solid[ni] || seen[ni] || done[ni]) continue; done[ni] = true; qq.Enqueue(ni); } }
                    res.Add(new("unreachable", $"an open area of {size} cell(s) at ({i % w},{i / w}) cannot be reached from the spawn", i % w, i / w));
                }
            }
            foreach (var mk in m.Markers.Where(x => x.Type is "exit" or "door" or "townsfolk"))
            {
                int cx = mk.At != null ? mk.At[0] / T : mk.Area != null ? (mk.Area[0] + mk.Area[2] / 2) / T : -1, cy = mk.At != null ? mk.At[1] / T : mk.Area != null ? (mk.Area[1] + mk.Area[3] / 2) / T : -1;
                if (cx >= 0 && cx < w && cy >= 0 && cy < h && !seen[cy * w + cx]) res.Add(new("unreachable", $"{mk.Type} '{mk.Id}' cannot be reached from the spawn", cx, cy));
            }
        }
        else res.Add(new("markers", "the map has no spawn marker, so reachability could not be checked"));
        return res;
    }

    /// <summary>Cells a player cannot stand in: terrain that blocks, plus every cell an object's collision rectangle touches.</summary>
    public static bool[] SolidCells(Project p, MapFile m)
    {
        var (blocked, rects) = MapRenderer.Collision(p, m); return SolidCells(blocked, rects, m.Size[0], m.Size[1], m.TileSize);
    }

    private static bool[] SolidCells(bool[] blocked, List<(int X, int Y, int W, int H, string Object)> rects, int w, int h, int T)
    {
        var solid = (bool[])blocked.Clone();
        foreach (var r in rects) for (int y = Math.Max(0, r.Y / T); y <= Math.Min(h - 1, (r.Y + r.H - 1) / T); y++) for (int x = Math.Max(0, r.X / T); x <= Math.Min(w - 1, (r.X + r.W - 1) / T); x++) solid[y * w + x] = true;
        return solid;
    }

    /// <summary>
    /// A terrain's base tiles should be drawn in its material's colours (dirt tiles in dirt browns). When most of a tile's pixels are some other material's colours,
    /// the terrain renders as the wrong ground: typically cels whose palette indices were copied into a tileset without being remapped.
    /// </summary>
    public static List<MapProblem> TerrainColourProblems(Project p, MapFile m, TileArt art)
    {
        var res = new List<MapProblem>();
        var used = new HashSet<string>(); foreach (var cell in MapLayers.Cells(m)) if (cell.Length > 0) used.Add(cell);
        foreach (var ts in p.Tilesets.Values) foreach (var t in ts.Terrains)
        {
            if (!used.Contains(t.Id) || !p.Theme.Materials.Contains(t.Material)) continue;
            var ramp = p.Theme.Ramp(t.Material).Select(c => p.Theme.Resolve(c)).ToHashSet();
            foreach (var name in t.Base.Take(1))
            {
                var rgba = art.Rgba(name, 0); if (rgba == null) continue;
                int opaque = 0, inRamp = 0;
                for (int i = 0; i < rgba.Length; i += 4) { if (rgba[i + 3] == 0) continue; opaque++; if (ramp.Contains(new Util.Rgb(rgba[i], rgba[i + 1], rgba[i + 2]))) inRamp++; }
                if (opaque > 0 && inRamp < opaque * 0.5)
                    res.Add(new("wrong_material", $"terrain '{t.Id}' is meant to be {t.Material}, but its tile '{name}' is drawn mostly in other colours ({inRamp} of {opaque} pixels are {t.Material} colours), so it will not look like {t.Material} on the map. Check that the tile art uses the {t.Material} palette entries."));
            }
        }
        return res;
    }
}

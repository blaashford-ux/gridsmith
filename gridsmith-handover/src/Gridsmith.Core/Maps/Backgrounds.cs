using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Maps;

/// <summary>Battle scenery: a 640x360 picture in layers (sky, distance, middle, ground, foreground), each with its own scroll rate, plus a ground line and battle positions.</summary>
public sealed class CreateBackgroundCommand(BackgroundFile bg, IReadOnlyDictionary<string, byte[]> layerPngs, bool overwrite = false) : Command
{
    private BackgroundFile? _old; private Dictionary<string, byte[]> _oldAssets = [];
    public override string Name => $"Create background {bg.Id}";
    public static string AssetPath(string id, string layerImage) => "backgrounds/" + layerImage;
    public override void Validate(Project p)
    {
        Ids.Require(bg.Id, "id");
        if (p.Backgrounds.ContainsKey(bg.Id) && !overwrite) throw new CommandException($"needs overwrite: background '{bg.Id}' already exists. Pass overwrite: true to replace it.");
        if (bg.Size.Length != 2 || bg.Size[0] < 16 || bg.Size[1] < 16 || bg.Size[0] > 2048 || bg.Size[1] > 2048) throw new CommandException($"size: {string.Join("x", bg.Size)} must be 16 to 2048 each way.");
        if (bg.Safe.Length != 4 || bg.Safe[0] < 0 || bg.Safe[1] < 0 || bg.Safe[0] + bg.Safe[2] > bg.Size[0] || bg.Safe[1] + bg.Safe[3] > bg.Size[1]) throw new CommandException($"safe: [{string.Join(",", bg.Safe)}] must lie inside the {bg.Size[0]}x{bg.Size[1]} canvas.");
        if (bg.Layers.Count == 0) throw new CommandException("layers: a background needs at least one layer.");
        foreach (var l in bg.Layers) { Ids.Require(l.Id, "layers.id"); if (!layerPngs.ContainsKey(l.Image)) throw new CommandException($"layers.{l.Id}: no picture was supplied for '{l.Image}'."); }
    }
    public override void Apply(Project p)
    {
        p.Backgrounds.TryGetValue(bg.Id, out _old);
        _oldAssets = p.Assets.Where(kv => kv.Key.StartsWith($"backgrounds/{bg.Id}/")).ToDictionary(kv => kv.Key, kv => kv.Value);
        foreach (var k in _oldAssets.Keys) p.Assets.Remove(k);
        foreach (var (img, bytes) in layerPngs) p.Assets[AssetPath(bg.Id, img)] = bytes;
        p.Backgrounds[bg.Id] = bg;
    }
    public override void Undo(Project p)
    {
        foreach (var img in layerPngs.Keys) p.Assets.Remove(AssetPath(bg.Id, img));
        foreach (var (k, v) in _oldAssets) p.Assets[k] = v;
        if (_old == null) p.Backgrounds.Remove(bg.Id); else p.Backgrounds[bg.Id] = _old;
    }
}

public sealed class SetBattlePositionsCommand(string bgId, int groundY, IReadOnlyList<int[]> party, IReadOnlyList<int[]> enemies) : Command
{
    private BackgroundPositions? _old;
    public override string Name => "Set battle positions";
    public override void Validate(Project p)
    {
        var b = p.Backgrounds.GetValueOrDefault(bgId) ?? throw new CommandException($"backgroundId: background '{bgId}' does not exist. Backgrounds: {string.Join(", ", p.Backgrounds.Keys)}.");
        if (groundY < 0 || groundY >= b.Size[1]) throw new CommandException($"groundY: {groundY} must be 0 to {b.Size[1] - 1}.");
        if (party.Count == 0 || enemies.Count == 0) throw new CommandException("party and enemies: give at least one position each.");
        foreach (var (n, list) in new[] { ("party", party), ("enemies", enemies) })
            for (int i = 0; i < list.Count; i++) if (list[i].Length != 2 || list[i][0] < 0 || list[i][0] >= b.Size[0] || list[i][1] < 0 || list[i][1] >= b.Size[1]) throw new CommandException($"{n}[{i}]: must be [x, y] inside the {b.Size[0]}x{b.Size[1]} picture.");
    }
    public override void Apply(Project p) { var b = p.Backgrounds[bgId]; _old = TileJson.Clone(b).Positions; b.Positions = new BackgroundPositions { GroundY = groundY, Party = party.ToList(), Enemies = enemies.ToList() }; }
    public override void Undo(Project p) => p.Backgrounds[bgId].Positions = _old!;
}

public static class BackgroundBuilder
{
    public static readonly string[] Scenes = ["forest_day", "forest_dusk", "cave", "village"];

    /// <summary>Builds a layered scene from the starter recipes. Safe area is the bottom-centre 480x270; everything important should sit in it.</summary>
    public static (BackgroundFile Bg, Dictionary<string, byte[]> Pngs) Build(Project p, string id, string scene, long seed = 1, int w = 640, int h = 360)
    {
        if (!Scenes.Contains(scene)) throw new CommandException($"scene: '{scene}' must be one of {string.Join(", ", Scenes)}.");
        var pngs = new Dictionary<string, byte[]>(); var bg = new BackgroundFile { Id = id, Size = [w, h], Safe = [(w - 480) / 2, h - 270, 480, 270] };
        (string Layer, string Recipe, double[] Scroll)[] stack = scene switch
        {
            "cave" => [("sky", "bg_cave_wall", [0, 0]), ("distance", "bg_cave_far", [0.2, 0]), ("ground", "bg_cave_floor", [1, 1]), ("foreground", "bg_cave_front", [1.3, 1])],
            "village" => [("sky", "bg_sky_day", [0, 0]), ("distance", "bg_hills", [0.2, 0]), ("middle", "bg_village_row", [0.5, 0]), ("ground", "bg_forest_ground", [1, 1])],
            _ => [("sky", scene == "forest_dusk" ? "bg_sky_dusk" : "bg_sky_day", [0, 0]), ("distance", "bg_hills", [0.15, 0]), ("middle", "bg_treeline", [0.4, 0]), ("ground", "bg_forest_ground", [1, 1]), ("foreground", "bg_foreground_grass", [1.4, 1])],
        };
        foreach (var (layer, recipe, scroll) in stack)
        {
            var r = p.FindRecipe(recipe) ?? throw new CommandException($"recipe: background recipe '{recipe}' does not exist.");
            if (r.Size[0] != w || r.Size[1] != h) r = TileJson.CloneRecipe(r, rr => rr.Size = [w, h]);
            var res = RecipeEngine.Run(r, p.Theme, p.Info.Style, seed + layer.GetHashCode() % 7, null, 1, p.FindRecipe);
            var v = res.Variants[0]; var rgba = new byte[w * h * 4];
            for (int i = 0; i < v.Colors.Length; i++) if (v.Colors[i] is { } c) { var rgb = p.Theme.Resolve(c); rgba[i * 4] = rgb.R; rgba[i * 4 + 1] = rgb.G; rgba[i * 4 + 2] = rgb.B; rgba[i * 4 + 3] = 255; }
            string img = $"{id}/{layer}.png"; pngs[img] = Png.WriteRgba(w, h, rgba);
            bg.Layers.Add(new BackgroundLayer { Id = layer, Image = img, Scroll = scroll });
        }
        int gy = h - 60;
        bg.Positions = new BackgroundPositions { GroundY = gy, Party = [[w / 2 - 110, gy], [w / 2 - 150, gy + 12], [w / 2 - 190, gy + 24]], Enemies = [[w / 2 + 110, gy], [w / 2 + 160, gy + 18]] };
        return (bg, pngs);
    }

    /// <summary>The layers composited, optionally with the safe frame, ground line and battle positions drawn on.</summary>
    public static byte[] Render(Project p, BackgroundFile bg, bool overlay, string? onlyLayer = null)
    {
        int W = bg.Size[0], H = bg.Size[1]; var px = new byte[W * H * 4];
        foreach (var l in bg.Layers.Where(l => onlyLayer == null || l.Id == onlyLayer))
        {
            if (!p.Assets.TryGetValue("backgrounds/" + l.Image, out var png)) continue;
            var (iw, ih, rgba) = Png.ReadRgba(png);
            for (int y = 0; y < Math.Min(H, ih); y++) for (int x = 0; x < Math.Min(W, iw); x++) { int s = (y * iw + x) * 4; if (rgba[s + 3] == 0) continue; Buffer.BlockCopy(rgba, s, px, (y * W + x) * 4, 4); }
        }
        if (overlay)
        {
            void Dot(int cx, int cy, byte r, byte g, byte b) { for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) { int x = cx + dx, y = cy + dy; if (x >= 0 && y >= 0 && x < W && y < H) { int o = (y * W + x) * 4; px[o] = r; px[o + 1] = g; px[o + 2] = b; px[o + 3] = 255; } } }
            void Line(int x0, int y0, int x1, int y1, byte r, byte g, byte b) { foreach (var q in Raster.Line(x0, y0, x1, y1)) if (q.X >= 0 && q.Y >= 0 && q.X < W && q.Y < H && (q.X + q.Y) % 3 != 0) { int o = (q.Y * W + q.X) * 4; px[o] = r; px[o + 1] = g; px[o + 2] = b; px[o + 3] = 255; } }
            var s = bg.Safe; Line(s[0], s[1], s[0] + s[2] - 1, s[1], 255, 255, 0); Line(s[0] + s[2] - 1, s[1], s[0] + s[2] - 1, s[1] + s[3] - 1, 255, 255, 0); Line(s[0] + s[2] - 1, s[1] + s[3] - 1, s[0], s[1] + s[3] - 1, 255, 255, 0); Line(s[0], s[1] + s[3] - 1, s[0], s[1], 255, 255, 0);
            Line(0, bg.Positions.GroundY, W - 1, bg.Positions.GroundY, 255, 255, 255);
            foreach (var q in bg.Positions.Party) Dot(q[0], q[1], 60, 220, 255); foreach (var q in bg.Positions.Enemies) Dot(q[0], q[1], 255, 80, 80);
        }
        return px;
    }
}

/// <summary>Builds houses and shops from a kit: walls, roof, door and windows, as one multi-tile object with footprint, collision, sort line and a door marker.</summary>
public static class BuildingAssembler
{
    public static readonly string[] Roofs = ["gable", "flat"];

    public static (ObjectDef Def, RecipeResultView Art) Build(Project p, string id, int widthTiles, int storeys, string roof, IReadOnlyList<(string Type, int X, int Floor)> openings, long seed = 1)
    {
        int T = p.Info.Tile.Size;
        if (widthTiles < 2 || widthTiles > 12) throw new CommandException($"width: {widthTiles} must be 2 to 12 tiles.");
        if (storeys < 1 || storeys > 3) throw new CommandException($"storeys: {storeys} must be 1 to 3.");
        if (!Roofs.Contains(roof)) throw new CommandException($"roof: '{roof}' must be one of {string.Join(", ", Roofs)}.");
        var wall = Variant(p, "plaster_wall", seed, 0); var shingles = Variant(p, "roof_shingles", seed, 0); var shingles2 = Variant(p, "roof_shingles", seed, 1);
        int wallRows = storeys * 2, roofRows = roof == "gable" ? Math.Max(2, Math.Min(4, (widthTiles + 1) / 2)) : 1;
        int pw = widthTiles * T, ph = (wallRows + roofRows) * T; var px = new string?[pw * ph];
        void Blit(string?[] tile, int tw, int th, int ox, int oy, Func<int, int, bool>? keep = null)
        {
            for (int y = 0; y < th; y++) for (int x = 0; x < tw; x++) { int dx = ox + x, dy = oy + y; if (dx < 0 || dy < 0 || dx >= pw || dy >= ph || tile[y * tw + x] == null) continue; if (keep != null && !keep(dx, dy)) continue; px[dy * pw + dx] = tile[y * tw + x]; }
        }
        // roof: a stepped triangle (gable) or a flat band, with an overhang one pixel wide
        for (int r = 0; r < roofRows; r++) for (int c = 0; c < widthTiles; c++)
        {
            int inset = roof == "gable" ? (roofRows - 1 - r) * T * widthTiles / (2 * Math.Max(1, roofRows)) / widthTiles : 0; _ = inset;
            Blit((r + c) % 2 == 0 ? shingles : shingles2, T, T, c * T, r * T, (x, y) =>
            {
                if (roof == "flat") return true;
                double frac = (r * T + (y - r * T) + 1.0) / (roofRows * T); double half = pw / 2.0 * frac + 1; return Math.Abs(x + 0.5 - pw / 2.0) <= half;
            });
        }
        for (int s = 0; s < storeys; s++) for (int c = 0; c < widthTiles; c++) for (int r = 0; r < 2; r++) Blit(wall, T, T, c * T, (roofRows + s * 2 + r) * T);
        var markers = new List<PlacementMarkerDef>(); int doorX = -1;
        foreach (var (type, x, floor) in openings)
        {
            if (x < 0 || x >= widthTiles) throw new CommandException($"openings: x {x} must be 0 to {widthTiles - 1}.");
            if (floor < 0 || floor >= storeys) throw new CommandException($"openings: floor {floor} must be 0 to {storeys - 1}.");
            if (type == "door") { if (floor != 0) throw new CommandException("openings: doors are on floor 0."); var d = Variant(p, "door", seed, 0, 16, 32); Blit(d, 16, 32, x * T, ph - 32); markers.Add(new PlacementMarkerDef { Name = "door", At = [x * T + T / 2, ph - 1] }); doorX = x; }
            else if (type == "window") Blit(Variant(p, "window", seed, 0), T, T, x * T, (roofRows + (storeys - 1 - floor) * 2) * T + T / 2);
            else throw new CommandException($"openings: type '{type}' must be door or window.");
        }
        // outline the whole silhouette
        var copy = (string?[])px.Clone(); string ink = p.Theme.File.Outline ?? p.Theme.File.Colors.First().Id;
        for (int y = 0; y < ph; y++) for (int x = 0; x < pw; x++)
            if (copy[y * pw + x] == null && ((x > 0 && copy[y * pw + x - 1] != null) || (x < pw - 1 && copy[y * pw + x + 1] != null) || (y > 0 && copy[(y - 1) * pw + x] != null) || (y < ph - 1 && copy[(y + 1) * pw + x] != null))) px[y * pw + x] = ink;
        var def = new ObjectDef { Id = id, Document = id, Footprint = [widthTiles, 2], Anchor = [pw / 2, ph - 1], SortY = ph - 2 };
        // the walls block movement except in front of the door
        var coll = new List<int[]>();
        int bodyY = ph - T;
        if (doorX < 0) coll.Add([0, bodyY, pw, T]);
        else { if (doorX > 0) coll.Add([0, bodyY, doorX * T, T]); if (doorX < widthTiles - 1) coll.Add([(doorX + 1) * T, bodyY, (widthTiles - 1 - doorX) * T, T]); }
        def.Collision = coll; def.Markers = markers;
        return (def, new RecipeResultView(pw, ph, [px], 100));
    }

    private static string?[] Variant(Project p, string recipe, long seed, int v, int? w = null, int? h = null)
    {
        var r = p.FindRecipe(recipe) ?? throw new CommandException($"recipe: kit recipe '{recipe}' does not exist.");
        var res = RecipeEngine.Run(r, p.Theme, p.Info.Style, seed, null, null, p.FindRecipe); _ = w; _ = h;
        return res.Variants[Math.Min(v, res.Variants.Count - 1)].Colors;
    }
}

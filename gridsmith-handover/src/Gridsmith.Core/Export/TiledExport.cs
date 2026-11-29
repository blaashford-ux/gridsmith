using System.Text.Json.Nodes;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Export;

public sealed class TiledResult
{
    public string MapId { get; init; } = "";
    public string TilesetId { get; init; } = "";
    public byte[] MapJson { get; init; } = [];
    public byte[] TilesetPng { get; init; } = [];
    public List<string> Warnings { get; } = [];
}

public sealed class ObjectAtlas
{
    public byte[] Png { get; init; } = [];
    public byte[] Json { get; init; } = [];
    public List<(ObjectDef Def, string DocId)> Objects { get; init; } = [];
}

/// <summary>
/// Tiled JSON for Phaser: one embedded tileset on a single image (margin 1, spacing 2, one pixel of extrude), tile slots that never move
/// once assigned, a display layer per terrain offset by half a tile, collision as a tile layer, objects and markers as object layers.
/// </summary>
public static class TiledExport
{
    public const int Columns = 16, Margin = 1, Spacing = 2;
    public const string CollisionTile = "__collision";

    /// <summary>The slot of a tile frame in its tileset image. New names take the next free number; existing numbers are never reused or moved.</summary>
    public static int Slot(Project p, string tilesetId, string key)
    {
        string k = tilesetId + "/" + key;
        if (p.Publish.TileSlots.TryGetValue(k, out var s)) return s;
        int next = p.Publish.TileSlots.Where(kv => kv.Key.StartsWith(tilesetId + "/")).Select(kv => kv.Value).DefaultIfEmpty(-1).Max() + 1;
        p.Publish.TileSlots[k] = next; return next;
    }

    public static string FrameKey(string name, int k) => k == 0 ? name : $"{name}#{k}";

    /// <summary>The single tileset image (every frame of every tile at its slot, plus the collision marker) and its size.</summary>
    public static (byte[] Png, int W, int H, int Rows) TilesetImage(Project p, string tilesetId)
    {
        var ts = p.Tilesets[tilesetId]; var doc = p.Documents[tilesetId]; int T = ts.TileSize;
        Slot(p, tilesetId, CollisionTile);
        foreach (var t in ts.Tiles) for (int k = 0; k < t.Frames.Count; k++) Slot(p, tilesetId, FrameKey(t.Name, k));
        int maxSlot = p.Publish.TileSlots.Where(kv => kv.Key.StartsWith(tilesetId + "/")).Max(kv => kv.Value);
        int rows = maxSlot / Columns + 1;
        int imgW = Margin * 2 + Columns * T + (Columns - 1) * Spacing, imgH = Margin * 2 + rows * T + (rows - 1) * Spacing;
        var img = new byte[imgW * imgH * 4];
        void Put(int slot, byte[] tile)
        {
            int ox = Margin + slot % Columns * (T + Spacing), oy = Margin + slot / Columns * (T + Spacing);
            for (int y = -1; y <= T; y++) for (int x = -1; x <= T; x++)
            {
                int sx = Math.Clamp(x, 0, T - 1), sy = Math.Clamp(y, 0, T - 1), dx = ox + x, dy = oy + y;
                if (dx < 0 || dy < 0 || dx >= imgW || dy >= imgH) continue;
                Buffer.BlockCopy(tile, (sy * T + sx) * 4, img, (dy * imgW + dx) * 4, 4);
            }
        }
        foreach (var t in ts.Tiles) for (int k = 0; k < t.Frames.Count; k++) Put(Slot(p, tilesetId, FrameKey(t.Name, k)), Compositor.Render(doc, t.Frames[k], p.Theme, null, p));
        var marker = new byte[T * T * 4]; for (int i = 0; i < T * T; i++) { marker[i * 4] = 255; marker[i * 4 + 1] = 40; marker[i * 4 + 2] = 40; marker[i * 4 + 3] = 110; }
        Put(Slot(p, tilesetId, CollisionTile), marker);
        return (Png.WriteRgba(imgW, imgH, img), imgW, imgH, rows);
    }

    public static TiledResult Build(Project p, MapFile m)
    {
        var L = MapLayers.Compute(p, m); int w = m.Size[0], h = m.Size[1], T = m.TileSize;
        // which tileset do the tiles come from?
        var art = new TileArt(p);
        var names = new HashSet<string>(); foreach (var a in L.Ground) if (a != null) names.Add(a);
        foreach (var (_, t) in L.Display) foreach (var a in t) if (a != null) names.Add(a);
        foreach (var a in L.Walls) if (a != null) names.Add(a);
        foreach (var arr in L.Hand.Values) foreach (var a in arr) if (a != null) names.Add(a);
        var owners = names.Select(n => { art.Tile(n, out var ts); return ts; }).Where(s => s.Length > 0).Distinct().ToList();
        string tilesetId = owners.Count == 1 ? owners[0] : m.Tilesets.FirstOrDefault() ?? throw new CommandException("tilesets: the map names no tileset.");
        var res = new TiledResult { MapId = m.Id, TilesetId = tilesetId };
        if (owners.Count > 1) throw new CommandException($"tilesets: map '{m.Id}' draws tiles from {owners.Count} tilesets ({string.Join(", ", owners)}); a map can use one tileset image. Merge them or split the map.");
        var ts = p.Tilesets[tilesetId]; var doc = p.Documents[tilesetId];

        var (tilesetPng, imgW, imgH, rows) = TilesetImage(p, tilesetId);

        int Gid(string? name) => name == null ? 0 : name == CollisionTile ? Slot(p, tilesetId, name) + 1 : art.Tile(name, out _) == null ? 0 : Slot(p, tilesetId, name) + 1;
        JsonArray Data(IEnumerable<string?> tiles) => new(tiles.Select(n => (JsonNode?)Gid(n)).ToArray());
        int id = 1;
        JsonObject TileLayer(string name, int lw, int lh, IEnumerable<string?> tiles, int offX = 0, int offY = 0, JsonObject? props = null)
        {
            var o = new JsonObject { ["id"] = id++, ["name"] = name, ["type"] = "tilelayer", ["x"] = 0, ["y"] = 0, ["width"] = lw, ["height"] = lh, ["opacity"] = 1, ["visible"] = true, ["data"] = Data(tiles) };
            if (offX != 0 || offY != 0) { o["offsetx"] = offX; o["offsety"] = offY; }
            if (props != null) o["properties"] = props;
            return o;
        }
        var layers = new JsonArray { TileLayer("ground", w, h, L.Ground) };
        foreach (var (tid, tiles) in L.Display) layers.Add(TileLayer("terrain_" + tid, w + 1, h + 1, tiles, -T / 2, -T / 2));
        layers.Add(TileLayer("walls", w, h, L.Walls));
        foreach (var layer in m.Layers.Where(l => L.Hand.ContainsKey(l.Id) && l.Kind != "overhead")) layers.Add(TileLayer(layer.Id, w, h, L.Hand[layer.Id]));
        var (cells, rects) = MapRenderer.Collision(p, m);
        string coll = CollisionTile;
        layers.Add(TileLayer("collision", w, h, cells.Select(b => b ? coll : null)));
        // objects: position is the anchor; the loader sets the origin from the object's size and anchor
        var objs = new JsonArray();
        foreach (var o in m.Objects)
        {
            var (def, odoc) = MapRenderer.ObjectLookup(p, o.Asset); if (def == null || odoc == null) { res.Warnings.Add($"object '{o.Id}': asset '{o.Asset}' does not exist"); continue; }
            var props = new JsonArray { Prop("sortY", def.SortY is { } sy ? (double)(o.At[1] - def.Anchor[1] + sy) : o.At[1], "int"), Prop("anchorX", def.Anchor[0], "int"), Prop("anchorY", def.Anchor[1], "int") };
            if (o.FlipX == true) props.Add(Prop("flipX", true, "bool"));
            if (ObjectOps.CastsShadow(def)) props.Add(Prop("shadow", true, "bool"));
            var cl = ObjectOps.Collision(def, odoc.Width, odoc.Height, m.TileSize, o)?.Select(c => new JsonArray(c[0], c[1], c[2], c[3])).ToArray();
            if (cl is { Length: > 0 }) props.Add(Prop("collision", new JsonArray(cl.Select(c => (JsonNode?)c).ToArray()).ToJsonString(), "string"));
            if (o.Properties != null) foreach (var (k, v) in o.Properties) props.Add(Prop(k, v.ToString(), "string"));
            objs.Add(new JsonObject { ["id"] = id++, ["name"] = o.Asset, ["type"] = "object", ["x"] = o.At[0], ["y"] = o.At[1], ["width"] = odoc.Width, ["height"] = odoc.Height, ["rotation"] = 0, ["visible"] = true, ["properties"] = props });
        }
        layers.Add(new JsonObject { ["id"] = id++, ["name"] = "objects", ["type"] = "objectgroup", ["draworder"] = "topdown", ["x"] = 0, ["y"] = 0, ["opacity"] = 1, ["visible"] = true, ["objects"] = objs });
        var marks = new JsonArray();
        foreach (var mk in m.Markers)
        {
            var props = new JsonArray(); if (mk.Properties != null) foreach (var (k, v) in mk.Properties) props.Add(Prop(k, v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString()! : v.ToString(), "string"));
            var jo = new JsonObject { ["id"] = id++, ["name"] = mk.Id, ["type"] = mk.Type, ["rotation"] = 0, ["visible"] = true, ["properties"] = props };
            if (mk.Area is { Length: 4 } a) { jo["x"] = a[0]; jo["y"] = a[1]; jo["width"] = a[2]; jo["height"] = a[3]; }
            else if (mk.At is { Length: 2 } at) { jo["x"] = at[0]; jo["y"] = at[1]; jo["width"] = 0; jo["height"] = 0; jo["point"] = true; }
            marks.Add(jo);
        }
        layers.Add(new JsonObject { ["id"] = id++, ["name"] = "markers", ["type"] = "objectgroup", ["draworder"] = "topdown", ["x"] = 0, ["y"] = 0, ["opacity"] = 1, ["visible"] = true, ["objects"] = marks });
        foreach (var layer in m.Layers.Where(l => L.Hand.ContainsKey(l.Id) && l.Kind == "overhead")) layers.Add(TileLayer(layer.Id, w, h, L.Hand[layer.Id]));

        // animated tiles: Tiled's animation array on the first frame's tile
        var tilesArr = new JsonArray();
        foreach (var t in ts.Tiles.Where(t => t.Frames.Count > 1))
            tilesArr.Add(new JsonObject { ["id"] = Slot(p, tilesetId, t.Name), ["animation"] = new JsonArray(Enumerable.Range(0, t.Frames.Count).Select(k => (JsonNode?)new JsonObject { ["tileid"] = Slot(p, tilesetId, FrameKey(t.Name, k)), ["duration"] = t.Ms ?? 120 }).ToArray()) });
        var tilesetJson = new JsonObject
        {
            ["firstgid"] = 1, ["name"] = tilesetId, ["image"] = $"../tiles/{tilesetId}.png", ["imagewidth"] = imgW, ["imageheight"] = imgH, ["margin"] = Margin, ["spacing"] = Spacing,
            ["tilewidth"] = T, ["tileheight"] = T, ["tilecount"] = Columns * rows, ["columns"] = Columns,
        };
        if (tilesArr.Count > 0) tilesetJson["tiles"] = tilesArr;
        var map = new JsonObject
        {
            ["type"] = "map", ["version"] = "1.10", ["tiledversion"] = "1.10.2", ["orientation"] = "orthogonal", ["renderorder"] = "right-down", ["infinite"] = false,
            ["width"] = w, ["height"] = h, ["tilewidth"] = T, ["tileheight"] = T, ["nextlayerid"] = id + 1, ["nextobjectid"] = id + 1,
            ["tilesets"] = new JsonArray(tilesetJson), ["layers"] = layers,
            ["properties"] = new JsonArray(Prop("gridsmithMap", m.Id, "string"), Prop("collisionGid", Slot(p, tilesetId, CollisionTile) + 1, "int")),
        };
        foreach (var wmsg in L.Warnings) res.Warnings.Add(wmsg);
        return new TiledResult { MapId = m.Id, TilesetId = tilesetId, MapJson = GsJson.NodeToBytes(map), TilesetPng = tilesetPng }.With(res.Warnings);
    }

    private static TiledResult With(this TiledResult r, IEnumerable<string> w) { r.Warnings.AddRange(w); return r; }

    private static JsonObject Prop(string name, object value, string type) => new() { ["name"] = name, ["type"] = type, ["value"] = JsonValue.Create(value) };

    /// <summary>Every object of a tileset packed into one image, with frame names `id` and `id#k`, and each object's placement data in meta.</summary>
    public static ObjectAtlas BuildAtlas(Project p, string tilesetId)
    {
        var ts = p.Tilesets[tilesetId];
        var items = ts.Objects.Where(o => p.Documents.ContainsKey(o.Document)).OrderBy(o => o.Id, StringComparer.Ordinal).Select(o => (Def: o, Doc: p.Documents[o.Document])).ToList();
        int pad = 1, rowW = 512, x = pad, y = pad, rowH = 0, maxW = 0;
        var place = new List<(string Name, int X, int Y, int W, int H, byte[] Rgba)>();
        foreach (var (def, doc) in items)
            for (int f = 0; f < doc.FrameCount; f++)
            {
                if (x + doc.Width + pad > rowW) { x = pad; y += rowH + pad; rowH = 0; }
                place.Add((FrameKey(def.Id, f), x, y, doc.Width, doc.Height, Compositor.Render(doc, f, p.Theme, null, p)));
                x += doc.Width + pad; rowH = Math.Max(rowH, doc.Height); maxW = Math.Max(maxW, x);
            }
        int W = Math.Max(rowW, 1), H = y + rowH + pad;
        var img = new byte[W * Math.Max(1, H) * 4];
        foreach (var (_, px, py, pw, ph, rgba) in place) for (int r = 0; r < ph; r++) Buffer.BlockCopy(rgba, r * pw * 4, img, ((py + r) * W + px) * 4, pw * 4);
        var frames = new JsonArray(place.Select(pl => (JsonNode?)new JsonObject
        {
            ["filename"] = pl.Name, ["frame"] = new JsonObject { ["x"] = pl.X, ["y"] = pl.Y, ["w"] = pl.W, ["h"] = pl.H }, ["rotated"] = false, ["trimmed"] = false,
            ["spriteSourceSize"] = new JsonObject { ["x"] = 0, ["y"] = 0, ["w"] = pl.W, ["h"] = pl.H }, ["sourceSize"] = new JsonObject { ["w"] = pl.W, ["h"] = pl.H },
        }).ToArray());
        var meta = new JsonObject { ["app"] = "Gridsmith", ["version"] = "1", ["image"] = $"{tilesetId}.png", ["format"] = "RGBA8888", ["size"] = new JsonObject { ["w"] = W, ["h"] = Math.Max(1, H) }, ["scale"] = "1" };
        var objMeta = new JsonObject();
        foreach (var (def, doc) in items)
            objMeta[def.Id] = new JsonObject
            {
                ["frames"] = new JsonArray(Enumerable.Range(0, doc.FrameCount).Select(f => (JsonNode?)FrameKey(def.Id, f)).ToArray()), ["ms"] = doc.Def.Frames[0].Ms,
                ["anchor"] = new JsonArray(def.Anchor[0], def.Anchor[1]), ["footprint"] = new JsonArray(def.Footprint[0], def.Footprint[1]), ["sortY"] = def.SortY,
                ["collision"] = ObjectOps.Collision(def, doc.Width, doc.Height, ts.TileSize) is { } cr ? new JsonArray(cr.Select(c => (JsonNode?)new JsonArray(c[0], c[1], c[2], c[3])).ToArray()) : null,
            };
        meta["objects"] = objMeta;
        return new ObjectAtlas { Png = Png.WriteRgba(W, Math.Max(1, H), img), Json = GsJson.NodeToBytes(new JsonObject { ["frames"] = frames, ["meta"] = meta }), Objects = items.Select(i => (i.Def, i.Doc.Id)).ToList() };
    }
}

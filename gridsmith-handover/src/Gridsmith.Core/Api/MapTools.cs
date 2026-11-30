using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

public sealed partial class ToolHost
{
    private TilesetFile TS(Args a, string key = "tilesetId")
    {
        var s = Need(); string id = a.Str(key);
        return s.Project.Tilesets.TryGetValue(id, out var t) ? t : throw new ToolError("not_found", $"{key}: tileset '{id}' does not exist. Tilesets: {(s.Project.Tilesets.Count == 0 ? "(none: run generate_set first)" : string.Join(", ", s.Project.Tilesets.Keys))}.", key, s.Project.Tilesets.Keys);
    }
    private MapFile MapOf(Args a, string key = "mapId")
    {
        var s = Need(); string id = a.Str(key);
        return s.Project.Maps.TryGetValue(id, out var m) ? m : throw new ToolError("not_found", $"{key}: map '{id}' does not exist. Maps: {(s.Project.Maps.Count == 0 ? "(none)" : string.Join(", ", s.Project.Maps.Keys))}.", key, s.Project.Maps.Keys);
    }

    // ---------- tilesets ----------

    private ToolResponse EditTileset(Args a)
    {
        var s = Need(); var ts = TS(a); string action = a.OneOf("action", "add", "remove", "set_props"); var tiles = a.ArrReq("tiles");
        if (tiles.Count == 0) throw new ToolError("invalid_argument", "tiles: give at least one tile.", "tiles");
        Command cmd;
        if (action == "add")
        {
            var images = new List<TileImage>();
            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i] as JsonObject ?? throw new ToolError("invalid_argument", $"tiles[{i}]: must be {{name, documentId, frame?}}.", "tiles");
                string name = t["name"]?.GetValue<string>() ?? throw new ToolError("invalid_argument", $"tiles[{i}].name: required.", "tiles"); string docId = t["documentId"]?.GetValue<string>() ?? throw new ToolError("invalid_argument", $"tiles[{i}].documentId: required.", "tiles");
                var d = s.Project.Documents.TryGetValue(docId, out var dd) ? dd : throw new ToolError("not_found", $"tiles[{i}].documentId: document '{docId}' does not exist.", "tiles");
                if (d.Width != ts.TileSize || d.Height != ts.TileSize) throw new ToolError("invalid_argument", $"tiles[{i}]: '{docId}' is {d.Width}x{d.Height}; this tileset's tiles are {ts.TileSize}x{ts.TileSize}.", "tiles");
                int from = t["frame"] is { } fn ? (int)fn.AsNum() : 0, count = t["frames"] is { } cn ? (int)cn.AsNum() : 1;
                if (from < 0 || from + count > d.FrameCount || count < 1) throw new ToolError("out_of_range", $"tiles[{i}].frame: frames {from} to {from + count - 1} must lie in 0 to {d.FrameCount - 1}.", "tiles");
                images.Add(TilesetOps.FromDocument(d, name, from, count));
            }
            cmd = new UpsertTilesCommand(ts.Id, ts.TileSize, images);
        }
        else
        {
            var names = tiles.Select(t => t is JsonObject o ? o["name"]?.GetValue<string>() ?? "" : t?.GetValue<string>() ?? "").ToList();
            foreach (var n in names) if (!ts.Tiles.Any(x => x.Name == n)) throw new ToolError("not_found", $"tiles: tile '{n}' is not in tileset '{ts.Id}'.", "tiles");
            if (action == "remove")
            {
                foreach (var n in names) if (ts.Terrains.Any(t => t.Base.Contains(n) || (t.Edges?.Contains(n) ?? false))) throw new ToolError("invalid_argument", $"tiles: '{n}' belongs to a terrain. Remove the terrain's items by regenerating, or edit it with define_terrain.", "tiles");
                cmd = new EditTilesetMetaCommand(ts.Id, "Remove tiles", (t, _) => t.Tiles.RemoveAll(x => names.Contains(x.Name)));
            }
            else
            {
                var ms = tiles.Select(t => (t as JsonObject)?["ms"] is { } m ? (int)m.AsNum() : -1).ToList();
                if (ms.All(m => m < 0)) throw new ToolError("invalid_argument", "tiles: set_props needs {name, ms} to change animation timing.", "tiles");
                if (ms.Any(m => m == 0)) throw new ToolError("out_of_range", "tiles.ms: must be at least 1.", "tiles");
                cmd = new EditTilesetMetaCommand(ts.Id, "Set tile properties", (t, _) => { for (int i = 0; i < names.Count; i++) if (ms[i] > 0) t.Tiles.Find(x => x.Name == names[i])!.Ms = ms[i]; });
            }
        }
        s.Execute(cmd);
        return new ToolResponse { Data = Ok(new JsonObject { ["tilesetId"] = ts.Id, ["tiles"] = s.Project.Tilesets[ts.Id].Tiles.Count }, [ts.Id]) };
    }

    private ToolResponse DefineTerrain(Args a)
    {
        var s = Need(); var ts = TS(a); string terrain = a.Str("terrain"), material = a.Str("material"); int? priority = a.OptInt("priority"); string? collision = a.Opt("collision");
        if (!Ids.IsValid(terrain)) throw new ToolError("invalid_argument", $"terrain: '{terrain}' is not a valid id.", "terrain");
        if (!s.Project.Theme.File.Ramps.ContainsKey(material)) throw new ToolError("invalid_argument", $"material: '{material}' is not in theme '{s.Project.Theme.Id}'. Materials: {string.Join(", ", s.Project.Theme.Materials)}.", "material", s.Project.Theme.Materials);
        if (collision is not (null or "none" or "full")) throw new ToolError("invalid_argument", $"collision: '{collision}' must be none or full.", "collision", ["none", "full"]);
        if (priority is < 0 or > 99) throw new ToolError("out_of_range", "priority: must be 0 to 99.", "priority");
        s.Execute(new EditTilesetMetaCommand(ts.Id, $"Define terrain {terrain}", (t, _) =>
        {
            var d = t.Terrains.Find(x => x.Id == terrain); if (d == null) { d = new TerrainDef { Id = terrain, Priority = t.Terrains.Count }; t.Terrains.Add(d); }
            d.Material = material; if (priority != null) d.Priority = priority.Value; if (collision != null) d.Collision = collision;
        }));
        return new ToolResponse { Data = Ok(new JsonObject { ["terrain"] = terrain, ["note"] = "A terrain with no tiles yet needs build_autotile or generate_set to draw it." }, [ts.Id]) };
    }

    private ToolResponse BuildAutotile(Args a)
    {
        var s = Need(); var ts = TS(a); string terrain = a.Str("terrain"); int set = a.OptInt("set") ?? 16; string? source = a.Opt("source");
        if (set is not (16 or 47)) throw new ToolError("invalid_argument", $"set: {set} must be 16 (corner terrain edges) or 47 (blob walls and cliffs).", "set", ["16", "47"]);
        var item = new BlueprintItem { Id = terrain, Kind = set == 47 ? "cliff" : "terrain", Recipe = source };
        if (set == 16)
        {
            var existing = ts.Terrains.Find(x => x.Id == terrain);
            item.Over = existing?.Over is { Count: > 0 } ? existing.Over : ts.Terrains.Where(x => x.Id != terrain).OrderBy(x => x.Priority).Select(x => x.Id).Take(1).ToList();
            if (item.Over.Count == 0) throw new ToolError("invalid_argument", "terrain: the tileset has no other terrain for this one to join, so there are no edges to build. Define a base terrain first.", "terrain");
        }
        var b = TilesetBuilder.Build(s.Project, item, 0, ts.Id);
        s.Execute(BlueprintGenerator.ToCommand(s.Project, ts.Id, b));
        return new ToolResponse { Data = Ok(new JsonObject { ["terrain"] = terrain, ["set"] = set, ["tiles"] = b.Tiles.Count }, [ts.Id], b.Warnings) };
    }

    private ToolResponse CreateObject(Args a)
    {
        var s = Need(); var ts = TS(a); string id = a.Str("id"); string? docId = a.Opt("documentId"), recipe = a.Opt("recipe");
        if ((docId == null) == (recipe == null)) throw new ToolError("invalid_argument", "create_object: give exactly one of documentId (existing art) or recipe.", "documentId");
        if (!Ids.IsValid(id)) throw new ToolError("invalid_argument", $"id: '{id}' is not a valid id.", "id");
        if (docId != null)
        {
            var d = s.Project.Documents.TryGetValue(docId, out var dd) ? dd : throw new ToolError("not_found", $"documentId: document '{docId}' does not exist.", "documentId");
            int T = ts.TileSize; var def = new ObjectDef { Id = id, Document = docId, Footprint = [(d.Width + T - 1) / T, (d.Height + T - 1) / T], Anchor = [d.Width / 2, d.Height - 1], SortY = d.Height - 2 };
            s.Execute(new EditTilesetMetaCommand(ts.Id, $"Create object {id}", (t, _) => { t.Objects.RemoveAll(o => o.Id == id); t.Objects.Add(def); }));
            return new ToolResponse { Data = Ok(new JsonObject { ["objectId"] = id, ["document"] = docId, ["footprint"] = new JsonArray(def.Footprint[0], def.Footprint[1]) }, [ts.Id]) };
        }
        var item = new BlueprintItem { Id = id, Kind = "object", Recipe = recipe, Collision = a.Opt("collision") };
        var b = TilesetBuilder.Build(s.Project, item, 0, ts.Id);
        s.Execute(BlueprintGenerator.ToCommand(s.Project, ts.Id, b));
        return new ToolResponse { Data = Ok(new JsonObject { ["objectIds"] = new JsonArray(b.Objects.Select(o => (JsonNode?)o.DocId).ToArray()) }, [ts.Id], b.Warnings) };
    }

    private ToolResponse SetFootprint(Args a)
    {
        var s = Need(); string oid = a.Str("objectId");
        var ts = s.Project.Tilesets.Values.FirstOrDefault(t => t.Objects.Any(o => o.Id == oid)) ?? throw new ToolError("not_found", $"objectId: object '{oid}' does not exist in any tileset. Objects: {string.Join(", ", s.Project.Tilesets.Values.SelectMany(t => t.Objects.Select(o => o.Id)).Take(30))}.", "objectId");
        var fp = a.IntArr("footprint", 2); var anchor = a.IntArr("anchor", 2); int? sortY = a.OptInt("sortY");
        var doc = s.Project.Documents[ts.Objects.First(o => o.Id == oid).Document];
        if (fp is { } f && (f[0] < 1 || f[1] < 1)) throw new ToolError("out_of_range", "footprint: width and height must be at least 1 tile.", "footprint");
        if (anchor is { } an && (an[0] < 0 || an[1] < 0 || an[0] >= doc.Width || an[1] >= doc.Height)) throw new ToolError("out_of_range", $"anchor: [{an[0]},{an[1]}] must be inside the {doc.Width}x{doc.Height} art.", "anchor");
        bool? blocks = a.OptBool("blocksMovement");
        List<int[]>? coll = null; bool setColl = a.Has("collision");
        if (setColl) { var arr = a.Arr("collision")!; coll = []; for (int i = 0; i < arr.Count; i++) { if (arr[i] is not JsonArray r || r.Count != 4) throw new ToolError("invalid_argument", $"collision[{i}]: must be [x, y, w, h] in art pixels.", "collision"); coll.Add(r.Select(x => (int)x!.AsNum()).ToArray()); } }
        List<PlacementMarkerDef>? marks = null; bool setMarks = a.Has("markers");
        if (setMarks) { marks = []; foreach (var n in a.Arr("markers")!) { var mo = n as JsonObject ?? throw new ToolError("invalid_argument", "markers: each must be {name, at:[x,y]}.", "markers"); marks.Add(new PlacementMarkerDef { Name = mo["name"]!.GetValue<string>(), At = [(int)mo["at"]![0]!.AsNum(), (int)mo["at"]![1]!.AsNum()] }); } }
        s.Execute(new EditTilesetMetaCommand(ts.Id, $"Set placement of {oid}", (t, _) =>
        {
            var o = t.Objects.First(x => x.Id == oid);
            if (fp != null) o.Footprint = fp; if (anchor != null) o.Anchor = anchor; if (sortY != null) o.SortY = sortY; if (setColl) o.Collision = coll!.Count == 0 ? null : coll; if (blocks != null) o.Blocks = blocks; if (setMarks) o.Markers = marks!.Count == 0 ? null : marks;
        }));
        return new ToolResponse { Data = Ok(new JsonObject { ["objectId"] = oid }, [ts.Id]) };
    }

    private ToolResponse AssembleBuilding(Args a)
    {
        var s = Need(); var ts = TS(a); string id = a.Str("id"); int width = a.Int("width"), storeys = a.OptInt("storeys") ?? 1; string roof = a.Opt("roof") ?? "gable"; _ = a.Opt("kit");
        var openings = new List<(string, int, int)>();
        foreach (var n in a.Arr("openings") ?? []) { var o = n as JsonObject ?? throw new ToolError("invalid_argument", "openings: each must be {type: door|window, x, floor?}.", "openings"); openings.Add((o["type"]?.GetValue<string>() ?? "", o["x"] is { } xn ? (int)xn.AsNum() : 0, o["floor"] is { } fnn ? (int)fnn.AsNum() : 0)); }
        if (!Ids.IsValid(id)) throw new ToolError("invalid_argument", $"id: '{id}' is not a valid id.", "id");
        var (def, art) = BuildingAssembler.Build(s.Project, id, width, storeys, roof, openings, (long)(a.OptNum("seed") ?? 1));
        s.Execute(new BatchCommand($"Assemble {id}", [new WriteObjectDocCommand(id, art), new EditTilesetMetaCommand(ts.Id, "Register building", (t, _) => { t.Objects.RemoveAll(o => o.Id == id); t.Objects.Add(def); })]));
        return WithPreview(s.Project.GetDocument(id), new JsonObject { ["objectId"] = id, ["footprint"] = new JsonArray(def.Footprint[0], def.Footprint[1]) }, [id, ts.Id]);
    }

    private ToolResponse CheckTiles(Args a)
    {
        var s = Need(); var ts = TS(a);
        var bp = new BlueprintFile { Id = ts.Id, Name = ts.Id, Groups = [new BlueprintGroup { Id = "all", Items = [] }], Checks = ["seams", "edge_continuity", "repetition", "off_theme_colors"] };
        var probs = BlueprintGenerator.Check(s.Project, bp, ts.Id, bp.Checks);
        return new ToolResponse { Data = new JsonObject { ["tilesetId"] = ts.Id, ["ok"] = probs.Count == 0, ["problems"] = new JsonArray(probs.Select(p => (JsonNode?)new JsonObject { ["item"] = p.Item, ["check"] = p.Check, ["detail"] = p.Detail }).ToArray()), ["warnings"] = new JsonArray() } };
    }

    private ToolResponse SetSlices(Args a)
    {
        var s = Need(); var d = Doc(a); var arr = a.ArrReq("slices"); var cmds = new List<Command>();
        foreach (var sl in d.Def.Slices ?? []) cmds.Add(new RemoveSliceCommand(d.Id, sl.Name));
        for (int i = 0; i < arr.Count; i++)
        {
            var o = arr[i] as JsonObject ?? throw new ToolError("invalid_argument", $"slices[{i}]: must be an object.", "slices");
            var r = (o["rect"] as JsonArray)?.Select(x => (int)x!.AsNum()).ToArray() ?? throw new ToolError("invalid_argument", $"slices[{i}].rect: required [x, y, w, h].", "slices");
            cmds.Add(new AddSliceCommand(d.Id, new SliceDef { Name = o["name"]?.GetValue<string>() ?? "", Rect = r, Kind = o["kind"]?.GetValue<string>(), Pivot = (o["pivot"] as JsonArray)?.Select(x => (int)x!.AsNum()).ToArray(), Center = (o["center"] as JsonArray)?.Select(x => (int)x!.AsNum()).ToArray() }));
        }
        if (cmds.Count == 0) throw new ToolError("invalid_argument", "slices: give at least one slice, or the document has none to clear.", "slices");
        s.Execute(cmds.Count == 1 ? cmds[0] : new BatchCommand("Set slices", cmds));
        return WithPreview(d, new JsonObject { ["slices"] = arr.Count }, [d.Id]);
    }

    // ---------- maps ----------

    private ToolResponse CreateMap(Args a)
    {
        var s = Need(); string id = a.Str("id"); var size = a.IntArr("size", 2) ?? throw new ToolError("invalid_argument", "create_map: 'size' is required, [width, height] in cells.", "size");
        var tilesets = a.ArrReq("tilesets").Select(x => x!.GetValue<string>()).ToList();
        var m = new MapFile { Id = id, Name = id, Size = size, TileSize = s.Project.Info.Tile.Size, Tilesets = tilesets, Seed = (long)(a.OptNum("seed") ?? 1) };
        foreach (var t in tilesets) if (!s.Project.Tilesets.ContainsKey(t)) throw new ToolError("not_found", $"tilesets: tileset '{t}' does not exist. Tilesets: {string.Join(", ", s.Project.Tilesets.Keys)}.", "tilesets", s.Project.Tilesets.Keys);
        var terr = tilesets.SelectMany(t => s.Project.Tilesets[t].Terrains).OrderBy(t => t.Priority).ToList();
        string fill = a.Opt("fill") ?? terr.FirstOrDefault()?.Id ?? throw new ToolError("invalid_argument", "create_map: the tilesets have no terrains to fill with.", "fill");
        if (!terr.Any(t => t.Id == fill)) throw new ToolError("invalid_argument", $"fill: terrain '{fill}' is not in those tilesets. Terrains: {string.Join(", ", terr.Select(t => t.Id))}.", "fill", terr.Select(t => t.Id));
        if (size[0] >= 1 && size[1] >= 1 && size[0] <= 512 && size[1] <= 512) { char c = MapOps.LegendChar(m, fill); for (int y = 0; y < size[1]; y++) m.Terrain.Rows.Add(new string(c, size[0])); }
        m.Layers = [new MapLayer { Id = "ground", Kind = "ground" }, new MapLayer { Id = "ground_detail", Kind = "ground_detail" }, new MapLayer { Id = "walls", Kind = "walls" }, new MapLayer { Id = "overhead", Kind = "overhead" }, new MapLayer { Id = "collision", Kind = "collision" }];
        s.Execute(new CreateMapCommand(m));
        var r = new ToolResponse { Data = Ok(new JsonObject { ["mapId"] = id, ["size"] = new JsonArray(size[0], size[1]) }, [id]) }; r.Images.Add(MapPreview(s.Project, m, 2, null)); return r;
    }

    private ToolResponse EditTilemap(Args a)
    {
        var s = Need(); var m = MapOf(a); var ops = a.ArrReq("ops");
        if (ops.Count < 1 || ops.Count > 200) throw new ToolError("out_of_range", $"ops: {ops.Count} operations given; send 1 to 200.", "ops");
        s.Execute(new EditMapCommand(m.Id, $"Edit map ({ops.Count} ops)", (mm, p) => { for (int i = 0; i < ops.Count; i++) MapOps.Apply(p, mm, ops[i] as JsonObject ?? throw new CommandException($"ops[{i}]: must be an object with an 'op' field."), i); }));
        var r = new ToolResponse { Data = Ok(new JsonObject { ["ops"] = ops.Count }, [m.Id]) }; r.Images.Add(MapPreview(s.Project, s.Project.Maps[m.Id], 2, null)); return r;
    }

    private ToolResponse PlaceObject(Args a)
    {
        var s = Need(); var m = MapOf(a); var add = a.Arr("objects"); var remove = a.Arr("remove")?.Select(x => x!.GetValue<string>()).ToList();
        if (add == null && remove == null) throw new ToolError("invalid_argument", "place_object: give objects to add and/or remove (object ids).", "objects");
        s.Execute(new EditMapCommand(m.Id, "Place objects", (mm, p) =>
        {
            foreach (var rid in remove ?? []) if (mm.Objects.RemoveAll(o => o.Id == rid) == 0) throw new CommandException($"remove: map '{mm.Id}' has no object '{rid}'. Objects: {string.Join(", ", mm.Objects.Select(o => o.Id).Take(20))}.");
            for (int i = 0; i < (add?.Count ?? 0); i++)
            {
                var o = add![i] as JsonObject ?? throw new CommandException($"objects[{i}]: must be {{asset, at:[x,y]}}.");
                string asset = o["asset"]?.GetValue<string>() ?? throw new CommandException($"objects[{i}].asset: required.");
                if (MapRenderer.ObjectLookup(p, asset).Def == null) throw new CommandException($"objects[{i}].asset: object '{asset}' does not exist in any tileset. Call get_state or list_assets.");
                var at = (o["at"] as JsonArray)?.Select(x => (int)x!.AsNum()).ToArray(); if (at is not { Length: 2 }) throw new CommandException($"objects[{i}].at: required, [x, y] in pixels (the anchor: bottom centre of the footprint).");
                if (at[0] < 0 || at[1] < 0 || at[0] >= mm.Size[0] * mm.TileSize || at[1] >= mm.Size[1] * mm.TileSize) throw new CommandException($"objects[{i}].at: ({at[0]},{at[1]}) is outside the {mm.Size[0] * mm.TileSize}x{mm.Size[1] * mm.TileSize} pixel map.");
                string oid = o["id"]?.GetValue<string>() ?? UniqueObjectId(mm, asset);
                if (mm.Objects.Any(x => x.Id == oid)) throw new CommandException($"objects[{i}].id: '{oid}' is already used on this map.");
                mm.Objects.Add(new MapObject { Id = oid, Asset = asset, At = at, FlipX = o["flipX"]?.GetValue<bool>() == true ? true : null });
            }
        }));
        var r = new ToolResponse { Data = Ok(new JsonObject { ["objects"] = s.Project.Maps[m.Id].Objects.Count }, [m.Id]) }; r.Images.Add(MapPreview(s.Project, s.Project.Maps[m.Id], 2, null)); return r;
    }

    private static string UniqueObjectId(MapFile m, string asset) { int n = m.Objects.Count + 1; string id; do { id = $"{asset}_{n++}"; } while (m.Objects.Any(o => o.Id == id)); return id; }

    private ToolResponse SetMarkers(Args a)
    {
        var s = Need(); var m = MapOf(a); var arr = a.ArrReq("markers");
        s.Execute(new EditMapCommand(m.Id, "Set markers", (mm, _) =>
        {
            mm.Markers.Clear();
            for (int i = 0; i < arr.Count; i++)
            {
                var o = arr[i] as JsonObject ?? throw new CommandException($"markers[{i}]: must be an object.");
                string id = o["id"]?.GetValue<string>() ?? throw new CommandException($"markers[{i}].id: required."); Ids.Require(id, $"markers[{i}].id");
                string type = o["type"]?.GetValue<string>() ?? throw new CommandException($"markers[{i}].type: required.");
                if (type is not ("spawn" or "townsfolk" or "door" or "exit" or "trigger" or "encounter")) throw new CommandException($"markers[{i}].type: '{type}' must be spawn, townsfolk, door, exit, trigger or encounter.");
                var mk = new MapMarker { Id = id, Type = type, At = (o["at"] as JsonArray)?.Select(x => (int)x!.AsNum()).ToArray(), Area = (o["area"] as JsonArray)?.Select(x => (int)x!.AsNum()).ToArray() };
                if ((mk.At == null) == (mk.Area == null)) throw new CommandException($"markers[{i}]: give exactly one of at ([x, y]) or area ([x, y, w, h]).");
                if (mk.At is { Length: not 2 } || mk.Area is { Length: not 4 }) throw new CommandException($"markers[{i}]: at needs 2 numbers and area needs 4.");
                if (o["properties"] is JsonObject po) mk.Properties = po.ToDictionary(kv => kv.Key, kv => JsonSerializer.SerializeToElement(kv.Value));
                if (WorldGraph.ValidateProps(mk) is { } bad) throw new CommandException($"markers[{i}].properties: {bad}");
                mm.Markers.Add(mk);
            }
        }));
        return new ToolResponse { Data = Ok(new JsonObject { ["markers"] = arr.Count }, [m.Id]) };
    }

    private ToolResponse PreviewMap(Args a)
    {
        var s = Need(); var m = MapOf(a); var rect = a.IntArr("rect", 4); int sc = a.OptInt("scale") ?? 2; string? frame = a.Opt("frames");
        if (rect is { } r && (r[2] < 1 || r[3] < 1 || r[0] < 0 || r[1] < 0 || r[0] + r[2] > m.Size[0] || r[1] + r[3] > m.Size[1])) throw new ToolError("out_of_range", $"rect: [{r[0]},{r[1]},{r[2]},{r[3]}] (in cells) must lie inside the {m.Size[0]}x{m.Size[1]} map.", "rect");
        if (frame is not (null or "game" or "max")) throw new ToolError("invalid_argument", $"frames: '{frame}' must be game (480x270) or max (640x360).", "frames", ["game", "max"]);
        if (sc < 1) throw new ToolError("out_of_range", "scale: must be at least 1.", "scale");
        MapFile view = m;
        if (a.Arr("layers") is { } la) { var keep = la.Select(x => x!.GetValue<string>()).ToHashSet(); view = TileJson.Clone(m); view.Layers = view.Layers.Where(l => keep.Contains(l.Id)).ToList(); if (!keep.Contains("objects")) view.Objects = []; }
        var resp = new ToolResponse(); resp.Images.Add(MapPreview(s.Project, view, sc, rect, frame));
        resp.Data["mapId"] = m.Id; resp.Data["warnings"] = new JsonArray(MapLayers.Compute(s.Project, m).Warnings.Take(10).Select(x => (JsonNode?)x).ToArray()); return resp;
    }

    private ToolResponse CheckMap(Args a)
    {
        var s = Need(); var m = MapOf(a); var probs = MapChecks.Check(s.Project, m);
        return new ToolResponse { Data = new JsonObject { ["mapId"] = m.Id, ["ok"] = probs.Count == 0, ["problems"] = new JsonArray(probs.Select(p => (JsonNode?)new JsonObject { ["check"] = p.Check, ["detail"] = p.Detail, ["x"] = p.X, ["y"] = p.Y }).ToArray()), ["warnings"] = new JsonArray() } };
    }

    // ---------- deleting ----------

    /// <summary>Deletes one asset through the same commands the app's Delete button uses. Refused while something still uses it; one undo step.</summary>
    private ToolResponse DeleteAsset(Args a)
    {
        var s = Need(); string kind = a.OneOf("kind", "document", "map", "tileset", "recipe", "background", "terrain", "sound"), id = a.Str("id");
        Command cmd = kind switch
        {
            "document" => new DeleteDocumentCommand(id),
            "map" => new DeleteMapCommand(id),
            "tileset" => new DeleteTilesetCommand(id),
            "recipe" => new DeleteRecipeCommand(id),
            "sound" => new Gridsmith.Core.Audio.DeleteSoundCommand(id),
            "background" => new DeleteBackgroundCommand(id),
            _ => new RemoveTerrainCommand(a.Str("tilesetId"), id),
        };
        s.Execute(cmd);
        return new ToolResponse { Data = Ok(new JsonObject { ["kind"] = kind, ["id"] = id, ["deleted"] = true }, [id]) };
    }

    // ---------- battle backgrounds ----------

    private ToolResponse CreateBackground(Args a)
    {
        var s = Need(); string id = a.Str("id"); string? scene = a.Opt("scene"); long seed = (long)(a.OptNum("seed") ?? 1);
        var size = a.IntArr("size", 2) ?? [640, 360];
        if (scene != null && !BackgroundBuilder.Scenes.Contains(scene)) throw new ToolError("invalid_argument", $"scene: '{scene}' must be one of {string.Join(", ", BackgroundBuilder.Scenes)}.", "scene", BackgroundBuilder.Scenes);
        BackgroundFile bg; Dictionary<string, byte[]> pngs;
        if (a.Arr("layers") is { } layers && layers.Count > 0)
        {
            bg = new BackgroundFile { Id = id, Size = size, Safe = [(size[0] - 480) / 2, size[1] - 270, 480, 270] }; pngs = [];
            for (int i = 0; i < layers.Count; i++)
            {
                var o = layers[i] as JsonObject ?? throw new ToolError("invalid_argument", $"layers[{i}]: must be {{id, recipe|documentId|image, scroll?}}.", "layers"); string lid = o["id"]?.GetValue<string>() ?? throw new ToolError("invalid_argument", $"layers[{i}].id: required.", "layers");
                byte[] rgba; int w = size[0], h = size[1];
                if (o["recipe"]?.GetValue<string>() is { } rid)
                {
                    var r = s.Project.FindRecipe(rid) ?? throw new ToolError("not_found", $"layers[{i}].recipe: recipe '{rid}' does not exist.", "layers"); if (r.Size[0] != w || r.Size[1] != h) r = TileJson.CloneRecipe(r, rr => rr.Size = [w, h]);
                    var v = RecipeEngine.Run(r, s.Project.Theme, s.Project.Info.Style, seed, null, 1, s.Project.FindRecipe).Variants[0]; rgba = ToRgba(s.Project, v.Colors, w, h);
                }
                else if (o["documentId"]?.GetValue<string>() is { } did)
                {
                    var d = s.Project.Documents.TryGetValue(did, out var dd) ? dd : throw new ToolError("not_found", $"layers[{i}].documentId: document '{did}' does not exist.", "layers");
                    var src = Previews.Rgba(s.Project, d, 0); rgba = new byte[w * h * 4]; for (int y = 0; y < Math.Min(h, d.Height); y++) Buffer.BlockCopy(src, y * d.Width * 4, rgba, y * w * 4, Math.Min(w, d.Width) * 4);
                }
                else if (o["image"]?.GetValue<string>() is { } path)
                {
                    string full = CheckPath(path, "layers"); if (!File.Exists(full)) throw new ToolError("not_found", $"layers[{i}].image: '{path}' does not exist.", "layers");
                    var img = Conversion.SourceImage.Decode(File.ReadAllBytes(full)); rgba = new byte[w * h * 4]; for (int y = 0; y < Math.Min(h, img.H); y++) Buffer.BlockCopy(img.Rgba, y * img.W * 4, rgba, y * w * 4, Math.Min(w, img.W) * 4);
                }
                else throw new ToolError("invalid_argument", $"layers[{i}]: give one of recipe, documentId or image.", "layers");
                string imgName = $"{id}/{lid}.png"; pngs[imgName] = Png.WriteRgba(w, h, rgba);
                bg.Layers.Add(new BackgroundLayer { Id = lid, Image = imgName, Scroll = (o["scroll"] as JsonArray)?.Select(x => x!.AsNum()).ToArray() ?? [0, 0], Frames = o["frames"] is { } fn ? (int)fn.AsNum() : null, Ms = o["ms"] is { } mn ? (int)mn.AsNum() : null });
            }
            int gy = size[1] - 60; bg.Positions = new BackgroundPositions { GroundY = gy, Party = [[size[0] / 2 - 110, gy], [size[0] / 2 - 150, gy + 12], [size[0] / 2 - 190, gy + 24]], Enemies = [[size[0] / 2 + 110, gy], [size[0] / 2 + 160, gy + 18]] };
        }
        else (bg, pngs) = BackgroundBuilder.Build(s.Project, id, scene ?? "forest_day", seed, size[0], size[1]);
        s.Execute(new CreateBackgroundCommand(bg, pngs, a.OptBool("overwrite") ?? false));
        return BackgroundResponse(s.Project, bg, [id]);
    }

    private static byte[] ToRgba(Project p, string?[] colors, int w, int h)
    {
        var rgba = new byte[w * h * 4];
        for (int i = 0; i < colors.Length; i++) if (colors[i] is { } c) { var rgb = p.Theme.Resolve(c); rgba[i * 4] = rgb.R; rgba[i * 4 + 1] = rgb.G; rgba[i * 4 + 2] = rgb.B; rgba[i * 4 + 3] = 255; }
        return rgba;
    }

    private ToolResponse BackgroundResponse(Project p, BackgroundFile bg, IEnumerable<string> changed)
    {
        var r = new ToolResponse { Data = Ok(new JsonObject { ["backgroundId"] = bg.Id, ["size"] = new JsonArray(bg.Size[0], bg.Size[1]), ["layers"] = new JsonArray(bg.Layers.Select(l => (JsonNode?)l.Id).ToArray()), ["safe"] = new JsonArray(bg.Safe.Select(v => (JsonNode?)v).ToArray()) }, changed) };
        r.Images.Add(new ToolImage { Label = $"{bg.Id}: safe frame (yellow), ground line (white), party (blue) and enemies (red)", Png = Previews.Render(BackgroundBuilder.Render(p, bg, true), bg.Size[0], bg.Size[1], null, Math.Max(1, 1024 / bg.Size[0]), false) });
        return r;
    }

    private ToolResponse SetBattlePositions(Args a)
    {
        var s = Need(); string id = a.Str("backgroundId"); int gy = a.Int("groundY");
        List<int[]> Pts(string k) => a.ArrReq(k).Select((n, i) => n is JsonArray p && p.Count == 2 ? new[] { (int)p[0]!.AsNum(), (int)p[1]!.AsNum() } : throw new ToolError("invalid_argument", $"{k}[{i}]: must be [x, y].", k)).ToList();
        s.Execute(new SetBattlePositionsCommand(id, gy, Pts("party"), Pts("enemies")));
        return BackgroundResponse(s.Project, s.Project.Backgrounds[id], [id]);
    }
}

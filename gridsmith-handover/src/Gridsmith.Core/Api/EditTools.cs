using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Conversion;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

public sealed partial class ToolHost
{
    private ToolResponse WithPreview(Document d, JsonObject data, IEnumerable<string> changed, IEnumerable<string>? warnings = null)
    {
        var r = new ToolResponse { Data = Ok(data, changed, warnings) };
        r.Images.Add(PreviewOf(d)); return r;
    }

    private static string UniqueId(string baseId, Func<string, bool> exists)
    {
        string id = baseId; int n = 1; while (exists(id)) id = $"{baseId}_{++n}"; return id;
    }

    private static string IdFromFile(string path)
    {
        string n = new string(Path.GetFileNameWithoutExtension(path).ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray()).Trim('_');
        return n.Length == 0 || !char.IsAsciiLetterOrDigit(n[0]) ? "image" : n;
    }

    // ---------- conversion ----------

    private ToolResponse ImportImage(Args a)
    {
        var s = Need(); string path = CheckPath(a.Str("path"), "path");
        if (!File.Exists(path)) throw new ToolError("not_found", $"path: '{path}' does not exist.", "path");
        var bytes = File.ReadAllBytes(path);
        var img = SourceImage.Decode(bytes);
        string? docId = a.Opt("documentId"); var cmds = new List<Command>();
        var size = a.IntArr("outputSize", 2);
        if (size != null && (size[0] < 1 || size[1] < 1 || size[0] > 4096 || size[1] > 4096)) throw new ToolError("out_of_range", "outputSize: width and height must be 1 to 4096.", "outputSize");
        if (docId == null)
        {
            docId = UniqueId(IdFromFile(path), id => s.Project.Documents.ContainsKey(id));
            size ??= s.Project.Info.Character.Size;
            cmds.Add(new CreateDocumentCommand(docId, "sprite", size[0], size[1]));
        }
        else if (!s.Project.Documents.ContainsKey(docId)) throw new ToolError("not_found", $"documentId: document '{docId}' does not exist. Omit it to create a new one.", "documentId", s.Project.Documents.Keys);
        var layerId = UniqueId("photo", id => s.Project.Documents.TryGetValue(docId, out var dd) && dd.FindLayer(id) != null);
        GridDef? grid = null;
        if (size != null && s.Project.Documents.ContainsKey(docId)) grid = GridTools.FitGrid(img.W, img.H, size[0], size[1]);
        cmds.Add(new ImportImageCommand(docId, layerId, Path.GetFileName(path), bytes, grid));
        s.Execute(cmds.Count == 1 ? cmds[0] : new BatchCommand($"Import {Path.GetFileName(path)}", cmds));
        var d = s.Project.GetDocument(docId);
        var data = new JsonObject { ["documentId"] = docId, ["layerId"] = layerId, ["sourceSize"] = new JsonArray(img.W, img.H), ["grid"] = JsonSerializer.SerializeToNode(d.GetLayer(layerId).Conversion!.Grid, GsJson.Options) };
        return WithPreview(d, data, [docId]);
    }

    private (Document D, string Layer) ConvLayer(Args a)
    {
        var d = Doc(a); string layer = a.Str("layerId");
        var l = d.FindLayer(layer) ?? throw new ToolError("not_found", $"layerId: layer '{layer}' does not exist in '{d.Id}'. Conversion layers: {string.Join(", ", d.Def.Layers.Where(x => x.Type == "conversion").Select(x => x.Id))}.", "layerId");
        if (l.Type != "conversion") throw new ToolError("invalid_argument", $"layerId: '{layer}' is a {l.Type} layer, not a conversion layer. Conversion layers: {string.Join(", ", d.Def.Layers.Where(x => x.Type == "conversion").Select(x => x.Id))}.", "layerId");
        return (d, layer);
    }

    private ToolResponse SetGrid(Args a)
    {
        var s = Need(); var (d, layer) = ConvLayer(a);
        var old = d.GetLayer(layer).Conversion!.Grid;
        var fit = a.Obj("fit");
        var g = fit != null ? FitFromArgs(fit, old, d, layer, a) : new GridDef
        {
            OriginX = a.OptNum("originX") ?? old.OriginX, OriginY = a.OptNum("originY") ?? old.OriginY,
            CellW = a.OptNum("cellW") ?? old.CellW, CellH = a.OptNum("cellH") ?? old.CellH, Cols = a.OptInt("cols") ?? old.Cols, Rows = a.OptInt("rows") ?? old.Rows,
        };
        var mode = a.Opt("keepOverrides") ?? "position";
        var om = mode switch { "position" => OverrideMode.Keep, "rescale" => OverrideMode.Rescale, "discard" => OverrideMode.Discard,
            _ => throw new ToolError("invalid_argument", $"keepOverrides: '{mode}' must be position, rescale or discard.", "keepOverrides", ["position", "rescale", "discard"]) };
        var warnings = new List<string>();
        if (GridTools.GridChangeAffectsOverrides(old, g, d.GetLayer(layer).Conversion!.Overrides))
            warnings.Add($"The grid size changed while hand fixes exist; they were handled with keepOverrides='{mode}'.");
        s.Execute(ConversionEdits.SetGrid(s.Project, d.Id, layer, g, om));
        return WithPreview(d, new JsonObject { ["grid"] = JsonSerializer.SerializeToNode(g, GsJson.Options) }, [d.Id], warnings);
    }

    private GridDef FitFromArgs(System.Text.Json.Nodes.JsonObject fit, GridDef old, Document d, string layer, Args a)
    {
        var fa = new Args(fit, "set_grid.fit");
        var conv = d.GetLayer(layer).Conversion!; var img = Session!.Project.PrepareSource(new ConversionDef { Source = conv.Source, Adjust = conv.Adjust, Grid = conv.Grid });
        int[] r;
        if (fa.OptBool("keptArea") == true)
        {
            var mk = conv.RemovalMask != null && Session.Project.Assets.TryGetValue(conv.RemovalMask, out var mbytes) ? Conversion.RemovalMask.FromPng(mbytes) : new RemovalMask(img.W, img.H);
            var kb = mk.KeptBounds(img) ?? throw new ToolError("invalid_argument", "fit.keptArea: nothing is left after background removal.", "fit.keptArea");
            r = [kb.X, kb.Y, kb.W, kb.H];
        }
        else r = fa.IntArr("rect", 4) ?? [0, 0, img.W, img.H];
        if (r[2] < 1 || r[3] < 1 || r[0] < 0 || r[1] < 0 || r[0] + r[2] > img.W || r[1] + r[3] > img.H) throw new ToolError("out_of_range", $"fit.rect: [{r[0]},{r[1]},{r[2]},{r[3]}] must lie inside the {img.W}x{img.H} image.", "fit.rect");
        string mode = fa.Opt("mode") ?? "fit";
        if (!GridTools.FitModes.Contains(mode)) throw new ToolError("invalid_argument", $"fit.mode: '{mode}' must be one of {string.Join(", ", GridTools.FitModes)}.", "fit.mode", GridTools.FitModes);
        return GridTools.FitToRect(r[0], r[1], r[2], r[3], a.OptInt("cols") ?? old.Cols, a.OptInt("rows") ?? old.Rows, mode);
    }

    private ToolResponse SetSampling(Args a)
    {
        var s = Need(); var (d, layer) = ConvLayer(a);
        string? method = a.Opt("method");
        if (method != null && !SamplingMethods.All.Contains(method)) throw new ToolError("invalid_argument", $"method: '{method}' must be one of {string.Join(", ", SamplingMethods.All)}.", "method", SamplingMethods.All);
        var cells = a.Arr("cells");
        var cmds = new List<Command>();
        if (cells != null)
        {
            var list = new List<(int, int)>();
            for (int i = 0; i < cells.Count; i++)
            {
                if (cells[i] is JsonObject o && o["x"] != null && o["y"] != null) list.Add((o["x"]!.GetValue<int>(), o["y"]!.GetValue<int>()));
                else if (cells[i] is JsonArray pa && pa.Count == 2) list.Add((pa[0]!.GetValue<int>(), pa[1]!.GetValue<int>()));
                else throw new ToolError("invalid_argument", $"cells[{i}]: must be {{\"x\":..,\"y\":..}} or [x, y].", "cells");
            }
            var g = d.GetLayer(layer).Conversion!.Grid;
            foreach (var (x, y) in list) if (x < 0 || y < 0 || x >= g.Cols || y >= g.Rows) throw new ToolError("out_of_range", $"cells: ({x},{y}) is outside the {g.Cols}x{g.Rows} grid (x 0 to {g.Cols - 1}, y 0 to {g.Rows - 1}).", "cells");
            cmds.Add(ConversionEdits.SetCellSampling(d.Id, layer, list, method));
        }
        else if (method == null && a.OptBool("linearLight") == null && a.OptNum("alphaThreshold") == null) throw new ToolError("invalid_argument", "set_sampling: give at least one of method, linearLight, alphaThreshold.", "method");
        if (cells == null && method != null || a.OptBool("linearLight") != null || a.OptNum("alphaThreshold") != null)
            cmds.Add(ConversionEdits.SetSampling(d.Id, layer, cells == null ? method : null, a.OptBool("linearLight"), a.OptNum("alphaThreshold")));
        s.Execute(cmds.Count == 1 ? cmds[0] : new BatchCommand("Set sampling", cmds));
        return WithPreview(d, new JsonObject(), [d.Id]);
    }

    private ToolResponse SetAdjustments(Args a)
    {
        var s = Need(); var (d, layer) = ConvLayer(a);
        var cmds = new List<Command>();
        if (a.Has("adjust"))
        {
            var adj = JsonSerializer.Deserialize<AdjustDef>(a.Obj("adjust")!.ToJsonString(), GsJson.Options)!;
            cmds.Add(ConversionEdits.SetAdjustments(d.Id, layer, adj));
        }
        if (a.Has("quantize"))
            cmds.Add(ConversionEdits.SetQuantize(d.Id, layer, JsonSerializer.Deserialize<QuantizeDef>(a.Obj("quantize")!.ToJsonString(), GsJson.Options)));
        if (a.Has("cleanup"))
            cmds.Add(ConversionEdits.SetCleanup(d.Id, layer, JsonSerializer.Deserialize<CleanupDef>(a.Obj("cleanup")!.ToJsonString(), GsJson.Options)));
        if (a.Has("remove"))
        {
            var rm = a.Obj("remove")!; var ra = new Args(rm, "set_adjustments.remove");
            if (cmds.Count > 0) { s.Execute(new BatchCommand("Adjust", cmds)); cmds.Clear(); } // the mask depends on the adjusted size
            var conv = d.GetLayer(layer).Conversion!;
            var adjusted = s.Project.PrepareSource(new ConversionDef { Source = conv.Source, Adjust = conv.Adjust, Grid = conv.Grid });
            var mask = conv.RemovalMask != null && s.Project.Assets.TryGetValue(conv.RemovalMask, out var mb) ? RemovalMask.FromPng(mb) : new RemovalMask(adjusted.W, adjusted.H);
            if (mask.W != adjusted.W || mask.H != adjusted.H) mask = new RemovalMask(adjusted.W, adjusted.H);
            string method = ra.OneOf("method", "color_key", "flood", "lasso", "grow", "shrink", "clear");
            double tol = ra.OptNum("tolerance") ?? 0.08;
            if (tol is < 0 or > 1) throw new ToolError("out_of_range", "remove.tolerance: must be 0 to 1.", "remove.tolerance");
            if (method == "clear") mask = null!;
            else if (method is "grow" or "shrink") { int amt = ra.OptInt("amount") ?? 1; if (method == "grow") mask.GrowRemoval(amt); else mask.ShrinkRemoval(amt); }
            else if (method == "lasso")
            {
                var pts = ra.ArrReq("points").Select((p, i) => p is JsonArray pa && pa.Count == 2 ? (pa[0]!.GetValue<double>(), pa[1]!.GetValue<double>()) : throw new ToolError("invalid_argument", $"remove.points[{i}]: must be [x, y].", "remove.points")).ToList();
                mask.Lasso(pts);
            }
            else
            {
                var seeds = ra.ArrReq("seeds");
                if (seeds.Count == 0) throw new ToolError("invalid_argument", "remove.seeds: give at least one [x, y] pixel (or, for color_key, a \"#rrggbb\" colour).", "remove.seeds");
                for (int i = 0; i < seeds.Count; i++)
                {
                    var sd = seeds[i];
                    if (sd is JsonValue v && v.GetValueKind() == JsonValueKind.String && method == "color_key") mask.ColorKey(adjusted, Rgb.FromHex(v.GetValue<string>()), tol);
                    else if (sd is JsonArray pa && pa.Count == 2)
                    {
                        int x = (int)pa[0]!.GetValue<double>(), y = (int)pa[1]!.GetValue<double>();
                        if (x < 0 || y < 0 || x >= adjusted.W || y >= adjusted.H) throw new ToolError("out_of_range", $"remove.seeds[{i}]: ({x},{y}) is outside the {adjusted.W}x{adjusted.H} image.", "remove.seeds");
                        if (method == "flood") mask.FloodSelect(adjusted, x, y, tol);
                        else { int o = (y * adjusted.W + x) * 4; mask.ColorKey(adjusted, new Rgb(adjusted.Rgba[o], adjusted.Rgba[o + 1], adjusted.Rgba[o + 2]), tol); }
                    }
                    else throw new ToolError("invalid_argument", $"remove.seeds[{i}]: must be [x, y]" + (method == "color_key" ? " or \"#rrggbb\"." : "."), "remove.seeds");
                }
            }
            cmds.Add(new SetRemovalMaskCommand(d.Id, layer, mask));
        }
        if (cmds.Count == 0 && !a.Has("remove")) throw new ToolError("invalid_argument", "set_adjustments: give at least one of adjust, remove, quantize, cleanup.", "adjust");
        if (cmds.Count > 0) s.Execute(cmds.Count == 1 ? cmds[0] : new BatchCommand("Adjust", cmds));
        return WithPreview(d, new JsonObject(), [d.Id]);
    }

    private ToolResponse OverrideCells(Args a)
    {
        var s = Need(); var (d, layer) = ConvLayer(a);
        var arr = a.ArrReq("cells"); var list = new List<(int, int, string?)>();
        for (int i = 0; i < arr.Count; i++)
        {
            if (arr[i] is not JsonObject o || o["x"] == null || o["y"] == null) throw new ToolError("invalid_argument", $"cells[{i}]: must be {{\"x\":..,\"y\":..,\"color\":\"grass.2\" or null}}.", "cells");
            list.Add((o["x"]!.GetValue<int>(), o["y"]!.GetValue<int>(), o["color"]?.GetValue<string>()));
        }
        if (list.Count == 0) throw new ToolError("invalid_argument", "cells: give at least one cell.", "cells");
        s.Execute(ConversionEdits.OverrideCells(d.Id, layer, list));
        return WithPreview(d, new JsonObject { ["overridden"] = list.Count }, [d.Id]);
    }

    private ToolResponse ConvertBatchTool(Args a)
    {
        var s = Need(); var paths = a.ArrReq("paths").Select(p => p?.GetValue<string>() ?? "").ToList();
        if (paths.Count == 0 || paths.Count > 64) throw new ToolError("out_of_range", $"paths: give 1 to 64 image paths (got {paths.Count}).", "paths");
        var preset = new GridPreset(); var pj = a.Obj("preset") ?? new JsonObject();
        int[] size = s.Project.Info.Character.Size;
        if (pj["outputSize"] is JsonArray os && os.Count == 2) size = [os[0]!.GetValue<int>(), os[1]!.GetValue<int>()];
        var pjCopy = JsonNode.Parse(pj.ToJsonString())!.AsObject(); pjCopy.Remove("outputSize"); pjCopy.Remove("kind");
        try { preset = JsonSerializer.Deserialize<GridPreset>(pjCopy.ToJsonString(), new JsonSerializerOptions(GsJson.Options) { UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow })!; }
        catch (JsonException e) { throw new ToolError("invalid_argument", "preset: " + e.Message, "preset"); }
        string kind = pj["kind"]?.GetValue<string>() ?? "sprite";
        if (!DocKinds.All.Contains(kind)) throw new ToolError("invalid_argument", $"preset.kind: '{kind}' must be one of {string.Join(", ", DocKinds.All)}.", "preset.kind", DocKinds.All);
        var images = new List<(string, string, byte[])>(); var used = new HashSet<string>(s.Project.Documents.Keys);
        foreach (var p in paths)
        {
            string full = CheckPath(p, "paths");
            if (!File.Exists(full)) throw new ToolError("not_found", $"paths: '{p}' does not exist.", "paths");
            string id = UniqueId(IdFromFile(full), used.Contains); used.Add(id);
            images.Add((id, Path.GetFileName(full), File.ReadAllBytes(full)));
        }
        s.Execute(ConvertBatch.Build(s.Project, images, preset, kind, size[0], size[1]));
        var ids = images.Select(i => i.Item1).ToList();
        var r = new ToolResponse { Data = Ok(new JsonObject { ["documentIds"] = new JsonArray(ids.Select(i => (JsonNode?)i).ToArray()) }, ids) };
        r.Images.Add(new ToolImage { Label = "contact sheet", Png = Previews.ContactSheet(s.Project, ids.Select(i => s.Project.GetDocument(i)).ToList(), 4) });
        return r;
    }

    // ---------- editing ----------

    private ToolResponse Draw(Args a)
    {
        var s = Need(); var d = Doc(a); string layer = Layer(d, a.Str("layer")); int frame = a.Int("frame");
        var ops = a.ArrReq("ops");
        s.Execute(new DrawCommand(d.Id, layer, frame, ops));
        return WithPreview(d, new JsonObject { ["ops"] = ops.Count }, [d.Id]);
    }

    private ToolResponse SelectAndTransform(Args a)
    {
        var s = Need(); var d = Doc(a); string layer = Layer(d, a.Str("layer")); int frame = a.Int("frame");
        var rect = a.IntArr("rect", 4); string? color = a.Opt("color");
        var act = a.OneOf("action", "move", "copy", "flip_h", "flip_v", "rotate", "scale", "delete");
        double[]? amount = a.Arr("amount")?.Select(x => x!.GetValue<double>()).ToArray();
        if (amount == null && a.OptNum("amount") is { } one) amount = [one];
        var action = act switch { "move" => TransformAction.Move, "copy" => TransformAction.Copy, "flip_h" => TransformAction.FlipH, "flip_v" => TransformAction.FlipV, "rotate" => TransformAction.Rotate, "scale" => TransformAction.Scale, _ => TransformAction.Delete };
        s.Execute(new TransformCommand(d.Id, layer, frame, rect, color, action, amount));
        return WithPreview(d, new JsonObject(), [d.Id]);
    }

    private ToolResponse ManageLayers(Args a)
    {
        var s = Need(); var d = Doc(a);
        string action = a.OneOf("action", "add", "delete", "rename", "reorder", "merge", "set");
        string layer = a.Str("layer"); var props = a.Obj("props") ?? new JsonObject();
        Command c = action switch
        {
            "add" => new AddLayerCommand(d.Id, layer, props["name"]?.GetValue<string>() ?? layer, props["type"]?.GetValue<string>() ?? "pixel", props["index"]?.GetValue<int>(), props["parent"]?.GetValue<string>()),
            "delete" => new RemoveLayerCommand(d.Id, layer),
            "rename" => new SetLayerPropertiesCommand(d.Id, layer, name: props["name"]?.GetValue<string>() ?? throw new ToolError("invalid_argument", "props.name: required for rename.", "props.name")),
            "reorder" => new MoveLayerCommand(d.Id, layer, props["index"]?.GetValue<int>() ?? throw new ToolError("invalid_argument", "props.index: required for reorder (0 is the bottom).", "props.index")),
            "merge" => new MergeDownCommand(d.Id, layer),
            _ => new SetLayerPropertiesCommand(d.Id, layer, props["name"]?.GetValue<string>(), props["visible"]?.GetValue<bool>(), props["locked"]?.GetValue<bool>(), props["opacity"]?.GetValue<double>()),
        };
        s.Execute(c);
        return WithPreview(d, new JsonObject { ["layers"] = DocSummary(d)["layers"]!.DeepClone() }, [d.Id]);
    }

    private ToolResponse ManageFrames(Args a)
    {
        var s = Need(); var d = Doc(a);
        string action = a.OneOf("action", "add", "delete", "duplicate", "reorder", "set_ms", "tag", "untag");
        int frame = a.OptInt("frame") ?? 0; var props = a.Obj("props") ?? new JsonObject();
        Command c = action switch
        {
            "add" => new AddFrameCommand(d.Id, props["index"]?.GetValue<int>(), props["ms"]?.GetValue<int>() ?? 100, props["copyPrevious"]?.GetValue<bool>() ?? false),
            "delete" => new RemoveFrameCommand(d.Id, frame),
            "duplicate" => new DuplicateFrameCommand(d.Id, frame),
            "reorder" => new MoveFrameCommand(d.Id, frame, props["to"]?.GetValue<int>() ?? throw new ToolError("invalid_argument", "props.to: required for reorder.", "props.to")),
            "set_ms" => new SetFrameDurationCommand(d.Id, frame, props["ms"]?.GetValue<int>() ?? throw new ToolError("invalid_argument", "props.ms: required for set_ms.", "props.ms")),
            "tag" => new AddTagCommand(d.Id, new TagDef
            {
                Name = props["name"]?.GetValue<string>() ?? throw new ToolError("invalid_argument", "props.name: required for tag.", "props.name"),
                From = props["from"]?.GetValue<int>() ?? frame, To = props["to"]?.GetValue<int>() ?? frame, Direction = props["direction"]?.GetValue<string>(),
            }),
            _ => new RemoveTagCommand(d.Id, props["name"]?.GetValue<string>() ?? throw new ToolError("invalid_argument", "props.name: required for untag.", "props.name")),
        };
        s.Execute(c);
        return WithPreview(d, new JsonObject { ["frames"] = d.FrameCount }, [d.Id]);
    }
}

using System.Text.Json.Nodes;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

public sealed partial class ToolHost
{
    private (int X, int Y, int W, int H)? RectArg(Args a, string key, Document d)
    {
        var r = a.IntArr(key, 4); if (r == null) return null;
        if (r[2] < 1 || r[3] < 1 || r[0] < 0 || r[1] < 0 || r[0] + r[2] > d.Width || r[1] + r[3] > d.Height)
            throw new ToolError("out_of_range", $"{key}: [{r[0]},{r[1]},{r[2]},{r[3]}] must lie inside the {d.Width}x{d.Height} canvas with width and height at least 1.", key);
        return (r[0], r[1], r[2], r[3]);
    }

    private int FrameArg(Args a, Document d, string key = "frame")
    {
        int f = a.OptInt(key) ?? 0;
        if (f < 0 || f >= d.FrameCount) throw new ToolError("out_of_range", $"{key}: {f} must be 0 to {d.FrameCount - 1}.", key);
        return f;
    }

    private List<string>? LayersArg(Args a, Document d)
    {
        var arr = a.Arr("layers"); if (arr == null) return null;
        var ids = arr.Select(x => x?.GetValue<string>() ?? "").ToList();
        foreach (var id in ids) if (d.FindLayer(id) == null) throw new ToolError("not_found", $"layers: layer '{id}' does not exist in '{d.Id}'. Layers: {string.Join(", ", d.Def.Layers.Select(l => l.Id))}.", "layers", d.Def.Layers.Select(l => l.Id));
        return ids;
    }

    /// <summary>The standard preview attached to editing calls: the document, upscaled.</summary>
    internal ToolImage PreviewOf(Document d, int frame = 0, bool labels = false)
    {
        int sc = Previews.ChooseScale(d.Width, d.Height, null);
        return new ToolImage { Label = $"{d.Id} frame {frame}", Png = Previews.Render(Previews.Rgba(Session!.Project, d, frame), d.Width, d.Height, null, sc, labels) };
    }

    private ToolResponse RenderPreview(Args a)
    {
        var d = Doc(a); int frame = FrameArg(a, d); var layers = LayersArg(a, d); var rect = RectArg(a, "rect", d);
        bool labels = a.OptBool("labels") ?? false;
        var (rw, rh) = rect == null ? (d.Width, d.Height) : (rect.Value.W, rect.Value.H);
        int? requested = a.OptInt("scale");
        if (requested is < 1) throw new ToolError("out_of_range", "scale: must be at least 1.", "scale");
        int scale = Previews.ChooseScale(rw, rh, requested);
        var rgba = Previews.Rgba(Session!.Project, d, frame, layers);
        var resp = new ToolResponse();
        if (a.OptBool("crt") == true)
        {
            // a CRT preview of the area: scanlines, phosphor mask and bloom, for looking only
            var (cx, cy, cw, ch) = rect ?? (0, 0, d.Width, d.Height); var crop = new byte[cw * ch * 4];
            for (int yy = 0; yy < ch; yy++) Buffer.BlockCopy(rgba, ((cy + yy) * d.Width + cx) * 4, crop, yy * cw * 4, cw * 4);
            int cs = Math.Clamp(scale, 2, 16); var (crt, crw, crh) = Conversion.CrtFilter.Apply(crop, cw, ch, cs);
            resp.Images.Add(new ToolImage { Label = $"{d.Id} frame {frame} CRT preview at {cs}x", Png = Previews.Render(crt, crw, crh, null, 1, false) });
        }
        else
        resp.Images.Add(new ToolImage { Label = $"{d.Id} frame {frame} at {scale}x", Png = Previews.Render(rgba, d.Width, d.Height, rect, scale, labels) });
        if (rw * rh <= 64 * 64 && scale > 1) resp.Images.Add(new ToolImage { Label = "1x", Png = Previews.Render(rgba, d.Width, d.Height, rect, 1, false) });
        resp.Data["documentId"] = d.Id; resp.Data["frame"] = frame; resp.Data["scale"] = scale;
        if (requested != null && requested != scale) resp.Data["note"] = $"scale reduced from {requested} to {scale} to keep the longest side within {Previews.MaxSide} px.";
        resp.Data["warnings"] = new JsonArray();
        return resp;
    }

    private ToolResponse ContactSheet(Args a)
    {
        var s = Session ?? throw new ToolError("no_project", "No project is open.");
        var ids = a.ArrReq("ids").Select(x => x?.GetValue<string>() ?? "").ToList();
        if (ids.Count == 0 || ids.Count > 64) throw new ToolError("out_of_range", $"ids: give 1 to 64 document ids (got {ids.Count}).", "ids");
        var docs = ids.Select(id => s.Project.Documents.TryGetValue(id, out var d) ? d : throw new ToolError("not_found", $"ids: document '{id}' does not exist. Documents: {string.Join(", ", s.Project.Documents.Keys)}.", "ids", s.Project.Documents.Keys)).ToList();
        int cols = a.OptInt("columns") ?? 4;
        if (cols < 1 || cols > 16) throw new ToolError("out_of_range", "columns: must be 1 to 16.", "columns");
        var resp = new ToolResponse(); resp.Images.Add(new ToolImage { Label = "contact sheet", Png = Previews.ContactSheet(s.Project, docs, cols) });
        resp.Data["documents"] = new JsonArray(ids.Select(i => (JsonNode?)i).ToArray()); resp.Data["warnings"] = new JsonArray();
        return resp;
    }

    private ToolResponse ReadPixels(Args a)
    {
        var d = Doc(a); int frame = FrameArg(a, d);
        var rect = RectArg(a, "rect", d) ?? (0, 0, Math.Min(d.Width, 64), Math.Min(d.Height, 64));
        if (rect.W > 64 || rect.H > 64) throw new ToolError("out_of_range", $"rect: {rect.W}x{rect.H} is larger than 64x64. Read it in tiles of at most 64x64.", "rect");
        string? layer = a.Opt("layer");
        string?[] colors = new string?[rect.W * rect.H];
        var theme = Session!.Project.Theme;
        if (layer != null)
        {
            var l = d.GetLayer(layer);
            if (l.Type == "conversion")
            {
                var o = Session.Project.GetConversion(d, l);
                for (int y = 0; y < rect.H; y++) for (int x = 0; x < rect.W; x++) { int sx = rect.X + x, sy = rect.Y + y; colors[y * rect.W + x] = sx < o.W && sy < o.H ? o.Colors[sy * o.W + sx] : null; }
            }
            else
            {
                var cel = d.GetCel(layer, frame);
                for (int y = 0; y < rect.H; y++) for (int x = 0; x < rect.W; x++)
                { int v = cel?.Pixels[(rect.Y + y) * d.Width + rect.X + x] ?? 0; colors[y * rect.W + x] = v == 0 ? null : d.Def.Palette[v - 1]; }
            }
        }
        else
        {
            var rgba = Previews.Rgba(Session.Project, d, frame);
            var lookup = new Dictionary<(byte, byte, byte), string>();
            foreach (var c in theme.File.Colors) { var r = theme.Resolve(c.Id); lookup.TryAdd((r.R, r.G, r.B), c.Id); }
            for (int y = 0; y < rect.H; y++) for (int x = 0; x < rect.W; x++)
            {
                int o = ((rect.Y + y) * d.Width + rect.X + x) * 4; if (rgba[o + 3] == 0) continue;
                colors[y * rect.W + x] = lookup.TryGetValue((rgba[o], rgba[o + 1], rgba[o + 2]), out var id) ? id : $"#{rgba[o]:x2}{rgba[o + 1]:x2}{rgba[o + 2]:x2}";
            }
        }
        const string chars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        var legend = new JsonObject { ["."] = null }; var map = new Dictionary<string, char>();
        var rows = new JsonArray();
        for (int y = 0; y < rect.H; y++)
        {
            var sb = new System.Text.StringBuilder();
            for (int x = 0; x < rect.W; x++)
            {
                var c = colors[y * rect.W + x];
                if (c == null) { sb.Append('.'); continue; }
                if (!map.TryGetValue(c, out char ch)) { if (map.Count >= chars.Length) throw new ToolError("out_of_range", "rect: more than 62 distinct colours; read a smaller area.", "rect"); ch = chars[map.Count]; map[c] = ch; legend[ch.ToString()] = c; }
                sb.Append(ch);
            }
            rows.Add(sb.ToString());
        }
        return new ToolResponse { Data = new JsonObject
        {
            ["documentId"] = d.Id, ["layer"] = layer, ["frame"] = frame, ["at"] = new JsonArray(rect.X, rect.Y), ["size"] = new JsonArray(rect.W, rect.H),
            ["legend"] = legend, ["rows"] = rows, ["warnings"] = new JsonArray(),
        } };
    }

    private ToolResponse Compare(Args a)
    {
        var s = Need();
        (Document D, int F) Side(string key)
        {
            var o = a.Obj(key) ?? throw new ToolError("invalid_argument", $"compare: '{key}' is required, like {{\"documentId\": \"hero\", \"frame\": 0}}.", key);
            var sub = new Args(o, "compare." + key); var d = Doc(sub); return (d, FrameArg(sub, d));
        }
        var (da, fa) = Side("a"); var (db, fb) = Side("b");
        var ra = Previews.Rgba(s.Project, da, fa); var rb = Previews.Rgba(s.Project, db, fb);
        int w = Math.Max(da.Width, db.Width), h = Math.Max(da.Height, db.Height), changed = 0;
        var diff = new byte[w * h * 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            bool ia = x < da.Width && y < da.Height, ib = x < db.Width && y < db.Height;
            int oa = (y * da.Width + x) * 4, ob = (y * db.Width + x) * 4, od = (y * w + x) * 4;
            bool same = ia && ib && ra.AsSpan(oa, 4).SequenceEqual(rb.AsSpan(ob, 4));
            if (!same) { changed++; diff[od] = 255; diff[od + 1] = 40; diff[od + 2] = 40; diff[od + 3] = 255; }
            else if (ra[oa + 3] != 0) { diff[od] = ra[oa]; diff[od + 1] = ra[oa + 1]; diff[od + 2] = ra[oa + 2]; diff[od + 3] = 90; }
        }
        int sc = Previews.ChooseScale(w * 3 + 2, h, null);
        var resp = new ToolResponse();
        resp.Images.Add(new ToolImage { Label = "a | b | difference", Png = Previews.SideBySide(
            Previews.Render(Pad(ra, da.Width, da.Height, w, h), w, h, null, sc, false), Previews.Render(Pad(rb, db.Width, db.Height, w, h), w, h, null, sc, false), Previews.Render(diff, w, h, null, sc, false)) });
        resp.Data["changedPixels"] = changed; resp.Data["identical"] = changed == 0; resp.Data["warnings"] = new JsonArray();
        if (da.Width != db.Width || da.Height != db.Height) ((JsonArray)resp.Data["warnings"]!).Add($"The documents differ in size ({da.Width}x{da.Height} vs {db.Width}x{db.Height}); the extra area counts as changed.");
        return resp;
    }

    private static byte[] Pad(byte[] rgba, int w, int h, int nw, int nh)
    {
        if (w == nw && h == nh) return rgba;
        var o = new byte[nw * nh * 4];
        for (int y = 0; y < h; y++) Buffer.BlockCopy(rgba, y * w * 4, o, y * nw * 4, w * 4);
        return o;
    }
}

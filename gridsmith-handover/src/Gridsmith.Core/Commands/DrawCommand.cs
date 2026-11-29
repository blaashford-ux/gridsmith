using System.Text.Json.Nodes;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Commands;

/// <summary>Writes a set of (pixel, colour) pairs. Colour null erases. Grouped by colour so palette changes stay minimal.</summary>
public sealed class WritePixelsCommand(string docId, string layerId, int frame, IReadOnlyList<(Pt Pt, string? Color)> writes, string label = "Write pixels") : Command
{
    private List<PaintCommand> _paints = [];
    public override string Name => label;
    public override string? DocumentId => docId;
    public override void Validate(Project p) { foreach (var pc in Build()) pc.Validate(p); }
    private List<PaintCommand> Build()
    {
        // last write to a pixel wins; erase first so a later paint over the same pixel is not lost
        var final = new Dictionary<Pt, string?>();
        foreach (var (pt, c) in writes) final[pt] = c;
        var groups = final.GroupBy(kv => kv.Value).OrderBy(g => g.Key == null ? 0 : 1).ThenBy(g => g.Key, StringComparer.Ordinal);
        return groups.Select(g => new PaintCommand(docId, layerId, frame, g.Select(kv => kv.Key).OrderBy(p => p.Y).ThenBy(p => p.X).ToList(), g.Key)).ToList();
    }
    public override void Apply(Project p)
    {
        _paints = Build(); int done = 0;
        try { foreach (var pc in _paints) { pc.Validate(p); pc.Apply(p); done++; } }
        catch { for (int i = done - 1; i >= 0; i--) _paints[i].Undo(p); throw; }
    }
    public override void Undo(Project p) { for (int i = _paints.Count - 1; i >= 0; i--) _paints[i].Undo(p); }
}

/// <summary>The draw tool: many operations, all or nothing, one undo step. Operations see the result of earlier ones.</summary>
public sealed class DrawCommand(string docId, string layerId, int frame, JsonArray ops) : Command
{
    private readonly List<WritePixelsCommand> _applied = [];
    public override string Name => $"Draw ({ops.Count} ops)";
    public override string? DocumentId => docId;

    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId); var l = d.GetLayer(layerId);
        if (l.Type != "pixel") throw new CommandException($"layer: '{layerId}' is a {l.Type} layer; draw works on pixel layers. Flatten a conversion layer first, or draw on a pixel layer above it.");
        if (l.IsLocked) throw new CommandException($"layer: '{layerId}' is locked.");
        if (frame < 0 || frame >= d.FrameCount) throw new CommandException($"frame: {frame} must be 0 to {d.FrameCount - 1}.");
        if (ops.Count < 1 || ops.Count > 500) throw new CommandException($"ops: {ops.Count} operations given; send 1 to 500.");
        for (int i = 0; i < ops.Count; i++) DrawOps.Check(ops[i] as JsonObject ?? throw new CommandException($"ops[{i}]: must be an object with an 'op' field."), i, p, d);
    }

    public override void Apply(Project p)
    {
        _applied.Clear();
        var d = p.GetDocument(docId);
        try
        {
            for (int i = 0; i < ops.Count; i++)
            {
                var writes = DrawOps.Expand((JsonObject)ops[i]!, i, p, d, layerId, frame);
                if (writes.Count == 0) continue;
                var w = new WritePixelsCommand(docId, layerId, frame, writes);
                w.Validate(p); w.Apply(p); _applied.Add(w);
            }
        }
        catch { Undo(p); throw; }
    }

    public override void Undo(Project p) { for (int i = _applied.Count - 1; i >= 0; i--) _applied[i].Undo(p); _applied.Clear(); }
}

public static class DrawOps
{
    public static readonly string[] Names = ["pixels", "rows", "line", "rect", "ellipse", "polygon", "fill", "replace", "shade", "outline", "gradient", "spray", "pattern"];

    private static string? Color(JsonObject o, string key, int i, Project p, bool required = true)
    {
        if (!o.ContainsKey(key)) { if (required) throw new CommandException($"ops[{i}].{key}: required (a theme colour id such as grass.2, or null to erase)."); return null; }
        var n = o[key]; if (n == null) return null;
        string s = n.GetValueKind() == System.Text.Json.JsonValueKind.String ? n.GetValue<string>() : throw new CommandException($"ops[{i}].{key}: must be a theme colour id string or null.");
        if (!p.Theme.Has(s)) throw new CommandException($"ops[{i}].{key}: colour '{s}' is not in theme '{p.Theme.Id}'. Call get_state or list_themes for valid ids.");
        return s;
    }
    private static int[] Ints(JsonObject o, string key, int i, int count, bool required = true)
    {
        if (!o.ContainsKey(key) || o[key] == null) { if (required) throw new CommandException($"ops[{i}].{key}: required, an array of {count} integers."); return []; }
        if (o[key] is not JsonArray a || a.Count != count || a.Any(x => x == null || x.GetValueKind() != System.Text.Json.JsonValueKind.Number))
            throw new CommandException($"ops[{i}].{key}: must be an array of {count} integers.");
        return a.Select(x => (int)Math.Round(x!.GetValue<double>())).ToArray();
    }
    private static List<Pt> Points(JsonObject o, string key, int i, int min = 1)
    {
        if (o[key] is not JsonArray a || a.Count < min) throw new CommandException($"ops[{i}].{key}: required, an array of at least {min} [x,y] points.");
        var res = new List<Pt>();
        for (int k = 0; k < a.Count; k++)
        {
            if (a[k] is not JsonArray pa || pa.Count != 2) throw new CommandException($"ops[{i}].{key}[{k}]: must be [x, y].");
            res.Add(new Pt((int)Math.Round(pa[0]!.GetValue<double>()), (int)Math.Round(pa[1]!.GetValue<double>())));
        }
        return res;
    }

    public static void Check(JsonObject o, int i, Project p, Document d)
    {
        string op = o["op"]?.GetValue<string>() ?? throw new CommandException($"ops[{i}].op: required. One of {string.Join(", ", Names)}.");
        if (!Names.Contains(op)) throw new CommandException($"ops[{i}].op: '{op}' must be one of {string.Join(", ", Names)}.");
        // parse everything now so errors name the field before anything is drawn; bounds are checked per op
        void InCanvas(Pt pt, string what) { if (pt.X < 0 || pt.Y < 0 || pt.X >= d.Width || pt.Y >= d.Height) throw new CommandException($"ops[{i}].{what}: point ({pt.X},{pt.Y}) is outside the {d.Width}x{d.Height} canvas (x 0 to {d.Width - 1}, y 0 to {d.Height - 1})."); }
        switch (op)
        {
            case "pixels": Color(o, "color", i, p); foreach (var pt in Points(o, "points", i)) InCanvas(pt, "points"); break;
            case "rows":
            {
                var at = Ints(o, "at", i, 2);
                if (o["legend"] is not JsonObject legend) throw new CommandException($"ops[{i}].legend: required, an object mapping one character to a theme colour id or null.");
                foreach (var (k, v) in legend)
                {
                    if (k.Length != 1) throw new CommandException($"ops[{i}].legend: key '{k}' must be a single character.");
                    if (v != null && !p.Theme.Has(v.GetValue<string>())) throw new CommandException($"ops[{i}].legend.{k}: colour '{v}' is not in theme '{p.Theme.Id}'.");
                }
                if (o["rows"] is not JsonArray rows || rows.Count == 0) throw new CommandException($"ops[{i}].rows: required, an array of strings.");
                for (int r = 0; r < rows.Count; r++)
                {
                    string row = rows[r]!.GetValue<string>();
                    foreach (char ch in row) if (!legend.ContainsKey(ch.ToString())) throw new CommandException($"ops[{i}].rows[{r}]: character '{ch}' is not in the legend.");
                    if (at[0] < 0 || at[0] + row.Length > d.Width || at[1] + r < 0 || at[1] + r >= d.Height) throw new CommandException($"ops[{i}].rows[{r}]: runs outside the {d.Width}x{d.Height} canvas starting at ({at[0]},{at[1]}).");
                }
                break;
            }
            case "line":
                Color(o, "color", i, p); Ints(o, "from", i, 2); Ints(o, "to", i, 2);
                if (o["width"] != null && o["width"]!.GetValue<int>() < 1) throw new CommandException($"ops[{i}].width: must be at least 1.");
                InCanvas(new Pt(Ints(o, "from", i, 2)[0], Ints(o, "from", i, 2)[1]), "from"); InCanvas(new Pt(Ints(o, "to", i, 2)[0], Ints(o, "to", i, 2)[1]), "to"); break;
            case "rect" or "ellipse":
            {
                Color(o, "color", i, p); var r = Ints(o, "rect", i, 4);
                if (r[2] < 1 || r[3] < 1) throw new CommandException($"ops[{i}].rect: width and height must be at least 1.");
                if (r[0] < 0 || r[1] < 0 || r[0] + r[2] > d.Width || r[1] + r[3] > d.Height) throw new CommandException($"ops[{i}].rect: [{r[0]},{r[1]},{r[2]},{r[3]}] leaves the {d.Width}x{d.Height} canvas.");
                break;
            }
            case "polygon": Color(o, "color", i, p); foreach (var pt in Points(o, "points", i, 3)) InCanvas(pt, "points"); break;
            case "fill": Color(o, "color", i, p); var at2 = Ints(o, "at", i, 2); InCanvas(new Pt(at2[0], at2[1]), "at"); break;
            case "replace": Color(o, "from", i, p); Color(o, "to", i, p); if (o["rect"] != null) Ints(o, "rect", i, 4); break;
            case "shade":
                foreach (var pt in Points(o, "points", i)) InCanvas(pt, "points");
                if (o["steps"] == null) throw new CommandException($"ops[{i}].steps: required, an integer (negative darkens, positive lightens).");
                break;
            case "outline": Color(o, "color", i, p); break;
            case "gradient":
            {
                var r = Ints(o, "rect", i, 4);
                if (r[2] < 1 || r[3] < 1 || r[0] < 0 || r[1] < 0 || r[0] + r[2] > d.Width || r[1] + r[3] > d.Height) throw new CommandException($"ops[{i}].rect: [{r[0]},{r[1]},{r[2]},{r[3]}] must lie inside the {d.Width}x{d.Height} canvas.");
                Colors(o, "colors", i, p);
                break;
            }
            case "spray": Color(o, "color", i, p); var at3 = Ints(o, "at", i, 2); InCanvas(new Pt(at3[0], at3[1]), "at"); break;
            case "pattern":
            {
                var r = Ints(o, "rect", i, 4);
                if (r[2] < 1 || r[3] < 1 || r[0] < 0 || r[1] < 0 || r[0] + r[2] > d.Width || r[1] + r[3] > d.Height) throw new CommandException($"ops[{i}].rect: [{r[0]},{r[1]},{r[2]},{r[3]}] must lie inside the {d.Width}x{d.Height} canvas.");
                if (o["rows"] is not JsonArray || o["legend"] is not JsonObject) throw new CommandException($"ops[{i}]: pattern needs 'rows' (strings) and 'legend' (character to colour id or null).");
                break;
            }
        }
        if (o["symmetry"] != null)
        {
            string sym = o["symmetry"]!.GetValue<string>();
            if (!PaintTools_SymmetryModes.Contains(sym)) throw new CommandException($"ops[{i}].symmetry: '{sym}' must be one of {string.Join(", ", PaintTools_SymmetryModes)}.");
            if (sym == "diagonal" && d.Width != d.Height) throw new CommandException($"ops[{i}].symmetry: diagonal needs a square canvas (this one is {d.Width}x{d.Height}).");
        }
        if (o["brush"] is JsonObject b)
        {
            string shape = b["shape"]?.GetValue<string>() ?? "square"; int size = b["size"]?.GetValue<int>() ?? 1;
            if (shape is not ("square" or "round")) throw new CommandException($"ops[{i}].brush.shape: '{shape}' must be square or round.");
            if (size < 1 || size > 64) throw new CommandException($"ops[{i}].brush.size: {size} must be 1 to 64.");
        }
    }

    private static readonly string[] PaintTools_SymmetryModes = Documents.SymmetryModes.All;

    private static List<string> Colors(JsonObject o, string key, int i, Project p)
    {
        if (o[key] is not JsonArray a || a.Count < 2) throw new CommandException($"ops[{i}].{key}: required, an array of at least 2 theme colour ids (dark to light).");
        var res = new List<string>();
        foreach (var n in a)
        {
            string c = n?.GetValue<string>() ?? throw new CommandException($"ops[{i}].{key}: colours must be strings.");
            if (!p.Theme.Has(c)) throw new CommandException($"ops[{i}].{key}: colour '{c}' is not in theme '{p.Theme.Id}'.");
            res.Add(c);
        }
        return res;
    }

    private static string? ColorAt(Document d, string layer, int frame, int x, int y)
    {
        var cel = d.GetCel(layer, frame); if (cel == null) return null;
        int v = cel.Pixels[y * d.Width + x]; return v == 0 ? null : d.Def.Palette[v - 1];
    }

    public static List<(Pt, string?)> Expand(JsonObject o, int i, Project p, Document d, string layer, int frame)
    {
        string op = o["op"]!.GetValue<string>();
        var w = new List<(Pt, string?)>();
        void Add(int x, int y, string? c) { if (x >= 0 && y >= 0 && x < d.Width && y < d.Height) w.Add((new Pt(x, y), c)); }
        bool fill = o["fill"]?.GetValue<bool>() ?? false;
        switch (op)
        {
            case "pixels": { var c = Color(o, "color", i, p); foreach (var pt in Points(o, "points", i)) Add(pt.X, pt.Y, c); break; }
            case "rows":
            {
                var at = Ints(o, "at", i, 2); var legend = (JsonObject)o["legend"]!; var rows = (JsonArray)o["rows"]!;
                for (int r = 0; r < rows.Count; r++)
                {
                    string row = rows[r]!.GetValue<string>();
                    for (int k = 0; k < row.Length; k++) { var v = legend[row[k].ToString()]; Add(at[0] + k, at[1] + r, v?.GetValue<string>()); }
                }
                break;
            }
            case "line":
            {
                var c = Color(o, "color", i, p); var a = Ints(o, "from", i, 2); var b = Ints(o, "to", i, 2);
                int width = o["width"]?.GetValue<int>() ?? 1; bool pp = o["pixelPerfect"]?.GetValue<bool>() ?? false;
                var path = Raster.Line(a[0], a[1], b[0], b[1]); if (pp) path = Raster.PixelPerfect(path);
                foreach (var pt in path)
                    for (int dy = -(width - 1) / 2; dy <= width / 2; dy++) for (int dx = -(width - 1) / 2; dx <= width / 2; dx++) Add(pt.X + dx, pt.Y + dy, c);
                break;
            }
            case "rect":
            {
                var c = Color(o, "color", i, p); var r = Ints(o, "rect", i, 4);
                for (int y = r[1]; y < r[1] + r[3]; y++) for (int x = r[0]; x < r[0] + r[2]; x++)
                    if (fill || x == r[0] || y == r[1] || x == r[0] + r[2] - 1 || y == r[1] + r[3] - 1) Add(x, y, c);
                break;
            }
            case "ellipse":
            {
                var c = Color(o, "color", i, p); var r = Ints(o, "rect", i, 4);
                double cx = r[0] + r[2] / 2.0, cy = r[1] + r[3] / 2.0, rx = r[2] / 2.0, ry = r[3] / 2.0;
                bool In(double x, double y) { double dx = (x + 0.5 - cx) / rx, dy = (y + 0.5 - cy) / ry; return dx * dx + dy * dy <= 1.0; }
                for (int y = r[1]; y < r[1] + r[3]; y++) for (int x = r[0]; x < r[0] + r[2]; x++)
                {
                    if (!In(x, y)) continue;
                    bool edge = !In(x - 1, y) || !In(x + 1, y) || !In(x, y - 1) || !In(x, y + 1);
                    if (fill || edge) Add(x, y, c);
                }
                break;
            }
            case "polygon":
            {
                var c = Color(o, "color", i, p); var pts = Points(o, "points", i, 3);
                if (fill)
                {
                    int minY = pts.Min(q => q.Y), maxY = pts.Max(q => q.Y), minX = pts.Min(q => q.X), maxX = pts.Max(q => q.X);
                    for (int y = minY; y <= maxY; y++) for (int x = minX; x <= maxX; x++)
                    {
                        bool inside = false;
                        for (int a = 0, b = pts.Count - 1; a < pts.Count; b = a++)
                        {
                            double yy = y + 0.5, xx = x + 0.5;
                            if ((pts[a].Y > yy) != (pts[b].Y > yy) && xx < (double)(pts[b].X - pts[a].X) * (yy - pts[a].Y) / (pts[b].Y - pts[a].Y) + pts[a].X) inside = !inside;
                        }
                        if (inside) Add(x, y, c);
                    }
                }
                for (int a = 0; a < pts.Count; a++) { var b = pts[(a + 1) % pts.Count]; foreach (var pt in Raster.Line(pts[a].X, pts[a].Y, b.X, b.Y)) Add(pt.X, pt.Y, c); }
                break;
            }
            case "fill":
            {
                var c = Color(o, "color", i, p); var at = Ints(o, "at", i, 2); bool contiguous = o["contiguous"]?.GetValue<bool>() ?? true;
                var cel = d.GetCel(layer, frame); var px = cel?.Pixels ?? new byte[d.Width * d.Height];
                foreach (var pt in Raster.FloodRegion(px, d.Width, d.Height, at[0], at[1], contiguous)) Add(pt.X, pt.Y, c);
                break;
            }
            case "replace":
            {
                var from = Color(o, "from", i, p); var to = Color(o, "to", i, p);
                int x0 = 0, y0 = 0, x1 = d.Width, y1 = d.Height;
                if (o["rect"] != null) { var r = Ints(o, "rect", i, 4); x0 = r[0]; y0 = r[1]; x1 = r[0] + r[2]; y1 = r[1] + r[3]; }
                for (int y = Math.Max(0, y0); y < Math.Min(d.Height, y1); y++) for (int x = Math.Max(0, x0); x < Math.Min(d.Width, x1); x++)
                    if (ColorAt(d, layer, frame, x, y) == from) Add(x, y, to);
                break;
            }
            case "shade":
            {
                int steps = o["steps"]!.GetValue<int>();
                foreach (var pt in Points(o, "points", i))
                {
                    var cur = ColorAt(d, layer, frame, pt.X, pt.Y); if (cur == null) continue;
                    var next = StepAlongRamp(p, cur, steps); if (next != null) Add(pt.X, pt.Y, next);
                }
                break;
            }
            case "gradient":
            {
                var r = Ints(o, "rect", i, 4); var ramp = Colors(o, "colors", i, p);
                w.AddRange(PaintTools.Gradient((r[0], r[1], r[2], r[3]), ramp, o["direction"]?.GetValue<string>() ?? "down", o["dither"]?.GetValue<bool>() ?? true).Select(t => (t.Item1, t.Item2)));
                break;
            }
            case "spray":
            {
                var c = Color(o, "color", i, p); var at = Ints(o, "at", i, 2);
                foreach (var pt in PaintTools.Spray(new Pt(at[0], at[1]), o["radius"]?.GetValue<int>() ?? 4, o["density"]?.GetValue<double>() ?? 0.4, (ulong)(o["seed"]?.GetValue<long>() ?? 1))) Add(pt.X, pt.Y, c);
                break;
            }
            case "pattern":
            {
                var r = Ints(o, "rect", i, 4); var rows = ((JsonArray)o["rows"]!).Select(x => x!.GetValue<string>()).ToList();
                var legend = ((JsonObject)o["legend"]!).ToDictionary(kv => kv.Key[0], kv => kv.Value?.GetValue<string>());
                var pixels = new List<Pt>(); for (int y = r[1]; y < r[1] + r[3]; y++) for (int x = r[0]; x < r[0] + r[2]; x++) pixels.Add(new Pt(x, y));
                w.AddRange(PaintTools.PatternFill(pixels, rows, legend));
                break;
            }
            case "outline":
            {
                var c = Color(o, "color", i, p); bool inner = o["inner"]?.GetValue<bool>() ?? false;
                var cel = d.GetCel(layer, frame); if (cel == null) break;
                bool Opaque(int x, int y) => x >= 0 && y >= 0 && x < d.Width && y < d.Height && cel.Pixels[y * d.Width + x] != 0;
                for (int y = 0; y < d.Height; y++) for (int x = 0; x < d.Width; x++)
                {
                    bool near = !Opaque(x - 1, y) || !Opaque(x + 1, y) || !Opaque(x, y - 1) || !Opaque(x, y + 1);
                    bool anyNeighbour = Opaque(x - 1, y) || Opaque(x + 1, y) || Opaque(x, y - 1) || Opaque(x, y + 1);
                    if (inner) { if (Opaque(x, y) && near) Add(x, y, c); }
                    else if (!Opaque(x, y) && anyNeighbour) Add(x, y, c);
                }
                break;
            }
        }
        if (o["brush"] is JsonObject bo && op is "pixels" or "line" or "polygon" or "spray")
        {
            string shape = bo["shape"]?.GetValue<string>() ?? "square"; int size = bo["size"]?.GetValue<int>() ?? 1;
            if (size > 1)
            {
                var stamped = new List<(Pt, string?)>();
                foreach (var (pt, c) in w) foreach (var q in PaintTools.BrushStamp(shape, size, pt)) stamped.Add((q, c));
                w = stamped;
            }
        }
        if (o["symmetry"] != null) w = PaintTools.ApplySymmetry(w, o["symmetry"]!.GetValue<string>(), d.Width, d.Height);
        // 'tile' wraps and brush stamps may leave the canvas; the canvas edge simply clips them
        return w.Where(t => t.Item1.X >= 0 && t.Item1.Y >= 0 && t.Item1.X < d.Width && t.Item1.Y < d.Height).ToList();
    }

    /// <summary>Moves a colour along the theme ramp it belongs to. Returns null if it is not on any ramp.</summary>
    public static string? StepAlongRamp(Project p, string colorId, int steps)
    {
        foreach (var mat in p.Theme.Materials)
        {
            var ramp = p.Theme.Ramp(mat); int idx = ramp.ToList().IndexOf(colorId);
            if (idx >= 0) return ramp[Math.Clamp(idx + steps, 0, ramp.Count - 1)];
        }
        return null;
    }
}

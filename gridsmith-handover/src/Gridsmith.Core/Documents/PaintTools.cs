using Gridsmith.Core.Util;
namespace Gridsmith.Core.Documents;

public static class SymmetryModes
{
    public static readonly string[] All = ["none", "h", "v", "both", "diagonal", "tile"];
}

/// <summary>Symmetry, brushes, gradients and spray: pure functions from points to points, shared by the editor and MCP.</summary>
public static class PaintTools
{
    /// <summary>
    /// Mirrors writes. h mirrors left-right, v top-bottom, both does all four, diagonal swaps x and y (square canvases only),
    /// tile repeats the drawing at every wrap-around offset so edges join.
    /// </summary>
    public static List<(Pt Pt, string? Color)> ApplySymmetry(IReadOnlyList<(Pt Pt, string? Color)> writes, string mode, int w, int h)
    {
        if (mode == "none") return writes.ToList();
        if (!SymmetryModes.All.Contains(mode)) throw new CommandException($"symmetry: '{mode}' must be one of {string.Join(", ", SymmetryModes.All)}.");
        if (mode == "diagonal" && w != h) throw new CommandException($"symmetry: diagonal needs a square canvas (this one is {w}x{h}).");
        var res = new List<(Pt, string?)>(writes.Count * 4);
        foreach (var (p, c) in writes)
        {
            res.Add((p, c));
            switch (mode)
            {
                case "h": res.Add((new Pt(w - 1 - p.X, p.Y), c)); break;
                case "v": res.Add((new Pt(p.X, h - 1 - p.Y), c)); break;
                case "both": res.Add((new Pt(w - 1 - p.X, p.Y), c)); res.Add((new Pt(p.X, h - 1 - p.Y), c)); res.Add((new Pt(w - 1 - p.X, h - 1 - p.Y), c)); break;
                case "diagonal": res.Add((new Pt(p.Y, p.X), c)); break;
                case "tile":
                    // a point that left the canvas comes back on the opposite side
                    res.RemoveAt(res.Count - 1);
                    res.Add((new Pt(((p.X % w) + w) % w, ((p.Y % h) + h) % h), c));
                    break;
            }
        }
        return res;
    }

    public static List<Pt> BrushStamp(string shape, int size, Pt at, IReadOnlyList<Pt>? custom = null)
    {
        if (size < 1 || size > 64) throw new CommandException($"brush.size: {size} must be 1 to 64.");
        var pts = new List<Pt>();
        switch (shape)
        {
            case "square":
                for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) pts.Add(new Pt(at.X + x - (size - 1) / 2, at.Y + y - (size - 1) / 2));
                break;
            case "round":
            {
                double r = size / 2.0, c = (size - 1) / 2.0;
                for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
                    if ((x - c) * (x - c) + (y - c) * (y - c) <= r * r - (size > 2 ? 0.25 : 0)) pts.Add(new Pt(at.X + x - (size - 1) / 2, at.Y + y - (size - 1) / 2));
                break;
            }
            case "custom":
                if (custom == null || custom.Count == 0) throw new CommandException("brush.points: a custom brush needs at least one [x,y] offset.");
                foreach (var o in custom) pts.Add(new Pt(at.X + o.X, at.Y + o.Y));
                break;
            default: throw new CommandException($"brush.shape: '{shape}' must be square, round or custom.");
        }
        return pts;
    }

    /// <summary>Stamps the brush along a path, one stamp every 'spacing' path points.</summary>
    public static List<Pt> BrushStroke(IReadOnlyList<Pt> path, string shape, int size, int spacing = 1, IReadOnlyList<Pt>? custom = null)
    {
        if (spacing < 1) throw new CommandException($"brush.spacing: {spacing} must be at least 1.");
        var res = new List<Pt>();
        for (int i = 0; i < path.Count; i += spacing) res.AddRange(BrushStamp(shape, size, path[i], custom));
        return res;
    }

    /// <summary>Pattern fill: tiles a small pattern (rows of characters mapped through a legend) over a set of pixels, anchored at the canvas origin.</summary>
    public static List<(Pt, string?)> PatternFill(IEnumerable<Pt> pixels, IReadOnlyList<string> rows, IReadOnlyDictionary<char, string?> legend)
    {
        if (rows.Count == 0 || rows.Any(r => r.Length != rows[0].Length)) throw new CommandException("pattern: rows must be non-empty and all the same length.");
        var res = new List<(Pt, string?)>();
        foreach (var p in pixels)
        {
            char ch = rows[((p.Y % rows.Count) + rows.Count) % rows.Count][((p.X % rows[0].Length) + rows[0].Length) % rows[0].Length];
            if (!legend.TryGetValue(ch, out var c)) throw new CommandException($"pattern: character '{ch}' is not in the legend.");
            if (c != null || legend.ContainsKey(ch)) res.Add((p, c));
        }
        return res;
    }

    private static readonly int[,] Bayer4 = { { 0, 8, 2, 10 }, { 12, 4, 14, 6 }, { 3, 11, 1, 9 }, { 15, 7, 13, 5 } };

    /// <summary>
    /// A gradient over a rect through a ramp of colours (dark to light), dithered with a 4x4 Bayer matrix so a small palette still shows a smooth blend.
    /// direction is "down", "up", "right", "left" or "radial".
    /// </summary>
    public static List<(Pt, string?)> Gradient((int X, int Y, int W, int H) rect, IReadOnlyList<string> ramp, string direction, bool dither = true)
    {
        if (ramp.Count < 2) throw new CommandException("colors: a gradient needs at least 2 colours.");
        if (direction is not ("down" or "up" or "right" or "left" or "radial")) throw new CommandException($"direction: '{direction}' must be down, up, right, left or radial.");
        var res = new List<(Pt, string?)>();
        for (int y = 0; y < rect.H; y++)
            for (int x = 0; x < rect.W; x++)
            {
                double t = direction switch
                {
                    "down" => rect.H == 1 ? 0 : (double)y / (rect.H - 1),
                    "up" => rect.H == 1 ? 0 : 1.0 - (double)y / (rect.H - 1),
                    "right" => rect.W == 1 ? 0 : (double)x / (rect.W - 1),
                    "left" => rect.W == 1 ? 0 : 1.0 - (double)x / (rect.W - 1),
                    _ => Math.Min(1.0, Math.Sqrt(Math.Pow((x - (rect.W - 1) / 2.0) / Math.Max(1, rect.W / 2.0), 2) + Math.Pow((y - (rect.H - 1) / 2.0) / Math.Max(1, rect.H / 2.0), 2))),
                };
                double pos = t * (ramp.Count - 1); int lo = (int)Math.Floor(pos); if (lo >= ramp.Count - 1) lo = ramp.Count - 2;
                double frac = pos - lo;
                double thr = dither ? (Bayer4[y & 3, x & 3] + 0.5) / 16.0 : 0.5;
                res.Add((new Pt(rect.X + x, rect.Y + y), frac > thr ? ramp[lo + 1] : ramp[lo]));
            }
        return res;
    }

    /// <summary>Spray: random pixels within a radius, seeded so the same call always paints the same pixels.</summary>
    public static List<Pt> Spray(Pt centre, int radius, double density, ulong seed)
    {
        if (radius < 1 || radius > 64) throw new CommandException($"radius: {radius} must be 1 to 64.");
        if (density is <= 0 or > 1) throw new CommandException($"density: {density} must be above 0 and at most 1.");
        var rng = new Pcg32(seed); var res = new List<Pt>();
        for (int y = -radius; y <= radius; y++) for (int x = -radius; x <= radius; x++)
            if (x * x + y * y <= radius * radius && rng.NextDouble() < density) res.Add(new Pt(centre.X + x, centre.Y + y));
        return res;
    }
}

/// <summary>A set of selected pixels. Built from rect, lasso, wand or colour, combined by add and subtract.</summary>
public sealed class Selection
{
    public int W { get; }
    public int H { get; }
    public bool[] Mask { get; }
    public Selection(int w, int h) { W = w; H = h; Mask = new bool[w * h]; }
    public int Count => Mask.Count(m => m);
    public bool this[int x, int y] => x >= 0 && y >= 0 && x < W && y < H && Mask[y * W + x];

    public static Selection Rect(int w, int h, int x, int y, int rw, int rh)
    {
        var s = new Selection(w, h);
        for (int j = Math.Max(0, y); j < Math.Min(h, y + rh); j++) for (int i = Math.Max(0, x); i < Math.Min(w, x + rw); i++) s.Mask[j * w + i] = true;
        return s;
    }
    public static Selection Lasso(int w, int h, IReadOnlyList<Pt> poly)
    {
        if (poly.Count < 3) throw new CommandException("lasso: needs at least 3 points.");
        var s = new Selection(w, h);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            bool inside = false;
            for (int a = 0, b = poly.Count - 1; a < poly.Count; b = a++)
                if ((poly[a].Y > y + 0.5) != (poly[b].Y > y + 0.5) && x + 0.5 < (double)(poly[b].X - poly[a].X) * (y + 0.5 - poly[a].Y) / (poly[b].Y - poly[a].Y) + poly[a].X) inside = !inside;
            s.Mask[y * w + x] = inside;
        }
        return s;
    }
    /// <summary>Magic wand: the region around (x,y) with the same index (contiguous) or every pixel with that index.</summary>
    public static Selection Wand(byte[] px, int w, int h, int x, int y, bool contiguous = true)
    {
        var s = new Selection(w, h);
        foreach (var p in Raster.FloodRegion(px, w, h, x, y, contiguous)) s.Mask[p.Y * w + p.X] = true;
        return s;
    }
    public static Selection ByIndex(byte[] px, int w, int h, byte index)
    {
        var s = new Selection(w, h); for (int i = 0; i < px.Length; i++) s.Mask[i] = px[i] == index; return s;
    }
    public Selection Add(Selection o) { var r = Clone(); for (int i = 0; i < Mask.Length; i++) r.Mask[i] |= o.Mask[i]; return r; }
    public Selection Subtract(Selection o) { var r = Clone(); for (int i = 0; i < Mask.Length; i++) r.Mask[i] &= !o.Mask[i]; return r; }
    public Selection Invert() { var r = Clone(); for (int i = 0; i < Mask.Length; i++) r.Mask[i] = !r.Mask[i]; return r; }
    public Selection Clone() { var r = new Selection(W, H); Array.Copy(Mask, r.Mask, Mask.Length); return r; }
    /// <summary>Pixels just outside the selection (4-neighbour border).</summary>
    public Selection Outline()
    {
        var r = new Selection(W, H);
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            if (!this[x, y] && (this[x - 1, y] || this[x + 1, y] || this[x, y - 1] || this[x, y + 1])) r.Mask[y * W + x] = true;
        return r;
    }
    public IEnumerable<Pt> Points() { for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (Mask[y * W + x]) yield return new Pt(x, y); }
}

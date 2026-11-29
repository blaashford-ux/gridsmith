using Gridsmith.Core.Formats;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Conversion;

public enum OverrideMode { Keep, Rescale, Discard }

public static class GridTools
{
    /// <summary>A grid with cols x rows output pixels, square cells sized so the whole image fits, centred on it.</summary>
    public static GridDef FitGrid(int imgW, int imgH, int cols, int rows)
    {
        double cell = Math.Max((double)imgW / cols, (double)imgH / rows);
        return new GridDef { CellW = cell, CellH = cell, Cols = cols, Rows = rows, OriginX = (imgW - cell * cols) / 2, OriginY = (imgH - cell * rows) / 2 };
    }

    /// <summary>A grid with a chosen cell size, covering the image from its top-left with as many cells as fit.</summary>
    public static GridDef CellGrid(int imgW, int imgH, double cellW, double cellH)
    {
        if (cellW <= 0 || cellH <= 0) throw new CommandException($"cell size: must be above 0 (got {cellW} x {cellH}).");
        return new GridDef { CellW = cellW, CellH = cellH, OriginX = 0, OriginY = 0, Cols = Math.Max(1, (int)Math.Floor(imgW / cellW)), Rows = Math.Max(1, (int)Math.Floor(imgH / cellH)) };
    }

    public static readonly string[] FitModes = ["fit", "fill", "stretch"];

    /// <summary>
    /// Places a cols x rows grid over a rectangle of the source (a crop box, or the whole image) whatever its aspect ratio.
    /// fit: square cells sized so the whole rectangle is inside the grid (spare space at the sides). fill: square cells that cover the
    /// grid completely (the rectangle's overflow is cut off). stretch: non-square cells, the rectangle fills the grid exactly.
    /// </summary>
    public static GridDef FitToRect(double x, double y, double w, double h, int cols, int rows, string mode = "fit")
    {
        if (w <= 0 || h <= 0) throw new CommandException($"rect: width and height must be above 0 (got {w} x {h}).");
        if (!FitModes.Contains(mode)) throw new CommandException($"mode: '{mode}' must be one of {string.Join(", ", FitModes)}.");
        double cw, ch;
        if (mode == "stretch") { cw = w / cols; ch = h / rows; }
        else { cw = ch = mode == "fit" ? Math.Max(w / cols, h / rows) : Math.Min(w / cols, h / rows); }
        return new GridDef { CellW = cw, CellH = ch, Cols = cols, Rows = rows, OriginX = x + (w - cw * cols) / 2, OriginY = y + (h - ch * rows) / 2 };
    }

    public static bool GridChangeAffectsOverrides(GridDef oldG, GridDef newG, IReadOnlyList<OverrideDef>? overrides) =>
        overrides is { Count: > 0 } && (oldG.Cols != newG.Cols || oldG.Rows != newG.Rows);

    /// <summary>Keep: same positions (those outside the new grid are dropped). Rescale: positions scale with the grid size. Discard: none.</summary>
    public static List<OverrideDef>? RemapOverrides(GridDef oldG, GridDef newG, IReadOnlyList<OverrideDef>? overrides, OverrideMode mode)
    {
        if (overrides == null || mode == OverrideMode.Discard) return null;
        var res = new Dictionary<(int, int), OverrideDef>();
        foreach (var o in overrides)
        {
            int x = o.X, y = o.Y;
            if (mode == OverrideMode.Rescale)
            {
                x = (int)Math.Floor((o.X + 0.5) * newG.Cols / oldG.Cols);
                y = (int)Math.Floor((o.Y + 0.5) * newG.Rows / oldG.Rows);
            }
            if (x < 0 || y < 0 || x >= newG.Cols || y >= newG.Rows) continue;
            res[(x, y)] = new OverrideDef { X = x, Y = y, Color = o.Color };
        }
        return res.Count == 0 ? null : res.Values.OrderBy(o => o.Y).ThenBy(o => o.X).ToList();
    }

    /// <summary>
    /// Finds the cell size and offset of an image that is already blocky (an upscaled pixel-art image).
    /// Returns null when no block structure is found.
    /// </summary>
    public static GridDef? DetectBlocks(SourceImage img, int maxCell = 64)
    {
        var px = DetectAxis(img, horizontal: true, maxCell);
        var py = DetectAxis(img, horizontal: false, maxCell);
        if (px == null || py == null) return null;
        var (cw, ox) = px.Value; var (ch, oy) = py.Value;
        int cols = (img.W - ox) / cw, rows = (img.H - oy) / ch;
        if (cols < 1 || rows < 1) return null;
        return new GridDef { CellW = cw, CellH = ch, OriginX = ox, OriginY = oy, Cols = cols, Rows = rows };
    }

    private static (int Size, int Offset)? DetectAxis(SourceImage img, bool horizontal, int maxCell)
    {
        int n = horizontal ? img.W : img.H, m = horizontal ? img.H : img.W;
        // edge[i] = total colour difference between line i-1 and line i
        var edge = new double[n];
        for (int i = 1; i < n; i++)
        {
            double sum = 0;
            for (int j = 0; j < m; j++)
            {
                int a = horizontal ? (j * img.W + i - 1) * 4 : ((i - 1) * img.W + j) * 4;
                int b = horizontal ? (j * img.W + i) * 4 : (i * img.W + j) * 4;
                sum += Math.Abs(img.Rgba[a] - img.Rgba[b]) + Math.Abs(img.Rgba[a + 1] - img.Rgba[b + 1]) + Math.Abs(img.Rgba[a + 2] - img.Rgba[b + 2]) + Math.Abs(img.Rgba[a + 3] - img.Rgba[b + 3]);
            }
            edge[i] = sum;
        }
        double total = edge.Sum();
        if (total <= 0) return null;
        // A true grid of size s and phase p puts (almost) all edge energy on lines i where (i - p) % s == 0.
        (int, int)? best = null; double bestScore = 0.97;
        for (int s = 2; s <= Math.Min(maxCell, n / 2); s++)
            for (int p = 0; p < s; p++)
            {
                double on = 0;
                for (int i = p == 0 ? s : p; i < n; i += s) on += edge[i];
                double frac = on / total;
                if (frac > bestScore + 1e-9 || (best == null && frac >= 0.97)) { best = (s, p); bestScore = frac; }
                else if (best is { } b && Math.Abs(frac - bestScore) < 1e-9 && s % b.Item1 != 0 && b.Item1 % s != 0) { /* keep first */ }
            }
        if (best == null) return null;
        // Prefer the smallest cell size explaining the structure: a grid of size s also explains multiples of s.
        var (bs, bp) = best.Value;
        for (int d = 2; d < bs; d++)
            if (bs % d == 0)
            {
                int cand = d; for (int p = 0; p < cand; p++) if ((bp - p) % cand == 0)
                {
                    double on = 0; for (int i = p == 0 ? cand : p; i < n; i += cand) on += edge[i];
                    if (on / total >= 0.97) return (cand, p);
                }
            }
        return (bs, bp);
    }
}

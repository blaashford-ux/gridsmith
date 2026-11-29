using Gridsmith.Core.Formats;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Conversion;

/// <summary>
/// Which pixels of the adjusted source image are removed. Stored beside the source as a PNG whose alpha is 0 where removed,
/// so the source image itself is never touched.
/// </summary>
public sealed class RemovalMask
{
    public int W { get; }
    public int H { get; }
    public bool[] Removed { get; }
    public RemovalMask(int w, int h) { W = w; H = h; Removed = new bool[w * h]; }

    public RemovalMask Clone() { var m = new RemovalMask(W, H); Array.Copy(Removed, m.Removed, Removed.Length); return m; }

    public byte[] ToPng()
    {
        var rgba = new byte[W * H * 4];
        for (int i = 0; i < Removed.Length; i++) { rgba[i * 4] = rgba[i * 4 + 1] = rgba[i * 4 + 2] = 255; rgba[i * 4 + 3] = (byte)(Removed[i] ? 0 : 255); }
        return Png.WriteRgba(W, H, rgba);
    }

    public static RemovalMask FromPng(byte[] png)
    {
        var (w, h, rgba) = Png.ReadRgba(png);
        var m = new RemovalMask(w, h);
        for (int i = 0; i < m.Removed.Length; i++) m.Removed[i] = rgba[i * 4 + 3] == 0;
        return m;
    }

    /// <summary>Grows the removed area outward by n pixels (eats a halo left around a lasso line). 4-connected.</summary>
    public void GrowRemoval(int n)
    {
        if (n < 1 || n > 32) throw new CommandException($"amount: {n} must be 1 to 32.");
        for (int k = 0; k < n; k++)
        {
            var src = (bool[])Removed.Clone();
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                if (!src[y * W + x] && ((x > 0 && src[y * W + x - 1]) || (x < W - 1 && src[y * W + x + 1]) || (y > 0 && src[(y - 1) * W + x]) || (y < H - 1 && src[(y + 1) * W + x]))) Removed[y * W + x] = true;
        }
    }

    /// <summary>Shrinks the removed area by n pixels (gives back edge pixels the lasso cut too deep).</summary>
    public void ShrinkRemoval(int n)
    {
        if (n < 1 || n > 32) throw new CommandException($"amount: {n} must be 1 to 32.");
        for (int k = 0; k < n; k++)
        {
            var src = (bool[])Removed.Clone();
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                if (src[y * W + x] && ((x > 0 && !src[y * W + x - 1]) || (x < W - 1 && !src[y * W + x + 1]) || (y > 0 && !src[(y - 1) * W + x]) || (y < H - 1 && !src[(y + 1) * W + x]))) Removed[y * W + x] = false;
        }
    }

    /// <summary>Bounding box of the pixels that are still there (not removed, not transparent), or null if none.</summary>
    public (int X, int Y, int W, int H)? KeptBounds(SourceImage img)
    {
        Check(img); int x0 = W, y0 = H, x1 = -1, y1 = -1;
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            if (!Removed[y * W + x] && img.Rgba[(y * W + x) * 4 + 3] > 0) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
        return x1 < 0 ? null : (x0, y0, x1 - x0 + 1, y1 - y0 + 1);
    }

    private void Check(SourceImage img) { if (img.W != W || img.H != H) throw new CommandException($"mask: is {W}x{H} but the image is {img.W}x{img.H}."); }

    /// <summary>Remove every pixel within tolerance (0..1 of the RGB cube diagonal) of the key colour.</summary>
    public void ColorKey(SourceImage img, Rgb key, double tolerance)
    {
        Check(img); CheckTol(tolerance);
        for (int i = 0; i < W * H; i++) if (Near(img, i, key, tolerance)) Removed[i] = true;
    }

    /// <summary>Remove the region around (x,y) that is within tolerance of the pixel there. Contiguous (4-connected) or global.</summary>
    public void FloodSelect(SourceImage img, int x, int y, double tolerance, bool contiguous = true)
    {
        Check(img); CheckTol(tolerance);
        if (x < 0 || y < 0 || x >= W || y >= H) throw new CommandException($"point ({x},{y}): outside the {W}x{H} image.");
        int s = (y * W + x) * 4; var key = new Rgb(img.Rgba[s], img.Rgba[s + 1], img.Rgba[s + 2]);
        if (!contiguous) { ColorKey(img, key, tolerance); return; }
        var seen = new bool[W * H]; var stack = new Stack<int>(); stack.Push(y * W + x); seen[y * W + x] = true;
        while (stack.Count > 0)
        {
            int p = stack.Pop(); Removed[p] = true;
            int px = p % W, py = p / W;
            foreach (var (nx, ny) in new[] { (px + 1, py), (px - 1, py), (px, py + 1), (px, py - 1) })
            {
                if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
                int q = ny * W + nx; if (seen[q] || !Near(img, q, key, tolerance)) continue;
                seen[q] = true; stack.Push(q);
            }
        }
    }

    /// <summary>Remove (or restore) everything inside a polygon (even-odd rule), tested at pixel centres.</summary>
    public void Lasso(IReadOnlyList<(double X, double Y)> polygon, bool remove = true)
    {
        if (polygon.Count < 3) throw new CommandException("lasso: needs at least 3 points.");
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
                if (Inside(polygon, x + 0.5, y + 0.5)) Removed[y * W + x] = remove;
    }

    /// <summary>Round brush: remove (or restore) pixels whose centres lie within radius of (cx,cy).</summary>
    public void Brush(double cx, double cy, double radius, bool remove = true)
    {
        if (radius <= 0) throw new CommandException($"radius: {radius} must be above 0.");
        int x0 = Math.Max(0, (int)Math.Floor(cx - radius)), x1 = Math.Min(W - 1, (int)Math.Ceiling(cx + radius));
        int y0 = Math.Max(0, (int)Math.Floor(cy - radius)), y1 = Math.Min(H - 1, (int)Math.Ceiling(cy + radius));
        for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
        { double dx = x + 0.5 - cx, dy = y + 0.5 - cy; if (dx * dx + dy * dy <= radius * radius) Removed[y * W + x] = remove; }
    }

    private static void CheckTol(double t) { if (t < 0 || t > 1) throw new CommandException($"tolerance: {t} must be 0 to 1."); }
    private static bool Near(SourceImage img, int i, Rgb key, double tol)
    {
        int p = i * 4; if (img.Rgba[p + 3] == 0) return false;
        double dr = img.Rgba[p] - key.R, dg = img.Rgba[p + 1] - key.G, db = img.Rgba[p + 2] - key.B;
        return Math.Sqrt(dr * dr + dg * dg + db * db) <= tol * 441.6729559300637 + 1e-9;
    }
    private static bool Inside(IReadOnlyList<(double X, double Y)> poly, double x, double y)
    {
        bool inside = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            if ((poly[i].Y > y) != (poly[j].Y > y) && x < (poly[j].X - poly[i].X) * (y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X) inside = !inside;
        return inside;
    }
}

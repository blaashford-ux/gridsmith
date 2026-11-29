namespace Gridsmith.Core.Documents;

public readonly record struct Pt(int X, int Y);

/// <summary>Integer raster helpers shared by tools, recipes and MCP. All deterministic.</summary>
public static class Raster
{
    /// <summary>Bresenham line, both ends included, in drawing order.</summary>
    public static List<Pt> Line(int x0, int y0, int x1, int y1)
    {
        var pts = new List<Pt>();
        int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0);
        int sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1;
        int err = dx + dy;
        while (true)
        {
            pts.Add(new Pt(x0, y0));
            if (x0 == x1 && y0 == y1) break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
        return pts;
    }

    /// <summary>Pixel-perfect: drops the middle pixel of an L-shaped corner so strokes stay one pixel thick.</summary>
    public static List<Pt> PixelPerfect(IReadOnlyList<Pt> path)
    {
        var r = new List<Pt>(path.Count);
        foreach (var p in path)
        {
            if (r.Count > 0 && r[^1] == p) continue;
            while (r.Count >= 2 && IsCorner(r[^2], r[^1], p)) r.RemoveAt(r.Count - 1);
            r.Add(p);
        }
        return r;
    }
    private static bool IsCorner(Pt a, Pt b, Pt c) =>
        Math.Abs(a.X - c.X) == 1 && Math.Abs(a.Y - c.Y) == 1 &&
        ((b.X == a.X && b.Y == c.Y) || (b.X == c.X && b.Y == a.Y));

    /// <summary>Flood fill region from (x,y). Contiguous is 4-connected. Returns pixels whose index equals the seed's.</summary>
    public static List<Pt> FloodRegion(byte[] px, int w, int h, int x, int y, bool contiguous)
    {
        byte target = px[y * w + x];
        var res = new List<Pt>();
        if (!contiguous)
        {
            for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) if (px[j * w + i] == target) res.Add(new Pt(i, j));
            return res;
        }
        var seen = new bool[w * h];
        var stack = new Stack<(int, int)>();
        stack.Push((x, y)); seen[y * w + x] = true;
        while (stack.Count > 0)
        {
            var (cx, cy) = stack.Pop();
            res.Add(new Pt(cx, cy));
            ReadOnlySpan<(int, int)> n = [(cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)];
            foreach (var (nx, ny) in n)
                if (nx >= 0 && ny >= 0 && nx < w && ny < h && !seen[ny * w + nx] && px[ny * w + nx] == target)
                { seen[ny * w + nx] = true; stack.Push((nx, ny)); }
        }
        res.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        return res;
    }
}

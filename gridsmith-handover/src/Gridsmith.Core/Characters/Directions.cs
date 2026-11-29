using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Characters;

/// <summary>Mirroring with re-shading (algorithms.md, Directions) and flat spin.</summary>
public static class Directions
{
    /// <summary>
    /// The picture flipped left to right with its light kept at the top left: after flipping, within each row each unbroken run of one material has its shade levels
    /// put back in reverse, so the highlight stays on the left. Outline pixels and any colour for which keepMirrored is true stay exactly as mirrored.
    /// </summary>
    public static Img MirrorReshaded(Img src, Theme theme, Func<string, bool>? keepMirrored = null)
        => Reshade(src.Mirror(), theme, keepMirrored);

    /// <summary>Flips a picture about a column (x becomes axis - x). A body that is mirrored in its frame uses 2*offset + width - 1.</summary>
    public static Img MirrorAbout(Img src, int axis)
    {
        var n = new Img(src.W, src.H);
        for (int y = 0; y < src.H; y++) for (int x = 0; x < src.W; x++) { var c = src[x, y]; if (c != null) n.Set(axis - x, y, c, src.PartAt(x, y)); }
        return n;
    }

    /// <summary>The re-shading half of <see cref="MirrorReshaded"/>, for a picture that has already been flipped.</summary>
    public static Img Reshade(Img m, Theme theme, Func<string, bool>? keepMirrored = null)
    {
        var src = m; m = m.Clone();
        bool Shaded(int x, int y, out (string Material, int Level) s)
        {
            s = default; var c = src[x, y]; if (c == null || (keepMirrored?.Invoke(c) ?? false)) return false;
            var r = src.ShadeAt(theme, x, y); if (r == null) return false; s = r.Value; return true;
        }
        for (int y = 0; y < m.H; y++)
        {
            int x = 0;
            while (x < m.W)
            {
                if (!Shaded(x, y, out var s)) { x++; continue; }
                int x2 = x; var levels = new List<int>();
                while (x2 < m.W && Shaded(x2, y, out var sc) && sc.Material == s.Material) { levels.Add(sc.Level); x2++; }
                var ramp = theme.File.Ramps[s.Material];
                for (int i = 0; i < levels.Count; i++) m.Set(x + i, y, ramp[levels[levels.Count - 1 - i]], src.PartAt(x + i, y), s.Material);
                x = x2;
            }
        }
        return m;
    }

    /// <summary>The body in any of eight facings. Drawn facings are as drawn; sw, w and nw are the mirrored, re-shaded se, e and ne.</summary>
    public static Img BodyFacing(Body body, Theme theme, string facing, Func<string, bool>? keepMirrored = null)
    {
        Facing.Require(facing);
        var src = body.Render(theme, Facing.Source(facing));
        return Facing.IsMirrored(facing) ? MirrorReshaded(src, theme, keepMirrored) : src;
    }

    // ---------- flat spin (RotSprite-style, written from the published method) ----------

    /// <summary>
    /// Rotates in the picture plane without blur or new colours: enlarge 8x with Scale2x three times, rotate that by nearest-neighbour, then shrink by taking
    /// the commonest colour of each 8x8 block (ties go to the first met). Quarter turns of a square picture are exact. The canvas keeps its size and centre.
    /// </summary>
    public static Img Rotate(Img src, double degrees)
    {
        double d = ((degrees % 360) + 360) % 360;
        if (d == 0) return src.Clone();
        if (src.W == src.H && d % 90 == 0) return Quarter(src, (int)(d / 90));
        // the same picture turned the same way comes up again and again (every frame of an animation, every facing, every export), so keep the last results
        long key = Fingerprint(src, d);
        lock (RotateCache) if (RotateCache.TryGetValue(key, out var hit)) return hit.Clone();
        var made = RotateCore(src, d);
        lock (RotateCache) { if (RotateCache.Count > 400) RotateCache.Clear(); RotateCache[key] = made; }
        return made.Clone();
    }

    private static readonly Dictionary<long, Img> RotateCache = new();

    private static long Fingerprint(Img s, double degrees)
    {
        unchecked
        {
            long h = 1469598103934665603L; h = (h ^ s.W) * 1099511628211L; h = (h ^ s.H) * 1099511628211L; h = (h ^ BitConverter.DoubleToInt64Bits(degrees)) * 1099511628211L;
            for (int i = 0; i < s.C.Length; i++) { h = (h ^ (s.C[i] == null ? 0 : s.C[i]!.GetHashCode())) * 1099511628211L; h = (h ^ s.P[i]) * 1099511628211L; h = (h ^ (s.M[i] == null ? 0 : s.M[i]!.GetHashCode())) * 1099511628211L; }
            return h;
        }
    }

    private static Img RotateCore(Img src, double d)
    {
        var big = Scale2x(Scale2x(Scale2x(src)));
        double rad = d * Math.PI / 180, cos = Math.Cos(rad), sin = Math.Sin(rad);
        double cx = big.W / 2.0, cy = big.H / 2.0;
        var rot = new Img(big.W, big.H);
        for (int y = 0; y < big.H; y++) for (int x = 0; x < big.W; x++)
        {
            double dx = x + 0.5 - cx, dy = y + 0.5 - cy;           // output pixel centre, inverse-rotated into the source
            int sx = (int)Math.Floor(cx + dx * cos + dy * sin), sy = (int)Math.Floor(cy - dx * sin + dy * cos);
            var c = big[sx, sy]; if (c != null) rot.Set(x, y, c, big.PartAt(sx, sy));
        }
        var o = new Img(src.W, src.H);
        for (int y = 0; y < src.H; y++) for (int x = 0; x < src.W; x++)
        {
            var seen = new List<(string? C, char P, int N)>();
            for (int j = 0; j < 8; j++) for (int i = 0; i < 8; i++)
            {
                var c = rot[x * 8 + i, y * 8 + j]; char p = rot.PartAt(x * 8 + i, y * 8 + j);
                int k = seen.FindIndex(e => e.C == c); if (k < 0) seen.Add((c, p, 1)); else seen[k] = (c, seen[k].P, seen[k].N + 1);
            }
            int best = 0; for (int k = 1; k < seen.Count; k++) if (seen[k].N > seen[best].N) best = k;
            if (seen[best].C != null) o.Set(x, y, seen[best].C, seen[best].P);
        }
        return o;
    }

    private static Img Quarter(Img s, int turns)
    {
        var cur = s;
        for (int t = 0; t < turns; t++)
        {
            var n = new Img(cur.W, cur.H);
            for (int y = 0; y < cur.H; y++) for (int x = 0; x < cur.W; x++) n.Set(cur.H - 1 - y, x, cur[x, y], cur.PartAt(x, y)); // clockwise
            cur = n;
        }
        return cur;
    }

    /// <summary>Scale2x (EPX): each pixel becomes four, with corners rounded where neighbours agree.</summary>
    public static Img Scale2x(Img s)
    {
        var o = new Img(s.W * 2, s.H * 2);
        for (int y = 0; y < s.H; y++) for (int x = 0; x < s.W; x++)
        {
            var p = s[x, y]; var a = s[x, y - 1]; var b = s[x + 1, y]; var c = s[x - 1, y]; var d = s[x, y + 1];
            char part = s.PartAt(x, y);
            string? e0 = p, e1 = p, e2 = p, e3 = p;
            if (c == a && c != d && a != b) e0 = a;
            if (a == b && a != c && b != d) e1 = b;
            if (d == c && d != b && c != a) e2 = c;
            if (b == d && b != a && d != c) e3 = d;
            o.Set(x * 2, y * 2, e0, e0 == p ? part : PartOfColor(s, x, y, e0, part)); o.Set(x * 2 + 1, y * 2, e1, e1 == p ? part : PartOfColor(s, x, y, e1, part));
            o.Set(x * 2, y * 2 + 1, e2, e2 == p ? part : PartOfColor(s, x, y, e2, part)); o.Set(x * 2 + 1, y * 2 + 1, e3, e3 == p ? part : PartOfColor(s, x, y, e3, part));
        }
        return o;
    }

    private static char PartOfColor(Img s, int x, int y, string? c, char fallback)
    {
        foreach (var (dx, dy) in new[] { (0, -1), (1, 0), (-1, 0), (0, 1) }) if (s[x + dx, y + dy] == c) return s.PartAt(x + dx, y + dy);
        return fallback;
    }

    /// <summary>A picture rotated about a point of its own. Returns the rotated picture on a square canvas big enough to hold it, and where the point ended up.</summary>
    public static (Img Img, int PivotX, int PivotY) RotateAbout(Img src, double degrees, int px, int py)
    {
        int far = 0;
        for (int y = 0; y < src.H; y++) for (int x = 0; x < src.W; x++) if (src[x, y] != null) far = Math.Max(far, (int)Math.Ceiling(Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py))));
        int half = far + 2, size = half * 2;
        var canvas = new Img(size, size); canvas.Blit(src, half - px, half - py);
        return (Rotate(canvas, degrees), half, half);
    }
}

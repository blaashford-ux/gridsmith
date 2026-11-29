using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Conversion;

public sealed record PaletteEntry(string Id, Rgb Rgb)
{
    public ColorMath.Lab Lab { get; } = ColorMath.ToOklab(Rgb.R, Rgb.G, Rgb.B);
}

public static class DitherModes
{
    public static readonly string[] All = ["none", "bayer2", "bayer4", "bayer8", "floyd_steinberg", "atkinson"];
}

/// <summary>Matches colours to a palette by Oklab distance (ties: lower index) and dithers in output-pixel space.</summary>
public static class Quantizer
{
    public static int Nearest(IReadOnlyList<PaletteEntry> pal, byte r, byte g, byte b)
    {
        var lab = ColorMath.ToOklab(r, g, b);
        int best = 0; double bd = double.MaxValue;
        for (int i = 0; i < pal.Count; i++)
        {
            double d = ColorMath.Dist2(lab, pal[i].Lab);
            if (d < bd) { bd = d; best = i; }
        }
        return best;
    }

    public static List<PaletteEntry> ThemePalette(Theme theme) =>
        theme.File.Colors.Select(c => new PaletteEntry(c.Id, Rgb.FromHex(c.Hex))).ToList();

    /// <summary>The theme colours chosen for "generate N colours": median cut on the sampled colours, snapped to the theme; locked colours are always kept.</summary>
    public static List<PaletteEntry> GeneratePalette(Theme theme, IEnumerable<Rgb> samples, int count)
    {
        var full = ThemePalette(theme);
        var chosen = new SortedSet<int>();
        for (int i = 0; i < theme.File.Colors.Count; i++) if (theme.File.Colors[i].Locked == true) chosen.Add(i);
        foreach (var c in MedianCut(samples.ToList(), Math.Max(1, count)))
            chosen.Add(Nearest(full, c.R, c.G, c.B));
        return chosen.Select(i => full[i]).ToList();
    }

    public static List<Rgb> MedianCut(List<Rgb> colors, int n)
    {
        if (colors.Count == 0) return [];
        var boxes = new List<List<Rgb>> { colors };
        while (boxes.Count < n)
        {
            int bi = -1; int bestRange = 0; int bestCh = 0;
            for (int i = 0; i < boxes.Count; i++)
            {
                if (boxes[i].Count < 2) continue;
                for (int ch = 0; ch < 3; ch++)
                {
                    int mn = 255, mx = 0;
                    foreach (var c in boxes[i]) { int v = Chan(c, ch); mn = Math.Min(mn, v); mx = Math.Max(mx, v); }
                    if (mx - mn > bestRange) { bestRange = mx - mn; bi = i; bestCh = ch; }
                }
            }
            if (bi < 0) break;
            var box = boxes[bi];
            box.Sort((a, b) => { int c = Chan(a, bestCh).CompareTo(Chan(b, bestCh)); return c != 0 ? c : a.ToHex().CompareTo(b.ToHex()); });
            int mid = box.Count / 2;
            boxes[bi] = box.GetRange(0, mid);
            boxes.Insert(bi + 1, box.GetRange(mid, box.Count - mid));
        }
        return boxes.Where(b => b.Count > 0).Select(b => new Rgb(
            ColorMath.RoundHalfUp(b.Average(c => (double)c.R)), ColorMath.RoundHalfUp(b.Average(c => (double)c.G)), ColorMath.RoundHalfUp(b.Average(c => (double)c.B)))).ToList();
    }
    private static int Chan(Rgb c, int ch) => ch == 0 ? c.R : ch == 1 ? c.G : c.B;

    /// <summary>Bayer threshold for an n x n matrix (n = 2, 4 or 8), normalised to (-0.5, 0.5). M(2n) = [[4M, 4M+2], [4M+3, 4M+1]].</summary>
    private static double BayerThreshold(int n, int x, int y)
    {
        int bits = (int)Math.Log2(n), v = 0;
        for (int i = 0; i < bits; i++)
        {
            int bx = (x >> i) & 1, by = (y >> i) & 1;
            v = v * 4 + (by == 0 ? (bx == 0 ? 0 : 2) : (bx == 0 ? 3 : 1));
        }
        return (v + 0.5) / (n * n) - 0.5;
    }

    /// <summary>
    /// Quantises output pixels. input[i] null means transparent. Returns palette index per pixel, or -1 for transparent.
    /// </summary>
    public static int[] Quantize(IReadOnlyList<PaletteEntry> pal, Rgb?[] input, int w, int h, string dither, double strength)
    {
        var res = new int[w * h];
        for (int i = 0; i < res.Length; i++) res[i] = -1;
        if (pal.Count == 0) return res;
        switch (dither)
        {
            case "none" or null:
                for (int i = 0; i < res.Length; i++) if (input[i] is { } c) res[i] = Nearest(pal, c.R, c.G, c.B);
                break;
            case "bayer2" or "bayer4" or "bayer8":
            {
                int n = dither == "bayer2" ? 2 : dither == "bayer4" ? 4 : 8;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        if (input[y * w + x] is not { } c) continue;
                        double off = BayerThreshold(n, x, y) * strength * ConversionTuning.BayerSpread * 2;
                        res[y * w + x] = Nearest(pal, ColorMath.RoundHalfUp(c.R + off), ColorMath.RoundHalfUp(c.G + off), ColorMath.RoundHalfUp(c.B + off));
                    }
                break;
            }
            case "floyd_steinberg" or "atkinson":
            {
                bool fs = dither == "floyd_steinberg";
                var buf = new double[w * h * 3];
                for (int i = 0; i < w * h; i++) if (input[i] is { } c) { buf[i * 3] = c.R; buf[i * 3 + 1] = c.G; buf[i * 3 + 2] = c.B; }
                void Push(int x, int y, double er, double eg, double eb, double f)
                {
                    if (x < 0 || y < 0 || x >= w || y >= h || input[y * w + x] == null) return;
                    int p = (y * w + x) * 3; buf[p] += er * f; buf[p + 1] += eg * f; buf[p + 2] += eb * f;
                }
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x; if (input[i] == null) continue;
                        byte r = ColorMath.RoundHalfUp(buf[i * 3]), g = ColorMath.RoundHalfUp(buf[i * 3 + 1]), b = ColorMath.RoundHalfUp(buf[i * 3 + 2]);
                        int k = Nearest(pal, r, g, b); res[i] = k;
                        double er = (buf[i * 3] - pal[k].Rgb.R) * strength, eg = (buf[i * 3 + 1] - pal[k].Rgb.G) * strength, eb = (buf[i * 3 + 2] - pal[k].Rgb.B) * strength;
                        if (fs)
                        {
                            Push(x + 1, y, er, eg, eb, 7 / 16.0); Push(x - 1, y + 1, er, eg, eb, 3 / 16.0);
                            Push(x, y + 1, er, eg, eb, 5 / 16.0); Push(x + 1, y + 1, er, eg, eb, 1 / 16.0);
                        }
                        else
                        {
                            foreach (var (dx, dy) in new[] { (1, 0), (2, 0), (-1, 1), (0, 1), (1, 1), (0, 2) }) Push(x + dx, y + dy, er, eg, eb, 1 / 8.0);
                        }
                    }
                break;
            }
            default:
                throw new CommandException($"dither: '{dither}' must be one of {string.Join(", ", DitherModes.All)}.");
        }
        return res;
    }
}

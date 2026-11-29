using Gridsmith.Core.Util;
namespace Gridsmith.Core.Conversion;

public static class SamplingMethods
{
    public static readonly string[] All = ["average", "median", "dominant", "center_weighted", "darkest_feature", "lightest_feature"];
}

public readonly record struct CellColor(bool Opaque, byte R, byte G, byte B, double Coverage);

/// <summary>Turns one grid cell of a source image into one colour. Method definitions follow docs/algorithms.md.</summary>
public static class Sampler
{
    private struct Acc { public double A, R, G, B; }

    public static CellColor SampleCell(SourceImage s, double x0, double y0, double x1, double y1, string method, bool linear, double alphaThreshold)
    {
        double cellArea = (x1 - x0) * (y1 - y0);
        var acc = Average(s, x0, y0, x1, y1, linear);
        double coverage = acc.A / cellArea;
        if (acc.A <= 0 || coverage < alphaThreshold - 1e-12) return new CellColor(false, 0, 0, 0, coverage);
        if (method == "average") return Finish(acc, linear, coverage);

        var px = Gather(s, x0, y0, x1, y1);
        if (px.Count == 0) return Finish(acc, linear, coverage);
        return method switch
        {
            "median" => Median(px, coverage),
            "dominant" => Dominant(px, coverage),
            "center_weighted" => CenterWeighted(px, x0, y0, x1, y1, linear, coverage),
            "darkest_feature" => Feature(px, acc, linear, coverage, darkest: true),
            "lightest_feature" => Feature(px, acc, linear, coverage, darkest: false),
            _ => throw new CommandException($"sampling: '{method}' must be one of {string.Join(", ", SamplingMethods.All)}."),
        };
    }

    private static CellColor Finish(Acc a, bool linear, double coverage)
    {
        if (a.A <= 0) return new CellColor(false, 0, 0, 0, coverage);
        if (linear) return new CellColor(true, ColorMath.Encode(a.R / a.A), ColorMath.Encode(a.G / a.A), ColorMath.Encode(a.B / a.A), coverage);
        return new CellColor(true, ColorMath.RoundHalfUp(a.R / a.A), ColorMath.RoundHalfUp(a.G / a.A), ColorMath.RoundHalfUp(a.B / a.A), coverage);
    }

    /// <summary>Area-and-alpha weighted sums. Full-weight pixels use integer accumulation (exact and fast); edges use doubles.</summary>
    private static Acc Average(SourceImage s, double x0, double y0, double x1, double y1, bool linear)
    {
        int ixa = Math.Max(0, (int)Math.Floor(x0)), ixb = Math.Min(s.W, (int)Math.Ceiling(x1));
        int iya = Math.Max(0, (int)Math.Floor(y0)), iyb = Math.Min(s.H, (int)Math.Ceiling(y1));
        var res = new Acc();
        if (ixa >= ixb || iya >= iyb) return res;
        // columns with full weight: [fa, fb)
        int fa = (int)Math.Ceiling(x0), fb = (int)Math.Floor(x1);
        fa = Math.Max(fa, ixa); fb = Math.Min(fb, ixb); if (fb < fa) fb = fa;
        var lin = linear ? s.Linear : null; var rgba = s.Rgba; int W = s.W; bool opaque = s.AllOpaque;
        double total = 0, tr = 0, tg = 0, tb = 0;
        for (int y = iya; y < iyb; y++)
        {
            double wy = Math.Min(y + 1, y1) - Math.Max(y, y0);
            if (wy <= 0) continue;
            long ia = 0, ir = 0, ig = 0, ib = 0;
            int row = y * W;
            if (linear && opaque)
            {
                var span = lin!.AsSpan((row + fa) * 3, (fb - fa) * 3);
                long sr = 0, sg = 0, sb = 0;
                for (int k = 0; k + 2 < span.Length; k += 3) { sr += span[k]; sg += span[k + 1]; sb += span[k + 2]; }
                ia += 255L * (fb - fa); ir += 255 * sr; ig += 255 * sg; ib += 255 * sb;
            }
            else if (linear)
            {
                for (int x = fa; x < fb; x++)
                {
                    int p = row + x; int a = rgba[p * 4 + 3]; if (a == 0) continue;
                    ia += a; ir += (long)a * lin![p * 3]; ig += (long)a * lin[p * 3 + 1]; ib += (long)a * lin[p * 3 + 2];
                }
            }
            else
            {
                for (int x = fa; x < fb; x++)
                {
                    int p = row + x; int a = rgba[p * 4 + 3]; if (a == 0) continue;
                    ia += a; ir += a * rgba[p * 4]; ig += a * rgba[p * 4 + 1]; ib += a * rgba[p * 4 + 2];
                }
            }
            double ra = ia, rr = ir, rg = ig, rb = ib;
            // partial edge columns
            for (int x = ixa; x < ixb; x++)
            {
                if (x >= fa && x < fb) { x = fb - 1; continue; }
                double wx = Math.Min(x + 1, x1) - Math.Max(x, x0);
                if (wx <= 0) continue;
                int p = row + x; int a = rgba[p * 4 + 3]; if (a == 0) continue;
                ra += wx * a;
                if (linear) { rr += wx * a * lin![p * 3]; rg += wx * a * lin[p * 3 + 1]; rb += wx * a * lin[p * 3 + 2]; }
                else { rr += wx * a * rgba[p * 4]; rg += wx * a * rgba[p * 4 + 1]; rb += wx * a * rgba[p * 4 + 2]; }
            }
            total += wy * ra; tr += wy * rr; tg += wy * rg; tb += wy * rb;
        }
        // total is in units of alpha(0..255) * area; convert alpha to 0..1 and linear to 0..1
        res.A = total / 255.0;
        double chanScale = linear ? 65535.0 : 1.0; // linear: value 0..65535 -> 0..1; srgb stays 0..255
        // colour sums are alpha-weighted: divide by 255 so Finish's R/A is a true mean
        res.R = tr / 255.0 / chanScale; res.G = tg / 255.0 / chanScale; res.B = tb / 255.0 / chanScale;
        return res;
    }

    private sealed class Px
    {
        public double W; public byte R, G, B; public double Cx, Cy; public ColorMath.Lab Lab;
    }

    private static List<Px> Gather(SourceImage s, double x0, double y0, double x1, double y1)
    {
        int ixa = Math.Max(0, (int)Math.Floor(x0)), ixb = Math.Min(s.W, (int)Math.Ceiling(x1));
        int iya = Math.Max(0, (int)Math.Floor(y0)), iyb = Math.Min(s.H, (int)Math.Ceiling(y1));
        var list = new List<Px>();
        long count = (long)(ixb - ixa) * (iyb - iya);
        int stride = count > ConversionTuning.MaxExactPixelsPerCell ? (int)Math.Ceiling(Math.Sqrt((double)count / ConversionTuning.MaxExactPixelsPerCell)) : 1;
        for (int y = iya; y < iyb; y += stride)
            for (int x = ixa; x < ixb; x += stride)
            {
                double wx = Math.Min(x + 1, x1) - Math.Max(x, x0), wy = Math.Min(y + 1, y1) - Math.Max(y, y0);
                if (wx <= 0 || wy <= 0) continue;
                int p = (y * s.W + x) * 4; int a = s.Rgba[p + 3]; if (a == 0) continue;
                list.Add(new Px { W = wx * wy * a / 255.0, R = s.Rgba[p], G = s.Rgba[p + 1], B = s.Rgba[p + 2], Cx = x + 0.5, Cy = y + 0.5 });
            }
        return list;
    }

    private static double WeightedMedian(List<(double V, double W)> items)
    {
        items.Sort((a, b) => a.V.CompareTo(b.V));
        double total = 0; foreach (var i in items) total += i.W;
        double half = total / 2, cum = 0;
        foreach (var i in items) { cum += i.W; if (cum >= half - 1e-12) return i.V; }
        return items[^1].V;
    }

    private static CellColor Median(List<Px> px, double coverage)
    {
        var l = new List<(double, double)>(px.Count); var a = new List<(double, double)>(px.Count); var b = new List<(double, double)>(px.Count);
        foreach (var p in px)
        {
            var lab = ColorMath.ToOklab(p.R, p.G, p.B);
            l.Add((lab.L, p.W)); a.Add((lab.A, p.W)); b.Add((lab.B, p.W));
        }
        var (r, g, bl) = ColorMath.FromOklab(new ColorMath.Lab(WeightedMedian(l), WeightedMedian(a), WeightedMedian(b)));
        return new CellColor(true, r, g, bl, coverage);
    }

    private static CellColor Dominant(List<Px> px, double coverage)
    {
        var w = new double[4096]; var r = new double[4096]; var g = new double[4096]; var b = new double[4096];
        foreach (var p in px)
        {
            int k = ((p.R >> 4) << 8) | ((p.G >> 4) << 4) | (p.B >> 4);
            w[k] += p.W; r[k] += p.W * p.R; g[k] += p.W * p.G; b[k] += p.W * p.B;
        }
        int best = -1; double bestLum = 0;
        for (int k = 0; k < 4096; k++)
        {
            if (w[k] <= 0) continue;
            double lum = 0.299 * r[k] / w[k] + 0.587 * g[k] / w[k] + 0.114 * b[k] / w[k];
            if (best < 0) { best = k; bestLum = lum; continue; }
            double tol = 1e-9 * Math.Max(w[best], w[k]);
            if (w[k] > w[best] + tol || (Math.Abs(w[k] - w[best]) <= tol && lum < bestLum)) { best = k; bestLum = lum; }
        }
        return new CellColor(true, ColorMath.RoundHalfUp(r[best] / w[best]), ColorMath.RoundHalfUp(g[best] / w[best]), ColorMath.RoundHalfUp(b[best] / w[best]), coverage);
    }

    private static CellColor Weighted(List<Px> px, Func<Px, double> weight, bool linear, double coverage)
    {
        double a = 0, r = 0, g = 0, b = 0;
        foreach (var p in px)
        {
            double w = weight(p); if (w <= 0) continue;
            a += w;
            if (linear) { r += w * ColorMath.Decode(p.R); g += w * ColorMath.Decode(p.G); b += w * ColorMath.Decode(p.B); }
            else { r += w * p.R; g += w * p.G; b += w * p.B; }
        }
        return Finish(new Acc { A = a, R = r, G = g, B = b }, linear, coverage);
    }

    private static CellColor CenterWeighted(List<Px> px, double x0, double y0, double x1, double y1, bool linear, double coverage)
    {
        double cx = (x0 + x1) / 2, cy = (y0 + y1) / 2, half = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)) / 2;
        return Weighted(px, p =>
        {
            double d = Math.Min(1.0, Math.Sqrt((p.Cx - cx) * (p.Cx - cx) + (p.Cy - cy) * (p.Cy - cy)) / half);
            return p.W * (1 - ConversionTuning.CenterWeightFalloff * d);
        }, linear, coverage);
    }

    private static CellColor Feature(List<Px> px, Acc all, bool linear, double coverage, bool darkest)
    {
        foreach (var p in px) p.Lab = ColorMath.ToOklab(p.R, p.G, p.B);
        double med = WeightedMedian(px.Select(p => (p.Lab.L, p.W)).ToList());
        double total = px.Sum(p => p.W);
        bool Hit(Px p) => darkest ? p.Lab.L <= med - ConversionTuning.FeatureLDelta + 1e-12 : p.Lab.L >= med + ConversionTuning.FeatureLDelta - 1e-12;
        double featureW = px.Where(Hit).Sum(p => p.W);
        if (featureW >= ConversionTuning.FeatureMinWeight * total - 1e-12 && featureW > 0)
            return Weighted(px, p => Hit(p) ? p.W : 0, linear, coverage);
        return Finish(all, linear, coverage);
    }
}

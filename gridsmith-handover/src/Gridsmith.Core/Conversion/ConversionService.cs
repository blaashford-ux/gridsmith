using Gridsmith.Core.Formats;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Conversion;

/// <summary>Result of a conversion: one theme colour id (or null = transparent) per output pixel.</summary>
public sealed class ConversionOutput
{
    public int W { get; }
    public int H { get; }
    public string?[] Colors { get; }
    public ConversionOutput(int w, int h, string?[] colors) { W = w; H = h; Colors = colors; }
}

public static class ConversionService
{
    /// <summary>
    /// The conversion pipeline from docs/algorithms.md. 'adjusted' must already have adjustments and the removal mask applied
    /// (see Prepare). Sampling runs one cell per task but each cell is summed in a fixed order, so results do not depend on threading.
    /// </summary>
    public static ConversionOutput Render(SourceImage adjusted, ConversionDef def, Theme theme)
    {
        Validate(def);
        var g = def.Grid; int w = g.Cols, h = g.Rows;
        bool linear = def.LinearLight ?? true;
        double thr = def.AlphaThreshold ?? ConversionTuning.DefaultAlphaThreshold;
        var cellMethod = new Dictionary<(int, int), string>();
        foreach (var c in def.CellSampling ?? []) cellMethod[(c.X, c.Y)] = c.Method;

        var cells = new CellColor[w * h];
        Parallel.For(0, h, j =>
        {
            for (int i = 0; i < w; i++)
            {
                string m = cellMethod.TryGetValue((i, j), out var cm) ? cm : def.Sampling;
                double x0 = g.OriginX + i * g.CellW, y0 = g.OriginY + j * g.CellH;
                cells[j * w + i] = Sampler.SampleCell(adjusted, x0, y0, x0 + g.CellW, y0 + g.CellH, m, linear, thr);
            }
        });

        var input = new Rgb?[w * h];
        for (int i = 0; i < input.Length; i++) if (cells[i].Opaque) input[i] = new Rgb(cells[i].R, cells[i].G, cells[i].B);

        var q = def.Quantize ?? new QuantizeDef();
        List<PaletteEntry> pal = q.Mode switch
        {
            "theme" or "profile_space" => Quantizer.ThemePalette(theme), // theme colours already lie inside the profile's colour space
            "generate" => Quantizer.GeneratePalette(theme, input.Where(c => c != null).Select(c => c!.Value), q.Count ?? throw new CommandException("quantize.count: required when mode is 'generate'.")),
            _ => throw new CommandException($"quantize.mode: '{q.Mode}' must be theme, profile_space or generate."),
        };
        int[] idx = Quantizer.Quantize(pal, input, w, h, q.Dither ?? "none", q.Strength ?? 1.0);

        var outp = new string?[w * h];
        for (int i = 0; i < outp.Length; i++) outp[i] = idx[i] < 0 ? null : pal[idx[i]].Id;

        if (def.Cleanup != null) Cleanup(outp, w, h, def.Cleanup, theme);

        // overrides last
        foreach (var o in def.Overrides ?? [])
        {
            if (o.X < 0 || o.Y < 0 || o.X >= w || o.Y >= h) continue; // stale override from a smaller grid: ignored, handled by the grid-change choice
            outp[o.Y * w + o.X] = o.Color;
        }
        return new ConversionOutput(w, h, outp);
    }

    /// <summary>Stray-pixel removal, edge smoothing and outline, in that order, on theme colour ids (null = transparent).</summary>
    public static void Cleanup(string?[] px, int w, int h, CleanupDef c, Theme theme)
    {
        bool Op(string?[] a, int x, int y) => x >= 0 && y >= 0 && x < w && y < h && a[y * w + x] != null;
        int N(string?[] a, int x, int y) => (Op(a, x - 1, y) ? 1 : 0) + (Op(a, x + 1, y) ? 1 : 0) + (Op(a, x, y - 1) ? 1 : 0) + (Op(a, x, y + 1) ? 1 : 0);
        if (c.StrayPixels == true)
        {
            var src = (string?[])px.Clone();
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (src[y * w + x] != null && N(src, x, y) == 0) px[y * w + x] = null;
        }
        if (c.Smooth == true)
        {
            var src = (string?[])px.Clone();
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int n = N(src, x, y), i = y * w + x;
                if (src[i] != null && n <= 1) px[i] = null;                       // spur: one neighbour or none
                else if (src[i] == null && n >= 3)                                 // notch: fill from the most common neighbour
                {
                    px[i] = new[] { (x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1) }.Where(q => Op(src, q.Item1, q.Item2)).Select(q => src[q.Item2 * w + q.Item1]!)
                        .GroupBy(v => v).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).First().Key;
                }
            }
        }
        if (c.Outline != null)
        {
            string col = c.OutlineColor ?? theme.File.Outline ?? theme.File.Colors.OrderBy(k => ColorMath.ToOklab(Rgb.FromHex(k.Hex).R, Rgb.FromHex(k.Hex).G, Rgb.FromHex(k.Hex).B).L).First().Id;
            var src = (string?[])px.Clone();
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                bool edgeNb = !Op(src, x - 1, y) || !Op(src, x + 1, y) || !Op(src, x, y - 1) || !Op(src, x, y + 1);
                if (c.Outline == "outer" ? src[y * w + x] == null && N(src, x, y) > 0 : src[y * w + x] != null && edgeNb) px[y * w + x] = col;
            }
        }
    }

    public static void Validate(ConversionDef def)
    {
        var g = def.Grid;
        if (g.CellW <= 0 || g.CellH <= 0) throw new CommandException($"grid: cellW and cellH must be above 0 (got {g.CellW} x {g.CellH}).");
        if (g.Cols < 1 || g.Rows < 1 || g.Cols > 4096 || g.Rows > 4096) throw new CommandException($"grid: cols and rows must be 1 to 4096 (got {g.Cols} x {g.Rows}).");
        if (!SamplingMethods.All.Contains(def.Sampling)) throw new CommandException($"sampling: '{def.Sampling}' must be one of {string.Join(", ", SamplingMethods.All)}.");
        foreach (var c in def.CellSampling ?? [])
            if (!SamplingMethods.All.Contains(c.Method)) throw new CommandException($"cellSampling ({c.X},{c.Y}): method '{c.Method}' must be one of {string.Join(", ", SamplingMethods.All)}.");
        if (def.Cleanup?.Outline is { } ol && ol is not ("outer" or "inner")) throw new CommandException($"cleanup.outline: '{ol}' must be outer or inner.");
        if (def.AlphaThreshold is < 0 or > 1) throw new CommandException($"alphaThreshold: {def.AlphaThreshold} must be 0 to 1.");
        if (def.Quantize?.Dither is { } d && !DitherModes.All.Contains(d)) throw new CommandException($"quantize.dither: '{d}' must be one of {string.Join(", ", DitherModes.All)}.");
        if (def.Quantize?.Strength is < 0 or > 1) throw new CommandException($"quantize.strength: {def.Quantize.Strength} must be 0 to 1.");
        if (def.Quantize is { Mode: "generate" } && (def.Quantize.Count ?? 0) < 1) throw new CommandException("quantize.count: must be at least 1 when mode is 'generate'.");
    }

    /// <summary>Step 1 of the pipeline: adjustments on a copy, then the removal mask.</summary>
    public static SourceImage Prepare(SourceImage original, AdjustDef? adjust, (byte[] Rgba, int W, int H)? removalMask)
    {
        var img = original.Adjusted(adjust);
        if (removalMask is { } m) img = img.WithRemovalMask(m.Rgba, m.W, m.H);
        return img;
    }
}

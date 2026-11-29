using System.Globalization;
using System.Text;
using Gridsmith.Core.Conversion;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Commands;

/// <summary>Reading and writing palette files: GPL (GIMP), PAL (JASC), HEX (one per line) and a PNG strip.</summary>
public static class PaletteIO
{
    public static readonly string[] Formats = ["gpl", "pal", "hex", "png"];

    public static byte[] Export(IReadOnlyList<(string Name, Rgb Rgb)> colors, string format, string paletteName = "Gridsmith")
    {
        var sb = new StringBuilder();
        switch (format)
        {
            case "gpl":
                sb.Append("GIMP Palette\nName: ").Append(paletteName).Append("\nColumns: 8\n#\n");
                foreach (var (n, c) in colors) sb.Append($"{c.R,3} {c.G,3} {c.B,3}\t{n}\n");
                return new UTF8Encoding(false).GetBytes(sb.ToString());
            case "pal":
                sb.Append("JASC-PAL\n0100\n").Append(colors.Count).Append('\n');
                foreach (var (_, c) in colors) sb.Append($"{c.R} {c.G} {c.B}\n");
                return new UTF8Encoding(false).GetBytes(sb.ToString());
            case "hex":
                foreach (var (_, c) in colors) sb.Append(c.ToHex().TrimStart('#')).Append('\n');
                return new UTF8Encoding(false).GetBytes(sb.ToString());
            case "png":
            {
                var rgba = new byte[colors.Count * 4];
                for (int i = 0; i < colors.Count; i++) { rgba[i * 4] = colors[i].Rgb.R; rgba[i * 4 + 1] = colors[i].Rgb.G; rgba[i * 4 + 2] = colors[i].Rgb.B; rgba[i * 4 + 3] = 255; }
                return Png.WriteRgba(Math.Max(1, colors.Count), 1, rgba);
            }
            default: throw new CommandException($"format: '{format}' must be one of {string.Join(", ", Formats)}.");
        }
    }

    public static List<Rgb> Import(byte[] bytes, string format)
    {
        var res = new List<Rgb>();
        if (format == "png")
        {
            var img = SourceImage.Decode(bytes);
            var seen = new HashSet<Rgb>();
            for (int i = 0; i < img.W * img.H; i++)
            {
                if (img.Rgba[i * 4 + 3] == 0) continue;
                var c = new Rgb(img.Rgba[i * 4], img.Rgba[i * 4 + 1], img.Rgba[i * 4 + 2]);
                if (seen.Add(c)) res.Add(c);
                if (res.Count > 256) throw new CommandException("palette image: more than 256 distinct colours. Use a palette strip, or extract a palette from the image instead.");
            }
            return res;
        }
        string text = Encoding.UTF8.GetString(bytes);
        var lines = text.Split('\n', StringSplitOptions.TrimEntries);
        switch (format)
        {
            case "gpl":
                if (lines.Length == 0 || !lines[0].StartsWith("GIMP Palette")) throw new CommandException("palette: not a GIMP palette (the first line should be 'GIMP Palette').");
                foreach (var l in lines.Skip(1))
                {
                    if (l.Length == 0 || l.StartsWith('#') || l.StartsWith("Name:") || l.StartsWith("Columns:")) continue;
                    var p = l.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 3 && byte.TryParse(p[0], out var r) && byte.TryParse(p[1], out var g) && byte.TryParse(p[2], out var b)) res.Add(new Rgb(r, g, b));
                }
                break;
            case "pal":
                if (lines.Length < 3 || lines[0] != "JASC-PAL") throw new CommandException("palette: not a JASC palette (the first line should be 'JASC-PAL').");
                foreach (var l in lines.Skip(3))
                {
                    var p = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length >= 3 && byte.TryParse(p[0], out var r) && byte.TryParse(p[1], out var g) && byte.TryParse(p[2], out var b)) res.Add(new Rgb(r, g, b));
                }
                break;
            case "hex":
                foreach (var l in lines)
                {
                    var h = l.TrimStart('#'); if (h.Length == 0) continue;
                    if (h.Length != 6 || !int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) throw new CommandException($"palette: '{l}' is not a 6-digit hex colour.");
                    res.Add(Rgb.FromHex("#" + h.ToLowerInvariant()));
                }
                break;
            default: throw new CommandException($"format: '{format}' must be one of {string.Join(", ", Formats)}.");
        }
        if (res.Count == 0) throw new CommandException("palette: no colours found in the file.");
        return res;
    }

    /// <summary>A custom theme from loose colours. Ids are c00, c01...; ramps are proposed by hue and lightness and can be edited.</summary>
    public static ThemeFile CustomTheme(string id, string name, IReadOnlyList<Rgb> colors)
    {
        var t = new ThemeFile { Id = id, Name = name, ColorSpace = "rgb24" };
        for (int i = 0; i < colors.Count; i++) t.Colors.Add(new ThemeColor { Id = $"c{i:00}", Hex = colors[i].ToHex() });
        var byMat = new SortedDictionary<string, List<(double L, string Id)>>(StringComparer.Ordinal);
        for (int i = 0; i < colors.Count; i++)
        {
            var c = colors[i]; var lab = ColorMath.ToOklab(c.R, c.G, c.B);
            double chroma = Math.Sqrt(lab.A * lab.A + lab.B * lab.B), hue = (Math.Atan2(lab.B, lab.A) * 180 / Math.PI + 360) % 360;
            string m = chroma < 0.035 ? (lab.L < 0.2 ? "outline" : "stone")
                : hue < 40 || hue >= 340 ? (lab.L > 0.75 ? "skin" : "cloth")
                : hue < 90 ? (lab.L > 0.6 ? "wood" : "dirt")
                : hue < 130 ? "wood"
                : hue < 200 ? "grass"
                : hue < 270 ? "water" : "cloth";
            if (!byMat.TryGetValue(m, out var l)) byMat[m] = l = [];
            l.Add((lab.L, $"c{i:00}"));
        }
        foreach (var (m, l) in byMat) t.Ramps[m] = l.OrderBy(x => x.L).Select(x => x.Id).ToArray();
        if (t.Ramps.ContainsKey("outline")) t.Outline = t.Ramps["outline"][0];
        return t;
    }

    /// <summary>A custom theme from an image's colours: median cut to n colours.</summary>
    public static ThemeFile ExtractFromImage(string id, string name, SourceImage img, int n)
    {
        if (n < 2 || n > 256) throw new CommandException($"count: {n} must be 2 to 256.");
        var samples = new List<Rgb>();
        int step = Math.Max(1, (int)Math.Sqrt((double)img.W * img.H / 20000));
        for (int y = 0; y < img.H; y += step) for (int x = 0; x < img.W; x += step) { int o = (y * img.W + x) * 4; if (img.Rgba[o + 3] > 127) samples.Add(new Rgb(img.Rgba[o], img.Rgba[o + 1], img.Rgba[o + 2])); }
        if (samples.Count == 0) throw new CommandException("image: has no opaque pixels to take colours from.");
        return CustomTheme(id, name, Quantizer.MedianCut(samples, n));
    }
}

public static class RampGenerator
{
    /// <summary>
    /// A dark-to-light ramp from one colour with hue shifting: shadows drift toward blue/purple, highlights toward yellow,
    /// which keeps pixel-art shading lively. hueShift is degrees across the whole ramp.
    /// </summary>
    public static List<Rgb> HueShifted(Rgb baseColor, int steps, double hueShift = 30)
    {
        if (steps < 2 || steps > 16) throw new CommandException($"steps: {steps} must be 2 to 16.");
        var lab = ColorMath.ToOklab(baseColor.R, baseColor.G, baseColor.B);
        double chroma = Math.Sqrt(lab.A * lab.A + lab.B * lab.B), hue = Math.Atan2(lab.B, lab.A);
        var res = new List<Rgb>();
        for (int i = 0; i < steps; i++)
        {
            double t = steps == 1 ? 0.5 : (double)i / (steps - 1);
            double L = 0.22 + t * 0.68;
            // hue moves toward 270 (blue) when dark and toward 90 (yellow) when light, by at most hueShift degrees
            double target = t < 0.5 ? 270 * Math.PI / 180 : 90 * Math.PI / 180;
            double amount = Math.Abs(t - 0.5) * 2 * (hueShift / 180.0);
            double dh = Math.Atan2(Math.Sin(target - hue), Math.Cos(target - hue));
            double h = hue + dh * Math.Min(1.0, amount);
            double c = chroma * (1 - Math.Abs(t - 0.5) * 0.5);
            var (r, g, b) = ColorMath.FromOklab(new ColorMath.Lab(L, c * Math.Cos(h), c * Math.Sin(h)));
            res.Add(new Rgb(r, g, b));
        }
        return res;
    }
}

/// <summary>Changes the hex of theme colours project-wide (e.g. "make the hair auburn"). Documents keep pointing at the same colour ids.</summary>
public sealed class EditThemeColorsCommand(IReadOnlyDictionary<string, string> changes, bool allowAdd = false) : Command
{
    private Dictionary<string, string> _old = [];
    private Theme? _oldTheme;
    public override string Name => $"Edit {changes.Count} theme colour(s)";
    public override void Validate(Project p)
    {
        if (changes.Count == 0) throw new CommandException("changes: give at least one colour.");
        foreach (var (id, hex) in changes)
        {
            if (!p.Theme.Has(id) && !allowAdd) throw new CommandException($"colorId: '{id}' is not in theme '{p.Theme.Id}'.");
            if (!Ids.IsValid(id)) throw new CommandException($"colorId: '{id}' is not a valid id.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(hex, "^#[0-9a-fA-F]{6}$")) throw new CommandException($"hex: '{hex}' for {id} must look like #rrggbb.");
            if (p.Theme.Has(id) && p.Theme.File.Colors.First(c => c.Id == id).Locked == true) throw new CommandException($"colorId: '{id}' is locked and cannot be changed.");
        }
    }
    public override void Apply(Project p)
    {
        _oldTheme = p.Theme; _old = [];
        var f = GsJson.Read<ThemeFile>(GsJson.ToBytes(p.Theme.File), "theme", 1, "theme");
        foreach (var (id, hex) in changes)
        {
            var c = f.Colors.FirstOrDefault(x => x.Id == id);
            if (c == null) { f.Colors.Add(new ThemeColor { Id = id, Hex = hex.ToLowerInvariant() }); continue; }
            _old[id] = c.Hex; c.Hex = hex.ToLowerInvariant();
        }
        p.Theme = new Theme(f);
    }
    public override void Undo(Project p) => p.Theme = _oldTheme!;
}

/// <summary>Replaces a material's ramp (an ordered list of colour ids, dark to light).</summary>
public sealed class SetRampCommand(string material, IReadOnlyList<string> colorIds) : Command
{
    private Theme? _old;
    public override string Name => $"Edit ramp {material}";
    public override void Validate(Project p)
    {
        if (!Ids.IsValid(material)) throw new CommandException($"material: '{material}' is not a valid id.");
        if (colorIds.Count == 0) throw new CommandException("ramp: give at least one colour id.");
        foreach (var c in colorIds) if (!p.Theme.Has(c)) throw new CommandException($"ramp: colour '{c}' is not in theme '{p.Theme.Id}'.");
    }
    public override void Apply(Project p)
    {
        _old = p.Theme;
        var f = GsJson.Read<ThemeFile>(GsJson.ToBytes(p.Theme.File), "theme", 1, "theme");
        f.Ramps[material] = colorIds.ToArray();
        p.Theme = new Theme(f);
    }
    public override void Undo(Project p) => p.Theme = _old!;
}

/// <summary>Reduces a document (one layer, or all pixel layers) to at most N colours, optionally dithered.</summary>
public sealed class QuantizeDocumentCommand(string docId, string? layerId, int count, string dither = "none") : Command
{
    private List<string> _palette = [];
    private Dictionary<(string, int), byte[]> _cels = [];
    public override string Name => $"Reduce {docId} to {count} colours";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId);
        if (count < 1 || count > 255) throw new CommandException($"count: {count} must be 1 to 255.");
        if (!DitherModes.All.Contains(dither)) throw new CommandException($"dither: '{dither}' must be one of {string.Join(", ", DitherModes.All)}.");
        if (layerId != null && d.GetLayer(layerId).Type != "pixel") throw new CommandException($"layer: '{layerId}' is not a pixel layer.");
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId);
        _palette = [.. d.Def.Palette]; _cels = d.Cels.ToDictionary(kv => kv.Key, kv => (byte[])kv.Value.Pixels.Clone());
        var keys = d.Cels.Keys.Where(k => layerId == null || k.Layer == layerId).ToList();
        // samples: every used pixel's colour
        var samples = new List<Rgb>();
        foreach (var k in keys) foreach (var v in d.Cels[k].Pixels) if (v != 0) samples.Add(p.Theme.Resolve(d.Def.Palette[v - 1]));
        if (samples.Count == 0) return;
        var pal = Quantizer.GeneratePalette(p.Theme, samples, count);
        if (pal.Count > count) pal = pal.Take(count).ToList();
        var newPalette = new List<string>(d.Def.Palette.Where(c => pal.Any(e => e.Id == c)));
        foreach (var e in pal) if (!newPalette.Contains(e.Id)) newPalette.Add(e.Id);
        foreach (var k in keys)
        {
            var cel = d.Cels[k]; var input = new Rgb?[cel.Pixels.Length];
            for (int i = 0; i < input.Length; i++) if (cel.Pixels[i] != 0) input[i] = p.Theme.Resolve(d.Def.Palette[cel.Pixels[i] - 1]);
            var idx = Quantizer.Quantize(pal, input, d.Width, d.Height, dither, 1.0);
            for (int i = 0; i < idx.Length; i++) cel.Pixels[i] = idx[i] < 0 ? (byte)0 : (byte)(newPalette.IndexOf(pal[idx[i]].Id) + 1);
        }
        // pixels on layers we did not touch keep their colours: re-index them by name
        foreach (var (k, cel) in d.Cels.Where(kv => !keys.Contains(kv.Key)).ToList())
            for (int i = 0; i < cel.Pixels.Length; i++)
            {
                if (cel.Pixels[i] == 0) continue; string id = _palette[cel.Pixels[i] - 1];
                int j = newPalette.IndexOf(id); if (j < 0) { newPalette.Add(id); j = newPalette.Count - 1; }
                cel.Pixels[i] = (byte)(j + 1);
            }
        d.Def.Palette.Clear(); d.Def.Palette.AddRange(newPalette);
    }
    public override void Undo(Project p)
    {
        var d = p.GetDocument(docId);
        d.Def.Palette.Clear(); d.Def.Palette.AddRange(_palette);
        foreach (var kv in d.Cels) Array.Copy(_cels[kv.Key], kv.Value.Pixels, _cels[kv.Key].Length);
    }
}

/// <summary>A recoloured copy of a document: each colour of one material moves to the same level of another material's ramp.</summary>
public sealed class MakeVariantCommand(string sourceId, string newId, IReadOnlyDictionary<string, string> swaps) : Command
{
    public override string Name => $"Make variant {newId}";
    public override string? DocumentId => newId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(sourceId); Ids.Require(newId, "newId");
        if (p.Documents.ContainsKey(newId)) throw new CommandException($"newId: document '{newId}' already exists.");
        if (swaps.Count == 0) throw new CommandException("swaps: give at least one {material: ramp} pair.");
        foreach (var (a, b) in swaps) { p.Theme.Ramp(a); p.Theme.Ramp(b); }
        _ = d;
    }
    public override void Apply(Project p)
    {
        var src = p.GetDocument(sourceId);
        var def = GsJson.Read<DocumentFile>(GsJson.ToBytes(src.Def), "document", 1, sourceId); def.Id = newId;
        var map = new Dictionary<string, string>();
        foreach (var (from, to) in swaps)
        {
            var fr = p.Theme.Ramp(from); var tr = p.Theme.Ramp(to);
            for (int i = 0; i < fr.Count; i++) map.TryAdd(fr[i], tr[fr.Count == 1 ? 0 : (int)Math.Round(i * (tr.Count - 1.0) / (fr.Count - 1.0), MidpointRounding.AwayFromZero)]);
        }
        var nd = new Document(def); var remap = new byte[256]; var pal = new List<string>();
        for (int i = 0; i < def.Palette.Count; i++)
        {
            string c = map.TryGetValue(def.Palette[i], out var m) ? m : def.Palette[i];
            int j = pal.IndexOf(c); if (j < 0) { pal.Add(c); j = pal.Count - 1; }
            remap[i + 1] = (byte)(j + 1);
        }
        def.Palette = pal;
        foreach (var kv in src.Cels) { var c = kv.Value.Clone(); for (int i = 0; i < c.Pixels.Length; i++) c.Pixels[i] = remap[c.Pixels[i]]; nd.Cels[kv.Key] = c; }
        foreach (var l in def.Layers.Where(l => l.Conversion?.Overrides != null)) foreach (var o in l.Conversion!.Overrides!) if (o.Color != null && map.TryGetValue(o.Color, out var m2)) o.Color = m2;
        p.Documents[newId] = nd;
    }
    public override void Undo(Project p) => p.Documents.Remove(newId);
}

public sealed class SortPaletteCommand(string docId, string by = "luminance") : Command
{
    private List<string> _oldPalette = []; private Dictionary<(string, int), byte[]> _cels = [];
    public override string Name => $"Sort palette by {by}";
    public override string? DocumentId => docId;
    public override void Validate(Project p) { p.GetDocument(docId); if (by is not ("luminance" or "hue" or "usage" or "name")) throw new CommandException($"by: '{by}' must be luminance, hue, usage or name."); }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId); _oldPalette = [.. d.Def.Palette]; _cels = d.Cels.ToDictionary(kv => kv.Key, kv => (byte[])kv.Value.Pixels.Clone());
        var usage = new int[d.Def.Palette.Count + 1]; foreach (var c in d.Cels.Values) foreach (var v in c.Pixels) usage[v]++;
        double Key(int i) { var lab = ColorMath.ToOklab(p.Theme.Resolve(d.Def.Palette[i]).R, p.Theme.Resolve(d.Def.Palette[i]).G, p.Theme.Resolve(d.Def.Palette[i]).B); return by == "hue" ? Math.Atan2(lab.B, lab.A) : by == "usage" ? -usage[i + 1] : lab.L; }
        var order = Enumerable.Range(0, d.Def.Palette.Count).OrderBy(i => by == "name" ? 0 : Key(i)).ThenBy(i => d.Def.Palette[i], StringComparer.Ordinal).ToList();
        var remap = new byte[256]; for (int n = 0; n < order.Count; n++) remap[order[n] + 1] = (byte)(n + 1);
        foreach (var c in d.Cels.Values) for (int i = 0; i < c.Pixels.Length; i++) c.Pixels[i] = remap[c.Pixels[i]];
        d.Def.Palette = order.Select(i => _oldPalette[i]).ToList();
    }
    public override void Undo(Project p)
    {
        var d = p.GetDocument(docId); d.Def.Palette = [.. _oldPalette];
        foreach (var kv in d.Cels) Array.Copy(_cels[kv.Key], kv.Value.Pixels, _cels[kv.Key].Length);
    }
}

/// <summary>Changes the canvas size, keeping pixels at the top-left (or centred). Used by validator fixes.</summary>
public sealed class ResizeCanvasCommand(string docId, int width, int height, bool centre = false) : Command
{
    private int[] _oldSize = []; private Dictionary<(string, int), Cel> _oldCels = [];
    public override string Name => $"Resize {docId} to {width}x{height}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        p.GetDocument(docId);
        if (width < 1 || width > 4096 || height < 1 || height > 4096) throw new CommandException($"size: {width}x{height} must be 1 to 4096 each.");
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId); _oldSize = d.Def.Size; _oldCels = new(d.Cels);
        int ox = centre ? (width - d.Width) / 2 : 0, oy = centre ? (height - d.Height) / 2 : 0;
        var nc = new Dictionary<(string, int), Cel>();
        foreach (var (k, c) in d.Cels)
        {
            var n = new Cel(width, height);
            for (int y = 0; y < d.Height; y++) for (int x = 0; x < d.Width; x++)
            { int nx = x + ox, ny = y + oy; if (nx >= 0 && ny >= 0 && nx < width && ny < height) n.Pixels[ny * width + nx] = c.Pixels[y * d.Width + x]; }
            nc[k] = n;
        }
        d.Cels.Clear(); foreach (var kv in nc) d.Cels[kv.Key] = kv.Value;
        d.Def.Size = [width, height];
    }
    public override void Undo(Project p)
    {
        var d = p.GetDocument(docId); d.Def.Size = _oldSize; d.Cels.Clear(); foreach (var kv in _oldCels) d.Cels[kv.Key] = kv.Value;
    }
}

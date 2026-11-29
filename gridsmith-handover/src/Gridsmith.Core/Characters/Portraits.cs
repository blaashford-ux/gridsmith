using Gridsmith.Core.Conversion;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Characters;

// ---------- base-bust/1 ----------

public sealed class BustPaletteEntry { public string Role { get; set; } = ""; public string Default { get; set; } = "#000000"; }
public sealed class BustData { public List<string> Body { get; set; } = []; public Dictionary<string, List<string>> Expression { get; set; } = new(); }
public sealed class BustFile
{
    public string Format { get; set; } = "base-bust/1";
    public int[] Size { get; set; } = [96, 96];
    public int[] Anchor { get; set; } = [48, 95];
    public List<string> LayerOrder { get; set; } = [];
    public Dictionary<string, BustPaletteEntry> Palette { get; set; } = new();
    public List<string> Expressions { get; set; } = [];
    public Dictionary<string, BustData> Busts { get; set; } = new();
    public Dictionary<string, Dictionary<string, List<string>>>? SampleHair { get; set; }
}

public static class BustLibrary
{
    private static BustFile? _file;
    public static BustFile File
    {
        get
        {
            if (_file != null) return _file;
            using var s = typeof(BustLibrary).Assembly.GetManifestResourceStream("busts/base_busts.json") ?? throw new InvalidOperationException("missing base_busts.json");
            using var ms = new MemoryStream(); s.CopyTo(ms);
            return _file = GsJson.Read<BustFile>(ms.ToArray(), "base-bust", 1, "base_busts.json");
        }
    }
    public static IReadOnlyList<string> Ids => File.Busts.Keys.ToList();
    public static IReadOnlyList<string> Expressions => File.Expressions;
    /// <summary>The bust for a body id (the built-in male and female); other bodies wear the male bust until they have their own.</summary>
    public static string BustFor(string bodyId) => File.Busts.ContainsKey(bodyId) ? bodyId : "male";
    public static string RequireExpression(string e) => File.Expressions.Contains(e) ? e : throw new CommandException($"expression: '{e}' must be one of {string.Join(", ", File.Expressions)}.");
}

public static class PortraitRender
{
    public const string DefaultExpression = "neutral";
    private static readonly Dictionary<string, Dictionary<char, string>> Cache = new();

    private static string Key(Theme t) => t.Id + "|" + t.File.Colors.Count + "|" + string.Join(",", t.File.Colors.Take(8).Select(c => c.Hex));

    /// <summary>Colour id and material of each pixel character under a theme. Skin, cloth and hair levels go to those ramps; eyes, mouth and the rest to the nearest theme colour.</summary>
    public static (string Color, string? Material) ColorOf(Theme theme, char c)
    {
        var pal = BustLibrary.File.Palette[c.ToString()]; string role = pal.Role;
        int dot = role.LastIndexOf('.');
        if (dot > 0 && role[..dot] is "skin" or "cloth" or "hair" && theme.File.Ramps.ContainsKey(role[..dot])) return (Shade.Resolve(theme, role), role[..dot]);
        if (role == "outline") return (theme.File.Outline ?? Shade.Resolve(theme, "outline.0"), null);
        var rgb = Rgb.FromHex(pal.Default); var tp = Quantizer.ThemePalette(theme);
        return (tp[Quantizer.Nearest(tp, rgb.R, rgb.G, rgb.B)].Id, null);
    }

    public static Img FromGrid(Project p, IReadOnlyList<string> rows, char part = '\0')
    {
        var f = BustLibrary.File; var img = new Img(f.Size[0], f.Size[1]);
        for (int y = 0; y < Math.Min(rows.Count, img.H); y++) for (int x = 0; x < Math.Min(rows[y].Length, img.W); x++)
        {
            char c = rows[y][x]; if (c == '.') continue;
            var (col, mat) = ColorOf(p.Theme, c); img.Set(x, y, col, part, mat);
        }
        return img;
    }

    public static Img Body(Project p, string bustId) => FromGrid(p, BustLibrary.File.Busts[bustId].Body);
    public static Img Expression(Project p, string bustId, string expression) => FromGrid(p, BustLibrary.File.Busts[bustId].Expression[BustLibrary.RequireExpression(expression)]);

    /// <summary>A piece's portrait art (front, or the layer behind the shoulders) as a picture, or null when it has none.</summary>
    public static Img? PieceArt(Project p, PieceFile piece, bool back)
    {
        string? id = back ? piece.Portrait?.BackImage : piece.Portrait?.Image; if (id == null || !p.Documents.TryGetValue(id, out var d)) return null;
        return DocImg.Of(d);
    }

    public static int OrderOf(PieceFile piece, bool back) => back ? -20 : piece.Slot switch { "hair" => 20, "torso" or "legs" or "feet" => 3, _ => 25 };

    /// <summary>The portrait's layers in drawing order: hair behind the shoulders, the body, outfit, the face, hair, accessories.</summary>
    public static List<Layer> Layers(Project p, CharacterFile c, string expression, List<string>? warnings = null)
    {
        var res = new List<Layer>(); string bust = BustLibrary.BustFor(c.Body);
        res.Add(new Layer("body", "body", 0, Body(p, bust))); res.Add(new Layer("expression", "face", 10, Expression(p, bust, expression)));
        foreach (var pid in c.Pieces)
        {
            var piece = p.Pieces.GetValueOrDefault(pid) ?? throw new CommandException($"pieces: piece '{pid}' does not exist.");
            var front = PieceArt(p, piece, false); var back = PieceArt(p, piece, true);
            if (front == null && back == null) { warnings?.Add($"piece '{pid}' has no portrait art, so it is not in the portrait. Draw it on piece:{pid}:portrait."); continue; }
            if (back != null) res.Add(new Layer(pid + ".back", piece.Slot, OrderOf(piece, true), back));
            if (front != null) res.Add(new Layer(pid, piece.Slot, OrderOf(piece, false), front));
        }
        return res;
    }

    public static Img Render(Project p, CharacterFile c, string expression, List<string>? warnings = null)
    {
        var f = BustLibrary.File; var layers = Layers(p, c, expression, warnings); var o = new Img(f.Size[0], f.Size[1]);
        foreach (var l in layers.Select((l, i) => (l, i)).OrderBy(t => t.l.Order).ThenBy(t => t.i)) o.Blit(l.l.Image, 0, 0);
        if (c.Swatches is { Count: > 0 })
            for (int k = 0; k < o.C.Length; k++) if (o.C[k] != null) { var sh = o.ShadeAt(p.Theme, k % o.W, k / o.W); o.C[k] = Shade.Swap(p.Theme, o.C[k]!, c.Swatches, sh); if (sh != null && c.Swatches.TryGetValue(sh.Value.Material, out var to) && p.Theme.File.Ramps.ContainsKey(to)) o.M[k] = to; }
        return o;
    }
}

/// <summary>Portrait art for the starter pieces: the sample short hair from the base busts, and a tunic cut from the busts' own shoulders.</summary>
public static class StarterPortraits
{
    public static Dictionary<string, Img>? For(Project p, string starterId)
    {
        var f = BustLibrary.File;
        if (starterId == "short_hair" && f.SampleHair != null && f.SampleHair.TryGetValue("short", out var sh))
        {
            var res = new Dictionary<string, Img>(); if (sh.TryGetValue("front", out var fr)) res["portrait"] = PortraitRender.FromGrid(p, fr); if (sh.TryGetValue("back", out var bk)) res["portrait.back"] = PortraitRender.FromGrid(p, bk); return res;
        }
        if (starterId == "tunic")
        {
            var body = PortraitRender.Body(p, "male"); var o = new Img(body.W, body.H); string mat = "red"; if (!p.Theme.File.Ramps.ContainsKey(mat)) return null; var ramp = p.Theme.File.Ramps[mat];
            for (int y = 0; y < body.H; y++) for (int x = 0; x < body.W; x++)
            {
                if (body[x, y] == null || body.MaterialAt(x, y) != "cloth") continue; var s = body.ShadeAt(p.Theme, x, y); int lvl = s?.Level ?? 1;
                o.Set(x, y, ramp[Math.Clamp(lvl * (ramp.Length - 1) / 3, 0, ramp.Length - 1)], '\0', mat);
            }
            return new() { ["portrait"] = o };
        }
        return null;
    }
}

public static class PortraitChecks
{
    /// <summary>Problems with a character's portrait across all expressions.</summary>
    public static List<string> Check(Project p, CharacterFile c)
    {
        var res = new List<string>(); var w = new List<string>(); string bust = BustLibrary.BustFor(c.Body);
        if (bust != c.Body) res.Add($"body '{c.Body}' has no bust of its own, so the portrait uses the {bust} bust.");
        foreach (var e in BustLibrary.Expressions) { var img = PortraitRender.Render(p, c, e, w); var bb = img.Bounds(); if (bb == null) res.Add($"{e}: nothing is drawn."); else if (bb.Value.Y0 == 0 || bb.Value.X0 == 0 || bb.Value.X1 == img.W - 1) res.Add($"{e}: art touches the edge of the {img.W}x{img.H} canvas."); }
        res.AddRange(w.Distinct());
        return res;
    }
}

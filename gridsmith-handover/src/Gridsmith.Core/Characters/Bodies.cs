using System.Reflection;
using Gridsmith.Core.Conversion;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Characters;

/// <summary>A base body ready to draw: its art per drawn facing, part maps, anchors and the colour role of every pixel character.</summary>
public sealed class Body
{
    public string Id { get; }
    public bool ReadOnly { get; }
    public BodyFile File { get; }
    private readonly Dictionary<string, BodyFacingFile> _facings;
    public int W => File.Size[0];
    public int H => File.Size[1];
    public int[] Feet => File.Anchor;

    public Body(string id, BodyFile file, bool readOnly)
    {
        Id = id; File = file; ReadOnly = readOnly;
        _facings = file.Bodies.TryGetValue(id, out var f) ? f : throw new CommandException($"body: file does not hold a body named '{id}'.");
    }

    public static string Key(string facing) => facing.ToUpperInvariant();
    public bool Has(string facing) => _facings.ContainsKey(Key(facing));
    public IEnumerable<string> DrawnFacings => Facing.Built.Where(Has);
    public BodyFacingFile FacingFile(string facing) => _facings.TryGetValue(Key(facing), out var f) ? f : throw new CommandException($"facing: body '{Id}' has no drawn '{facing}'. Drawn: {string.Join(", ", DrawnFacings)}.");
    public string PartName(char key) => File.Parts.TryGetValue(key.ToString(), out var n) ? n : key.ToString();
    public char PartKey(string name) => File.Parts.FirstOrDefault(kv => kv.Value == name).Key?[0] ?? '\0';

    /// <summary>The colour id a pixel character is drawn in under a theme.</summary>
    public string ColorOf(Theme theme, char c)
    {
        if (File.Roles != null && File.Roles.TryGetValue(c.ToString(), out var role)) return Shade.Resolve(theme, role);
        if (!File.Palette.TryGetValue(c.ToString(), out var hex)) throw new CommandException($"body '{Id}': pixel character '{c}' has no colour in its palette.");
        var rgb = Rgb.FromHex(hex); var pal = Quantizer.ThemePalette(theme);
        return pal[Quantizer.Nearest(pal, rgb.R, rgb.G, rgb.B)].Id;
    }

    /// <summary>The material a pixel character is drawn as: the part of its role before the dot (skin.2 is skin), or null for a character with no role.</summary>
    public string? MaterialOf(char c)
    {
        if (File.Roles == null || !File.Roles.TryGetValue(c.ToString(), out var role)) return null;
        int d = role.LastIndexOf('.'); return d > 0 ? role[..d] : null;
    }

    public (string Material, int Level)? ShadeOf(Theme theme, char c)
    {
        var mat = MaterialOf(c); string col = ColorOf(theme, c);
        if (mat == null) return Shade.Of(theme, col);
        if (!theme.File.Ramps.TryGetValue(mat, out var r)) return null;
        int k = Array.IndexOf(r, col); return k < 0 ? null : (mat, k);
    }

    /// <summary>One drawn facing as colour ids with part keys, 16x32 or whatever the body size is.</summary>
    public Img Render(Theme theme, string facing)
    {
        var f = FacingFile(facing); var img = new Img(W, H);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                char c = f.Pixels[y][x]; if (c == '.') continue;
                img.Set(x, y, ColorOf(theme, c), f.Parts[y][x], MaterialOf(c));
            }
        return img;
    }

    /// <summary>A named anchor on a drawn facing. A missing far hand is the near hand mirrored across the body, which is where it would be.</summary>
    public int[]? AnchorOf(string name, string facing)
    {
        var f = FacingFile(Facing.Source(facing));
        if (f.Anchors != null && f.Anchors.TryGetValue(name, out var p)) return p;
        if (name == "hand_far" && f.Anchors != null && f.Anchors.TryGetValue("hand_near", out var n)) return [W - 1 - n[0], n[1]];
        if (name == "feet") return Feet;
        return null;
    }

    /// <summary>The anchor in the final facing: mirrored facings flip across the body.</summary>
    public int[]? AnchorFor(string name, string facing)
    {
        var p = AnchorOf(name, facing); if (p == null) return null;
        return Facing.IsMirrored(facing) ? [W - 1 - p[0], p[1]] : p;
    }

    public List<string> Problems()
    {
        var res = new List<string>();
        if (File.Size.Length != 2 || File.Size[0] < 4 || File.Size[1] < 4) { res.Add("size: must be two numbers of at least 4."); return res; }
        foreach (var fk in Facing.Built.Select(Key))
        {
            if (!_facings.TryGetValue(fk, out var f)) { res.Add($"facing {fk}: not drawn. A body needs S, SE, E, NE and N."); continue; }
            if (f.Pixels.Count != H || f.Parts.Count != H || f.Pixels.Any(r => r.Length != W) || f.Parts.Any(r => r.Length != W)) { res.Add($"facing {fk}: art and part map must both be {W} wide and {H} tall."); continue; }
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            {
                char c = f.Pixels[y][x], p = f.Parts[y][x];
                if (c != '.' && p == '.') res.Add($"facing {fk}: pixel ({x},{y}) is drawn but belongs to no part.");
                if (c == '.' && p != '.') res.Add($"facing {fk}: part map marks ({x},{y}) but nothing is drawn there.");
                if (c != '.' && !File.Palette.ContainsKey(c.ToString())) res.Add($"facing {fk}: character '{c}' at ({x},{y}) is not in the palette.");
                if (p != '.' && !File.Parts.ContainsKey(p.ToString())) res.Add($"facing {fk}: part character '{p}' at ({x},{y}) is not a known part.");
            }
            if (f.Pixels.Count == H && !f.Pixels.Any(r => r.Any(ch => ch != '.'))) res.Add($"facing {fk}: nothing drawn.");
            if (f.Anchors == null || !f.Anchors.ContainsKey("head") || !f.Anchors.ContainsKey("hand_near") || !f.Anchors.ContainsKey("back")) res.Add($"facing {fk}: needs head, hand_near and back anchors (feet default to the body anchor).");
        }
        return res.Distinct().Take(40).ToList();
    }
}

public static class BodyLibrary
{
    private static BodyFile? _builtIn;
    private static BodyFile BuiltInFile()
    {
        if (_builtIn != null) return _builtIn;
        using var s = typeof(BodyLibrary).Assembly.GetManifestResourceStream("bodies/base_bodies.json") ?? throw new InvalidOperationException("missing base_bodies.json");
        using var ms = new MemoryStream(); s.CopyTo(ms);
        return _builtIn = GsJson.Read<BodyFile>(ms.ToArray(), "base-body", 1, "base_bodies.json");
    }

    public static IReadOnlyList<string> BuiltInIds => BuiltInFile().Bodies.Keys.ToList();

    public static Body? Find(Project p, string id)
    {
        if (p.Bodies.TryGetValue(id, out var f)) return new Body(id, f, false);
        var b = BuiltInFile();
        return b.Bodies.ContainsKey(id) ? new Body(id, b, true) : null;
    }

    public static Body Get(Project p, string id, string field = "body")
        => Find(p, id) ?? throw new CommandException($"{field}: body '{id}' does not exist. Bodies: {string.Join(", ", All(p))}.");

    public static IEnumerable<string> All(Project p) => BuiltInFile().Bodies.Keys.Concat(p.Bodies.Keys).Distinct();

    /// <summary>A copy of a body under a new id, as a one-body file the project can own and change.</summary>
    public static BodyFile Copy(Body from, string newId)
    {
        var f = from.File;
        var n = new BodyFile
        {
            Size = (int[])f.Size.Clone(), Anchor = (int[])f.Anchor.Clone(),
            Palette = new(f.Palette), Roles = f.Roles == null ? null : new(f.Roles), Parts = new(f.Parts), Mirrors = new(f.Mirrors),
            Pose = f.Pose, Status = "copy of " + from.Id,
        };
        n.Bodies[newId] = from.File.Bodies[from.Id].ToDictionary(kv => kv.Key, kv => new BodyFacingFile
        {
            Pixels = [.. kv.Value.Pixels], Parts = [.. kv.Value.Parts],
            Anchors = kv.Value.Anchors?.ToDictionary(a => a.Key, a => (int[])a.Value.Clone()),
        });
        return n;
    }

    // Part-map colours of an imported body (file-formats.md).
    public static readonly (char Key, string Name, string Hex)[] PartColors =
    [
        ('H', "head", "#ff0000"), ('T', "torso", "#00ff00"), ('P', "hips", "#0000ff"), ('A', "arm_near_left", "#ffff00"),
        ('B', "arm_right", "#ff00ff"), ('L', "leg_left", "#00ffff"), ('R', "leg_right", "#ff8000"),
    ];

    /// <summary>Builds a body from an 80x32 art PNG and a part-map PNG of the same size: five 16x32 cells, S SE E NE N.</summary>
    public static BodyFile Import(string id, byte[] artPng, byte[] partsPng, Theme theme)
    {
        Ids.Require(id, "id");
        var (aw, ah, art) = Png.ReadRgba(artPng); var (pw, ph, parts) = Png.ReadRgba(partsPng);
        if (aw != 80 || ah != 32) throw new CommandException($"art: image is {aw}x{ah} but a body is 80x32: five 16x32 cells (S, SE, E, NE, N).");
        if (pw != aw || ph != ah) throw new CommandException($"parts: image is {pw}x{ph} but must be the same size as the art, {aw}x{ah}.");
        var partChar = PartColors.ToDictionary(p => Rgb.FromHex(p.Hex), p => p.Key);
        var palette = new Dictionary<string, string>(); var charOf = new Dictionary<Rgb, char>();
        const string letters = "oshdcelmaSCLHxywvtrqpnbgfkijuzAEIOUDFGJKMNPQRTVWXYZ0123456789";
        var file = new BodyFile { Size = [16, 32], Anchor = [8, 31], Status = "imported" };
        foreach (var (k, n, _) in PartColors) file.Parts[k.ToString()] = n;
        file.Mirrors = new() { ["W"] = "E", ["SW"] = "SE", ["NW"] = "NE" };
        var facings = new Dictionary<string, BodyFacingFile>();
        for (int fi = 0; fi < 5; fi++)
        {
            var px = new List<string>(); var pt = new List<string>(); var problems = new List<string>();
            for (int y = 0; y < 32; y++)
            {
                var r = new char[16]; var q = new char[16];
                for (int x = 0; x < 16; x++)
                {
                    int o = (y * 80 + fi * 16 + x) * 4; bool solid = art[o + 3] >= 128; bool marked = parts[o + 3] >= 128;
                    var pc = new Rgb(parts[o], parts[o + 1], parts[o + 2]);
                    if (solid && !marked) { problems.Add($"({fi * 16 + x},{y}) has art but no part colour"); r[x] = '.'; q[x] = '.'; continue; }
                    if (!solid && marked) { problems.Add($"({fi * 16 + x},{y}) has a part colour but no art"); }
                    if (!solid) { r[x] = '.'; q[x] = '.'; continue; }
                    if (!partChar.TryGetValue(pc, out char key)) { problems.Add($"({fi * 16 + x},{y}) part colour {pc.ToHex()} is not one of the seven"); r[x] = '.'; q[x] = '.'; continue; }
                    var rgb = new Rgb(art[o], art[o + 1], art[o + 2]);
                    if (!charOf.TryGetValue(rgb, out char ch))
                    {
                        if (charOf.Count >= letters.Length) throw new CommandException($"art: more than {letters.Length} colours; reduce the art to the colours it needs.");
                        ch = letters[charOf.Count]; charOf[rgb] = ch; palette[ch.ToString()] = rgb.ToHex();
                    }
                    r[x] = ch; q[x] = key;
                }
                px.Add(new string(r)); pt.Add(new string(q));
            }
            if (problems.Count > 0) throw new CommandException($"parts: facing {BodyFacingNames[fi]}: {problems.Count} problem(s), first: {string.Join("; ", problems.Take(5))}. Every opaque art pixel needs a part colour and no other colours are allowed in the map.");
            if (!px.Any(r => r.Any(c => c != '.'))) throw new CommandException($"art: facing {BodyFacingNames[fi]} is empty.");
            if (!px[31].Any(c => c != '.')) throw new CommandException($"art: facing {BodyFacingNames[fi]} has nothing on the bottom row; the feet go on the bottom row.");
            facings[BodyFacingNames[fi]] = new BodyFacingFile { Pixels = px, Parts = pt };
        }
        file.Palette = palette;
        file.Roles = palette.ToDictionary(kv => kv.Key, kv => NearestRole(theme, Rgb.FromHex(kv.Value)));
        file.Bodies[id] = facings;
        AddDefaultAnchors(file.Bodies[id]);
        return file;
    }

    private static readonly string[] BodyFacingNames = ["S", "SE", "E", "NE", "N"];

    private static string NearestRole(Theme theme, Rgb c)
    {
        var pal = Quantizer.ThemePalette(theme);
        return pal[Quantizer.Nearest(pal, c.R, c.G, c.B)].Id;
    }

    /// <summary>Head, back and hand anchors from the part map, as the built-in bodies have them.</summary>
    public static void AddDefaultAnchors(Dictionary<string, BodyFacingFile> facings)
    {
        foreach (var f in facings.Values)
        {
            (int X0, int Y0, int X1, int Y1)? Bb(char k)
            {
                int x0 = 99, y0 = 99, x1 = -1, y1 = -1;
                for (int y = 0; y < f.Parts.Count; y++) for (int x = 0; x < f.Parts[y].Length; x++) if (f.Parts[y][x] == k) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
                return x1 < 0 ? null : (x0, y0, x1, y1);
            }
            var an = f.Anchors ?? new();
            if (Bb('H') is { } h) an.TryAdd("head", [(h.X0 + h.X1 + 1) / 2, h.Y0]);
            if (Bb('T') is { } t) an.TryAdd("back", [(t.X0 + t.X1 + 1) / 2, t.Y0 + 2]);
            if (Bb('A') is { } a) an.TryAdd("hand_near", [(a.X0 + a.X1 + 1) / 2, a.Y1]);
            if (Bb('B') is { } b) an.TryAdd("hand_far", [(b.X0 + b.X1 + 1) / 2, b.Y1]);
            f.Anchors = an;
        }
    }
}

using System.Text.Json.Serialization;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Characters;

// ---------- the eight facings ----------

public static class Facing
{
    public static readonly string[] All = ["s", "se", "e", "ne", "n", "nw", "w", "sw"];
    /// <summary>Facings that are drawn. The other three are the mirror of one of these.</summary>
    public static readonly string[] Built = ["s", "se", "e", "ne", "n"];
    public static bool IsMirrored(string f) => f is "sw" or "w" or "nw";
    /// <summary>The drawn facing a mirrored one is made from (itself when it is drawn).</summary>
    public static string Source(string f) => f switch { "sw" => "se", "w" => "e", "nw" => "ne", _ => f };
    public static string Require(string f, string field = "facing")
        => All.Contains(f) ? f : throw new CommandException($"{field}: '{f}' must be one of {string.Join(", ", All)}.");
}

// ---------- base-body/1 ----------

public sealed class BodyFacingFile
{
    public List<string> Pixels { get; set; } = [];
    public List<string> Parts { get; set; } = [];
    public Dictionary<string, int[]>? Anchors { get; set; }
}

/// <summary>A base-body/1 file. The built-in file holds male and female; a project file holds one body.</summary>
public sealed class BodyFile
{
    public string Format { get; set; } = "base-body/1";
    public int[] Size { get; set; } = [16, 32];
    public int[] Anchor { get; set; } = [8, 31];
    /// <summary>Pixel character to hex colour, as drawn.</summary>
    public Dictionary<string, string> Palette { get; set; } = new();
    /// <summary>Pixel character to a theme colour id (skin.2, cloth.1, outline.0). This is what makes skin and clothing swappable.</summary>
    public Dictionary<string, string>? Roles { get; set; }
    /// <summary>Part-map character to part name.</summary>
    public Dictionary<string, string> Parts { get; set; } = new();
    public Dictionary<string, string> Mirrors { get; set; } = new();
    public string? Pose { get; set; }
    public string? Status { get; set; }
    /// <summary>body id -> facing (S, SE, E, NE, N) -> art.</summary>
    public Dictionary<string, Dictionary<string, BodyFacingFile>> Bodies { get; set; } = new();
}

// ---------- rig/1 ----------

public sealed class PartDef
{
    public string Name { get; set; } = "";
    public string Key { get; set; } = "";
    public string? Parent { get; set; }
    public Dictionary<string, int[]>? Pivot { get; set; }
    public Dictionary<string, int>? Order { get; set; }
    public string? FillHidden { get; set; }
}

public sealed class RigFile
{
    public string Format { get; set; } = "rig/1";
    public string Id { get; set; } = "";
    public string BodyType { get; set; } = "humanoid";
    /// <summary>The portrait expression shown by default (neutral, happy, sad, angry, surprised, embarrassed).</summary>
    public string? Expression { get; set; }
    public List<PartDef> Parts { get; set; } = [];
    /// <summary>anchor name -> facing -> point.</summary>
    public Dictionary<string, Dictionary<string, int[]>> Anchors { get; set; } = new();
    /// <summary>Part maps for a sprite document: facing -> rows of part keys ('.' for none). Absent for bodies, whose maps ship with them.</summary>
    public Dictionary<string, List<string>>? Maps { get; set; }
    /// <summary>Colour id -> wrap, front_only or back_detail.</summary>
    public Dictionary<string, string>? Surface { get; set; }
}

// ---------- piece/1 ----------

public static class Slots
{
    public static readonly string[] All = ["hair", "head", "face", "torso", "legs", "feet", "back", "hand_near", "hand_far"];
    public static readonly string[] Kinds = ["fitted", "rigid", "flowing"];
    /// <summary>Draw order when a facing sets none: below zero is behind the body.</summary>
    public static int DefaultOrder(string slot) => slot switch
    {
        "back" => -10, "hand_far" => -1, "feet" => 1, "legs" => 2, "torso" => 3, "face" => 15, "hand_near" => 10, "hair" => 20, "head" => 21, _ => 5,
    };
    /// <summary>The body part a rigid piece in this slot moves with.</summary>
    public static string ParentPart(string slot) => slot switch
    {
        "hair" or "head" or "face" => "head", "back" => "torso", "hand_near" => "arm_near_left", "hand_far" => "arm_right", "torso" => "torso", "legs" => "hips", _ => "hips",
    };
    /// <summary>The body anchor a rigid piece in this slot hangs from.</summary>
    public static string AnchorName(string slot) => slot switch
    {
        "hair" or "head" or "face" => "head", "back" => "back", "hand_near" => "hand_near", "hand_far" => "hand_far", _ => "feet",
    };
}

public sealed class PieceFacing
{
    /// <summary>The document holding the art: the piece's own, named &lt;piece&gt;.&lt;facing&gt;.</summary>
    public string Image { get; set; } = "";
    public int[]? Anchor { get; set; }
    public string? BackImage { get; set; }
    public string? HideMask { get; set; }
    public int? Order { get; set; }
}
public sealed class PieceRole
{
    public string Swatch { get; set; } = "main";
    public int Levels { get; set; } = 1;
    /// <summary>The theme colour ids this role is painted in, dark to light. These are the pixels that take the chosen swatch's colours in the exported sheets.</summary>
    public List<string>? Colors { get; set; }
}
public sealed class PieceGrip
{
    public int[] Point { get; set; } = [0, 0];
    /// <summary>Degrees per facing for a held item that is drawn once.</summary>
    public Dictionary<string, double>? Angles { get; set; }
}
public sealed class PieceFlow { public int? FixedRows { get; set; } public double? Sway { get; set; } public int? LagFrames { get; set; } public Dictionary<string, string>? StrideFrames { get; set; } }
public sealed class PiecePortrait
{
    public string? Image { get; set; }
    public string? BackImage { get; set; }
    /// <summary>Swap role (skin, hair, main) to the theme colour ids the portrait art is painted in for it, dark to light. These pixels take the chosen swatch in the exported portrait.</summary>
    public Dictionary<string, List<string>>? Swap { get; set; }
}

public sealed class PieceFile
{
    public string Format { get; set; } = "piece/1";
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public string Slot { get; set; } = "hair";
    public string Kind { get; set; } = "rigid";
    public List<string>? Bodies { get; set; }
    public bool? OneSided { get; set; }
    public Dictionary<string, PieceFacing> Facings { get; set; } = new();
    public Dictionary<string, PieceRole> Roles { get; set; } = new();
    public PieceGrip? Grip { get; set; }
    public PieceFlow? Flow { get; set; }
    public List<string>? Hides { get; set; }
    public PiecePortrait? Portrait { get; set; }
    /// <summary>body id -> facing -> document holding this piece refitted to that body (fitted pieces).</summary>
    public Dictionary<string, Dictionary<string, string>>? Fits { get; set; }
    [JsonIgnore] public bool IsOneSided => OneSided ?? false;
}

// ---------- character/1 (one assembled character: body, items, swatches) ----------

public sealed class CharacterFile
{
    public string Format { get; set; } = "character/1";
    public string Id { get; set; } = "";
    /// <summary>player, woman, townsfolk or mob. Decides which animations it gets.</summary>
    public string Kind { get; set; } = "player";
    public string Body { get; set; } = "male";
    public bool HasWeapon { get; set; }
    public List<string> Pieces { get; set; } = [];
    /// <summary>material -> ramp to use for it (hair: hair_red).</summary>
    public Dictionary<string, string>? Swatches { get; set; }
    /// <summary>A creature (mob) has no base body: its art is the facings of this sprite document, one frame per facing as build_directions writes them (or frames 0 to 4 for S SE E NE N).</summary>
    public string? Source { get; set; }
    /// <summary>For a creature: humanoid, quadruped, bird, blob or object. Picks the parts and the motion templates.</summary>
    public string BodyType { get; set; } = "humanoid";
    /// <summary>The portrait expression shown by default (neutral, happy, sad, angry, surprised, embarrassed).</summary>
    public string? Expression { get; set; }
}

// ---------- a picture of colour ids ----------

/// <summary>A small picture whose pixels are theme colour ids, each tagged with the body part it belongs to. Everything in the character pipeline is built from these, so shading and swaps stay in colour ids until the last step.</summary>
public sealed class Img
{
    public int W { get; }
    public int H { get; }
    public string?[] C { get; }
    /// <summary>Part key per pixel ('\0' = none).</summary>
    public char[] P { get; }
    /// <summary>The material each pixel was drawn as ("skin"), where known. Themes may reuse one colour in two ramps, so the colour id alone cannot say which material a pixel is.</summary>
    public string?[] M { get; }
    public Img(int w, int h) { W = w; H = h; C = new string?[w * h]; P = new char[w * h]; M = new string?[w * h]; }
    public string? this[int x, int y] => x < 0 || y < 0 || x >= W || y >= H ? null : C[y * W + x];
    public char PartAt(int x, int y) => x < 0 || y < 0 || x >= W || y >= H ? '\0' : P[y * W + x];
    public void Set(int x, int y, string? c, char part = '\0', string? material = null) { if (x < 0 || y < 0 || x >= W || y >= H) return; C[y * W + x] = c; P[y * W + x] = c == null ? '\0' : part; M[y * W + x] = c == null ? null : material; }
    public string? MaterialAt(int x, int y) => x < 0 || y < 0 || x >= W || y >= H ? null : M[y * W + x];
    /// <summary>The material and ramp position of a pixel: from its hint when it has one, else from its colour id. Null for colours that are not on a ramp (outline).</summary>
    public (string Material, int Level)? ShadeAt(Theme theme, int x, int y)
    {
        var c = this[x, y]; if (c == null) return null;
        var hint = MaterialAt(x, y);
        if (hint != null) { if (!theme.File.Ramps.TryGetValue(hint, out var r)) return null; int k = Array.IndexOf(r, c); return k < 0 ? null : (hint, k); }
        return Shade.Of(theme, c);
    }
    public bool Opaque(int x, int y) => this[x, y] != null;
    public int Count => C.Count(c => c != null);

    public Img Clone() { var n = new Img(W, H); Array.Copy(C, n.C, C.Length); Array.Copy(P, n.P, P.Length); Array.Copy(M, n.M, M.Length); return n; }

    public Img Mirror()
    {
        var n = new Img(W, H);
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { n.C[y * W + (W - 1 - x)] = C[y * W + x]; n.P[y * W + (W - 1 - x)] = P[y * W + x]; n.M[y * W + (W - 1 - x)] = M[y * W + x]; }
        return n;
    }

    /// <summary>Draws src over this at an offset. Pixels of src that are empty leave this alone.</summary>
    public void Blit(Img src, int dx, int dy)
    {
        for (int y = 0; y < src.H; y++) for (int x = 0; x < src.W; x++)
        {
            var c = src.C[y * src.W + x]; if (c == null) continue;
            Set(x + dx, y + dy, c, src.P[y * src.W + x], src.M[y * src.W + x]);
        }
    }

    public (int X0, int Y0, int X1, int Y1)? Bounds()
    {
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (C[y * W + x] != null) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
        return x1 < 0 ? null : (x0, y0, x1, y1);
    }

    public byte[] ToRgba(Theme theme)
    {
        var o = new byte[W * H * 4];
        for (int i = 0; i < C.Length; i++) { var c = C[i]; if (c == null) continue; var rgb = theme.Resolve(c); o[i * 4] = rgb.R; o[i * 4 + 1] = rgb.G; o[i * 4 + 2] = rgb.B; o[i * 4 + 3] = 255; }
        return o;
    }

    public static bool SameShape(Img a, Img b)
    {
        if (a.W != b.W || a.H != b.H) return false;
        for (int i = 0; i < a.C.Length; i++) if ((a.C[i] == null) != (b.C[i] == null)) return false;
        return true;
    }
}

/// <summary>Reads "skin.2" as material "skin" and ramp position, against a theme.</summary>
public static class Shade
{
    /// <summary>The material of a colour id and its position in that material's ramp, or null for a colour that is not on a ramp (outline).</summary>
    public static (string Material, int Level)? Of(Theme theme, string colorId)
    {
        int dot = colorId.LastIndexOf('.'); if (dot < 0) return null;
        string mat = colorId[..dot];
        if (!theme.File.Ramps.TryGetValue(mat, out var ramp)) return null;
        int i = Array.IndexOf(ramp, colorId);
        return i < 0 ? null : (mat, i);
    }

    /// <summary>A colour id for a role like "skin.2": that id when the theme has it, else the same position on the material's ramp.</summary>
    public static string Resolve(Theme theme, string role)
    {
        if (theme.Has(role)) return role;
        int dot = role.LastIndexOf('.');
        if (dot > 0 && int.TryParse(role[(dot + 1)..], out int lvl) && theme.File.Ramps.ContainsKey(role[..dot])) return theme.RampColor(role[..dot], lvl);
        return theme.File.Outline ?? theme.File.Colors[0].Id;
    }

    /// <summary>Swaps a colour to another material's ramp at the same position.</summary>
    public static string Swap(Theme theme, string colorId, IReadOnlyDictionary<string, string>? swaps, (string Material, int Level)? known = null)
    {
        if (swaps == null || swaps.Count == 0) return colorId;
        var s = known ?? Of(theme, colorId); if (s == null || !swaps.TryGetValue(s.Value.Material, out var to) || !theme.File.Ramps.ContainsKey(to)) return colorId;
        var src = theme.File.Ramps[s.Value.Material]; var dst = theme.File.Ramps[to];
        int i = src.Length == 1 ? 0 : (int)Math.Round(s.Value.Level * (dst.Length - 1.0) / (src.Length - 1));
        return dst[Math.Clamp(i, 0, dst.Length - 1)];
    }
}

using System.Reflection;
using System.Text.Json.Serialization;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Characters;

// ---------- motion/1 ----------

public sealed class MotionPart
{
    public double? Dx { get; set; }
    public double? Dy { get; set; }
    public double? Rotate { get; set; }
    public double? Shear { get; set; }
    public int? Lift { get; set; }
    public int? Swing { get; set; }
    public int? Order { get; set; }
    public string? Swap { get; set; }
    public bool? Hide { get; set; }
    public double? Squash { get; set; }
    public MotionPart Clone() => (MotionPart)MemberwiseClone();
}

public sealed class MotionFrame
{
    public int Ms { get; set; } = 100;
    public int[]? Root { get; set; }
    public double? Rotate { get; set; }
    public bool? Flash { get; set; }
    public Dictionary<string, MotionPart> Parts { get; set; } = new();
    public List<string>? Events { get; set; }
}

public sealed class MotionFile
{
    public string Format { get; set; } = "motion/1";
    public string Id { get; set; } = "";
    public string Animation { get; set; } = "";
    public string BodyType { get; set; } = "humanoid";
    public bool Loop { get; set; }
    public bool? HoldLast { get; set; }
    public int? ReferenceHeight { get; set; }
    public Dictionary<string, double>? Params { get; set; }
    /// <summary>Facing (or "default") to its frames.</summary>
    public Dictionary<string, List<MotionFrame>> Facings { get; set; } = new();
    [JsonIgnore] public int FrameCount => Facings.Values.First().Count;
}

public sealed record AnimInfo(string Name, string Group, int Frames, bool Loop, bool HoldLast, string Label);

public static class Animations
{
    public static readonly AnimInfo[] All =
    [
        new("field_idle", "field", 4, true, false, "Field idle"), new("field_walk", "field", 4, true, false, "Field walk"), new("tool_use", "tool", 5, false, false, "Use tool"),
        new("mob_move", "field", 4, true, false, "Mob move"),
        new("battle_idle", "battle", 4, true, false, "Battle idle"), new("battle_attack", "battle", 5, false, false, "Attack"), new("battle_skill", "battle", 6, false, false, "Skill"),
        new("battle_defend", "battle", 3, false, true, "Defend"), new("battle_hurt", "battle", 3, false, false, "Hurt"), new("battle_collapse", "battle", 5, false, true, "Collapse"),
    ];

    public static AnimInfo Get(string name) => All.FirstOrDefault(a => a.Name == name) ?? throw new CommandException($"animation: '{name}' must be one of {string.Join(", ", All.Select(a => a.Name))}.");

    public static IReadOnlyList<string> For(string kind) => kind switch
    {
        "player" => ["field_idle", "field_walk", "tool_use", "battle_idle", "battle_attack", "battle_skill", "battle_defend", "battle_hurt", "battle_collapse"],
        "woman" or "townsfolk" => ["field_idle", "field_walk"],
        "mob" => ["mob_move", "battle_idle", "battle_attack", "battle_hurt", "battle_collapse"],
        _ => throw new CommandException($"kind: '{kind}' must be player, woman, townsfolk or mob."),
    };

    /// <summary>Frames in all of a character kind's animations: the counts the spec tests against (player 130, woman and townsfolk 64, mob 49).</summary>
    public static int TotalFrames(string kind) => For(kind).Sum(n => { var a = Get(n); return a.Group == "battle" ? a.Frames : a.Frames * 8; });

    /// <summary>Facings an animation is built in: all eight in the field, one (e for the party, w for mobs) in battle.</summary>
    public static IReadOnlyList<string> FacingsFor(string animation, string kind) => Get(animation).Group == "battle" ? [kind == "mob" ? "w" : "e"] : Facing.All;
    public static string TagFor(string animation, string facing) => Get(animation).Group == "battle" ? animation : $"{animation}_{facing}";
}

public static class MotionLibrary
{
    private static readonly Dictionary<string, MotionFile> Cache = new();

    public static MotionFile Template(string animation, string bodyType)
    {
        Animations.Get(animation);
        string key = $"{(bodyType == "humanoid" ? "humanoid" : bodyType)}_{animation}";
        lock (Cache)
        {
            if (!Cache.TryGetValue(key, out var m))
            {
                using var s = typeof(MotionLibrary).Assembly.GetManifestResourceStream($"motion/{key}.motion.json")
                    ?? throw new CommandException($"animation: there is no '{animation}' template for body type '{bodyType}'. Humanoids have all; creatures (quadruped, bird, blob, object) have mob_move and battle idle, attack, hurt, collapse.");
                using var ms = new MemoryStream(); s.CopyTo(ms); Cache[key] = m = GsJson.Read<MotionFile>(ms.ToArray(), "motion", 1, key);
            }
            return TileJson2.CloneMotion(m);
        }
    }
}

internal static class TileJson2
{
    public static MotionFile CloneMotion(MotionFile m) => System.Text.Json.JsonSerializer.Deserialize<MotionFile>(System.Text.Json.JsonSerializer.Serialize(m, GsJson.Options), GsJson.Options)!;
}

// ---------- the animator ----------

public static class Animator
{
    /// <summary>The motion in use for a character: its saved, adjusted one, else the shipped template for its body type.</summary>
    public static MotionFile MotionFor(Project p, CharacterFile c, string animation)
    {
        if (p.Motions.TryGetValue($"{c.Id}.{animation}", out var m)) return m;
        var t = MotionLibrary.Template(animation, c.Source != null ? c.BodyType : "humanoid"); t.Id = $"{c.Id}.{animation}"; return t;
    }

    private static int R(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);
    private static readonly Dictionary<string, int> Rank = new()
    {
        ["leg_left"] = 0, ["leg_right"] = 0, ["leg_front"] = 0, ["leg_back"] = 0, ["legs"] = 0, ["tail"] = 0, ["hips"] = 1, ["body"] = 1, ["object"] = 1, ["torso"] = 2, ["wing"] = 3, ["head"] = 3, ["arm_right"] = 4, ["arm_near_left"] = 5,
    };

    private sealed record Geom(int X0, int Y0, int X1, int Y1);

    /// <summary>One frame of one facing of a character, built from its parts by the motion's frame.</summary>
    public static Img Frame(Project p, CharacterFile c, string facing, MotionFile m, int index, Composed? composed = null)
    {
        var (fw, fh) = CharacterRenderer.FrameSizeFor(p, c); return FrameComposed(p, c, facing, m, index, composed).Flatten(fw, fh);
    }

    /// <summary>The same frame with its layers kept apart (body, each piece, back layers), each moved by the motion, for layered export.</summary>
    public static Composed FrameComposed(Project p, CharacterFile c, string facing, MotionFile m, int index, Composed? composed = null)
    {
        Facing.Require(facing);
        string src = Facing.Source(facing); bool flip = Facing.IsMirrored(facing) || (facing == "w" && c.Source != null);
        var frames = m.Facings.TryGetValue(src, out var f) ? f : m.Facings.TryGetValue("default", out var d) ? d : throw new CommandException($"motion '{m.Id}': no frames for '{src}'.");
        var mf = frames[Math.Clamp(index, 0, frames.Count - 1)];
        var comp = composed ?? CharacterRenderer.Compose(p, c, facing);
        var (fw, fh) = CharacterRenderer.FrameSizeFor(p, c);
        var prm = m.Params ?? new(); double amp = prm.GetValueOrDefault("amplitude", 1), stride = prm.GetValueOrDefault("stride", 1), swing = prm.GetValueOrDefault("swing", 1), bob = prm.GetValueOrDefault("bob", 1);
        var bodyImg = comp.Layers[0].Image; var bb = bodyImg.Bounds();
        double sc = bb == null ? 1 : Math.Max(1, bb.Value.Y1 - bb.Value.Y0 + 1) / (double)(m.ReferenceHeight ?? 32);
        if (c.Source != null) sc = Math.Max(0.25, (bb == null ? 32 : bb.Value.Y1 - bb.Value.Y0 + 1) / (double)(m.ReferenceHeight ?? 32));
        string BodyName(char key) => comp.Body != null ? comp.Body.PartName(key) : c.Source != null ? Rigging.Template(c.BodyType, "t").Parts.FirstOrDefault(pp => pp.Key[0] == key)?.Name ?? "body" : key.ToString();
        var rigParts = Rigging.Template(comp.Body != null ? "humanoid" : c.BodyType, "t").Parts;

        // geometry of each part from the body layer
        var geom = new Dictionary<char, Geom>();
        for (int y = 0; y < bodyImg.H; y++) for (int x = 0; x < bodyImg.W; x++)
        {
            char k = bodyImg.PartAt(x, y); if (k == '\0' || bodyImg[x, y] == null) continue;
            geom[k] = geom.TryGetValue(k, out var g) ? new Geom(Math.Min(g.X0, x), Math.Min(g.Y0, y), Math.Max(g.X1, x), Math.Max(g.Y1, y)) : new Geom(x, y, x, y);
        }
        MotionPart? whole = mf.Parts.GetValueOrDefault("body");
        double flipSign = flip ? -1 : 1;
        var layers = new List<Layer>();
        for (int li = 0; li < comp.Layers.Count; li++)
        {
            var layer = comp.Layers[li]; var img = layer.Image;
            if (whole?.Squash is { } sq && sq != 1 && bb != null) img = Squash(img, sq, bb.Value.Y1);
            var keys = Enumerable.Range(0, img.C.Length).Where(i => img.C[i] != null).Select(i => img.P[i]).Distinct().ToList();
            int RankOf(char k) { string nm = BodyName(k); return mf.Parts.TryGetValue(nm, out var mp) && mp.Order is { } o ? o : Rank.GetValueOrDefault(nm, 2); }
            var o2 = new Img(fw, fh);
            foreach (var k in keys.OrderBy(RankOf).ThenBy(k => k))
            {
                string name = BodyName(k); mf.Parts.TryGetValue(name, out var mp);
                if (mp?.Hide == true) continue;
                var part = new Img(img.W, img.H);
                for (int i = 0; i < img.C.Length; i++) if (img.C[i] != null && img.P[i] == k) { part.C[i] = img.C[i]; part.P[i] = k; part.M[i] = img.M[i]; }
                bool leg = name.StartsWith("leg"), arm = name.StartsWith("arm") || name == "wing";
                double kind = leg ? stride : arm ? swing : 1;
                double dx = ((mp?.Dx ?? 0) + (name == "body" ? 0 : (whole?.Dx ?? 0))) * sc * amp * kind * flipSign, dy = ((mp?.Dy ?? 0) * (leg ? stride : arm ? swing : bob) + (whole?.Dy ?? 0)) * sc * amp;
                var g = geom.GetValueOrDefault(k) ?? new Geom(0, 0, img.W - 1, img.H - 1);
                if (mp?.Shear is { } sh && sh != 0) part = Shear(part, R(sh * sc * amp * stride * flipSign), g.Y0, g.Y1);
                if (mp?.Lift is { } lf && lf != 0) part = Lift(part, R(lf * sc * amp * stride), g.Y0 + 3);
                if (mp?.Swing is { } sw && sw != 0) part = SwingArm(part, R(sw * sc * amp * swing), g.Y0 + (g.Y1 - g.Y0 + 1) / 2);
                if (mp?.Squash is { } sqp && sqp != 1) part = Squash(part, sqp, g.Y1);
                if (mp?.Rotate is { } rot && rot != 0)
                {
                    int px = (g.X0 + g.X1 + 1) / 2, py = name == "head" ? g.Y1 : g.Y0;
                    var (r, rx, ry) = Directions.RotateAbout(part, rot * amp * flipSign, px, py); part = new Img(img.W, img.H); part.Blit(r, px - rx, py - ry);
                }
                o2.Blit(part, R(dx), R(dy));
            }
            layers.Add(new Layer(layer.Name, layer.Slot, layer.Order, o2));
        }
        // fill the places a moved part left empty with what is behind it, then repair the outline
        var main = layers[0].Image; var orig = comp.Layers[0].Image;
        foreach (var rp in rigParts.Where(r => r.FillHidden != null))
        {
            char k = comp.Body != null ? comp.Body.PartKey(rp.Name) : '\0', fk = comp.Body != null ? comp.Body.PartKey(rp.FillHidden!) : '\0'; if (k == '\0' || fk == '\0') continue;
            for (int y = 0; y < orig.H; y++) for (int x = 0; x < orig.W; x++)
            {
                if (orig.PartAt(x, y) != k || main[x, y] != null) continue;
                int best = -1; for (int xx = 0; xx < main.W; xx++) if (main.PartAt(xx, y) == fk && main[xx, y] != null && (best < 0 || Math.Abs(xx - x) < Math.Abs(best - x))) best = xx;
                if (best >= 0) main.Set(x, y, main[best, y], fk, main.MaterialAt(best, y));
            }
        }
        RepairOutline(p.Theme, main, orig);
        // the whole figure: turn about the feet, then move
        int rdx = R((mf.Root?[0] ?? 0) * sc * amp * flipSign), rdy = R((mf.Root?[1] ?? 0) * sc * amp);
        var anchor = c.Source != null ? (X: fw / 2, Y: fh - 1) : (X: p.Info.Character.Anchor[0], Y: p.Info.Character.Anchor[1] - 1);
        for (int li = 0; li < layers.Count; li++)
        {
            var im = layers[li].Image;
            if (mf.Rotate is { } fr && fr != 0) { var (r, rx, ry) = Directions.RotateAbout(im, fr * amp * flipSign, anchor.X, anchor.Y); im = new Img(fw, fh); im.Blit(r, anchor.X - rx, anchor.Y - ry); }
            if (rdx != 0 || rdy != 0) { var sh2 = new Img(fw, fh); sh2.Blit(im, rdx, rdy); im = sh2; }
            if (mf.Flash == true) im = Flash(p.Theme, im);
            layers[li] = layers[li] with { Image = im };
        }
        var outComp = new Composed { Body = comp.Body, OffX = comp.OffX, OffY = comp.OffY, Facing = facing };
        outComp.Layers.AddRange(layers);
        return outComp;
    }

    private static Img Shear(Img s, int amp, int top, int bottom)
    {
        var o = new Img(s.W, s.H); int span = Math.Max(1, bottom - top);
        for (int y = 0; y < s.H; y++) { int dx = R(amp * (y - top) / (double)span); for (int x = 0; x < s.W; x++) if (s[x, y] != null) o.Set(x + dx, y, s[x, y], s.PartAt(x, y), s.MaterialAt(x, y)); }
        return o;
    }

    /// <summary>Raises a foot: n rows of the shin are removed from row start on and what was below moves up.</summary>
    private static Img Lift(Img s, int n, int start)
    {
        var o = new Img(s.W, s.H);
        for (int y = 0; y < s.H; y++) for (int x = 0; x < s.W; x++)
        {
            if (s[x, y] == null || (y >= start && y < start + n)) continue;
            o.Set(x, y >= start + n ? y - n : y, s[x, y], s.PartAt(x, y), s.MaterialAt(x, y));
        }
        return o;
    }

    /// <summary>Moves the lower half of an arm up or down by whole pixels (a swing seen from the front), repeating the join row so no gap opens.</summary>
    private static Img SwingArm(Img s, int n, int mid)
    {
        var o = new Img(s.W, s.H);
        for (int y = 0; y < s.H; y++) for (int x = 0; x < s.W; x++)
        {
            if (s[x, y] == null) continue;
            o.Set(x, y >= mid ? y + n : y, s[x, y], s.PartAt(x, y), s.MaterialAt(x, y));
            if (n > 0 && y == mid) o.Set(x, y, s[x, y], s.PartAt(x, y), s.MaterialAt(x, y));
        }
        return o;
    }

    /// <summary>Vertical scale about a bottom row by nearest rows (0.8 is a squash, 1.1 a stretch).</summary>
    private static Img Squash(Img s, double factor, int bottom)
    {
        var b = s.Bounds(); if (b == null) return s; var o = new Img(s.W, s.H);
        int top = b.Value.Y0, h = bottom - top + 1, nh = Math.Max(1, R(h * factor));
        for (int y = 0; y < nh; y++) { int sy = Math.Min(h - 1, (int)Math.Floor((y + 0.5) * h / nh)); int dy = bottom - nh + 1 + y; for (int x = 0; x < s.W; x++) if (s[x, top + sy] != null) o.Set(x, dy, s[x, top + sy], s.PartAt(x, top + sy), s.MaterialAt(x, top + sy)); }
        return o;
    }

    /// <summary>Where a moved part exposed a coloured pixel to empty space that the standing pose did not have, the outline closes round it. A standing pose is unchanged.</summary>
    private static void RepairOutline(Theme th, Img body, Img standing)
    {
        string? ol = th.File.Outline ?? (th.Has("outline.0") ? "outline.0" : null); if (ol == null) return;
        var add = new List<(int, int, char)>();
        for (int y = 0; y < body.H; y++) for (int x = 0; x < body.W; x++)
        {
            var c = body[x, y]; if (c == null || c == ol) continue;
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int nx = x + dx, ny = y + dy;
                if (nx >= 0 && ny >= 0 && nx < body.W && ny < body.H && body[nx, ny] == null && !(standing[x, y] != null && standing[nx, ny] == null)) add.Add((nx, ny, body.PartAt(x, y)));
            }
        }
        foreach (var (x, y, part) in add) if (body[x, y] == null) body.Set(x, y, ol, part);
    }

    private static Img Flash(Theme th, Img s)
    {
        var o = s.Clone();
        for (int i = 0; i < o.C.Length; i++) { if (o.C[i] == null) continue; var sh = o.ShadeAt(th, i % o.W, i / o.W); if (sh == null) continue; var ramp = th.File.Ramps[sh.Value.Material]; o.C[i] = ramp[^1]; o.M[i] = sh.Value.Material; }
        return o;
    }

    /// <summary>Every frame of one facing.</summary>
    public static List<Img> Frames(Project p, CharacterFile c, string facing, MotionFile m)
    {
        var comp = CharacterRenderer.Compose(p, c, facing); var res = new List<Img>();
        var n = (m.Facings.TryGetValue(Facing.Source(facing), out var f) ? f : m.Facings["default"]).Count;
        for (int i = 0; i < n; i++) res.Add(Frame(p, c, facing, m, i, comp));
        return res;
    }

    /// <summary>Per-frame milliseconds of a facing.</summary>
    public static List<int> Durations(MotionFile m, string facing) => (m.Facings.TryGetValue(Facing.Source(facing), out var f) ? f : m.Facings["default"]).Select(x => x.Ms).ToList();
    public static List<MotionFrame> FramesOf(MotionFile m, string facing) => m.Facings.TryGetValue(Facing.Source(facing), out var f) ? f : m.Facings["default"];
}

// ---------- checks ----------

public sealed record AnimationProblem(string Check, string Facing, int Frame, string Detail);

public static class AnimationChecks
{
    private static int Diff(Img a, Img b) { int n = 0; for (int i = 0; i < a.C.Length; i++) if (a.C[i] != b.C[i]) n++; return n; }

    public static List<AnimationProblem> Check(Project p, CharacterFile c, string animation, IReadOnlyList<string>? facings = null)
    {
        var info = Animations.Get(animation); var m = Animator.MotionFor(p, c, animation); var res = new List<AnimationProblem>();
        var standing = new Dictionary<string, Img>();
        foreach (var f in facings ?? Animations.FacingsFor(animation, c.Kind))
        {
            var frames = Animator.Frames(p, c, f, m); var stand = CharacterRenderer.Render(p, c, f);
            var allowed = stand.C.Where(x => x != null).Select(x => x!).ToHashSet(); standing[f] = stand;
            if (frames.Count != info.Frames) res.Add(new("frame_count", f, 0, $"{animation} has {frames.Count} frames but the set has {info.Frames}."));
            // jump from last frame back to first when it loops
            if (info.Loop && frames.Count > 1)
            {
                var steps = Enumerable.Range(0, frames.Count - 1).Select(i => Diff(frames[i], frames[i + 1])).OrderBy(v => v).ToList(); double median = steps.Count % 2 == 1 ? steps[steps.Count / 2] : (steps[steps.Count / 2 - 1] + steps[steps.Count / 2]) / 2.0;
                int seam = Diff(frames[^1], frames[0]);
                if (seam > Math.Max(median * 3, 8)) res.Add(new("loop_jump", f, frames.Count - 1, $"the last frame differs from the first by {seam} pixels but a step inside the loop is typically {median:0}. The loop will jump."));
            }
            for (int i = 0; i < frames.Count; i++)
            {
                var fr = frames[i]; var bb = fr.Bounds(); if (bb == null) { res.Add(new("empty_frame", f, i, "nothing is drawn")); continue; }
                int stray = 0, holes = 0;
                for (int y = 0; y < fr.H; y++) for (int x = 0; x < fr.W; x++)
                {
                    if (fr[x, y] != null && !new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) }.Any(d => fr[x + d.Item1, y + d.Item2] != null)) stray++;
                    if (fr[x, y] == null && x > 0 && x < fr.W - 1 && y > 0 && y < fr.H - 1 && fr[x - 1, y] != null && fr[x + 1, y] != null && fr[x, y - 1] != null && fr[x, y + 1] != null) holes++;
                }
                if (stray > 0) res.Add(new("stray_pixels", f, i, $"{stray} single pixel(s) with no neighbour."));
                int standHoles = 0; for (int y = 1; y < stand.H - 1; y++) for (int x = 1; x < stand.W - 1; x++) if (stand[x, y] == null && stand[x - 1, y] != null && stand[x + 1, y] != null && stand[x, y - 1] != null && stand[x, y + 1] != null) standHoles++;
                if (holes > standHoles) res.Add(new("holes", f, i, $"{holes - standHoles} hole(s) opened between parts."));
                var off = fr.C.Where(x => x != null && !allowed.Contains(x!) && !p.Theme.Has(x!)).Distinct().ToList();
                if (off.Count > 0) res.Add(new("off_palette", f, i, $"colour(s) not in the theme: {string.Join(", ", off)}."));
                var newColours = fr.C.Where(x => x != null && !allowed.Contains(x!)).Distinct().ToList();
                if (newColours.Count > 0 && m.Facings.Values.SelectMany(v => v).All(fx => fx.Flash != true)) res.Add(new("new_colours", f, i, $"colour(s) that the standing pose does not use: {string.Join(", ", newColours)}."));
                if (bb.Value.X0 == 0 || bb.Value.Y0 == 0 || bb.Value.X1 == fr.W - 1) res.Add(new("leaves_frame", f, i, "touches the edge of the frame and may be cut off."));
            }
            // a planted foot slides: the lowest leg pixel on the ground row moves between frames more than a stride allows
            if (animation is "field_walk")
            {
                int prev = int.MinValue;
                for (int i = 0; i < frames.Count; i++)
                {
                    var fr = frames[i]; int y = fr.Bounds()!.Value.Y1; var xs = Enumerable.Range(0, fr.W).Where(x => fr[x, y] != null).ToList(); if (xs.Count == 0) continue;
                    int cx = (xs.Min() + xs.Max()) / 2; if (prev != int.MinValue && Math.Abs(cx - prev) > 4) res.Add(new("foot_slide", f, i, $"the planted foot moves {Math.Abs(cx - prev)} pixels between frames {i - 1} and {i}."));
                    prev = cx;
                }
            }
        }
        return res;
    }
}

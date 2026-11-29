using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Characters;

/// <summary>Rigs for sprites that have no base body: a template per body type, snapped to colour regions, and part maps the user or Claude corrects.</summary>
public static class Rigging
{
    public static readonly string[] BodyTypes = ["humanoid", "quadruped", "bird", "blob", "object"];

    public static RigFile Template(string bodyType, string id)
    {
        var rig = new RigFile { Id = id, BodyType = bodyType };
        PartDef P(string name, char key, string? parent, string? fill = null) => new() { Name = name, Key = key.ToString(), Parent = parent, FillHidden = fill };
        switch (bodyType)
        {
            case "humanoid":
                rig.Parts = [P("hips", 'P', null), P("torso", 'T', "hips"), P("head", 'H', "torso"), P("arm_near_left", 'A', "torso", "torso"), P("arm_right", 'B', "torso"), P("leg_left", 'L', "hips"), P("leg_right", 'R', "hips")]; break;
            case "quadruped":
                rig.Parts = [P("body", 'T', null), P("head", 'H', "body"), P("tail", 'Q', "body"), P("leg_front", 'A', "body"), P("leg_back", 'L', "body")]; break;
            case "bird":
                rig.Parts = [P("body", 'T', null), P("head", 'H', "body"), P("wing", 'W', "body"), P("legs", 'L', "body")]; break;
            case "blob":
                rig.Parts = [P("body", 'T', null)]; break;
            case "object":
                rig.Parts = [P("object", 'T', null)]; break;
            default: throw new CommandException($"bodyType: '{bodyType}' must be one of {string.Join(", ", BodyTypes)}.");
        }
        return rig;
    }

    /// <summary>Which part a point belongs to, by proportion of the figure's bounding box (u and v run 0 to 1).</summary>
    private static char Guess(string bodyType, double u, double v) => bodyType switch
    {
        "humanoid" => v < 0.36 ? 'H' : v < 0.70 ? (u < 0.28 ? 'A' : u > 0.72 ? 'B' : v < 0.63 ? 'T' : 'P') : u < 0.5 ? 'L' : 'R',
        "quadruped" => u < 0.22 && v < 0.6 ? 'H' : u > 0.86 && v < 0.6 ? 'Q' : v > 0.68 ? (u < 0.5 ? 'A' : 'L') : 'T',
        "bird" => v < 0.3 && u < 0.5 ? 'H' : v > 0.78 ? 'L' : (u > 0.45 && v > 0.3 && v < 0.7 ? 'W' : 'T'),
        _ => 'T',
    };

    /// <summary>Tags every pixel of a picture with a part by body-type proportions, then lets small colour regions (eyes, buckles, hands) follow the part most of their neighbours are in.</summary>
    public static Img AssignParts(Img art, string bodyType)
    {
        var b = art.Bounds(); var map = new Img(art.W, art.H); if (b == null) return map;
        int bw = b.Value.X1 - b.Value.X0 + 1, bh = b.Value.Y1 - b.Value.Y0 + 1;
        for (int y = b.Value.Y0; y <= b.Value.Y1; y++) for (int x = b.Value.X0; x <= b.Value.X1; x++)
            if (art[x, y] is { } c) map.Set(x, y, c, Guess(bodyType, (x - b.Value.X0 + 0.5) / bw, (y - b.Value.Y0 + 0.5) / bh), art.MaterialAt(x, y));
        var seen = new bool[art.W * art.H];
        for (int y = 0; y < art.H; y++) for (int x = 0; x < art.W; x++)
        {
            if (seen[y * art.W + x] || art[x, y] == null) continue;
            var region = new List<(int, int)>(); var stack = new Stack<(int, int)>(); stack.Push((x, y)); seen[y * art.W + x] = true;
            while (stack.Count > 0)
            {
                var (cx, cy) = stack.Pop(); region.Add((cx, cy));
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int nx = cx + dx, ny = cy + dy;
                    if (nx >= 0 && ny >= 0 && nx < art.W && ny < art.H && !seen[ny * art.W + nx] && art[nx, ny] == art[x, y]) { seen[ny * art.W + nx] = true; stack.Push((nx, ny)); }
                }
            }
            if (region.Count > 8) continue;
            var votes = new Dictionary<char, int>();
            foreach (var (cx, cy) in region) foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { char pc = map.PartAt(cx + dx, cy + dy); if (pc != '\0' && art[cx + dx, cy + dy] != art[x, y]) votes[pc] = votes.GetValueOrDefault(pc) + 1; }
            if (votes.Count > 0) { char win = votes.OrderByDescending(v => v.Value).ThenBy(v => v.Key).First().Key; foreach (var (cx, cy) in region) map.P[cy * map.W + cx] = win; }
        }
        return map;
    }

    /// <summary>Divides the figure into parts (see <see cref="AssignParts"/>) and returns the rig and the part map.</summary>
    public static (RigFile Rig, Img Map) Suggest(Document d, string bodyType, string id)
    {
        var rig = Template(bodyType, id); var art = DocImg.Of(d); if (art.Bounds() == null) throw new CommandException($"documentId: '{d.Id}' has no pixels to rig. Draw or convert the sprite first.");
        var map = AssignParts(art, bodyType);
        rig.Parts = rig.Parts.Where(p => map.P.Contains(p.Key[0])).ToList();
        rig.Maps = new() { ["s"] = MapRows(map) };
        return (rig, map);
    }

    public static List<string> MapRows(Img map)
    {
        var rows = new List<string>();
        for (int y = 0; y < map.H; y++) { var r = new char[map.W]; for (int x = 0; x < map.W; x++) r[x] = map.C[y * map.W + x] == null ? '.' : map.P[y * map.W + x] == '\0' ? '.' : map.P[y * map.W + x]; rows.Add(new string(r)); }
        return rows;
    }

    public static Img MapOf(Document d, RigFile rig, string facing = "s")
    {
        var art = DocImg.Of(d);
        if (rig.Maps == null || !rig.Maps.TryGetValue(facing, out var rows)) throw new CommandException($"rig: '{rig.Id}' has no part map for '{facing}'. Call suggest_rig or set_parts first.");
        for (int y = 0; y < Math.Min(rows.Count, art.H); y++) for (int x = 0; x < Math.Min(rows[y].Length, art.W); x++) if (rows[y][x] != '.' && art.C[y * art.W + x] != null) art.P[y * art.W + x] = rows[y][x];
        return art;
    }

    public static List<string> Problems(Document d, RigFile rig)
    {
        var res = new List<string>();
        var keys = rig.Parts.Select(p => p.Key[0]).ToHashSet();
        foreach (var (f, rows) in rig.Maps ?? new())
        {
            var art = DocImg.Of(d); int unassigned = 0, unknown = 0;
            for (int y = 0; y < art.H; y++) for (int x = 0; x < art.W; x++)
            {
                char c = y < rows.Count && x < rows[y].Length ? rows[y][x] : '.';
                if (art[x, y] != null && c == '.') unassigned++;
                else if (art[x, y] != null && !keys.Contains(c)) unknown++;
            }
            if (unassigned > 0) res.Add($"{f}: {unassigned} drawn pixel(s) belong to no part.");
            if (unknown > 0) res.Add($"{f}: {unknown} pixel(s) use a part key the rig does not have.");
        }
        foreach (var part in rig.Parts) if (part.Parent != null && rig.Parts.All(q => q.Name != part.Parent)) res.Add($"part '{part.Name}': parent '{part.Parent}' is not a part.");
        return res;
    }
}

/// <summary>Base body transfer: the colours of the user's sprite put onto a base body part by part (algorithms.md, Directions).</summary>
public static class BodyTransfer
{
    private const string Alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789!#$%&*+-=?@^_~";

    public static BodyFile Transfer(Project p, Document sprite, RigFile rig, Body baseBody, string newId)
    {
        var th = p.Theme; var user = Rigging.MapOf(sprite, rig, "s");
        var front = baseBody.Render(th, "s");
        // user pixels and base pixels by part, with relative positions inside the part's box
        (int X0, int Y0, int X1, int Y1)? Box(Img im, char part)
        {
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            for (int y = 0; y < im.H; y++) for (int x = 0; x < im.W; x++) if (im.PartAt(x, y) == part && im[x, y] != null) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
            return x1 < 0 ? null : (x0, y0, x1, y1);
        }
        var file = new BodyFile
        {
            Size = (int[])baseBody.File.Size.Clone(), Anchor = (int[])baseBody.File.Anchor.Clone(), Parts = new(baseBody.File.Parts), Mirrors = new(baseBody.File.Mirrors),
            Pose = baseBody.File.Pose, Status = $"transferred from {sprite.Id} onto {baseBody.Id}", Roles = new(), Palette = new(),
        };
        // (part, old char) -> new char, with the colour it takes
        var map = new Dictionary<(char Part, char Old), char>(); int next = 0;
        string Pick(char part, char old)
        {
            if (map.TryGetValue((part, old), out var c)) return c.ToString();
            if (next >= Alphabet.Length) throw new CommandException("transfer: the body needs more colours than a body can hold.");
            c = Alphabet[next++]; map[(part, old)] = c;
            string baseCol = baseBody.ColorOf(th, old); string role = baseCol;
            var bs = baseBody.ShadeOf(th, old);
            if (bs != null && Box(front, part) is { } fb && Box(user, part) is { } ub)
            {
                // which of the user's materials sits where this base material sits in the front view
                var votes = new Dictionary<string, int>();
                for (int y = fb.Y0; y <= fb.Y1; y++) for (int x = fb.X0; x <= fb.X1; x++)
                {
                    if (front.PartAt(x, y) != part || front[x, y] == null || front.ShadeAt(th, x, y) is not { } bm || bm.Material != bs.Value.Material) continue;
                    int ux = ub.X0 + (int)Math.Round((x - fb.X0) * (double)(ub.X1 - ub.X0) / Math.Max(1, fb.X1 - fb.X0)), uy = ub.Y0 + (int)Math.Round((y - fb.Y0) * (double)(ub.Y1 - ub.Y0) / Math.Max(1, fb.Y1 - fb.Y0));
                    if (user.PartAt(ux, uy) == part && user[ux, uy] != null && user.ShadeAt(th, ux, uy) is { } um) votes[um.Material] = votes.GetValueOrDefault(um.Material) + 1;
                }
                if (votes.Count == 0) // fall back to the user's commonest ramp colour material in this part
                    for (int y = ub.Y0; y <= ub.Y1; y++) for (int x = ub.X0; x <= ub.X1; x++) if (user.PartAt(x, y) == part && user[x, y] != null && user.ShadeAt(th, x, y) is { } um) votes[um.Material] = votes.GetValueOrDefault(um.Material) + 1;
                if (votes.Count > 0)
                {
                    string mat = votes.OrderByDescending(v => v.Value).ThenBy(v => v.Key, StringComparer.Ordinal).First().Key;
                    // the user's colours of that material in this part, dark to light, and where the base level falls among the base levels in use
                    var used = new List<int>();
                    for (int y = ub.Y0; y <= ub.Y1; y++) for (int x = ub.X0; x <= ub.X1; x++) if (user.PartAt(x, y) == part && user[x, y] != null && user.ShadeAt(th, x, y) is { } um && um.Material == mat && !used.Contains(um.Level)) used.Add(um.Level);
                    used.Sort();
                    var baseLevels = new SortedSet<int>(); var bFacing = baseBody.FacingFile("s");
                    for (int y = 0; y < baseBody.H; y++) for (int x = 0; x < baseBody.W; x++) if (bFacing.Parts[y][x] == part && bFacing.Pixels[y][x] != '.' && baseBody.ShadeOf(th, bFacing.Pixels[y][x]) is { } l && l.Material == bs.Value.Material) baseLevels.Add(l.Level);
                    int rank = baseLevels.ToList().IndexOf(bs.Value.Level), n = Math.Max(1, baseLevels.Count - 1);
                    int pickIdx = used.Count == 1 ? 0 : (int)Math.Round(rank * (used.Count - 1.0) / n, MidpointRounding.AwayFromZero);
                    role = th.File.Ramps[mat][used[Math.Clamp(pickIdx, 0, used.Count - 1)]];
                }
            }
            file.Roles![c.ToString()] = role; file.Palette[c.ToString()] = th.Resolve(role).ToHex();
            return c.ToString();
        }
        var facings = new Dictionary<string, BodyFacingFile>();
        foreach (var f in Facing.Built)
        {
            var src = baseBody.FacingFile(f); var px = new List<string>();
            for (int y = 0; y < baseBody.H; y++)
            {
                var row = new char[baseBody.W];
                for (int x = 0; x < baseBody.W; x++) { char c = src.Pixels[y][x]; row[x] = c == '.' ? '.' : Pick(src.Parts[y][x], c)[0]; }
                px.Add(new string(row));
            }
            facings[Body.Key(f)] = new BodyFacingFile { Pixels = px, Parts = [.. src.Parts], Anchors = src.Anchors?.ToDictionary(a => a.Key, a => (int[])a.Value.Clone()) };
        }
        // close-fitting details: user pixels (front view) whose material is not the one that part took, copied by position inside the part, on the front-facing views only
        var rules = rig.Surface ?? new();
        var sfront = facings["S"]; var sdraw = sfront.Pixels.Select(r => r.ToCharArray()).ToArray(); int detailChars = 0;
        foreach (var part in rig.Parts)
        {
            if (Box(user, part.Key[0]) is not { } ub || Box(front, part.Key[0]) is not { } fb) continue;
            for (int y = ub.Y0; y <= ub.Y1; y++) for (int x = ub.X0; x <= ub.X1; x++)
            {
                if (user.PartAt(x, y) != part.Key[0] || user[x, y] is not { } uc) continue;
                if (rules.GetValueOrDefault(uc, "wrap") != "front_only") continue;
                int bx = fb.X0 + (int)Math.Round((x - ub.X0) * (double)(fb.X1 - fb.X0) / Math.Max(1, ub.X1 - ub.X0)), by = fb.Y0 + (int)Math.Round((y - ub.Y0) * (double)(fb.Y1 - fb.Y0) / Math.Max(1, ub.Y1 - ub.Y0));
                if (front.PartAt(bx, by) != part.Key[0] || sdraw[by][bx] == '.' || next >= Alphabet.Length) continue;
                char dc = Alphabet[next++]; file.Roles![dc.ToString()] = uc; file.Palette[dc.ToString()] = th.Resolve(uc).ToHex(); sdraw[by][bx] = dc; detailChars++;
            }
        }
        if (detailChars > 0) sfront.Pixels = sdraw.Select(r => new string(r)).ToList();
        file.Bodies[newId] = facings;
        return file;
    }
}

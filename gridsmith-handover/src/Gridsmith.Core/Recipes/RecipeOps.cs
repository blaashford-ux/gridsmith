using Gridsmith.Core.Util;
namespace Gridsmith.Core.Recipes;

public sealed record OpDef(string Name, string Group, string Doc, string Example, Action<RecipeContext, StepArgs> Run, bool SetsOwnArea = false);

/// <summary>The recipe operations. Natural-shape ops are ports of the approved forest prototype (reference/forest/forest.py).</summary>
public static partial class RecipeOps
{
    public static readonly Dictionary<string, OpDef> Table = Build();

    private static Dictionary<string, OpDef> Build()
    {
        var t = new Dictionary<string, OpDef>();
        void Add(string name, string group, string doc, string example, Action<RecipeContext, StepArgs> run, bool own = false) => t[name] = new OpDef(name, group, doc, example, run, own);

        // ---------- shapes ----------
        Add("fill", "Shapes", "Fills the canvas (or rect) with a material at a level.", "{\"op\":\"fill\",\"material\":\"grass\",\"level\":2}", (c, a) =>
        {
            var r = a.Ints("rect", 4) ?? [0, 0, c.W, c.H]; string m = a.Str("material"); int lv = a.Int("level", 2);
            for (int y = r[1]; y < r[1] + r[3]; y++) for (int x = r[0]; x < r[0] + r[2]; x++) c.Set(x, y, m, lv);
        });
        Add("rect", "Shapes", "A rectangle [x,y,w,h]; fill false draws only the border.", "{\"op\":\"rect\",\"rect\":[2,2,10,8],\"material\":\"wood\",\"level\":2,\"fill\":true}", (c, a) =>
        {
            var r = a.Ints("rect", 4) ?? throw a.Err("rect", "required, [x, y, w, h]."); string m = a.Str("material"); int lv = a.Int("level", 2); bool fill = a.Bool("fill", true);
            for (int y = r[1]; y < r[1] + r[3]; y++) for (int x = r[0]; x < r[0] + r[2]; x++) if (fill || x == r[0] || y == r[1] || x == r[0] + r[2] - 1 || y == r[1] + r[3] - 1) c.Set(x, y, m, lv);
        });
        Add("ellipse", "Shapes", "An ellipse inside rect [x,y,w,h].", "{\"op\":\"ellipse\",\"rect\":[1,1,14,10],\"material\":\"water\",\"level\":2}", (c, a) =>
        {
            var r = a.Ints("rect", 4) ?? throw a.Err("rect", "required, [x, y, w, h]."); string m = a.Str("material"); int lv = a.Int("level", 2); bool fill = a.Bool("fill", true);
            double cx = r[0] + r[2] / 2.0, cy = r[1] + r[3] / 2.0, rx = r[2] / 2.0, ry = r[3] / 2.0;
            bool In(double x, double y) { double dx = (x + 0.5 - cx) / rx, dy = (y + 0.5 - cy) / ry; return dx * dx + dy * dy <= 1; }
            for (int y = r[1]; y < r[1] + r[3]; y++) for (int x = r[0]; x < r[0] + r[2]; x++)
                if (In(x, y) && (fill || !In(x - 1, y) || !In(x + 1, y) || !In(x, y - 1) || !In(x, y + 1))) c.Set(x, y, m, lv);
        });
        Add("polygon", "Shapes", "A filled polygon from points.", "{\"op\":\"polygon\",\"points\":[[2,2],[12,4],[6,12]],\"material\":\"stone\",\"level\":2}", (c, a) =>
        {
            var pts = a.Points("points", 3); string m = a.Str("material"); int lv = a.Int("level", 2);
            Poly(c, pts, (x, y) => c.Set(x, y, m, lv));
        });
        Add("line", "Shapes", "A straight line with width.", "{\"op\":\"line\",\"from\":[0,0],\"to\":[15,15],\"material\":\"wood\",\"level\":1,\"width\":1}", (c, a) =>
        {
            var f = a.Ints("from", 2) ?? throw a.Err("from", "required."); var to = a.Ints("to", 2) ?? throw a.Err("to", "required.");
            string m = a.Str("material"); int lv = a.Int("level", 2), w = a.Int("width", 1, 1, 16);
            foreach (var p in Documents.Raster.Line(f[0], f[1], to[0], to[1])) for (int dy = 0; dy < w; dy++) for (int dx = 0; dx < w; dx++) c.Set(p.X + dx - (w - 1) / 2, p.Y + dy - (w - 1) / 2, m, lv);
        });
        Add("curve", "Shapes", "A smooth line through points (Catmull-Rom), with width.", "{\"op\":\"curve\",\"points\":[[0,10],[6,2],[12,10],[15,4]],\"material\":\"bark\",\"level\":1,\"width\":2}", (c, a) =>
        {
            var pts = a.Points("points", 2); string m = a.Str("material"); int lv = a.Int("level", 2), w = a.Int("width", 1, 1, 16);
            for (int i = 0; i < pts.Count - 1; i++)
            {
                var p0 = pts[Math.Max(0, i - 1)]; var p1 = pts[i]; var p2 = pts[i + 1]; var p3 = pts[Math.Min(pts.Count - 1, i + 2)];
                int prevX = (int)Math.Round(p1.X), prevY = (int)Math.Round(p1.Y);
                for (int s = 1; s <= 16; s++)
                {
                    double u = s / 16.0, u2 = u * u, u3 = u2 * u;
                    double x = 0.5 * (2 * p1.X + (-p0.X + p2.X) * u + (2 * p0.X - 5 * p1.X + 4 * p2.X - p3.X) * u2 + (-p0.X + 3 * p1.X - 3 * p2.X + p3.X) * u3);
                    double y = 0.5 * (2 * p1.Y + (-p0.Y + p2.Y) * u + (2 * p0.Y - 5 * p1.Y + 4 * p2.Y - p3.Y) * u2 + (-p0.Y + 3 * p1.Y - 3 * p2.Y + p3.Y) * u3);
                    int nx = (int)Math.Round(x), ny = (int)Math.Round(y);
                    foreach (var q in Documents.Raster.Line(prevX, prevY, nx, ny)) for (int dy = 0; dy < w; dy++) for (int dx = 0; dx < w; dx++) c.Set(q.X + dx - (w - 1) / 2, q.Y + dy - (w - 1) / 2, m, lv);
                    prevX = nx; prevY = ny;
                }
            }
        });
        Add("blob", "Shapes", "An irregular rounded shape: sides, jitter (0-0.5). Use id to name it for later masks.", "{\"op\":\"blob\",\"id\":\"body\",\"sides\":9,\"jitter\":0.18}", (c, a) =>
        {
            int sides = a.Int("sides", 9, 3, 24); double jit = a.Num("jitter", 0.15, 0, 0.5);
            var r = a.Ints("rect", 4) ?? [1, 1, c.W - 2, c.H - 3]; string? m = a.Has("material") ? a.Str("material") : null; int lv = a.Int("level", 2);
            var rng = c.Rng(); double cx = r[0] + r[2] / 2.0, cy = r[1] + r[3] / 2.0;
            var pts = new List<(double, double)>();
            for (int i = 0; i < sides; i++) { double ang = i / (double)sides * Math.PI * 2, k = 1 - jit + rng.NextDouble() * jit; pts.Add((cx + Math.Cos(ang) * r[2] / 2 * k, cy + Math.Min(Math.Sin(ang) * r[3] / 2 * k * 1.1, r[3] / 2 - 0.5))); }
            // the shape lives in an area named by id; if material is given it is also painted
            var area = new bool[c.W * c.H]; Poly(c, pts, (x, y) => { if (c.In(x, y)) area[y * c.W + x] = true; if (m != null) c.Set(x, y, m, lv); });
            if (a.Raw["id"] != null) c.Areas[a.Raw["id"]!.GetValue<string>()] = area;
            c.Areas["$last"] = area;
        }, own: true);
        Add("combine", "Shapes", "Joins named areas into a new named area (give id).", "{\"op\":\"combine\",\"id\":\"all\",\"ids\":[\"a\",\"b\"]}", (c, a) =>
        {
            var ids = a.Strs("ids") ?? throw a.Err("ids", "required, area ids."); var area = new bool[c.W * c.H];
            foreach (var id in ids) { if (!c.Areas.TryGetValue(id, out var x)) throw a.Err("ids", $"no earlier step has id '{id}'."); for (int i = 0; i < area.Length; i++) area[i] |= x[i]; }
            if (a.Raw["id"] != null) c.Areas[a.Raw["id"]!.GetValue<string>()] = area;
            if (a.Has("material")) for (int i = 0; i < area.Length; i++) if (area[i]) c.Set(i % c.W, i / c.W, a.Str("material"), a.Int("level", 2));
        }, own: true);
        Add("subtract", "Shapes", "Removes one named area from another into a new named area (give id).", "{\"op\":\"subtract\",\"id\":\"rim\",\"from\":\"body\",\"area\":\"inner\"}", (c, a) =>
        {
            string from = a.Str("from"), sub = a.Str("area");
            if (!c.Areas.TryGetValue(from, out var f)) throw a.Err("from", $"no earlier step has id '{from}'."); if (!c.Areas.TryGetValue(sub, out var s)) throw a.Err("area", $"no earlier step has id '{sub}'.");
            var area = new bool[c.W * c.H]; for (int i = 0; i < area.Length; i++) area[i] = f[i] && !s[i];
            if (a.Raw["id"] != null) c.Areas[a.Raw["id"]!.GetValue<string>()] = area;
            if (a.Has("material")) for (int i = 0; i < area.Length; i++) if (area[i]) c.Set(i % c.W, i / c.W, a.Str("material"), a.Int("level", 2));
        }, own: true);

        // ---------- texture ----------
        Add("noise", "Texture", "Value, perlin or cellular noise mapped to levels min..max of a material.", "{\"op\":\"noise\",\"type\":\"value\",\"scale\":4,\"material\":\"dirt\",\"min\":1,\"max\":3}", (c, a) =>
        {
            string type = a.Str("type", "value"); double scale = a.Num("scale", 4, 1, 128); string m = a.Str("material"); int lo = a.Int("min", 0), hi = a.Int("max", 3);
            if (type is not ("value" or "perlin" or "cellular")) throw a.Err("type", "must be value, perlin or cellular.");
            uint seed = (uint)(c.Rng().NextUInt());
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            {
                double v = type == "cellular" ? Cellular(x / scale, y / scale, seed, c.W / scale, c.H / scale, c.Tileable) : ValueNoise(x / scale, y / scale, seed, c.W / scale, c.H / scale, c.Tileable);
                c.Set(x, y, m, lo + (int)Math.Min(hi - lo, Math.Floor(v * (hi - lo + 1))));
            }
        });
        Add("cells", "Texture", "Voronoi cells with gaps (stone, tiles). id names the gap lines.", "{\"op\":\"cells\",\"id\":\"gaps\",\"count\":5,\"gap\":1,\"gapLevel\":0}", (c, a) =>
        {
            int n = a.Int("count", 5, 1, 64); int gap = a.Int("gap", 1, 1, 3); int gl = a.Int("gapLevel", 0);
            var rng = c.Rng(); var sx = new double[n]; var sy = new double[n];
            for (int i = 0; i < n; i++) { sx[i] = rng.NextDouble() * c.W; sy[i] = rng.NextDouble() * c.H; }
            int Nearest(int x, int y)
            {
                int best = 0; double bd = double.MaxValue;
                for (int i = 0; i < n; i++)
                {
                    double dx = Math.Abs(x + 0.5 - sx[i]), dy = Math.Abs(y + 0.5 - sy[i]);
                    if (c.Tileable) { dx = Math.Min(dx, c.W - dx); dy = Math.Min(dy, c.H - dy); }
                    double d = dx * dx + dy * dy; if (d < bd) { bd = d; best = i; }
                }
                return best;
            }
            var own = new int[c.W * c.H]; for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++) own[y * c.W + x] = Nearest(x, y);
            var gaps = new bool[c.W * c.H];
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            {
                bool edge = false;
                for (int k = 0; k < gap && !edge; k++)
                    foreach (var (dx, dy) in new[] { (1 + k, 0), (0, 1 + k) })
                    {
                        int nx = x + dx, ny = y + dy;
                        if (c.Tileable) { nx = c.Wrap(nx, c.W); ny = c.Wrap(ny, c.H); } else if (!c.In(nx, ny)) continue;
                        if (own[ny * c.W + nx] != own[y * c.W + x]) { edge = true; break; }
                    }
                if (edge) gaps[y * c.W + x] = true;
            }
            for (int i = 0; i < gaps.Length; i++) if (gaps[i]) { var (mat, _) = c.Get(i % c.W, i / c.W); if (mat != 0 && mat != 255) c.SetIdx(i % c.W, i / c.W, mat, gl); }
            if (a.Raw["id"] != null) c.Areas[a.Raw["id"]!.GetValue<string>()] = gaps;
        }, own: true);
        Add("scatter", "Texture", "Scatters single pixels of a material over the canvas or a mask, at a density 0-1.", "{\"op\":\"scatter\",\"material\":\"foliage\",\"level\":2,\"mask\":\"gaps\",\"density\":0.35}", (c, a) =>
        {
            string m = a.Str("material"); int lv = a.Int("level", 2); double d = a.Num("density", 0.1, 0, 1); var rng = c.Rng();
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++) if (rng.NextDouble() < d && c.Allowed(x, y)) c.Set(x, y, m, lv);
        });
        Add("speckle", "Texture", "Places count single pixels at random.", "{\"op\":\"speckle\",\"material\":\"grass\",\"level\":3,\"count\":4}", (c, a) =>
        {
            string m = a.Str("material"); int lv = a.Int("level", 2), n = a.Int("count", 4, 0, 10000); var rng = c.Rng();
            for (int i = 0; i < n; i++) c.Set(rng.NextInt(0, c.W - 1), rng.NextInt(0, c.H - 1), m, lv);
        });
        Add("bricks", "Texture", "Brick courses: brickW, brickH, mortar level.", "{\"op\":\"bricks\",\"material\":\"stone\",\"level\":2,\"brickW\":8,\"brickH\":4,\"mortarLevel\":0}", (c, a) =>
        {
            string m = a.Str("material"); int lv = a.Int("level", 2), bw = a.Int("brickW", 8, 2, 64), bh = a.Int("brickH", 4, 2, 32), ml = a.Int("mortarLevel", 0); var rng = c.Rng();
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            {
                int row = y / bh, off = row % 2 == 0 ? 0 : bw / 2; int bx = (x + off) % bw;
                c.Set(x, y, m, y % bh == 0 || bx == 0 ? ml : lv + ((x + off) / bw + row) % 3 % 2);
            }
        });
        Add("planks", "Texture", "Wooden planks: plankW, gap level, grain.", "{\"op\":\"planks\",\"material\":\"wood\",\"level\":2,\"plankW\":4,\"gapLevel\":0}", (c, a) =>
        {
            string m = a.Str("material"); int lv = a.Int("level", 2), pw = a.Int("plankW", 4, 2, 64), gl = a.Int("gapLevel", 0); var rng = c.Rng();
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++) c.Set(x, y, m, x % pw == 0 ? gl : lv + ((x / pw) % 2) + (((x * 7 + y * 3) % 11 == 0) ? -1 : 0));
        });
        Add("shingles", "Texture", "Overlapping roof shingles in rows: shingleW, shingleH, a darker line under each row.", "{\"op\":\"shingles\",\"material\":\"wood\",\"level\":2,\"shingleW\":4,\"shingleH\":3}", (c, a) =>
        {
            string m = a.Str("material"); int lv = a.Int("level", 2), sw = a.Int("shingleW", 4, 2, 32), sh = a.Int("shingleH", 3, 2, 16);
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            {
                int row = y / sh, off = row % 2 == 0 ? 0 : sw / 2, bx = (x + off) % sw, ry = y % sh;
                int l = ry == sh - 1 ? lv - 2 : bx == 0 ? lv - 1 : ry == 0 ? lv + 1 : lv;
                c.Set(x, y, m, l);
            }
        });
        Add("grain", "Texture", "Streaks along the canvas (wood, bark): density 0-1, length.", "{\"op\":\"grain\",\"material\":\"bark\",\"level\":0,\"density\":0.2,\"length\":4}", (c, a) =>
        {
            string m = a.Str("material"); int lv = a.Int("level", 0), len = a.Int("length", 4, 1, 32); double d = a.Num("density", 0.15, 0, 1); var rng = c.Rng();
            for (int x = 0; x < c.W; x++) for (int y = 0; y < c.H; y++) if (rng.NextDouble() < d / len && c.Allowed(x, y)) for (int k = 0; k < len; k++) c.Set(x, y + k, m, lv);
        });

        // ---------- form ----------
        Add("mirror", "Form", "Copies one half onto the other: axis x (left to right) or y (top to bottom).", "{\"op\":\"mirror\",\"axis\":\"x\"}", (c, a) =>
        {
            string ax = a.Str("axis", "x"); if (ax is not ("x" or "y")) throw a.Err("axis", "must be x or y.");
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            {
                if (ax == "x" && x >= c.W / 2 || ax == "y" && y >= c.H / 2) continue;
                var (m, l) = c.Get(x, y); int mx = ax == "x" ? c.W - 1 - x : x, my = ax == "y" ? c.H - 1 - y : y;
                if (m == 255) continue; if (m != 0) c.SetIdx(mx, my, m, l); else c.Clear(mx, my);
            }
        });
        Add("grow", "Form", "Grows the shape outward by amount pixels using neighbouring materials.", "{\"op\":\"grow\",\"amount\":1}", (c, a) => Morph(c, a.Int("amount", 1, 1, 8), grow: true));
        Add("shrink", "Form", "Shrinks the shape inward by amount pixels.", "{\"op\":\"shrink\",\"amount\":1}", (c, a) => Morph(c, a.Int("amount", 1, 1, 8), grow: false));
        Add("jitter_edges", "Form", "Roughens the outline: amount 0-1 is the chance each edge pixel moves.", "{\"op\":\"jitter_edges\",\"amount\":0.3}", (c, a) =>
        {
            double amt = a.Num("amount", 0.25, 0, 1); var rng = c.Rng(); var l = c.Cur; var cm = (byte[])l.Mat.Clone(); var cl = (byte[])l.Lvl.Clone();
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            {
                if (cm[y * c.W + x] == 0 || !c.Allowed(x, y)) continue;
                bool edge = !Has(cm, c, x - 1, y) || !Has(cm, c, x + 1, y) || !Has(cm, c, x, y - 1) || !Has(cm, c, x, y + 1);
                if (edge && rng.NextDouble() < amt) c.Clear(x, y);
            }
        });

        // ---------- shading ----------
        Add("light", "Shading", "Sets the light direction for later shading steps: top_left, top_right, left, right, top, bottom.", "{\"op\":\"light\",\"direction\":\"top_left\"}", (c, a) =>
        {
            string d = a.Str("direction", "top_left"); var v = new StyleSheet { Light = d }.LightVector(); c.LightOverride = v;
        });
        Add("bevel", "Shading", "Lights edges facing the light and darkens the others, depth pixels deep.", "{\"op\":\"bevel\",\"light\":\"top_left\",\"depth\":1}", (c, a) =>
        {
            int depth = a.Int("depth", 1, 1, 4); var lv = a.Has("light") ? new StyleSheet { Light = a.Str("light") }.LightVector() : c.LightVec;
            var l = c.Cur; var m0 = (byte[])l.Mat.Clone(); var l0 = (byte[])l.Lvl.Clone();
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            {
                int i = y * c.W + x; if (m0[i] == 0 || m0[i] == 255 || !c.Allowed(x, y)) continue;
                int sx = lv.X < -0.3 ? -1 : lv.X > 0.3 ? 1 : 0, sy = lv.Y < -0.3 ? -1 : lv.Y > 0.3 ? 1 : 0;
                bool lit = (sx != 0 && !Has(m0, c, x + sx, y)) || (sy != 0 && !Has(m0, c, x, y + sy)) || (sx != 0 && sy != 0 && false);
                bool dark = (sx != 0 && !Has(m0, c, x - sx, y)) || (sy != 0 && !Has(m0, c, x, y - sy));
                // inside a tile, "edge" means the neighbour is a different level (a cell gap) as well as empty
                bool litGap = (sx != 0 && Has(m0, c, x + sx, y) && l0[(y) * c.W + c.Wrap(x + sx, c.W)] < l0[i] - 1) || (sy != 0 && Has(m0, c, x, y + sy) && l0[c.Wrap(y + sy, c.H) * c.W + x] < l0[i] - 1);
                bool darkGap = (sx != 0 && Has(m0, c, x - sx, y) && l0[y * c.W + c.Wrap(x - sx, c.W)] < l0[i] - 1) || (sy != 0 && Has(m0, c, x, y - sy) && l0[c.Wrap(y - sy, c.H) * c.W + x] < l0[i] - 1);
                if (lit || litGap) c.SetIdx(x, y, m0[i], l0[i] + depth); else if (dark || darkGap) c.SetIdx(x, y, m0[i], l0[i] - depth);
            }
        });
        Add("ramp_shade", "Shading", "Shades the shape across the light direction: strength levels from lit side to shadow side.", "{\"op\":\"ramp_shade\",\"strength\":2}", (c, a) =>
        {
            int strength = a.Int("strength", 2, 1, 4); var lv = c.LightVec; var l = c.Cur;
            var xs = new List<(int x, int y)>(); for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++) if (l.Mat[y * c.W + x] is not (0 or 255) && c.Allowed(x, y)) xs.Add((x, y));
            if (xs.Count == 0) return;
            double min = xs.Min(p => -(p.x * lv.X + p.y * lv.Y)), max = xs.Max(p => -(p.x * lv.X + p.y * lv.Y));
            foreach (var (x, y) in xs) { double t = max == min ? 0.5 : (-(x * lv.X + y * lv.Y) - min) / (max - min); int i = y * c.W + x; c.SetIdx(x, y, l.Mat[i], l.Lvl[i] + (int)Math.Round((t - 0.5) * 2 * strength)); }
        });
        Add("rim_light", "Shading", "A one-pixel highlight along the edge facing the light.", "{\"op\":\"rim_light\",\"level\":3}", (c, a) =>
        {
            var lv = c.LightVec; int sx = lv.X < -0.3 ? -1 : lv.X > 0.3 ? 1 : 0, sy = lv.Y < -0.3 ? -1 : lv.Y > 0.3 ? 1 : 0; var l = c.Cur; var m0 = (byte[])l.Mat.Clone(); var l0 = (byte[])l.Lvl.Clone(); int up = a.Int("amount", 1, 1, 3);
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            { int i = y * c.W + x; if (m0[i] is 0 or 255 || !c.Allowed(x, y)) continue; if ((sx != 0 && !Has(m0, c, x + sx, y)) || (sy != 0 && !Has(m0, c, x, y + sy))) c.SetIdx(x, y, m0[i], l0[i] + up); }
        });
        Add("drop_shadow", "Shading", "A shadow below and away from the light: one ramp step darker than what is underneath (set material to force).", "{\"op\":\"drop_shadow\",\"dx\":1,\"dy\":2,\"material\":\"dirt\",\"level\":0}", (c, a) =>
        {
            int dx = a.Int("dx", 1), dy = a.Int("dy", 2); string m = a.Str("material", "dirt"); int lv = a.Int("level", 0);
            var l = c.Cur; var m0 = (byte[])l.Mat.Clone();
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
                if (m0[y * c.W + x] != 0) { int nx = x + dx, ny = y + dy; if (c.In(nx, ny) && m0[ny * c.W + nx] == 0) c.Set(nx, ny, m, lv); }
        });
        Add("dither_gradient", "Shading", "A dithered gradient of one material from level 'from' to 'to' across rect.", "{\"op\":\"dither_gradient\",\"rect\":[0,0,16,16],\"material\":\"grass\",\"from\":1,\"to\":3,\"direction\":\"down\"}", (c, a) =>
        {
            var r = a.Ints("rect", 4) ?? [0, 0, c.W, c.H]; string m = a.Str("material"); int from = a.Int("from", 0), to = a.Int("to", 3); string dir = a.Str("direction", "down");
            int[,] B = { { 0, 8, 2, 10 }, { 12, 4, 14, 6 }, { 3, 11, 1, 9 }, { 15, 7, 13, 5 } };
            for (int y = 0; y < r[3]; y++) for (int x = 0; x < r[2]; x++)
            {
                double tt = dir == "down" ? y / Math.Max(1.0, r[3] - 1) : dir == "up" ? 1 - y / Math.Max(1.0, r[3] - 1) : dir == "right" ? x / Math.Max(1.0, r[2] - 1) : 1 - x / Math.Max(1.0, r[2] - 1);
                double pos = from + (to - from) * tt; int lo = (int)Math.Floor(pos); double frac = pos - lo;
                c.Set(r[0] + x, r[1] + y, m, frac > (B[y & 3, x & 3] + 0.5) / 16.0 ? lo + 1 : lo);
            }
        });

        // ---------- finishing ----------
        Add("outline", "Finishing", "Outlines the shape with a theme colour id (color) or a material level (material, level); default is the theme's outline. inner true draws inside the edge; all true outlines the union of every layer.", "{\"op\":\"outline\",\"color\":\"outline.0\"}", (c, a) =>
        {
            bool inner = a.Bool("inner"), all = a.Bool("all"); var l = c.Cur;
            string? col = null; byte matIdx = 0; int matLvl = 0;
            if (a.Has("material")) { matIdx = c.MatIndex(a.Str("material")); matLvl = a.Int("level", 0); }
            else
            {
                col = a.Has("color") ? a.Str("color") : c.Theme.File.Outline ?? c.Theme.Ramp(c.Theme.File.Ramps.ContainsKey("outline") ? "outline" : c.Theme.Materials.First())[0];
                if (!c.Theme.Has(col))
                {
                    var fallback = c.Theme.File.Outline ?? c.Theme.File.Colors.OrderBy(k => Conversion.ColorMath.ToOklab(Rgb.FromHex(k.Hex).R, Rgb.FromHex(k.Hex).G, Rgb.FromHex(k.Hex).B).L).First().Id;
                    c.Warnings.Add($"outline colour '{col}' is not in theme '{c.Theme.Id}'; used '{fallback}' instead.");
                    col = fallback;
                }
            }
            var occ = new bool[c.W * c.H];
            foreach (var layer in all ? c.Layers.Values.ToList() : new List<RecipeLayer> { l }) for (int i = 0; i < occ.Length; i++) if (layer.Mat[i] != 0) occ[i] = true;
            bool Op(int x, int y) => c.In(x, y) && occ[y * c.W + x];
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            {
                bool near = Op(x - 1, y) || Op(x + 1, y) || Op(x, y - 1) || Op(x, y + 1);
                bool edge = !Op(x - 1, y) || !Op(x + 1, y) || !Op(x, y - 1) || !Op(x, y + 1);
                if (!(inner ? Op(x, y) && edge : !Op(x, y) && near)) continue;
                if (col != null) c.SetRaw(x, y, col); else c.SetIdx(x, y, matIdx, matLvl);
            }
        });
        Add("selective_outline", "Finishing", "An outline that is a darker shade of the colour it touches, softer than a black line.", "{\"op\":\"selective_outline\",\"darken\":2}", (c, a) =>
        {
            int dk = a.Int("darken", 2, 1, 4); var l = c.Cur; var m0 = (byte[])l.Mat.Clone(); var l0 = (byte[])l.Lvl.Clone();
            bool Op(int x, int y) => c.In(x, y) && m0[y * c.W + x] is not 0;
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            {
                if (Op(x, y)) continue; int bm = 0, bl = 0;
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) if (Op(x + dx, y + dy) && m0[(y + dy) * c.W + x + dx] != 255) { bm = m0[(y + dy) * c.W + x + dx]; bl = l0[(y + dy) * c.W + x + dx]; break; }
                if (bm != 0) c.SetIdx(x, y, (byte)bm, bl - dk);
            }
        });
        Add("palette_map", "Finishing", "Swaps materials: {\"map\":{\"stone\":\"wood\"}}.", "{\"op\":\"palette_map\",\"map\":{\"stone\":\"wood\"}}", (c, a) =>
        {
            var map = a.Raw["map"] as System.Text.Json.Nodes.JsonObject ?? throw a.Err("map", "required, {fromMaterial: toMaterial}.");
            var l = c.Cur;
            foreach (var (from, to) in map)
            {
                int fi = c.Materials.IndexOf(c.ResolveMaterial(from)); if (fi < 0) continue; byte ti = c.MatIndex(to!.GetValue<string>());
                for (int i = 0; i < l.Mat.Length; i++) if (l.Mat[i] == fi + 1 && c.Allowed(i % c.W, i / c.W)) l.Mat[i] = ti;
            }
        });
        Add("cleanup", "Finishing", "Removes single pixels with no neighbours.", "{\"op\":\"cleanup\"}", (c, a) =>
        {
            var l = c.Cur; var m0 = (byte[])l.Mat.Clone();
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
                if (m0[y * c.W + x] != 0 && !Has(m0, c, x - 1, y) && !Has(m0, c, x + 1, y) && !Has(m0, c, x, y - 1) && !Has(m0, c, x, y + 1)) c.Clear(x, y);
        });

        // ---------- composition ----------
        Add("layer", "Composition", "Starts drawing on a named layer (same as giving later steps into).", "{\"op\":\"layer\",\"name\":\"shadow\"}", (c, a) =>
        {
            string n = a.Str("name"); if (!Ids.IsValid(n)) throw a.Err("name", "must be a valid id."); if (!c.Layers.ContainsKey(n)) c.Layers[n] = new RecipeLayer(c.W * c.H); c.CurrentLayerName = n;
        });
        Add("mask", "Composition", "Makes a named area from the current layer's filled pixels (give id); later steps can use mask with that id.", "{\"op\":\"mask\",\"id\":\"solid\"}", (c, a) =>
        {
            var area = new bool[c.W * c.H]; for (int i = 0; i < area.Length; i++) area[i] = c.Cur.Mat[i] != 0;
            if (a.Raw["id"] != null) c.Areas[a.Raw["id"]!.GetValue<string>()] = area;
        }, own: true);
        Add("call", "Composition", "Runs another recipe and draws its result at a position. variant picks which tile of a tile_variants or terrain16 recipe (for a terrain16 edge recipe, the corner combination 0-15); frame picks the animation frame; seed overrides the seed.", "{\"op\":\"call\",\"recipe\":\"oak\",\"at\":[0,0],\"params\":{},\"variant\":0,\"frame\":0}", (c, a) =>
        {
            string id = a.Str("recipe"); var r = c.Resolver?.Invoke(id) ?? throw a.Err("recipe", $"recipe '{id}' was not found.");
            var at = a.Ints("at", 2) ?? [0, 0];
            int variant = a.Int("variant", 0), frame = a.Int("frame", 0);
            if (variant < 0 || frame < 0) throw a.Err(variant < 0 ? "variant" : "frame", "must be 0 or more.");
            var ov = (a.Raw["params"] as System.Text.Json.Nodes.JsonObject)?.ToDictionary(kv => kv.Key, kv => kv.Value);
            string kind = r.Output.Kind; int perTile = kind is "tile_variants" or "terrain16" ? Math.Max(1, r.Output.Frames ?? 1) : 1;
            // ask the engine for just enough tiles to reach the one wanted
            int count = kind == "frames" ? frame + 1 : variant + 1;
            long seed = a.Raw["seed"] != null ? (long)a.Num("seed") : c.Seed + c.Step;
            var res = RecipeEngine.Run(r, c.Theme, null, seed, ov, count, c.Resolver, c.Depth + 1);
            int pick = kind == "frames" ? frame : variant * perTile + frame;
            if (kind is not ("tile_variants" or "terrain16" or "frames") && (variant != 0 || frame != 0)) throw a.Err(variant != 0 ? "variant" : "frame", $"recipe '{id}' makes a single image ({kind}), so variant and frame must be 0.");
            if (frame >= perTile && kind != "frames") throw a.Err("frame", $"recipe '{id}' has {perTile} frame(s) per tile; frame {frame} does not exist.");
            if (pick >= res.Variants.Count) throw a.Err(kind == "frames" ? "frame" : "variant", $"recipe '{id}' makes {res.Variants.Count / perTile} tile(s); {(kind == "frames" ? "frame" : "variant")} {(kind == "frames" ? frame : variant)} does not exist.");
            var v = res.Variants[pick];
            for (int y = 0; y < v.H; y++) for (int x = 0; x < v.W; x++) if (v.Colors[y * v.W + x] is { } col) c.SetRaw(at[0] + x, at[1] + y, col);
        });

        AddNatural(t);
        return t;
    }

    // ---------- helpers ----------

    internal static bool Has(byte[] mat, RecipeContext c, int x, int y)
    {
        if (c.Tileable) { x = c.Wrap(x, c.W); y = c.Wrap(y, c.H); } else if (!c.In(x, y)) return false;
        return mat[y * c.W + x] != 0;
    }

    internal static void Poly(RecipeContext c, List<(double X, double Y)> pts, Action<int, int> put)
    {
        int minY = (int)Math.Floor(pts.Min(p => p.Y)), maxY = (int)Math.Ceiling(pts.Max(p => p.Y)), minX = (int)Math.Floor(pts.Min(p => p.X)), maxX = (int)Math.Ceiling(pts.Max(p => p.X));
        for (int y = minY; y <= maxY; y++) for (int x = minX; x <= maxX; x++)
        {
            bool inside = false; double yy = y + 0.5, xx = x + 0.5;
            for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
                if ((pts[i].Y > yy) != (pts[j].Y > yy) && xx < (pts[j].X - pts[i].X) * (yy - pts[i].Y) / (pts[j].Y - pts[i].Y) + pts[i].X) inside = !inside;
            if (inside) put(x, y);
        }
    }

    private static void Morph(RecipeContext c, int amount, bool grow)
    {
        for (int k = 0; k < amount; k++)
        {
            var l = c.Cur; var m0 = (byte[])l.Mat.Clone(); var l0 = (byte[])l.Lvl.Clone();
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            {
                if (!c.Allowed(x, y)) continue;
                if (grow && m0[y * c.W + x] == 0)
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) if (Has(m0, c, x + dx, y + dy)) { var (m, lv) = (m0[c.Wrap(y + dy, c.H) * c.W + c.Wrap(x + dx, c.W)], l0[c.Wrap(y + dy, c.H) * c.W + c.Wrap(x + dx, c.W)]); if (m != 255) c.SetIdx(x, y, m, lv); break; }
                if (!grow && m0[y * c.W + x] != 0 && (!Has(m0, c, x - 1, y) || !Has(m0, c, x + 1, y) || !Has(m0, c, x, y - 1) || !Has(m0, c, x, y + 1))) c.Clear(x, y);
            }
        }
    }

    // integer-lattice hash noise: no platform-dependent maths beyond +,-,*,/
    private static double Hash(int x, int y, uint seed)
    {
        uint h = seed ^ (uint)(x * 374761393) ^ (uint)(y * 668265263); h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16; return h / 4294967296.0;
    }
    internal static double ValueNoise(double x, double y, uint seed, double wrapW, double wrapH, bool wrap)
    {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y); double fx = x - x0, fy = y - y0; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        int pw = wrap ? Math.Max(1, (int)Math.Round(wrapW)) : int.MaxValue, ph = wrap ? Math.Max(1, (int)Math.Round(wrapH)) : int.MaxValue;
        double V(int ix, int iy) => Hash(wrap ? ((ix % pw) + pw) % pw : ix, wrap ? ((iy % ph) + ph) % ph : iy, seed);
        return (V(x0, y0) * (1 - fx) + V(x0 + 1, y0) * fx) * (1 - fy) + (V(x0, y0 + 1) * (1 - fx) + V(x0 + 1, y0 + 1) * fx) * fy;
    }
    internal static double Cellular(double x, double y, uint seed, double wrapW, double wrapH, bool wrap)
    {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y); double best = 9;
        int pw = wrap ? Math.Max(1, (int)Math.Round(wrapW)) : int.MaxValue, ph = wrap ? Math.Max(1, (int)Math.Round(wrapH)) : int.MaxValue;
        for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++)
        {
            int cx = x0 + i, cy = y0 + j; int hx = wrap ? ((cx % pw) + pw) % pw : cx, hy = wrap ? ((cy % ph) + ph) % ph : cy;
            double px = cx + Hash(hx, hy, seed), py = cy + Hash(hx, hy, seed ^ 0xABCD);
            best = Math.Min(best, (px - x) * (px - x) + (py - y) * (py - y));
        }
        return Math.Min(0.999, Math.Sqrt(best));
    }
}

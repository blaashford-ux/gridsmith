using Gridsmith.Core.Util;
namespace Gridsmith.Core.Recipes;

public static partial class RecipeOps
{
    private static void AddNatural(Dictionary<string, OpDef> t)
    {
        void Add(string name, string doc, string example, Action<RecipeContext, StepArgs> run) => t[name] = new OpDef(name, "Natural shapes", doc, example, run);

        Add("grass_tufts", "Small V tufts with a lit tip; wraps at tile edges. perVariant gives how many tufts each variant has.",
            "{\"op\":\"grass_tufts\",\"material\":\"grass\",\"shadowLevel\":1,\"tipLevel\":3,\"perVariant\":[1,2,3,2]}", (c, a) =>
        {
            string m = a.Str("material", "grass"); int sh = a.Int("shadowLevel", 1), tip = a.Int("tipLevel", 3);
            var per = a.Nums("perVariant") ?? [1, 2, 3, 2]; int n = (int)per[c.Variant % per.Count];
            var rng = c.Rng(); (int, int)[] spots = [(2, 3), (10, 11), (11, 2), (4, 10)];
            for (int i = 0; i < n; i++)
            {
                var (sx, sy) = spots[(i + c.Variant) % 4]; int x = sx + rng.NextInt(-1, 1), y = sy + rng.NextInt(-1, 1);
                foreach (var (dx, dy) in new[] { (0, 0), (1, 1), (2, 0) }) c.Set(x + dx, y + dy, m, sh);
                c.Set(x + 1, y, m, tip);
            }
        });

        Add("leaf_clumps", "A canopy of scalloped leaf discs lit from the top left, layered back to front. variety 0-1 changes ring counts, radii and lighting per variant so trees of one kind differ.",
            "{\"op\":\"leaf_clumps\",\"material\":\"foliage\",\"variety\":0.6}", (c, a) =>
        {
            string m = a.Str("material", "foliage"); double scale = a.Num("scale", c.W / 48.0, 0.2, 4), variety = a.Num("variety", 0.5, 0, 1);
            double cx = a.Num("cx", c.W / 2.0), cy = a.Num("cy", c.H * 0.37); var rng = c.Rng(7);
            var lv = c.LightVec;
            var rings = new List<(int Ring, int N, double Rad, double R)> { (0, 9 + (variety > 0 ? rng.NextInt(-1, 1) : 0), 14, 8.5), (1, 6 + (variety > 0.4 ? rng.NextInt(-1, 1) : 0), 8, 8), (2, 1, 0, 9) };
            var centres = new List<(double X, double Y, double R, int Ring)>();
            double stretch = 1 + variety * (rng.NextDouble() - 0.5) * 0.5, sq = 0.78 + variety * (rng.NextDouble() - 0.5) * 0.25;
            foreach (var (ring, n, rad, r) in rings)
                for (int i = 0; i < n; i++)
                {
                    double ang = i / (double)Math.Max(1, n) * Math.PI * 2 + rng.NextDouble() * 0.5;
                    centres.Add((cx + Math.Cos(ang) * rad * scale * stretch + (rng.NextDouble() * 3 - 1.5) * scale, cy + Math.Sin(ang) * rad * scale * sq + (rng.NextDouble() * 3 - 1.5) * scale, (r + rng.NextDouble() * 2 - 1 + variety * (rng.NextDouble() - 0.5) * 2) * scale, ring));
                }
            // keep the canopy inside the canvas: leave room for pixel rounding, the outline and one clear pixel, and if the canopy would reach further, shrink all of it
            // uniformly about its centre. Done after the random draws, so the same seed still gives the same shapes.
            {
                const double Margin = 3.5, Wob = 1.16;
                double needL = 0, needR = 0, needT = 0, needB = 0;
                foreach (var (x, y, r, _) in centres)
                {
                    needL = Math.Max(needL, cx - (x - r * Wob)); needR = Math.Max(needR, x + 0.8 * scale + r * Wob - cx);
                    needT = Math.Max(needT, cy - (y - r * Wob)); needB = Math.Max(needB, y + 1.2 * scale + r * Wob - cy);
                }
                double fit = 1;
                foreach (var (need, room) in new[] { (needL, cx - Margin), (needR, c.W - Margin - cx), (needT, cy - Margin), (needB, c.H - Margin - cy) })
                    if (need > room) fit = Math.Min(fit, Math.Max(0.3, room / need));
                if (fit < 1) centres = centres.Select(q => (cx + (q.X - cx) * fit, cy + (q.Y - cy) * fit, q.R * fit, q.Ring)).ToList();
            }
            foreach (var (x, y, r, ring) in centres.OrderBy(q => q.Ring).ThenBy(q => q.Y))
            {
                int bs = a.Int("baseLevel", 2), baseL = y > cy + 6 * scale ? bs - 1 : bs;
                Clump(c, m, x + 0.8 * scale, y + 1.2 * scale, r, 0, lv); // dark underside rim separates clumps
                Clump(c, m, x, y, r - 0.6 * scale, baseL, lv);
            }
        });

        Add("leaf_dapple", "Scatters one-step highlights over leaf pixels. count says how many.", "{\"op\":\"leaf_dapple\",\"material\":\"foliage\",\"count\":55}", (c, a) =>
        {
            string m = a.Str("material", "foliage"); int n = a.Int("count", 40, 0, 5000); var rng = c.Rng(); byte mi = c.MatIndex(m); var l = c.Cur;
            var pts = new List<int>(); for (int i = 0; i < l.Mat.Length; i++) if (l.Mat[i] == mi) pts.Add(i);
            for (int k = 0; k < n && pts.Count > 0; k++)
            {
                int j = rng.NextInt(0, pts.Count - 1); int i = pts[j]; pts.RemoveAt(j); int x = i % c.W, y = i / c.W; int up = l.Lvl[i] + 1;
                foreach (var (dx, dy) in new[] { (0, 0), (1, 0), (0, 1) }) { var (mm, _) = c.Get(x + dx, y + dy); if (mm == mi) c.SetIdx(x + dx, y + dy, mi, up); }
            }
        });

        Add("conifer_tiers", "Stacked jagged skirts shaded left to right (pine).", "{\"op\":\"conifer_tiers\",\"material\":\"pine\",\"tiers\":5}", (c, a) =>
        {
            string m = a.Str("material", "pine"); int tiers = a.Int("tiers", 5, 2, 9); int cx = c.W / 2; int top = a.Int("top", 2), bottom = a.Int("bottom", c.H - 9);
            double step = (bottom - top) / (tiers + 0.6); var rng = c.Rng();
            for (int tt = tiers - 1; tt >= 0; tt--)
            {
                int y0 = (int)(top + tt * step), y1 = (int)(y0 + step * 1.75); double half = 5 + tt * (c.W / 2.0 - 7) / (tiers - 1) + (c.Variant % 3 - 1) * 0.5;
                for (int y = y0; y < Math.Min(y1 + 1, c.H); y++)
                {
                    double f = (y - y0) / (double)Math.Max(1, y1 - y0), span = Math.Max(1, half * Math.Pow(f, 0.85));
                    for (int x = (int)(cx - span); x <= (int)(cx + span); x++)
                    {
                        int jag = new[] { 0, 1, 3, 1 }[((x + tt * 2) % 4 + 4) % 4]; if (y > y1 - jag) continue;
                        double s = (x - cx) / Math.Max(1.0, half); int lv = 2;
                        if (s < -0.15 && f < 0.8) lv = 3; if (s < -0.35 && f > 0.35 && f < 0.7) lv = 4; if (s > 0.3) lv = 1;
                        if (y >= y1 - jag - 2) lv = Math.Max(0, lv - 2); if (f < 0.22 && tt > 0) lv = 0; if ((x * 5 + y * 3) % 11 == 0) lv = Math.Max(0, lv - 1);
                        c.Set(x, y, m, lv);
                    }
                }
            }
        });

        Add("trunk", "A flared, bark-streaked trunk with roots.", "{\"op\":\"trunk\",\"material\":\"bark\",\"cx\":24,\"top\":34,\"bottom\":57,\"width\":8}", (c, a) =>
        {
            string m = a.Str("material", "bark"); int cx = a.Int("cx", c.W / 2), top = a.Int("top", c.H - 26), bot = a.Int("bottom", c.H - 3), wide = a.Int("width", 8, 2, 32);
            for (int y = top; y <= bot; y++)
            {
                int flare = Math.Max(0, y - (bot - 4)); int x0 = cx - wide / 2 - flare, x1 = cx + wide / 2 + flare - 1;
                for (int x = x0; x <= x1; x++)
                {
                    double tt = (x - x0) / (double)Math.Max(1, x1 - x0); int lv = tt < 0.2 ? 3 : tt < 0.55 ? 2 : tt < 0.85 ? 1 : 0;
                    if ((x * 3 + y / 3) % 5 == 0 && tt > 0.2 && tt < 0.9) lv = tt > 0.55 ? 0 : 1;
                    if (y == bot && flare > 0 && (x - x0) % 4 == 2) continue;
                    c.Set(x, y, m, lv);
                }
            }
        });

        Add("rock_facets", "Fills the masked shape with flat facets around seed points: light facets top left, dark below. mask is usually a blob.",
            "{\"op\":\"rock_facets\",\"material\":\"stone\",\"mask\":\"body\",\"facets\":5}", (c, a) =>
        {
            string m = a.Str("material", "stone"); int facets = a.Int("facets", 5, 2, 8);
            var area = c.Mask ?? c.Areas.GetValueOrDefault("$last") ?? throw a.Err("mask", "give the id of a blob to fill."); var rng = c.Rng();
            int minX = c.W, maxX = 0, minY = c.H, maxY = 0; for (int i = 0; i < area.Length; i++) if (area[i]) { minX = Math.Min(minX, i % c.W); maxX = Math.Max(maxX, i % c.W); minY = Math.Min(minY, i / c.W); maxY = Math.Max(maxY, i / c.W); }
            if (maxX < minX) return; double w = maxX - minX + 1, h = maxY - minY + 1, cx = minX + w / 2, cy = minY + h / 2;
            (double X, double Y, int L)[] basis = [(cx - w * 0.2, cy - h * 0.25, 4), (cx + w * 0.12, cy - h * 0.18, 3), (cx - w * 0.28, cy + h * 0.15, 2), (cx + w * 0.05, cy + h * 0.18, 1), (cx + w * 0.34, cy + h * 0.1, 0)];
            var seeds = basis.Take(facets).Select(s => (X: s.X + (rng.NextDouble() - 0.5) * w * 0.1, Y: s.Y + (rng.NextDouble() - 0.5) * h * 0.1, s.L)).ToList();
            for (int i = 0; i < c.W * c.H; i++)
            {
                if (!area[i]) continue; int x = i % c.W, y = i / c.W;
                var d = seeds.Select(s => (D: (x - s.X) * (x - s.X) + (y - s.Y) * 1.3 * (y - s.Y) * 1.3, s.L)).OrderBy(q => q.D).ToList();
                int lv = d[0].L; if (d.Count > 1 && d[1].D - d[0].D < w * 0.5 && d[1].L < lv) lv = Math.Max(0, lv - 1);
                if (y > cy + h * 0.32) lv = 0;
                c.Set(x, y, m, lv);
            }
        });

        Add("moss_cap", "Ragged moss along the top pixels of the masked shape. coverage 0-1 is how much of the width is mossy.",
            "{\"op\":\"moss_cap\",\"material\":\"foliage\",\"mask\":\"body\",\"coverage\":0.65}", (c, a) =>
        {
            string m = a.Str("material", "foliage"); double cov = a.Num("coverage", 0.6, 0, 1); var area = c.Mask ?? c.Areas.GetValueOrDefault("$last");
            int minX = c.W, maxX = 0; var l = c.Cur;
            for (int i = 0; i < l.Mat.Length; i++) if ((area == null ? l.Mat[i] != 0 : area[i])) { minX = Math.Min(minX, i % c.W); maxX = Math.Max(maxX, i % c.W); }
            double w = maxX - minX + 1; c.Mask = null;
            for (int x = minX; x <= maxX; x++)
            {
                int top = -1; for (int y = 0; y < c.H; y++) { int i = y * c.W + x; if ((area == null ? l.Mat[i] != 0 : area[i]) && l.Mat[i] != 0) { top = y; break; } }
                if (top < 0 || (x - minX) >= w * cov || w <= 10) continue;
                int extra = 1 + (x * 7 % 3 == 0 ? 1 : 0) + (x * 5 % 4 == 0 ? 1 : 0);
                for (int k = 0; k < extra; k++) c.Set(x, top + k, m, k == 0 ? 4 : 3);
            }
        });

        Add("blade_cluster", "Leaning blades of tall grass, dark base to light tip.", "{\"op\":\"blade_cluster\",\"material\":\"grass\",\"blades\":6}", (c, a) =>
        {
            string m = a.Str("material", "grass"); int n = a.Int("blades", 6, 1, 20); var rng = c.Rng(); int baseY = c.H - 1;
            for (int b = 0; b < n; b++)
            {
                int bx = 1 + (int)((c.W - 3) * (b + 0.5) / n) + rng.NextInt(-1, 1), hh = rng.NextInt(c.H * 5 / 10, c.H * 9 / 10), lean = rng.NextInt(-1, 1);
                for (int i = 0; i < hh; i++)
                {
                    int x = bx + (int)(lean * Math.Pow(i / (double)hh, 2) * 3), y = baseY - i; c.Set(x, y, m, i < 3 ? 0 : i < hh - 3 ? 1 : 3);
                    if (i < hh / 2) c.Set(x + 1, y, m, 1);
                }
            }
        });

        Add("flower_cluster", "Small four-petal heads on stems. petal {material, level}, centre {material, level}.",
            "{\"op\":\"flower_cluster\",\"stem\":\"grass\",\"petal\":{\"material\":\"cloth\",\"level\":2},\"count\":3}", (c, a) =>
        {
            string stem = a.Str("stem", "grass"); var rng = c.Rng(); int n = a.Int("count", 3, 1, 12);
            var petalNode = (a.Raw["petal"] as System.Text.Json.Nodes.JsonObject)?["material"];
            string pm = petalNode is System.Text.Json.Nodes.JsonArray pa && pa.Count > 0 ? pa[rng.NextInt(0, pa.Count - 1)]!.GetValue<string>() : petalNode?.GetValue<string>() ?? "cloth"; int pl = (a.Raw["petal"] as System.Text.Json.Nodes.JsonObject)?["level"]?.AsNum() is { } lv1 ? (int)lv1 : 2;
            string cm = (a.Raw["centre"] as System.Text.Json.Nodes.JsonObject)?["material"]?.GetValue<string>() ?? (pm == "yellow" ? "white" : "yellow"); int cl = (a.Raw["centre"] as System.Text.Json.Nodes.JsonObject)?["level"]?.AsNum() is { } lv2 ? (int)lv2 : 3;
            for (int i = 0; i < n; i++)
            {
                int x = 2 + (int)((c.W - 5) * (i + 0.5) / n) + rng.NextInt(-1, 1), y = rng.NextInt(2, Math.Max(2, c.H / 2));
                c.Set(x, y + 1, stem, 0); c.Set(x, y + 2, stem, 0);
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) c.Set(x + dx, y + dy, pm, pl);
                c.Set(x, y, cm, cl);
            }
        });

        Add("log_body", "A barked cylinder lying on its side.", "{\"op\":\"log_body\",\"material\":\"bark\",\"rect\":[4,3,28,11]}", (c, a) =>
        {
            string m = a.Str("material", "bark"); var r = a.Ints("rect", 4) ?? [4, 3, c.W - 8, c.H - 5];
            for (int y = r[1]; y < r[1] + r[3]; y++) for (int x = r[0]; x < r[0] + r[2]; x++)
            {
                double tt = (y - r[1]) / (double)Math.Max(1, r[3] - 1); int lv = tt < 0.25 ? 3 : tt < 0.5 ? 2 : tt < 0.8 ? 1 : 0; if ((x * 3 + y * 7) % 13 == 0) lv = 0; c.Set(x, y, m, lv);
            }
        });

        Add("ring_end", "A ringed cut face (stump top, log end).", "{\"op\":\"ring_end\",\"material\":\"wood\",\"rect\":[1,3,8,11]}", (c, a) =>
        {
            string m = a.Str("material", "wood"); var r = a.Ints("rect", 4) ?? [1, 3, 8, c.H - 5];
            double cx = r[0] + r[2] / 2.0, cy = r[1] + r[3] / 2.0, rx = r[2] / 2.0, ry = r[3] / 2.0;
            for (int y = r[1]; y < r[1] + r[3]; y++) for (int x = r[0]; x < r[0] + r[2]; x++)
            {
                double dx = (x + 0.5 - cx) / rx, dy = (y + 0.5 - cy) / ry, d = Math.Sqrt(dx * dx + dy * dy); if (d > 1) continue;
                c.Set(x, y, m, d > 0.85 ? 1 : (int)(d * 6) % 2 == 0 ? 3 : 2);
            }
        });

        Add("flame", "A flickering flame: tongues of three heats that change with the animation frame. Use output kind frames.",
            "{\"op\":\"flame\",\"material\":\"dirt\"}", (c, a) =>
        {
            string m = a.Str("material", "dirt"); double cx = a.Num("cx", c.W / 2.0), by = a.Num("baseY", c.H - 4), h = a.Num("height", Math.Max(4, c.H * 0.5)); int f = c.Frame;
            double[] sway = [0, 1, 0, -1], tall = [1.0, 0.8, 0.95, 0.75];
            for (int layer = 0; layer < 3; layer++)
            {
                double w = (4 - layer * 1.2), hh = h * tall[(f + layer) % 4] * (1 - layer * 0.28), dx = sway[(f + layer * 2) % 4];
                var pts = new List<(double, double)> { (cx - w, by), (cx + w, by), (cx + dx * (layer == 0 ? 1.5 : 1), by - hh) };
                int lv = 2 + layer; Poly(c, pts, (x, y) => c.Set(x, y, m, lv));
            }
        });
        Add("water_ripples", "Short moving highlight lines placed by variant; frame moves them. Use output kind frames for the animation.",
            "{\"op\":\"water_ripples\",\"material\":\"water\",\"mask\":\"pond\"}", (c, a) =>
        {
            string m = a.Str("material", "water"); (int X, int Y, int L)[][] sets = [[], [(2, 4, 4), (9, 12, 5)], [(7, 8, 3)], [(11, 3, 4)]];
            var set = sets[c.Variant % 4]; int shift = new[] { 0, 1, 2, 1 }[c.Frame % 4];
            foreach (var (sx, sy, len) in set) for (int i = 0; i < len; i++) c.Set((sx + shift + i) % c.W, sy, m, i == 0 || i == len - 1 ? 2 : 3);
        });

        Add("terrain_edge", "One of 16 corner-based tiles for a terrain: variant n (0-15) encodes corners TL,TR,BL,BR. Soft wobbled edge, a rim and shading. Tiles join because edges are zero-wobble at the border.",
            "{\"op\":\"terrain_edge\",\"material\":\"dirt\",\"level\":2}", (c, a) =>
        {
            string m = a.Str("material", "dirt"); int lv = a.Int("level", 2); int bits = c.Variant & 15;
            var mask = CornerMask(c.W, c.H, ((bits >> 3) & 1, (bits >> 2) & 1, (bits >> 1) & 1, bits & 1));
            bool Ext(int x, int y) => mask[Math.Clamp(y, 0, c.H - 1) * c.W + Math.Clamp(x, 0, c.W - 1)];
            bool NearOut(int x, int y, int d) { for (int dx = -d; dx <= d; dx++) for (int dy = -d; dy <= d; dy++) if (Math.Abs(dx) + Math.Abs(dy) <= d && !Ext(x + dx, y + dy)) return true; return false; }
            var rng = c.Rng();
            for (int y = 0; y < c.H; y++) for (int x = 0; x < c.W; x++)
            {
                if (!mask[y * c.W + x]) continue;
                int l = lv; if (NearOut(x, y, 1)) l = lv - 1; else if (!Ext(x, y - 2)) l = lv - 1; else if (!Ext(x, y + 2)) l = lv + 1;
                else if (rng.NextDouble() < 0.07) l = lv + (rng.NextDouble() < 0.5 ? 1 : -1);
                c.Set(x, y, m, l);
            }
        });
    }

    private static void Clump(RecipeContext c, string m, double cx, double cy, double r, int baseL, (double X, double Y) light)
    {
        for (int y = (int)(cy - r - 1); y < (int)(cy + r + 2); y++) for (int x = (int)(cx - r - 1); x < (int)(cx + r + 2); x++)
        {
            double dx = (x - cx) / r, dy = (y - cy) / (r * 0.85), ang = Math.Atan2(dy, dx), edge = 1 + 0.14 * Math.Sin(ang * 7 + cx), d = Math.Sqrt(dx * dx + dy * dy);
            if (d > edge) continue;
            double lit = dx * light.X + dy * light.Y; lit = -lit; // positive toward the light
            int lv = baseL; if (lit > 0.35) lv = baseL + 1; if (lit > 0.72 && d > 0.35) lv = baseL + 2; if (lit < -0.45) lv = baseL - 1;
            c.Set(x, y, m, Math.Max(0, lv));
        }
    }

    private static readonly int[] Wob = [0, 0, 1, 1, 1, 0, 0, -1, -1, 0, 1, 1, 0, -1, 0, 0];
    private static int Wobble(int i, int seed, int n) => 0 < i && i < n - 1 ? Wob[(i + seed) % 16] : 0;

    /// <summary>The prototype's dual-grid mask: smoothstep blend of four corners with an edge wobble that is zero at the tile border.</summary>
    public static bool[] CornerMask(int w, int h, (int TL, int TR, int BL, int BR) b)
    {
        var m = new bool[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            double u = Math.Clamp((x + 0.5 + Wobble(y, 3, h)) / w, 0, 1), v = Math.Clamp((y + 0.5 + Wobble(x, 9, w)) / h, 0, 1);
            double su = u * u * (3 - 2 * u), sv = v * v * (3 - 2 * v);
            double val = (b.TL * (1 - su) + b.TR * su) * (1 - sv) + (b.BL * (1 - su) + b.BR * su) * sv;
            m[y * w + x] = val > 0.5 || (val == 0.5 && x < w / 2);
        }
        return m;
    }
}

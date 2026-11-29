using Gridsmith.Core.Api;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Tiles;
using Xunit;
namespace Gridsmith.Core.Tests;

/// <summary>Renders the forest set laid out like reference/forest/forest_pieces.png so the two can be compared by eye, plus measured checks.</summary>
public class ForestParityTests
{
    private static byte[] Doc(Gridsmith.Core.Projects.Project p, string id) => Previews.Rgba(p, p.Documents[id], 0);

    private static void Blit(byte[] dst, int dw, int dh, byte[] src, int sw, int sh, int x0, int y0)
    {
        for (int y = 0; y < sh; y++) for (int x = 0; x < sw; x++)
        {
            int dx = x0 + x, dy = y0 + y; if (dx < 0 || dy < 0 || dx >= dw || dy >= dh) continue;
            int s = (y * sw + x) * 4; if (src[s + 3] == 0) continue; int d = (dy * dw + dx) * 4; Array.Copy(src, s, dst, d, 4);
        }
    }

    public static byte[] OurSheet(Gridsmith.Core.Projects.Project p, out int W, out int H)
    {
        W = 256; H = 200; var sheet = new byte[W * H * 4];
        for (int i = 0; i < W * H; i++) { sheet[i * 4] = 0x33; sheet[i * 4 + 1] = 0x33; sheet[i * 4 + 2] = 0x33; sheet[i * 4 + 3] = 255; }
        var ts = p.Tilesets["forest_ground"]; var sheetDoc = p.Documents["forest_ground"]; int T = ts.TileSize;
        byte[] Tile(string name) => Previews.Rgba(p, sheetDoc, ts.Tiles.Find(t => t.Name == name)!.Frames[0]);
        var grass = ts.Terrains.First(t => t.Id == "grass");
        for (int v = 0; v < Math.Min(4, grass.Base.Count); v++) Blit(sheet, W, H, Tile(grass.Base[v]), T, T, 4 + v * 18, 4);
        int row = 24;
        foreach (var tid in new[] { "dirt_path", "shallow_water" })
        {
            var t = ts.Terrains.First(x => x.Id == tid);
            for (int n = 0; n < 16; n++)
            {
                int x0 = 4 + n % 8 * 18, y0 = row + n / 8 * 18; Blit(sheet, W, H, Tile(grass.Base[0]), T, T, x0, y0);
                string name = n == 15 ? t.Base[0] : t.Edges![n]; if (!string.IsNullOrEmpty(name)) Blit(sheet, W, H, Tile(name), T, T, x0, y0);
            }
            row += 36;
        }
        int x = 4;
        foreach (var id in new[] { "oak_large_0", "oak_large_1", "oak_large_2", "pine_large_0", "pine_large_1", "pine_small_0" })
        { if (!p.Documents.TryGetValue(id, out var d)) continue; Blit(sheet, W, H, Doc(p, id), d.Width, d.Height, x, 98); x += d.Width + 1; }
        x = 4;
        foreach (var id in new[] { "rock_large_0", "rock_medium_0", "rock_small_0", "bush_0", "bush_1", "tall_grass_0", "flowers_0", "flowers_1", "mushrooms_0" })
        { if (!p.Documents.TryGetValue(id, out var d)) continue; Blit(sheet, W, H, Doc(p, id), d.Width, d.Height, x, 188 - d.Height); x += d.Width + 3; }
        if (p.Documents.TryGetValue("fallen_log_0", out var lg)) Blit(sheet, W, H, Doc(p, "fallen_log_0"), lg.Width, lg.Height, 160, 8);
        if (p.Documents.TryGetValue("stump_0", out var st)) Blit(sheet, W, H, Doc(p, "stump_0"), st.Width, st.Height, 200, 8);
        return sheet;
    }

    [Fact]
    public void RenderOurPiecesSheetBesideTheReferenceForTheUserToJudge()
    {
        using var s = Forest.NewProject(); Forest.Generate(s);
        var sheet = OurSheet(s.Project, out int w, out int h);
        string outDir = Path.Combine(TestSupport.RepoRoot, "tests", "golden", "out"); Directory.CreateDirectory(outDir);
        File.WriteAllBytes(Path.Combine(outDir, "forest_pieces_ours.png"), Previews.Render(sheet, w, h, null, 4, false));
    }

    private static (byte[] Rgba, int W, int H) LoadPng(string path)
    {
        using var bmp = SkiaSharp.SKBitmap.Decode(path); using var conv = bmp.Copy(SkiaSharp.SKColorType.Rgba8888);
        return (conv.Bytes.ToArray(), conv.Width, conv.Height);
    }

    /// <summary>Our version of the approved scene, with the same character standing in it.</summary>
    public static (byte[] Rgba, int W, int H) OurScene(Gridsmith.Core.Projects.ProjectSession s)
    {
        s.Execute(new CreateMapCommand(ReferenceScene.Build(s.Project, "forest_ground", "reference")));
        var body = BaseBodies.StandingRgba("male", "s");
        var r = MapRenderer.Render(s.Project, s.Project.Maps["reference"], 0, true, null, [new Actor(body, 16, 32, 8, 31, 216, 168)]);
        return (r.Rgba, r.W, r.H);
    }

    [Fact]
    public void OurReferenceSceneIsComparedWithTheApprovedOneByEyeAndByMeasurement()
    {
        using var s = Forest.NewProject(); Forest.Generate(s);
        var (ours, ow, oh) = OurScene(s);
        var (refPx, rw, rh) = LoadPng(Path.Combine(TestSupport.RepoRoot, "reference", "forest", "forest_1x.png"));
        int w = Math.Min(ow, rw), h = Math.Min(oh, rh);
        // side by side at 2x, ours on the left
        var both = new byte[(w * 2 + 8) * h * 4]; int bw = w * 2 + 8;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        { Array.Copy(ours, (y * ow + x) * 4, both, (y * bw + x) * 4, 4); Array.Copy(refPx, (y * rw + x) * 4, both, (y * bw + w + 8 + x) * 4, 4); }
        string outDir = Path.Combine(TestSupport.RepoRoot, "tests", "golden", "out");
        File.WriteAllBytes(Path.Combine(outDir, "forest_vs_reference.png"), Previews.Render(both, bw, h, null, 2, false));
        File.WriteAllBytes(Path.Combine(outDir, "forest_reference_scene.png"), Previews.Render(ours, ow, oh, null, 3, false));

        // measured: average colour in a 10 x 6 grid of blocks, and how much of the picture is ground-green
        double diff = 0; int blocks = 0;
        for (int by = 0; by < 6; by++) for (int bx = 0; bx < 10; bx++)
        {
            double[] a = new double[3], b = new double[3]; int n = 0;
            for (int y = by * h / 6; y < (by + 1) * h / 6; y++) for (int x = bx * w / 10; x < (bx + 1) * w / 10; x++)
            { for (int c = 0; c < 3; c++) { a[c] += ours[(y * ow + x) * 4 + c]; b[c] += refPx[(y * rw + x) * 4 + c]; } n++; }
            diff += Enumerable.Range(0, 3).Sum(c => Math.Abs(a[c] - b[c]) / n) / 3; blocks++;
        }
        double meanBlockDiff = diff / blocks;
        var refColours = new HashSet<int>(); for (int i = 0; i < rw * rh; i++) refColours.Add(refPx[i * 4] << 16 | refPx[i * 4 + 1] << 8 | refPx[i * 4 + 2]);
        int shared = 0; for (int i = 0; i < w * h; i++) if (refColours.Contains(ours[i * 4] << 16 | ours[i * 4 + 1] << 8 | ours[i * 4 + 2])) shared++;
        Console.WriteLine($"PARITY meanBlockDiff={meanBlockDiff:F1} sharedPalette={shared / (double)(w * h):P0} objects={s.Project.Maps["reference"].Objects.Count}");
        Assert.True(meanBlockDiff < 8, $"average colour per block differs from the approved scene by {meanBlockDiff:F1}");
        Assert.True(shared / (double)(w * h) > 0.9, "most pixels use colours the approved scene uses");
        var objs = s.Project.Maps["reference"].Objects;
        foreach (var (stem, min) in new[] { ("oak", 12), ("pine", 14), ("rock", 7), ("bush", 8), ("tall_grass", 20), ("flowers", 11), ("mushrooms", 3), ("lily_pads", 4), ("fallen_log", 1), ("stump", 1) })
            Assert.True(objs.Count(o => o.Asset.StartsWith(stem)) >= min, $"the scene needs at least {min} {stem} objects");
        File.WriteAllText(Path.Combine(outDir, "forest_parity.txt"), $"meanBlockDiff={meanBlockDiff:F1}{Environment.NewLine}sharedPalette={shared / (double)(w * h):P1}{Environment.NewLine}objects={s.Project.Maps["reference"].Objects.Count}{Environment.NewLine}");
    }
}

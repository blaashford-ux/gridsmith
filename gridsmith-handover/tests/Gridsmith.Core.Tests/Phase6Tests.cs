using System.Text.Json.Nodes;
using Gridsmith.Core.Api;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Export;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

public static class Forest
{
    public static BlueprintFile Blueprint() => TileJson.ReadBlueprint(File.ReadAllBytes(Path.Combine(TestSupport.RepoRoot, "examples", "forest.blueprint.json")));

    public static ProjectSession NewProject(string themeName = "forest_test")
    {
        var theme = themeName == "forest_test"
            ? GsJson.Read<ThemeFile>(File.ReadAllBytes(Path.Combine(TestSupport.RepoRoot, "examples", "forest-test.theme.json")), "theme", 1, "forest-test")
            : BundledThemes.Load(themeName);
        return ProjectSession.CreateNew(TestSupport.TempDir("forest"), Project.Create("forest", "Forest", theme));
    }

    /// <summary>The whole set generated into a tileset, as "Create a complete outdoor forest tileset" does.</summary>
    public static (BlueprintFile Bp, ProjectCommandResult Res) Generate(ProjectSession s, string tilesetId = "forest_ground", BlueprintChanges? changes = null)
    {
        var bp = Blueprint(); s.Execute(new SaveBlueprintCommand(bp, true));
        var eff = BlueprintGenerator.Effective(bp, changes);
        var (res, cmd) = BlueprintGenerator.Generate(s.Project, eff, tilesetId, null, false, 0, CancellationToken.None, null);
        if (cmd != null) s.Execute(cmd);
        return (eff, res);
    }
}

public class ForestSetTests
{
    [Fact]
    public void GenerateAndRenderTheSampleMapForTheUserToJudge()
    {
        using var s = Forest.NewProject();
        var (bp, res) = Forest.Generate(s);
        Assert.Empty(res.Failed);
        var map = SampleMapBuilder.Build(s.Project, "forest_ground", "sample", 30, 17, 4);
        s.Execute(new CreateMapCommand(map));
        var r = MapRenderer.Render(s.Project, s.Project.Maps["sample"]);
        string outDir = Path.Combine(TestSupport.RepoRoot, "tests", "golden", "out"); Directory.CreateDirectory(outDir);
        File.WriteAllBytes(Path.Combine(outDir, "forest_sample_map.png"), Previews.Render(r.Rgba, r.W, r.H, null, 2, false));
        var docs = s.Project.Documents.Values.Where(d => d.Def.Kind == "map_object").Take(40).ToList();
        File.WriteAllBytes(Path.Combine(outDir, "forest_objects.png"), Previews.ContactSheet(s.Project, docs, 8));
        File.WriteAllBytes(Path.Combine(outDir, "forest_tileset.png"), TilesetSheet(s.Project, "forest_ground"));
        Assert.True(r.W == 480 && r.H == 272);
    }

    public static byte[] TilesetSheet(Project p, string id)
    {
        var d = p.Documents[id]; int cols = 24, rows = (d.FrameCount + cols - 1) / cols, T = d.Width;
        var sheet = new byte[cols * T * rows * T * 4];
        for (int f = 0; f < d.FrameCount; f++)
        {
            var rgba = Compositor.Render(d, f, p.Theme, null, p); int ox = (f % cols) * T, oy = (f / cols) * T;
            for (int y = 0; y < T; y++) Buffer.BlockCopy(rgba, y * T * 4, sheet, ((oy + y) * cols * T + ox) * 4, T * 4);
        }
        return Previews.Render(sheet, cols * T, rows * T, null, 3, false);
    }
}

public class ForestPhaserTests
{
    private static (string Out, int Code) Node(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("node", string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))) { WorkingDirectory = Path.Combine(TestSupport.RepoRoot, "loader"), RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = System.Diagnostics.Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        if (!p.WaitForExit(180000)) { p.Kill(); throw new TimeoutException(o); }
        return (o, p.ExitCode);
    }

    private static JsonNode Last(string o) => JsonNode.Parse(o.Split('\n').Last(l => l.TrimStart().StartsWith("{")))!;

    [Fact]
    public void TheSampleForestMapRunsInPhaserAndMatchesTheAppsOwnRender()
    {
        using var s = Forest.NewProject(); Forest.Generate(s);
        s.Execute(new CreateMapCommand(SampleMapBuilder.Build(s.Project, "forest_ground", "sample", 30, 17, 4)));
        string game = TestSupport.TempDir("phmap"); s.Execute(new SetProjectInfoCommand(i => i.GameFolder = game, "Link"));
        PackPublisher.Publish(s, null);
        string root = PackPublisher.PackRoot(game); string shot = Path.Combine(TestSupport.TempDir("shot"), "map.png");
        var (o, code) = Node("test/run-phaser.mjs", "--mode", "map", "--pack", root, "--asset", "sample", "--w", "480", "--h", "272", "--objects", "0", "--still", "1", "--shot", shot);
        Assert.True(code == 0, o);
        var r = Last(o); Assert.True(r["ok"]!.GetValue<bool>());
        var layers = r["map"]!["layers"]!.AsArray().Select(x => x!.GetValue<string>()).ToList();
        Assert.Contains("ground", layers); Assert.Contains("collision", layers); Assert.Contains("walls", layers);
        Assert.Contains(layers, l => l.StartsWith("terrain_dirt_path")); Assert.Contains(layers, l => l.StartsWith("terrain_shallow_water"));

        // the same picture: Phaser's tile layers against Gridsmith's renderer, pixel for pixel
        var expected = MapRenderer.Render(s.Project, s.Project.Maps["sample"], 0, objects: false);
        using var bmp = SkiaSharp.SKBitmap.Decode(shot); Assert.Equal((480, 272), (bmp.Width, bmp.Height));
        int diff = 0; var rgba = new byte[480 * 272 * 4];
        for (int y = 0; y < 272; y++) for (int x = 0; x < 480; x++)
        {
            var c = bmp.GetPixel(x, y); int i = (y * 480 + x) * 4;
            // transparent areas show the black background
            int er = expected.Rgba[i + 3] == 0 ? 0 : expected.Rgba[i], eg = expected.Rgba[i + 3] == 0 ? 0 : expected.Rgba[i + 1], eb = expected.Rgba[i + 3] == 0 ? 0 : expected.Rgba[i + 2];
            if (Math.Abs(c.Red - er) > 2 || Math.Abs(c.Green - eg) > 2 || Math.Abs(c.Blue - eb) > 2) diff++;
        }
        Console.WriteLine($"Phaser vs renderer: {diff} of {480 * 272} pixels differ");
        Assert.True(diff < 480 * 272 * 0.002, $"{diff} pixels differ between Phaser and the app's own render");

        // objects, markers and collision come through
        var (o2, c2) = Node("test/run-phaser.mjs", "--mode", "map", "--pack", root, "--asset", "sample", "--w", "480", "--h", "272", "--objects", "1", "--still", "1");
        Assert.True(c2 == 0, o2);
        var r2 = Last(o2)["map"]!;
        Assert.Equal(s.Project.Maps["sample"].Objects.Count, r2["objects"]!.GetValue<int>());
        Assert.Contains(r2["markers"]!.AsArray(), mk => mk!["type"]!.GetValue<string>() == "spawn");
        Assert.True(r2["collisionRects"]!.GetValue<int>() > 5, "collision rects: " + r2.ToJsonString()); Assert.True(r2["blockedCells"]!.GetValue<int>() > 5, "blocked cells: " + r2.ToJsonString());
    }
}

public class ForestChecksTests
{
    public static IEnumerable<object[]> Themes() => [["forest_test"], ["db32"], ["megadrive"]];

    [Theory, MemberData(nameof(Themes))]
    public void TheWholeBlueprintIsGeneratedAndPassesItsChecks(string theme)
    {
        using var s = Forest.NewProject(theme);
        var (bp, res) = Forest.Generate(s);
        Assert.Empty(res.Failed);
        int expected = bp.Groups.Sum(g => g.Items.Count);
        Assert.Equal(expected, res.Created.Count);
        var probs = BlueprintGenerator.Check(s.Project, bp, "forest_ground", bp.Checks);
        foreach (var p in probs) Console.WriteLine($"[{theme}] {p.Check}: {p.Item}: {p.Detail}");
        Assert.Empty(probs.Where(p => p.Check != "material_contrast"));
    }
}

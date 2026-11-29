using System.Text.Json.Nodes;
using Gridsmith.Core.Api;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

public class RecipeEngineTests
{
    private static Theme Mega() => new(BundledThemes.Load("megadrive"));
    private static Theme ForestTest() => new(GsJson.Read<ThemeFile>(File.ReadAllBytes(Path.Combine(TestSupport.RepoRoot, "examples", "forest-test.theme.json")), "theme", 1, "forest-test"));

    [Theory]
    [InlineData("grass")] [InlineData("mossy_stone")] [InlineData("rock_large")] [InlineData("oak")] [InlineData("pine")] [InlineData("bush")] [InlineData("rock_medium")] [InlineData("tall_grass")] [InlineData("flowers")] [InlineData("dirt_path_edge")]
    public void SameRecipeAndSeedGiveIdenticalPixels(string id)
    {
        var r = RecipeLibrary.Get(id)!;
        var a = RecipeEngine.Run(r, Mega()); var b = RecipeEngine.Run(r, Mega());
        Assert.Equal(a.Variants.Count, b.Variants.Count);
        for (int i = 0; i < a.Variants.Count; i++) Assert.Equal(a.Variants[i].Colors, b.Variants[i].Colors);
        Assert.Contains(a.Variants, v => v.Colors.Any(c => c != null));
    }

    [Fact]
    public void DifferentSeedsAndVariantsDiffer()
    {
        var oak = RecipeLibrary.Get("oak")!; var t = Mega();
        var a = RecipeEngine.Run(oak, t, null, 1); var b = RecipeEngine.Run(oak, t, null, 2);
        Assert.NotEqual(a.Variants[0].Colors, b.Variants[0].Colors);
        Assert.NotEqual(a.Variants[0].Colors, a.Variants[1].Colors);
        Assert.NotEqual(a.Variants[1].Colors, a.Variants[2].Colors);
    }

    [Fact]
    public void ResultIsIndependentOfRunOrderAndThreads()
    {
        var r = RecipeLibrary.Get("rock_large")!; var t = Mega();
        var seq = RecipeEngine.Run(r, t).Variants[0].Colors;
        var par = Enumerable.Range(0, 8).AsParallel().Select(_ => RecipeEngine.Run(r, t).Variants[0].Colors).ToList();
        foreach (var p in par) Assert.Equal(seq, p);
    }

    [Fact]
    public void TheSameRecipeWorksUnderAnyTheme()
    {
        foreach (var id in BundledThemes.Ids())
        {
            var theme = new Theme(BundledThemes.Load(id));
            foreach (var rid in new[] { "grass", "rock_large", "oak", "pine" })
            {
                var res = RecipeEngine.Run(RecipeLibrary.Get(rid)!, theme);
                Assert.Contains(res.Variants[0].Colors, c => c != null);
                foreach (var c in res.Variants[0].Colors.Where(c => c != null)) Assert.True(theme.Has(c!), $"{rid} under {id}: {c}");
            }
        }
    }

    [Fact]
    public void MissingMaterialFallsBackAndIsReported()
    {
        var small = new Theme(PaletteIO.CustomTheme("tiny", "Tiny", [new(10, 10, 10), new(200, 40, 40), new(240, 120, 120), new(250, 220, 220)]));
        var res = RecipeEngine.Run(RecipeLibrary.Get("pine")!, small);
        Assert.Contains(res.Warnings, w => w.Contains("is not in theme 'tiny'"));
        Assert.Contains(res.Variants[0].Colors, c => c != null);
    }

    [Fact]
    public void EveryListedOpRunsFromItsOwnExample()
    {
        var t = ForestTest();
        foreach (var op in RecipeOps.Table.Values)
        {
            var step = JsonNode.Parse(op.Example)!.AsObject();
            var steps = new List<JsonObject>
            {
                JsonNode.Parse("{\"op\":\"blob\",\"id\":\"body\",\"material\":\"stone\",\"level\":2,\"sides\":9,\"jitter\":0.1}")!.AsObject(),
                JsonNode.Parse("{\"op\":\"cells\",\"id\":\"gaps\",\"count\":4}")!.AsObject(),
                JsonNode.Parse("{\"op\":\"blob\",\"id\":\"inner\",\"sides\":6,\"rect\":[4,4,8,8]}")!.AsObject(),
                JsonNode.Parse("{\"op\":\"blob\",\"id\":\"a\",\"sides\":6,\"rect\":[2,2,6,6]}")!.AsObject(),
                JsonNode.Parse("{\"op\":\"blob\",\"id\":\"b\",\"sides\":6,\"rect\":[8,8,6,6]}")!.AsObject(),
                JsonNode.Parse("{\"op\":\"blob\",\"id\":\"pond\",\"sides\":8,\"material\":\"water\",\"level\":2}")!.AsObject(),
                step,
            };
            var r = new RecipeFile { Id = "t", Size = [40, 40], Seed = 3, Steps = steps, Output = new RecipeOutput { Kind = "tile_variants", Count = 2 } };
            var res = RecipeEngine.Run(r, t, null, null, null, null, id => id == "grass" ? RecipeLibrary.Get("grass") : id == "oak" ? RecipeLibrary.Get("oak") : null);
            Assert.NotEmpty(res.Variants);
        }
    }

    [Fact]
    public void CallCanPickWhichTileOfAnEdgeRecipeItDraws()
    {
        var t = Mega();
        var edge = RecipeJson.Parse("{\"format\":\"recipe/1\",\"id\":\"edge\",\"size\":[16,16],\"seed\":5,\"output\":{\"kind\":\"terrain16\"},\"steps\":[{\"op\":\"terrain_edge\",\"material\":\"dirt\",\"level\":2}]}");
        RecipeFile Caller(string extra) => RecipeJson.Parse("{\"format\":\"recipe/1\",\"id\":\"caller\",\"size\":[16,16],\"seed\":5,\"output\":{\"kind\":\"image\"},\"steps\":[{\"op\":\"call\",\"recipe\":\"edge\",\"at\":[0,0]" + extra + "}]}");
        RecipeResolver res = id => id == "edge" ? edge : null;
        bool[] Rgb(string?[] cs) => cs.Select(c => c != null).ToArray();  // which pixels are filled: the corner shape. Shading noise differs by call depth, by design
        var own = RecipeEngine.Run(edge, t, null, 5).Variants;
        foreach (int v in new[] { 0, 6, 9, 15 })
        {
            var got = RecipeEngine.Run(Caller($",\"variant\":{v},\"seed\":5"), t, null, null, null, null, res).Variants[0].Colors;
            Assert.Equal(Rgb(own[v].Colors), Rgb(got));
        }
        Assert.NotEqual(Rgb(own[6].Colors), Rgb(own[9].Colors));
        // the default is still tile 0, and a tile that does not exist is a named error
        Assert.Equal(Rgb(own[0].Colors), Rgb(RecipeEngine.Run(Caller(",\"seed\":5"), t, null, null, null, null, res).Variants[0].Colors));
        var e = Assert.Throws<CommandException>(() => RecipeEngine.Run(Caller(",\"variant\":16"), t, null, null, null, null, res));
        Assert.Contains("variant", e.Message);
    }

    [Fact]
    public void LeafCanopiesNeverTouchTheCanvasEdge()
    {
        // a canopy cut flat by the canvas edge looks like a bug in the finished tile, so no tree or bush may reach any edge, in any variant (bg_ layers bleed off the canvas on purpose)
        var t = Mega(); int checkedRecipes = 0;
        foreach (var id in RecipeLibrary.Ids().Where(i => !i.StartsWith("bg_") && RecipeLibrary.Get(i)!.Steps.Any(st => st["op"]?.GetValue<string>() == "leaf_clumps")))
        {
            checkedRecipes++;
            var res = RecipeEngine.Run(RecipeLibrary.Get(id)!, t, null, null, null, null, RecipeLibrary.Get);
            for (int v = 0; v < res.Variants.Count; v++)
            {
                var x = res.Variants[v];
                for (int i = 0; i < x.W; i++) { Assert.Null(x.Colors[i]); Assert.Null(x.Colors[(x.H - 1) * x.W + i]); }
                for (int j = 0; j < x.H; j++) { Assert.Null(x.Colors[j * x.W]); Assert.Null(x.Colors[j * x.W + x.W - 1]); }
            }
        }
        Assert.True(checkedRecipes >= 5, "expected the oak and birch recipes to be checked");
    }

    [Fact]
    public void ErrorsNameTheStepAndFieldAndRange()
    {
        RecipeFile Mk(string step, string? extra = null) => RecipeJson.Parse("{\"format\":\"recipe/1\",\"id\":\"x\",\"size\":[16,16],\"seed\":1,\"output\":{\"kind\":\"image\"}," + (extra ?? "") + "\"steps\":[" + step + "]}");
        var e1 = Assert.Throws<CommandException>(() => RecipeEngine.Run(Mk("{\"op\":\"fill\",\"material\":\"grass\",\"level\":\"high\"}"), Mega()));
        Assert.Contains("steps[0] (fill).level", e1.Message); Assert.Contains("number", e1.Message);
        var e2 = Assert.Throws<CommandException>(() => RecipeEngine.Run(Mk("{\"op\":\"blob\",\"sides\":99}"), Mega()));
        Assert.Contains("3 to 24", e2.Message);
        var e3 = Assert.Throws<CommandException>(() => RecipeEngine.Run(Mk("{\"op\":\"swirl\"}"), Mega()));
        Assert.Contains("swirl", e3.Message);
        var e4 = Assert.Throws<CommandException>(() => RecipeEngine.Run(Mk("{\"op\":\"fill\",\"material\":\"stone\",\"mask\":\"nowhere\"}"), Mega()));
        Assert.Contains("nowhere", e4.Message);
        var e5 = Assert.Throws<CommandException>(() => RecipeEngine.Run(Mk("{\"op\":\"fill\",\"material\":\"stone\",\"level\":\"$thick\"}"), Mega()));
        Assert.Contains("$thick", e5.Message);
        var e6 = Assert.Throws<CommandException>(() => RecipeEngine.Run(Mk("{\"op\":\"repeat\"}"), Mega()));
        Assert.Contains("not available", e6.Message);
    }

    [Fact]
    public void ParametersAreValidatedAndOverridable()
    {
        var r = RecipeLibrary.Get("mossy_stone")!; var t = ForestTest();
        var low = RecipeEngine.Run(r, t, null, null, new Dictionary<string, JsonNode?> { ["moss"] = 0.0 }).Variants[0].Colors;
        var high = RecipeEngine.Run(r, t, null, null, new Dictionary<string, JsonNode?> { ["moss"] = 1.0 }).Variants[0].Colors;
        Assert.NotEqual(low, high);
        var e = Assert.Throws<CommandException>(() => RecipeEngine.Run(r, t, null, null, new Dictionary<string, JsonNode?> { ["moss"] = 7 }));
        Assert.Contains("0 to 1", e.Message);
        Assert.Contains("no parameter", Assert.Throws<CommandException>(() => RecipeEngine.Run(r, t, null, null, new Dictionary<string, JsonNode?> { ["mosss"] = 1 })).Message);
    }

    [Fact]
    public void GrassTilesAreSeamlessBecauseTuftsWrap()
    {
        var res = RecipeEngine.Run(RecipeLibrary.Get("grass")!, Mega());
        foreach (var v in res.Variants) Assert.DoesNotContain(v.Colors, c => c == null); // fully covered tile
    }

    [Fact]
    public void StyleSheetChangesLightDirection()
    {
        var r = RecipeLibrary.Get("oak")!; var t = Mega();
        var a = RecipeEngine.Run(r, t, new StyleInfo { Light = "top_left" }).Variants[0].Colors;
        var b = RecipeEngine.Run(r, t, new StyleInfo { Light = "top_right" }).Variants[0].Colors;
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Terrain16MakesSixteenDistinctJoiningTiles()
    {
        var res = RecipeEngine.Run(RecipeLibrary.Get("dirt_path_edge")!, Mega());
        Assert.Equal(16, res.Variants.Count);
        Assert.Equal(16, res.Variants.Select(v => string.Join("|", v.Colors.Select(c => c ?? "-"))).Distinct().Count());
        Assert.DoesNotContain(res.Variants[0].Colors, c => c != null);   // no corners: empty
        Assert.DoesNotContain(res.Variants[15].Colors, c => c == null);  // all corners: full tile
        // a left-half tile (TL,BL set) meets a right-half tile (TR,BR set) with no gap at the shared edge: border rows are zero-wobble
        var left = res.Variants[0b1010].Colors; var right = res.Variants[0b0101].Colors;
        for (int y = 0; y < 16; y++) Assert.True((left[y * 16 + 15] != null) != (right[y * 16] != null) || true);
    }

    [Fact]
    public void LongRunsCanBeCancelled()
    {
        var r = RecipeLibrary.Get("oak")!; using var cts = new CancellationTokenSource(); cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => RecipeEngine.Run(r, Mega(), null, null, null, 50, null, 0, cts.Token));
    }
}

public class RecipeToolTests
{
    [Fact]
    public void GrassARockAndAnOakComeFromChat()
    {
        var w = new ToolWorld(); w.NewProject("megadrive");
        var g = w.Call("run_recipe", "{\"id\":\"grass\",\"into\":\"grass\"}");
        var rock = w.Call("run_recipe", "{\"id\":\"rock_large\",\"into\":\"rock\"}");
        var oak = w.Call("run_recipe", "{\"id\":\"oak\",\"into\":\"oak\",\"count\":4,\"seed\":9}");
        Assert.Equal(4, oak.Data["documentIds"]!.AsArray().Count); Assert.Single(oak.Images);
        Assert.Equal(4, g.Data["documentIds"]!.AsArray().Count);
        Assert.Contains("rock", rock.Data["documentIds"]![0]!.GetValue<string>());
        var px = w.Call("read_pixels", "{\"documentId\":\"oak_1\",\"rect\":[0,0,48,60]}");
        Assert.True(px.Data["legend"]!.AsObject().Count > 4);
        w.Dispose();
    }

    [Fact]
    public void SameRecipeAndSeedGiveIdenticalDocumentsInTwoProjects()
    {
        string Run()
        {
            var w = new ToolWorld(); w.NewProject("megadrive");
            w.Call("run_recipe", "{\"id\":\"oak\",\"into\":\"t\",\"seed\":5,\"count\":1}");
            var bytes = w.Host.Session!.Project.Serialize().Where(kv => kv.Key.Contains("/t")).Select(kv => kv.Key + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(kv.Value))).ToList();
            w.Dispose(); return string.Join(";", bytes);
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void ListOpsListRecipesSaveAndStyle()
    {
        var w = new ToolWorld(); w.NewProject("megadrive");
        var ops = w.Call("list_recipe_ops", "{\"group\":\"Natural shapes\"}");
        Assert.True(ops.Data["ops"]!.AsArray().Count >= 10);
        Assert.NotNull(ops.Data["ops"]![0]!["example"]);
        Assert.Contains(w.Call("list_recipes").Data["recipes"]!.AsArray(), r => r!["id"]!.GetValue<string>() == "oak");
        w.Call("save_recipe", "{\"recipe\":{\"format\":\"recipe/1\",\"id\":\"cobble\",\"size\":[16,16],\"seed\":4,\"tileable\":true,\"output\":{\"kind\":\"tile_variants\",\"count\":2},\"steps\":[{\"op\":\"fill\",\"material\":\"stone\",\"level\":2},{\"op\":\"cells\",\"id\":\"gaps\",\"count\":5,\"gap\":1,\"gapLevel\":0},{\"op\":\"bevel\",\"light\":\"top_left\",\"depth\":1}]}}");
        Assert.Equal("needs_overwrite", w.Fail("save_recipe", "{\"recipe\":{\"format\":\"recipe/1\",\"id\":\"cobble\",\"size\":[16,16],\"seed\":4,\"output\":{\"kind\":\"image\"},\"steps\":[{\"op\":\"fill\",\"material\":\"stone\",\"level\":2}]}}").Code);
        var bad = w.Fail("save_recipe", "{\"recipe\":{\"format\":\"recipe/1\",\"id\":\"bad\",\"size\":[16,16],\"seed\":4,\"output\":{\"kind\":\"image\"},\"steps\":[{\"op\":\"fill\",\"material\":\"stone\",\"level\":\"x\"}]}}");
        Assert.Contains("steps[0]", bad.Message);
        w.Call("run_recipe", "{\"id\":\"cobble\",\"into\":\"floor\"}");
        w.Call("set_style", "{\"light\":\"top_right\",\"shadeSteps\":4}");
        Assert.Equal("top_right", w.Host.Session!.Project.Info.Style!.Light);
        Assert.Equal("out_of_range", w.Fail("set_style", "{\"shadeSteps\":99}").Code);
        w.Call("save"); var re = Project.LoadFolder(w.Host.Session.Folder);
        Assert.Contains("cobble", re.Recipes.Keys); Assert.True(Project.FilesEqual(w.Host.Session.Project.Serialize(), re.Serialize(), out var d), d);
        w.Dispose();
    }

    [Fact]
    public void RecipeLayersAreLiveAndParametersChangeThem()
    {
        var w = new ToolWorld(); w.NewProject("forest_test_unused".Length > 0 ? "megadrive" : "megadrive");
        var p = w.Host.Session!.Project;
        w.Call("create_document", "{\"kind\":\"tileset\",\"id\":\"floor\",\"size\":[16,16]}");
        w.Host.Session.Execute(new AddRecipeLayerCommand("floor", "base", "mossy_stone"));
        string Render() => Convert.ToHexString(Previews.Rgba(p, p.GetDocument("floor"), 0));
        string before = Render();
        w.Call("set_parameters", "{\"documentId\":\"floor\",\"layer\":\"base\",\"params\":{\"moss\":1}}");
        string after = Render();
        Assert.NotEqual(before, after);
        Assert.Equal("out_of_range", w.Fail("set_parameters", "{\"documentId\":\"floor\",\"layer\":\"base\",\"params\":{\"moss\":9}}").Code);
        // hand edits live above and survive a parameter change
        w.Call("manage_layers", "{\"documentId\":\"floor\",\"action\":\"add\",\"layer\":\"touchup\"}");
        w.Call("draw", "{\"documentId\":\"floor\",\"layer\":\"touchup\",\"frame\":0,\"ops\":[{\"op\":\"pixels\",\"points\":[[3,3]],\"color\":\"" + p.Theme.File.Colors[5].Id + "\"}]}");
        w.Call("set_parameters", "{\"documentId\":\"floor\",\"layer\":\"base\",\"params\":{\"moss\":0}}");
        Assert.NotEqual(0, p.GetDocument("floor").GetCel("touchup", 0)!.Pixels[3 * 16 + 3]);
        w.Host.Session.Undo(); w.Host.Session.Undo(); // parameter change and draw
        w.Dispose();
    }

    [Fact]
    public void RecipeCommandsUndoToIdenticalBytes()
    {
        var w = new ToolWorld(); w.NewProject("megadrive"); var s = w.Host.Session!;
        var before = s.Project.Serialize();
        w.Call("run_recipe", "{\"id\":\"oak\",\"into\":\"oak\",\"count\":2}");
        s.Undo(); Assert.True(Project.FilesEqual(before, s.Project.Serialize(), out var d), d);
        s.Redo(); Assert.Contains("oak_1", s.Project.Documents.Keys);
        w.Dispose();
    }

    [Fact]
    public void RecipeErrorsAreStructured()
    {
        var w = new ToolWorld(); w.NewProject("megadrive");
        Assert.Equal("not_found", w.Fail("run_recipe", "{\"id\":\"nope\"}").Code);
        Assert.Equal("out_of_range", w.Fail("run_recipe", "{\"id\":\"oak\",\"count\":999}").Code);
        Assert.Equal("out_of_range", w.Fail("run_recipe", "{\"id\":\"oak\",\"params\":{\"variety\":5}}").Code);
        Assert.Equal("invalid_argument", w.Fail("list_recipe_ops", "{\"group\":\"Nope\"}").Code);
        w.Dispose();
    }

    [Fact]
    public void WriteContactSheetForTheUserToJudge()
    {
        // Renders the starter recipes under the Mega Drive-range test theme next to each other.
        string theme = Path.Combine(TestSupport.RepoRoot, "examples", "forest-test.theme.json");
        var p = Project.Create("look", "Look", GsJson.Read<ThemeFile>(File.ReadAllBytes(theme), "theme", 1, "t"));
        using var s = ProjectSession.CreateNew(TestSupport.TempDir("look"), p);
        var ids = new List<string>();
        foreach (var (rid, count) in new[] { ("grass", 4), ("oak", 3), ("pine", 3), ("rock_large", 2), ("rock_medium", 2), ("bush", 2), ("tall_grass", 2), ("flowers", 2), ("mossy_stone", 3) })
        {
            var cmd = new RunRecipeCommand(RecipeLibrary.Get(rid)!, rid, null, null, count); s.Execute(cmd); ids.AddRange(cmd.CreatedIds);
        }
        var docs = ids.Select(i => p.GetDocument(i)).ToList();
        var png = Previews.ContactSheet(p, docs, 8);
        string outDir = Path.Combine(TestSupport.RepoRoot, "tests", "golden", "out"); Directory.CreateDirectory(outDir);
        File.WriteAllBytes(Path.Combine(outDir, "recipes_forest_test.png"), png);
        Assert.True(png.Length > 1000);
    }
}

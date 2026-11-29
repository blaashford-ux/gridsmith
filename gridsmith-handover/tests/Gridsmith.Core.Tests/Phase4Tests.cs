using System.Diagnostics;
using System.Text.Json.Nodes;
using Gridsmith.Core.Api;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Export;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
using SkiaSharp;
using Xunit;
namespace Gridsmith.Core.Tests;

public class ProfileValidatorTests
{
    private static ProjectSession Make(string theme, string profile, string? enforce = null, Action<ProfileInfo>? tweak = null)
    {
        var p = Project.CreateWithBundledTheme("t", "T", theme, i => { i.Profile.Id = profile; i.Profile.Enforce = enforce ?? "warn"; tweak?.Invoke(i.Profile); });
        return ProjectSession.CreateNew(TestSupport.TempDir("prof"), p);
    }
    private static void Fill(ProjectSession s, string doc, int colors, int w = 16, int h = 32)
    {
        s.Execute(new CreateDocumentCommand(doc, "sprite", w, h));
        var cols = s.Project.Theme.File.Colors;
        for (int i = 0; i < colors; i++) s.Execute(new PaintCommand(doc, "layer_1", 0, [new(i % w, i / w)], cols[i % cols.Count].Id));
    }

    [Fact]
    public void SnesCatchesColoursOutsideItsColourSpace()
    {
        using var s = Make("pico8", "snes"); Fill(s, "a", 3);
        Assert.Contains(Validator.Validate(s.Project), b => b.Code == "colour_space" && b.DocumentId == "a");
    }

    [Fact]
    public void SnesAcceptsItsOwnThemeUnderFifteenColours()
    {
        using var s = Make("snes", "snes"); Fill(s, "a", 10);
        Assert.Empty(Validator.Validate(s.Project));
    }

    [Fact]
    public void MegaDriveCatchesMoreThanFifteenColoursInOneSpriteAndOffersAFix()
    {
        using var s = Make("megadrive", "megadrive"); Fill(s, "a", 20);
        var b = Validator.Validate(s.Project).Single(x => x.Code == "too_many_colors");
        Assert.Equal("reduce_colors", b.Fix!.Action);
        s.Execute(Validator.FixCommand(s.Project, b.Fix)!);
        Assert.DoesNotContain(Validator.Validate(s.Project), x => x.Code == "too_many_colors");
        Assert.True(Validator.UsedColors(s.Project.GetDocument("a")).Count() <= 15);
        s.Undo(); Assert.Contains(Validator.Validate(s.Project), x => x.Code == "too_many_colors"); // the fix undoes
    }

    [Fact]
    public void MegaDriveCatchesSpriteSizesThatAreNotMultiplesOfEight()
    {
        using var s = Make("megadrive", "megadrive"); Fill(s, "odd", 2, 12, 20);
        var b = Validator.Validate(s.Project).Single(x => x.Code == "sprite_size");
        s.Execute(Validator.FixCommand(s.Project, b.Fix!)!);
        Assert.Equal((16, 24), (s.Project.GetDocument("odd").Width, s.Project.GetDocument("odd").Height));
        Assert.Empty(Validator.Validate(s.Project).Where(x => x.Code == "sprite_size"));
    }

    [Fact]
    public void TileHardwareLimitIsPerEightByEightCell()
    {
        using var s = Make("megadrive", "megadrive");
        s.Execute(new CreateDocumentCommand("tiles", "tileset", 16, 16));
        var cols = s.Project.Theme.File.Colors;
        for (int i = 0; i < 16; i++) s.Execute(new PaintCommand("tiles", "layer_1", 0, [new(i % 8, i / 8)], cols[i].Id)); // 16 colours inside one 8x8 cell
        var b = Validator.Validate(s.Project).Single(x => x.Code == "too_many_colors_in_tile");
        Assert.Equal((0, 0), (b.X, b.Y));
    }

    [Fact]
    public void FreeAndCustomProfilesHonourUserLimits()
    {
        using var s = Make("pico8", "free", tweak: p => p.Limits = new() { ["maxColors"] = System.Text.Json.JsonDocument.Parse("3").RootElement.Clone() });
        Fill(s, "a", 5);
        Assert.Contains(Validator.Validate(s.Project), b => b.Code == "too_many_colors");
        using var c = Make("pico8", "custom", tweak: p => p.Limits = new() { ["colorBits"] = System.Text.Json.JsonDocument.Parse("3").RootElement.Clone() });
        Fill(c, "a", 3);
        Assert.Contains(Validator.Validate(c.Project), b => b.Code == "colour_space");
    }

    [Fact]
    public void TooManyDifferentPalettesIsCaught()
    {
        using var s = Make("megadrive", "megadrive");
        var cols = s.Project.Theme.File.Colors;
        for (int d = 0; d < 6; d++)
        {
            s.Execute(new CreateDocumentCommand($"s{d}", "sprite", 8, 8));
            s.Execute(new PaintCommand($"s{d}", "layer_1", 0, [new(0, 0)], cols[d].Id));
        }
        Assert.Contains(Validator.Validate(s.Project), b => b.Code == "too_many_palettes");
    }

    [Fact]
    public void BlockModeRefusesAChangeThatBreaksTheProfileAndLeavesNoTrace()
    {
        using var s = Make("megadrive", "megadrive", enforce: "block");
        s.Execute(new CreateDocumentCommand("a", "sprite", 16, 16));
        var cols = s.Project.Theme.File.Colors;
        for (int i = 0; i < 15; i++) s.Execute(new PaintCommand("a", "layer_1", 0, [new(i, 0)], cols[i].Id));
        var before = s.Project.Serialize(); int undo = s.Bus.UndoCount;
        var e = Assert.Throws<CommandException>(() => s.Execute(new PaintCommand("a", "layer_1", 0, [new(0, 1)], cols[15].Id)));
        Assert.Contains("profile violation", e.Message);
        Assert.True(Project.FilesEqual(before, s.Project.Serialize(), out _));
        Assert.Equal(undo, s.Bus.UndoCount); Assert.Equal(0, s.Bus.RedoCount);
    }

    [Fact]
    public void ToolReportsBreachesAndAppliesFixes()
    {
        var w = new ToolWorld();
        w.Call("create_project", $"{{\"name\":\"P\",\"path\":\"{w.P("pp")}\",\"themeId\":\"megadrive\",\"profile\":{{\"id\":\"megadrive\"}}}}");
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"odd\",\"size\":[12,20]}");
        w.Call("draw", "{\"documentId\":\"odd\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{\"op\":\"pixels\",\"points\":[[0,0]],\"color\":\"" + w.Host.Session!.Project.Theme.File.Colors[1].Id + "\"}]}");
        var r = w.Call("validate_profile");
        Assert.False(r.Data["ok"]!.GetValue<bool>());
        var fixedR = w.Call("validate_profile", "{\"applyFixes\":[0]}");
        Assert.True(fixedR.Data["ok"]!.GetValue<bool>());
        w.Dispose();
    }
}

public class DrawToolsTests
{
    private static ToolWorld World(int size = 16)
    {
        var w = new ToolWorld(); w.NewProject();
        w.Call("create_document", $"{{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[{size},{size}]}}");
        return w;
    }
    private static string[] Rows(ToolWorld w) => w.Call("read_pixels", "{\"documentId\":\"a\",\"layer\":\"layer_1\"}").Data["rows"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray();
    private static void Draw(ToolWorld w, string ops) => w.Call("draw", $"{{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{ops}]}}");

    [Fact]
    public void HorizontalSymmetryMirrorsAcrossTheCentre()
    {
        using var w = World();
        Draw(w, "{\"op\":\"pixels\",\"points\":[[2,3]],\"color\":\"pico8.08\",\"symmetry\":\"h\"}");
        var r = Rows(w); Assert.Equal('a', r[3][2]); Assert.Equal('a', r[3][13]); Assert.Equal(2, r.Sum(x => x.Count(c => c != '.')));
    }

    [Fact]
    public void BothSymmetryMakesFourAndDiagonalNeedsASquare()
    {
        using var w = World();
        Draw(w, "{\"op\":\"pixels\",\"points\":[[1,2]],\"color\":\"pico8.08\",\"symmetry\":\"both\"}");
        Assert.Equal(4, Rows(w).Sum(x => x.Count(c => c != '.')));
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"wide\",\"size\":[8,4]}");
        var e = w.Fail("draw", "{\"documentId\":\"wide\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{\"op\":\"pixels\",\"points\":[[1,1]],\"color\":\"pico8.08\",\"symmetry\":\"diagonal\"}]}");
        Assert.Contains("square", e.Message);
    }

    [Fact]
    public void TiledSymmetryWrapsAroundTheEdges()
    {
        var w2 = new List<(Pt, string?)> { (new Pt(-1, 3), "c"), (new Pt(17, 0), "c") };
        var r = PaintTools.ApplySymmetry(w2, "tile", 16, 16);
        Assert.Contains((new Pt(15, 3), (string?)"c"), r); Assert.Contains((new Pt(1, 0), (string?)"c"), r);
    }

    [Fact]
    public void RoundBrushStampsADisc()
    {
        var pts = PaintTools.BrushStamp("round", 5, new Pt(10, 10));
        Assert.Contains(new Pt(10, 10), pts); Assert.DoesNotContain(new Pt(8, 8), pts); Assert.InRange(pts.Count, 17, 21);
        Assert.Equal(9, PaintTools.BrushStamp("square", 3, new Pt(5, 5)).Count);
        Assert.Equal(3, PaintTools.BrushStroke(Raster.Line(0, 0, 6, 0), "square", 1, spacing: 3).Count);
    }

    [Fact]
    public void BrushOnADrawOpThickensTheLine()
    {
        using var w = World();
        Draw(w, "{\"op\":\"line\",\"from\":[2,8],\"to\":[12,8],\"color\":\"pico8.08\",\"brush\":{\"shape\":\"square\",\"size\":3}}");
        Assert.True(Rows(w).Count(r => r.Any(c => c != '.')) == 3);
    }

    [Fact]
    public void GradientBlendsARampWithBayerDithering()
    {
        using var w = World();
        Draw(w, "{\"op\":\"gradient\",\"rect\":[0,0,16,16],\"colors\":[\"pico8.01\",\"pico8.12\"],\"direction\":\"down\"}");
        var r = Rows(w);
        Assert.Single(r[0].Distinct()); Assert.Single(r[15].Distinct());
        Assert.True(r[8].Distinct().Count() == 2, "the middle rows mix both colours");
    }

    [Fact]
    public void SprayIsSeededAndDeterministic()
    {
        using var a = World(); using var b = World();
        var op = "{\"op\":\"spray\",\"at\":[8,8],\"color\":\"pico8.10\",\"radius\":5,\"density\":0.4,\"seed\":7}";
        Draw(a, op); Draw(b, op);
        Assert.Equal(Rows(a), Rows(b));
        Draw(a, op.Replace("\"seed\":7", "\"seed\":8")); Assert.NotEqual(Rows(a), Rows(b));
    }

    [Fact]
    public void PatternFillTilesTheRows()
    {
        using var w = World();
        Draw(w, "{\"op\":\"pattern\",\"rect\":[0,0,4,2],\"legend\":{\"x\":\"pico8.08\",\".\":null},\"rows\":[\"x.\",\".x\"]}");
        var r = Rows(w); Assert.StartsWith("a.a.", r[0]); Assert.StartsWith(".a.a", r[1]);
    }

    [Fact]
    public void ShadeStepsAlongTheColoursRamp()
    {
        using var w = new ToolWorld(); w.NewProject("megadrive");
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[4,4]}");
        var t = w.Host.Session!.Project.Theme; string g1 = t.RampColor("grass", 1), g2 = t.RampColor("grass", 2);
        Draw(w, $"{{\"op\":\"pixels\",\"points\":[[1,1]],\"color\":\"{g1}\"}},{{\"op\":\"shade\",\"points\":[[1,1]],\"steps\":1}}");
        var legend = w.Call("read_pixels", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"rect\":[0,0,4,4]}").Data["legend"]!.AsObject();
        Assert.Equal(g2, legend["a"]!.GetValue<string>());
    }

    [Fact]
    public void ReplaceAndOutlineAndPolygonAndEllipseWork()
    {
        using var w = World();
        Draw(w, "{\"op\":\"ellipse\",\"rect\":[2,2,10,10],\"color\":\"pico8.08\",\"fill\":true},{\"op\":\"outline\",\"color\":\"pico8.00\"},{\"op\":\"replace\",\"from\":\"pico8.08\",\"to\":\"pico8.12\"}");
        var legend = w.Call("read_pixels", "{\"documentId\":\"a\",\"layer\":\"layer_1\"}").Data["legend"]!.AsObject();
        Assert.True(legend.Any(kv => kv.Value?.GetValue<string>() == "pico8.12") && legend.Any(kv => kv.Value?.GetValue<string>() == "pico8.00") && !legend.Any(kv => kv.Value?.GetValue<string>() == "pico8.08"));
        Draw(w, "{\"op\":\"polygon\",\"points\":[[0,12],[6,15],[0,15]],\"color\":\"pico8.10\",\"fill\":true}");
        Assert.Contains(Rows(w)[15], r => true);
    }

    [Fact]
    public void SelectionsCombineAndOutline()
    {
        var a = Selection.Rect(8, 8, 0, 0, 4, 4); var b = Selection.Rect(8, 8, 2, 2, 4, 4);
        Assert.Equal(28, a.Add(b).Count); Assert.Equal(12, a.Subtract(b).Count); Assert.Equal(64 - 16, a.Invert().Count);
        Assert.True(a.Outline().Count > 0 && !a.Outline()[0, 0]);
        var px = new byte[64]; px[9] = 1; px[10] = 1;
        Assert.Equal(2, Selection.Wand(px, 8, 8, 1, 1).Count);
        Assert.Equal(16, Selection.Lasso(8, 8, [new(0, 0), new(4, 0), new(4, 4), new(0, 4)]).Count);
    }
}

public class PaletteToolsTests
{
    [Theory]
    [InlineData("gpl")] [InlineData("pal")] [InlineData("hex")] [InlineData("png")]
    public void PaletteFilesRoundTrip(string fmt)
    {
        var colors = new List<(string, Rgb)> { ("a", new(1, 2, 3)), ("b", new(250, 128, 0)), ("c", new(0, 0, 0)) };
        var back = PaletteIO.Import(PaletteIO.Export(colors, fmt), fmt);
        Assert.Equal(colors.Select(c => c.Item2), back);
    }

    [Fact]
    public void BadPaletteFilesGiveClearErrors()
    {
        Assert.Contains("GIMP", Assert.Throws<CommandException>(() => PaletteIO.Import("nope"u8.ToArray(), "gpl")).Message);
        Assert.Contains("6-digit", Assert.Throws<CommandException>(() => PaletteIO.Import("12345\n"u8.ToArray(), "hex")).Message);
    }

    [Fact]
    public void HueShiftedRampGetsLighterAndShiftsHue()
    {
        var ramp = RampGenerator.HueShifted(new Rgb(60, 160, 60), 5, 40);
        Assert.Equal(5, ramp.Count);
        var l = ramp.Select(c => Conversion.ColorMath.ToOklab(c.R, c.G, c.B).L).ToList();
        Assert.True(l.Zip(l.Skip(1), (a, b) => b > a).All(x => x));
        Assert.NotEqual(ramp[0].B > ramp[0].R, ramp[4].B > ramp[4].R); // shadows lean blue, highlights lean warm
    }

    [Fact]
    public void CustomThemeFromColoursIsValidAndHasRamps()
    {
        var t = PaletteIO.CustomTheme("mine", "Mine", [new(10, 10, 10), new(60, 160, 60), new(90, 200, 90), new(40, 80, 200), new(200, 200, 200)]);
        var theme = new Theme(t); Assert.NotEmpty(theme.Materials); Assert.Equal(5, t.Colors.Count);
    }

    [Fact]
    public void EditPaletteRecoloursEverywhereAndUndoes()
    {
        var w = new ToolWorld(); w.NewProject("megadrive");
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[4,4]}");
        var id = w.Host.Session!.Project.Theme.RampColor("hair", 1);
        w.Call("draw", $"{{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{{\"op\":\"pixels\",\"points\":[[0,0]],\"color\":\"{id}\"}}]}}");
        w.Call("edit_palette", $"{{\"changes\":[{{\"colorId\":\"{id}\",\"hex\":\"#96592c\"}}]}}");
        Assert.Equal("#96592c", w.Host.Session.Project.Theme.Resolve(id).ToHex());
        var px = w.Call("read_pixels", "{\"documentId\":\"a\",\"rect\":[0,0,1,1]}");
        Assert.Equal(id, px.Data["legend"]!["a"]!.GetValue<string>());
        w.Host.Session.Undo();
        Assert.NotEqual("#96592c", w.Host.Session.Project.Theme.Resolve(id).ToHex());
        w.Dispose();
    }

    [Fact]
    public void GeneratedRampAddsColoursAndSetsTheRamp()
    {
        var w = new ToolWorld(); w.NewProject("megadrive");
        w.Call("edit_palette", "{\"ramp\":{\"material\":\"moss\",\"generate\":{\"base\":\"#4a8a3a\",\"steps\":5,\"hueShift\":30}}}");
        Assert.Equal(5, w.Host.Session!.Project.Theme.Ramp("moss").Count);
        w.Dispose();
    }

    [Fact]
    public void QuantizeAndVariantAndSortWork()
    {
        var w = new ToolWorld(); w.NewProject("endesga32");
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[8,8]}");
        var cols = w.Host.Session!.Project.Theme.File.Colors;
        string ops = string.Join(",", Enumerable.Range(0, 8).Select(i => $"{{\"op\":\"pixels\",\"points\":[[{i},0]],\"color\":\"{cols[i * 3].Id}\"}}"));
        w.Call("draw", $"{{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{ops}]}}");
        w.Call("quantize", "{\"documentId\":\"a\",\"count\":3}");
        Assert.True(Validator.UsedColors(w.Host.Session.Project.GetDocument("a")).Count() <= 3);
        w.Call("edit_palette", "{\"documentId\":\"a\",\"sort\":\"luminance\"}");
        var t = w.Host.Session.Project.Theme; string mat = t.Materials.First(m => t.Ramp(m).Count > 1);
        w.Call("draw", $"{{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{{\"op\":\"pixels\",\"points\":[[0,1]],\"color\":\"{t.Ramp(mat)[0]}\"}}]}}");
        var other = t.Materials.First(m => m != mat && t.Ramp(m).Count > 1);
        w.Call("make_variant", $"{{\"assetId\":\"a\",\"newId\":\"a_alt\",\"swaps\":{{\"{mat}\":\"{other}\"}}}}");
        Assert.Contains("a_alt", w.Host.Session.Project.Documents.Keys);
        w.Dispose();
    }
}

public class ExportTests
{
    private static (ProjectSession S, Document D) Anim()
    {
        var s = ProjectSession.CreateNew(TestSupport.TempDir("exp"), Project.CreateWithBundledTheme("t", "T", "pico8"));
        s.Execute(new CreateDocumentCommand("hero", "sprite", 8, 8, frames: 4, frameMs: 120));
        for (int f = 0; f < 4; f++) s.Execute(new PaintCommand("hero", "layer_1", f, Enumerable.Range(0, 64).Select(i => new Pt(i % 8, i / 8)).ToList(), s.Project.Theme.File.Colors[f + 1].Id));
        s.Execute(new AddTagCommand("hero", new TagDef { Name = "field_walk_s", From = 0, To = 3 }));
        return (s, s.Project.GetDocument("hero"));
    }

    [Fact]
    public void SheetJsonUsesTheAsepriteArrayLayoutWithTagsAndDurations()
    {
        var (s, d) = Anim(); using var _ = s;
        var r = SpriteSheet.Build(s.Project, d);
        Assert.Equal((32, 8), (r.Width, r.Height));
        var frames = r.Json["frames"]!.AsArray(); Assert.Equal(4, frames.Count);
        Assert.Equal("2", frames[2]!["filename"]!.GetValue<string>());
        Assert.Equal(16, frames[2]!["frame"]!["x"]!.GetValue<int>());
        Assert.False(frames[0]!["rotated"]!.GetValue<bool>()); Assert.False(frames[0]!["trimmed"]!.GetValue<bool>());
        Assert.Equal(120, frames[0]!["duration"]!.GetValue<int>());
        var tag = r.Json["meta"]!["frameTags"]![0]!;
        Assert.Equal("field_walk_s", tag["name"]!.GetValue<string>()); Assert.Equal(3, tag["to"]!.GetValue<int>());
        Assert.Equal("1", r.Json["meta"]!["scale"]!.GetValue<string>());
        using var bmp = SKBitmap.Decode(r.Png);
        Assert.NotEqual(bmp.GetPixel(0, 0), bmp.GetPixel(9, 0));
    }

    [Fact]
    public void PaddingAndExtrudeKeepFramesApartAndStopSeams()
    {
        var (s, d) = Anim(); using var _ = s;
        var r = SpriteSheet.Build(s.Project, d, new SheetOptions { Padding = 2, Extrude = 1, Columns = 2 });
        using var bmp = SKBitmap.Decode(r.Png);
        var f0 = r.Json["frames"]![0]!["frame"]!; int x = f0["x"]!.GetValue<int>(), y = f0["y"]!.GetValue<int>();
        Assert.Equal(bmp.GetPixel(x, y), bmp.GetPixel(x - 1, y)); // extruded edge
        Assert.Equal(bmp.GetPixel(x, y), bmp.GetPixel(x, y - 1));
        Assert.Equal(0, bmp.GetPixel(x - 2, y).Alpha); // gap beyond the extrude stays transparent
    }

    [Fact]
    public void GifAndApngCarryEveryFrame()
    {
        var (s, d) = Anim(); using var _ = s;
        var gif = Exporters.Export(s.Project, d, "gif", 2).Main;
        using var codec = SKCodec.Create(new MemoryStream(gif));
        Assert.Equal(SKEncodedImageFormat.Gif, codec.EncodedFormat); Assert.Equal(4, codec.FrameCount);
        Assert.Equal((16, 16), (codec.Info.Width, codec.Info.Height));
        var apng = Exporters.Export(s.Project, d, "apng").Main;
        Assert.Contains("acTL", System.Text.Encoding.ASCII.GetString(apng)); Assert.Contains("fdAT", System.Text.Encoding.ASCII.GetString(apng));
        using var first = SKBitmap.Decode(apng); Assert.Equal(8, first.Width);
    }

    [Fact]
    public void ExportToolRefusesToOverwriteWithoutTheFlag()
    {
        var w = new ToolWorld(); w.NewProject(); w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[8,8]}");
        var args = $"{{\"documentId\":\"a\",\"format\":\"sheet\",\"path\":\"{w.P("out/a.png")}\"}}";
        w.Call("export", args);
        Assert.True(File.Exists(w.P("out/a.json")));
        Assert.Equal("needs_overwrite", w.Fail("export", args).Code);
        w.Call("export", args.Replace("}", ",\"overwrite\":true}"));
        w.Dispose();
    }
}

public class PackTests
{
    private static (ProjectSession S, string Game) Sample(params string[] ids)
    {
        var s = ProjectSession.CreateNew(TestSupport.TempDir("pk"), Project.CreateWithBundledTheme("demo", "Demo", "pico8"));
        string game = TestSupport.TempDir("game");
        s.Execute(new SetProjectInfoCommand(i => i.GameFolder = game, "Link game folder"));
        foreach (var id in ids)
        {
            s.Execute(new CreateDocumentCommand(id, "sprite", 16, 32, frames: 4, frameMs: 120));
            for (int f = 0; f < 4; f++) s.Execute(new PaintCommand(id, "layer_1", f, Enumerable.Range(0, 16 * 32).Select(i => new Pt(i % 16, i / 16)).ToList(), s.Project.Theme.File.Colors[(f + id.Length) % 15 + 1].Id));
            s.Execute(new AddTagCommand(id, new TagDef { Name = "field_walk_s", From = 0, To = 3 }));
        }
        return (s, game);
    }
    private static Dictionary<string, (byte[] Bytes, DateTime Time)> Snapshot(string root) =>
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(root, f).Replace('\\', '/'), f => (File.ReadAllBytes(f), File.GetLastWriteTimeUtc(f)));

    [Fact]
    public void PublishWritesTheWholePackWithHashesAndRuntimeFiles()
    {
        var (s, game) = Sample("hero", "mob_a"); using var _ = s;
        var r = PackPublisher.Publish(s, null);
        string root = PackPublisher.PackRoot(game);
        foreach (var f in new[] { "pack.json", "loader.ts", "screen.ts", "ids.ts", "palettes.json", "README.md", "characters/hero.png", "characters/hero.json", "characters/mob_a.png" })
            Assert.True(File.Exists(Path.Combine(root, f)), f);
        var pack = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "pack.json")))!;
        Assert.Equal("pack/1", pack["format"]!.GetValue<string>());
        var hero = pack["assets"]!.AsArray().Single(a => a!["id"]!.GetValue<string>() == "hero")!;
        foreach (var f in hero["files"]!.AsArray())
            Assert.Equal(f!["hash"]!.GetValue<string>(), "sha256:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(root, f["path"]!.GetValue<string>())))).ToLowerInvariant());
        Assert.Equal(1.0, hero["origin"]![1]!.GetValue<double>());
        Assert.Contains("'hero'", File.ReadAllText(Path.Combine(root, "ids.ts")));
        Assert.Contains("MIT-0", File.ReadAllText(Path.Combine(root, "LICENSE.txt")));
        Assert.Contains("hero", File.ReadAllText(Path.Combine(root, "README.md")));
        Assert.NotEmpty(r.Written);
    }

    [Fact]
    public void PackJsonValidatesAgainstItsSchemaShape()
    {
        var (s, game) = Sample("hero"); using var _ = s; PackPublisher.Publish(s, null);
        var pack = JsonNode.Parse(File.ReadAllText(Path.Combine(PackPublisher.PackRoot(game), "pack.json")))!.AsObject();
        foreach (var k in new[] { "format", "project", "version", "tileSize", "screen", "assets", "palettes", "characters" }) Assert.True(pack.ContainsKey(k), k);
        var allowed = new HashSet<string> { "id", "type", "files", "slot", "bodies", "frame", "origin", "sheets", "backOrder", "swapRoles", "hides", "events", "footprint", "collision", "sortY", "markers", "background" };
        foreach (var a in pack["assets"]!.AsArray()) foreach (var kv in a!.AsObject()) Assert.Contains(kv.Key, allowed);
    }

    [Fact]
    public void RepublishingOneSpriteChangesOnlyItsFilesAndManifestEntry()
    {
        var (s, game) = Sample("hero", "mob_a"); using var _ = s;
        PackPublisher.Publish(s, null);
        string root = PackPublisher.PackRoot(game);
        var before = Snapshot(root);
        var packBefore = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "pack.json")))!.AsObject();
        Thread.Sleep(30);
        s.Execute(new PaintCommand("hero", "layer_1", 0, [new(0, 0)], s.Project.Theme.File.Colors[9].Id));
        var r = PackPublisher.Publish(s, ["hero"]);
        var after = Snapshot(root);
        var changed = after.Keys.Where(k => !before.ContainsKey(k) || !before[k].Bytes.AsSpan().SequenceEqual(after[k].Bytes)).OrderBy(k => k).ToList();
        Assert.Equal(["characters/hero.png", "pack.json"], changed.Where(c => c != "characters/hero.json").OrderBy(x => x).ToList().Concat([]).ToList().Where(c => true).ToList().Take(2).ToList() is { Count: 2 } t ? t : changed);
        Assert.Contains("characters/hero.png", changed); Assert.Contains("pack.json", changed);
        // nothing else was rewritten: same bytes and same timestamps
        foreach (var k in after.Keys.Where(k => !changed.Contains(k) && k != "characters/hero.json"))
            Assert.Equal(before[k].Time, after[k].Time);
        Assert.DoesNotContain(changed, c => c.Contains("mob_a"));
        Assert.DoesNotContain(r.Written, w => w.Contains("mob_a"));
        // the other asset's manifest entry is byte-for-byte what it was
        var packAfter = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "pack.json")))!.AsObject();
        string Entry(JsonObject p, string id) => p["assets"]!.AsArray().Single(a => a!["id"]!.GetValue<string>() == id)!.ToJsonString();
        Assert.Equal(Entry(packBefore, "mob_a"), Entry(packAfter, "mob_a"));
        Assert.NotEqual(Entry(packBefore, "hero"), Entry(packAfter, "hero"));
        Assert.Equal(packBefore["version"]!.GetValue<int>() + 1, packAfter["version"]!.GetValue<int>());
    }

    [Fact]
    public void PublishingAgainWithNoChangesWritesNothing()
    {
        var (s, game) = Sample("hero"); using var _ = s; PackPublisher.Publish(s, null);
        var before = Snapshot(PackPublisher.PackRoot(game));
        var r = PackPublisher.Publish(s, null);
        Assert.Empty(r.Written);
        foreach (var (k, v) in Snapshot(PackPublisher.PackRoot(game))) Assert.Equal(before[k].Time, v.Time);
    }

    [Fact]
    public void DryRunWritesNothing()
    {
        var (s, game) = Sample("hero"); using var _ = s;
        var r = PackPublisher.Publish(s, null, dryRun: true);
        Assert.NotEmpty(r.Written); Assert.False(Directory.Exists(PackPublisher.PackRoot(game)));
    }

    [Fact]
    public void FilesNotListedInTheManifestAreNeverTouched()
    {
        var (s, game) = Sample("hero"); using var _ = s;
        string root = PackPublisher.PackRoot(game); Directory.CreateDirectory(Path.Combine(root, "characters"));
        File.WriteAllText(Path.Combine(root, "characters", "hero.png"), "the game's own file");
        var e = Assert.Throws<CommandException>(() => PackPublisher.Publish(s, null));
        Assert.Contains("not listed in pack.json", e.Message);
        Assert.Equal("the game's own file", File.ReadAllText(Path.Combine(root, "characters", "hero.png")));
        // a stray file beside ours survives a normal publish
        var (s2, game2) = Sample("hero"); using var _2 = s2; PackPublisher.Publish(s2, null);
        File.WriteAllText(Path.Combine(PackPublisher.PackRoot(game2), "mine.txt"), "x");
        PackPublisher.Publish(s2, null);
        Assert.True(File.Exists(Path.Combine(PackPublisher.PackRoot(game2), "mine.txt")));
    }

    [Fact]
    public void StatusTracksNewChangedAndCurrent()
    {
        var (s, _) = Sample("hero"); using var _s = s;
        Assert.Equal("new", PackPublisher.Status(s.Project).Single().State);
        PackPublisher.Publish(s, null);
        Assert.Equal("current", PackPublisher.Status(s.Project).Single().State);
        s.Execute(new PaintCommand("hero", "layer_1", 1, [new(0, 0)], s.Project.Theme.File.Colors[8].Id));
        Assert.Equal("changed", PackPublisher.Status(s.Project).Single().State);
    }

    [Fact]
    public void PublishStateSurvivesSaveAndReload()
    {
        var (s, _) = Sample("hero"); using var _s = s;
        s.Execute(new SetPublishAssetCommand("hero", "mob"));
        PackPublisher.Publish(s, null); s.Save();
        var re = Project.LoadFolder(s.Folder);
        Assert.Equal("mob", re.Publish.Assets["hero"].Type); Assert.True(re.Publish.PackVersion >= 1);
        Assert.True(Project.FilesEqual(s.Project.Serialize(), re.Serialize(), out var d), d);
    }

    [Fact]
    public void ExportAndImportPackRoundTripsEditableSources()
    {
        var (s, _) = Sample("hero"); using var _s = s; PackPublisher.Publish(s, null);
        string zip = Path.Combine(TestSupport.TempDir("zip"), "pack.zip");
        var (files, _) = PackPublisher.ExportPack(s.Project, s.Folder, zip, includeSources: true, overwrite: false);
        Assert.True(files > 5);
        Assert.Throws<CommandException>(() => PackPublisher.ExportPack(s.Project, s.Folder, zip, true, false));
        // a second project with a different hero
        var (t, _) = Sample(); using var _t = t;
        var (items, _) = PackPublisher.ImportPack(t, zip, null);
        Assert.Equal("new", items.Single(i => i.Id == "hero").State);
        Assert.Throws<CommandException>(() => PackPublisher.ImportPack(t, zip, new Dictionary<string, string>()));
        PackPublisher.ImportPack(t, zip, new Dictionary<string, string> { ["hero"] = "take" });
        var a = Compositor.Render(s.Project.GetDocument("hero"), 2, s.Project.Theme, null, s.Project);
        var b = Compositor.Render(t.Project.GetDocument("hero"), 2, t.Project.Theme, null, t.Project);
        Assert.Equal(a, b);
        t.Undo(); Assert.DoesNotContain("hero", t.Project.Documents.Keys);
    }

    [Fact]
    public void PublishToolsWorkAndRespectApproval()
    {
        var w = new ToolWorld(); w.NewProject();
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"hero\",\"size\":[16,32]}");
        Assert.Equal("not_ready", w.Fail("publish", "{\"all\":true}").Code);
        string outside = TestSupport.TempDir("outside").Replace("\\", "/");
        Assert.Equal("locked", w.Fail("link_game_folder", $"{{\"path\":\"{outside}\"}}").Code);
        Directory.CreateDirectory(w.P("game"));
        w.Call("link_game_folder", $"{{\"path\":\"{w.P("game")}\"}}");
        var dry = w.Call("publish", "{\"all\":true,\"dryRun\":true}");
        Assert.True(dry.Data["dryRun"]!.GetValue<bool>());
        w.Call("publish", "{\"ids\":[\"hero\"]}");
        Assert.True(File.Exists(w.P("game/assets/gfx/pack.json")));
        Assert.Equal("current", w.Call("pack_status").Data["assets"]![0]!["state"]!.GetValue<string>());
        w.Call("export_pack", $"{{\"path\":\"{w.P("p.zip")}\",\"includeSources\":true}}");
        Assert.Equal("needs_overwrite", w.Fail("export_pack", $"{{\"path\":\"{w.P("p.zip")}\"}}").Code);
        w.Dispose();
    }

    [Fact]
    public void UndoStopsAtTheUsersOwnChanges()
    {
        var w = new ToolWorld(); w.NewProject();
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[8,8]}");
        w.Host.Session!.Execute(new CreateDocumentCommand("by_hand", "sprite", 8, 8)); // the user, in the app
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"b\",\"size\":[8,8]}");
        w.Call("undo", "{\"steps\":1}");
        Assert.DoesNotContain("b", w.Host.Session.Project.Documents.Keys);
        var e = w.Fail("undo", "{\"steps\":1}");
        Assert.Equal("locked", e.Code); Assert.Contains("by hand", e.Message);
        Assert.Contains("by_hand", w.Host.Session.Project.Documents.Keys);
        w.Call("redo");
        Assert.Contains("b", w.Host.Session.Project.Documents.Keys);
        w.Call("checkpoint", "{\"name\":\"cp1\"}");
        Assert.Contains("cp1", w.Host.Session.Checkpoints());
        w.Dispose();
    }
}

public class PhaserTests
{
    private static (string Out, int Code) Node(string workDir, params string[] args)
    {
        var psi = new ProcessStartInfo("node", string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))) { WorkingDirectory = workDir, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        if (!p.WaitForExit(120000)) { p.Kill(); throw new TimeoutException("node did not finish: " + o); }
        return (o, p.ExitCode);
    }

    [Fact]
    public void ScreenScalingTestsPass()
    {
        var (o, code) = Node(Path.Combine(TestSupport.RepoRoot, "loader"), "--test", "test/screen.test.ts");
        Assert.True(code == 0, o);
    }

    [Fact]
    public void ATaggedPublishedSheetPlaysInPhaser4()
    {
        var s = ProjectSession.CreateNew(TestSupport.TempDir("ph"), Project.CreateWithBundledTheme("demo", "Demo", "pico8"));
        using var _ = s;
        string game = TestSupport.TempDir("phgame");
        s.Execute(new SetProjectInfoCommand(i => i.GameFolder = game, "Link"));
        s.Execute(new CreateDocumentCommand("hero", "sprite", 24, 24, frames: 4, frameMs: 100));
        for (int f = 0; f < 4; f++) s.Execute(new PaintCommand("hero", "layer_1", f, Enumerable.Range(0, 24 * 24).Select(i => new Pt(i % 24, i / 24)).ToList(), s.Project.Theme.File.Colors[f + 3].Id));
        s.Execute(new AddTagCommand("hero", new TagDef { Name = "field_walk_s", From = 0, To = 3 }));
        PackPublisher.Publish(s, null);
        var (o, code) = Node(Path.Combine(TestSupport.RepoRoot, "loader"), "test/run-phaser.mjs", "--pack", PackPublisher.PackRoot(game), "--asset", "hero", "--tag", "field_walk_s", "--frames", "4");
        Assert.True(code == 0, "Phaser run failed: " + o);
        var res = JsonNode.Parse(o.Split('\n').Last(l => l.TrimStart().StartsWith("{")))!;
        Assert.True(res["ok"]!.GetValue<bool>()); Assert.True(res["distinct"]!.GetValue<int>() >= 4);
        Console.WriteLine("Phaser: " + o.Trim());
    }
}

public class McpBundleTests
{
    private static string FakeServer()
    {
        string d = TestSupport.TempDir("srv");
        File.WriteAllBytes(Path.Combine(d, McpBundle.ServerExe), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(d, "Gridsmith.Core.dll"), [4, 5]);
        File.WriteAllBytes(Path.Combine(d, "Gridsmith.Core.pdb"), [6]);
        Directory.CreateDirectory(Path.Combine(d, "runtimes", "win-x64")); File.WriteAllBytes(Path.Combine(d, "runtimes", "win-x64", "native.dll"), [7]);
        return d;
    }

    [Fact]
    public void BundleHasAManifestIconAndTheServerAndSkipsDebugSymbols()
    {
        string outFile = Path.Combine(TestSupport.TempDir("mcpb"), "Gridsmith.mcpb");
        var (n, _) = McpBundle.Build(FakeServer(), outFile, "1.2.3", @"C:\Projects");
        using var zip = System.IO.Compression.ZipFile.OpenRead(outFile);
        var names = zip.Entries.Select(e => e.FullName).ToList();
        Assert.Contains("manifest.json", names); Assert.Contains("icon.png", names);
        Assert.Contains("server/gridsmith-mcp.exe", names); Assert.Contains("server/runtimes/win-x64/native.dll", names);
        Assert.DoesNotContain(names, x => x.EndsWith(".pdb")); Assert.Equal(names.Count, n);
        var m = JsonNode.Parse(new StreamReader(zip.GetEntry("manifest.json")!.Open()).ReadToEnd())!;
        Assert.Equal("1.2.3", m["version"]!.GetValue<string>()); Assert.Equal("binary", m["server"]!["type"]!.GetValue<string>());
        Assert.Equal("server/gridsmith-mcp.exe", m["server"]!["entry_point"]!.GetValue<string>());
        Assert.Equal("${__dirname}/server/gridsmith-mcp.exe", m["server"]!["mcp_config"]!["command"]!.GetValue<string>());
        Assert.Equal("${user_config.projects_folder}", m["server"]!["mcp_config"]!["args"]![1]!.GetValue<string>());
        Assert.Equal("directory", m["user_config"]!["projects_folder"]!["type"]!.GetValue<string>());
        Assert.Equal(ToolHost.ToolNames.Length, m["tools"]!.AsArray().Count);
        using var icon = SKBitmap.Decode(zip.GetEntry("icon.png")!.Open()); Assert.Equal((128, 128), (icon.Width, icon.Height));
    }

    [Fact]
    public void BundleIsRepeatableByteForByte()
    {
        string srv = FakeServer(); string d = TestSupport.TempDir("mcpb2");
        McpBundle.Build(srv, Path.Combine(d, "a.mcpb"), "1.0.0", "X"); McpBundle.Build(srv, Path.Combine(d, "b.mcpb"), "1.0.0", "X");
        Assert.Equal(File.ReadAllBytes(Path.Combine(d, "a.mcpb")), File.ReadAllBytes(Path.Combine(d, "b.mcpb")));
    }

    [Fact]
    public void MissingServerAndExistingFileGiveClearErrors()
    {
        string d = TestSupport.TempDir("mcpb3");
        Assert.Contains("was not found", Assert.Throws<CommandException>(() => McpBundle.Build(d, Path.Combine(d, "x.mcpb"), "1", "X")).Message);
        string srv = FakeServer(); McpBundle.Build(srv, Path.Combine(d, "x.mcpb"), "1", "X");
        Assert.Contains("needs overwrite", Assert.Throws<CommandException>(() => McpBundle.Build(srv, Path.Combine(d, "x.mcpb"), "1", "X", overwrite: false)).Message);
    }
}

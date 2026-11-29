using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

public class Pcg32Tests
{
    [Fact]
    public void MatchesReferenceVector()
    {
        // pcg32 demo: seed 42, stream 54
        var r = new Pcg32(42, 54);
        uint[] expected = [0xa15c02b7, 0x7b47f409, 0xba1d3330, 0x83d2f293, 0xbfa4784b, 0xcbed606e];
        foreach (var e in expected) Assert.Equal(e, r.NextUInt());
    }

    [Fact]
    public void SameSeedSameSequence()
    {
        var a = new Pcg32(7); var b = new Pcg32(7);
        for (int i = 0; i < 1000; i++) Assert.Equal(a.NextInt(0, 99), b.NextInt(0, 99));
    }

    [Fact]
    public void BoundedValuesStayInRange()
    {
        var r = new Pcg32(1);
        for (int i = 0; i < 5000; i++) { int v = r.NextInt(-3, 4); Assert.InRange(v, -3, 4); }
    }
}

public class ThemeTests
{
    public static IEnumerable<object[]> BundledIds() => BundledThemes.Ids().Select(i => new object[] { i });

    [Fact]
    public void NineThemesAreBundled() => Assert.Equal(9, BundledThemes.Ids().Count);

    [Theory, MemberData(nameof(BundledIds))]
    public void EveryBundledThemeLoadsAndValidates(string id)
    {
        var t = new Theme(BundledThemes.Load(id));
        Assert.Equal(id, t.Id);
        Assert.NotEmpty(t.Materials);
    }

    [Theory, MemberData(nameof(BundledIds))]
    public void EveryThemeFileInThemesFolderLoads(string id)
    {
        var path = Path.Combine(TestSupport.RepoRoot, "themes", id + ".theme.json");
        var t = new Theme(GsJson.Read<ThemeFile>(File.ReadAllBytes(path), "theme", 1, path));
        Assert.Equal(id, t.Id);
    }

    [Fact]
    public void ForestTestThemeLoads()
    {
        var path = Path.Combine(TestSupport.RepoRoot, "examples", "forest-test.theme.json");
        var t = new Theme(GsJson.Read<ThemeFile>(File.ReadAllBytes(path), "theme", 1, path));
        Assert.True(t.Has("grass.2"));
        Assert.Equal("grass.2", t.RampColor("grass", 2));
    }

    [Fact]
    public void RampLevelClamps()
    {
        var t = new Theme(BundledThemes.Load("megadrive"));
        string m = t.Materials.First();
        Assert.Equal(t.Ramp(m)[0], t.RampColor(m, -5));
        Assert.Equal(t.Ramp(m)[^1], t.RampColor(m, 99));
    }

    [Fact]
    public void UnknownMaterialErrorListsKnownOnes()
    {
        var t = new Theme(BundledThemes.Load("megadrive"));
        var e = Assert.Throws<CommandException>(() => t.Ramp("unobtainium"));
        Assert.Contains("unobtainium", e.Message);
        Assert.Contains("grass", e.Message);
    }

    [Fact]
    public void GameBoyHasIndistinguishableMaterials()
    {
        var t = new Theme(BundledThemes.Load("gameboy"));
        Assert.NotEmpty(t.IndistinguishableMaterials());
    }

    [Fact]
    public void BrokenThemeIsRejectedWithFieldNames()
    {
        var f = BundledThemes.Load("pico8");
        f.Ramps["grass"] = ["nope.1"];
        var e = Assert.Throws<FormatException2>(() => new Theme(f));
        Assert.Contains("ramps.grass", e.Message);
        Assert.Contains("nope.1", e.Message);
    }

    [Fact]
    public void ConsoleThemesStayInsideTheirColourSpace()
    {
        foreach (var (id, bits) in new[] { ("megadrive", 3), ("snes", 5) })
        {
            var t = new Theme(BundledThemes.Load(id));
            int levels = (1 << bits) - 1;
            var legal = Enumerable.Range(0, levels + 1).SelectMany(k => new[] { (int)Math.Round(k * 255.0 / levels), (k * 255) / levels, (k << (8 - bits)) | (k >> (2 * bits - 8 < 0 ? 0 : 2 * bits - 8)) }).ToHashSet();
            foreach (var c in t.File.Colors)
            {
                var rgb = Rgb.FromHex(c.Hex);
                Assert.True(legal.Contains(rgb.R) && legal.Contains(rgb.G) && legal.Contains(rgb.B), $"{id}: {c.Id} {c.Hex} is outside the {bits}-bit-per-channel range");
            }
        }
    }
}

public class FormatTests
{
    [Fact]
    public void NewerMajorIsRefusedClearly()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("{\"format\":\"project/2\"}");
        var e = Assert.Throws<FormatException2>(() => GsJson.Read<ProjectFile>(bytes, "project", 1, "project.json"));
        Assert.Contains("newer", e.Message);
    }

    [Fact]
    public void WrongNameIsRefused()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("{\"format\":\"theme/1\"}");
        Assert.Throws<FormatException2>(() => GsJson.Read<ProjectFile>(bytes, "project", 1, "project.json"));
    }

    [Fact]
    public void UnknownFieldIsRefusedByName()
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("{\"format\":\"project/1\",\"bogus\":1}");
        var e = Assert.Throws<FormatException2>(() => GsJson.Read<ProjectFile>(bytes, "project", 1, "project.json"));
        Assert.Contains("bogus", e.Message);
    }

    [Fact]
    public void PngIndexedRoundTrips()
    {
        var px = new byte[16 * 8];
        for (int i = 0; i < px.Length; i++) px[i] = (byte)(i * 7 % 5);
        var png = Png.WriteIndexed(16, 8, px, [new Rgb(1, 2, 3), new Rgb(4, 5, 6), new Rgb(7, 8, 9), new Rgb(10, 11, 12)]);
        var (w, h, idx) = Png.ReadIndexed(png);
        Assert.Equal((16, 8), (w, h));
        Assert.Equal(px, idx);
    }

    [Fact]
    public void PngIsReadableByASecondDecoder()
    {
        var px = new byte[4 * 4]; px[5] = 1;
        var png = Png.WriteIndexed(4, 4, px, [new Rgb(200, 10, 10)]);
        using var bmp = SkiaSharp.SKBitmap.Decode(png);
        Assert.NotNull(bmp);
        Assert.Equal(new SkiaSharp.SKColor(200, 10, 10, 255), bmp.GetPixel(1, 1));
        Assert.Equal(0, bmp.GetPixel(0, 0).Alpha);
    }

    [Fact]
    public void ExampleProjectJsonLoads()
    {
        var p = Project.LoadFolder(Path.Combine(TestSupport.RepoRoot, "examples"));
        Assert.Equal("demo", p.Info.Id);
        Assert.Equal("forest_test", p.Theme.Id);
        Assert.Equal([16, 32], p.Info.Character.Size);
    }

    [Fact]
    public void ExampleVillagerDocumentLoadsAgainstTheExampleTheme()
    {
        var files = new Dictionary<string, byte[]>
        {
            ["project.json"] = File.ReadAllBytes(Path.Combine(TestSupport.RepoRoot, "examples", "project.json")),
            ["forest-test.theme.json"] = File.ReadAllBytes(Path.Combine(TestSupport.RepoRoot, "examples", "forest-test.theme.json")),
            ["documents/villager.doc.json"] = File.ReadAllBytes(Path.Combine(TestSupport.RepoRoot, "examples", "villager.doc.json")),
            ["documents/villager/touchup_0.png"] = Png.WriteIndexed(16, 32, new byte[16 * 32], [new Rgb(0, 0, 0)]),
            ["sources/villager.png"] = Png.WriteRgba(2, 2, new byte[16]),
        };
        var p = Project.FromFiles(files);
        var d = p.GetDocument("villager");
        Assert.Equal("photo", d.Def.Layers[0].Id);
        Assert.Equal("average", d.Def.Layers[0].Conversion!.Sampling);
        Assert.Equal(18.5, d.Def.Layers[0].Conversion!.Grid.CellW);
        Assert.Null(d.Def.Layers[0].Conversion!.Overrides![1].Color);
        Assert.Equal("field_idle_s", d.Def.Tags![0].Name);
    }
}

public class SaveReloadTests
{
    [Theory]
    [InlineData("forest_test")]
    [InlineData("megadrive")]
    [InlineData("snes")]
    [InlineData("pico8")]
    [InlineData("gameboy")]
    [InlineData("custom_starter")]
    public void SaveAndReloadIsLossless(string theme)
    {
        using var s = TestSupport.RichSession(theme == "forest_test" ? "forest_test" : theme);
        if (theme != "forest_test")
        {
            // RichSession paints with the first colours of the theme; fine for any theme.
        }
        s.Save();
        var onDisk = ReadAll(s.Folder);
        var expected = s.Project.Serialize();
        foreach (var (k, v) in expected) { Assert.True(onDisk.ContainsKey(k), $"missing {k}"); Assert.True(v.AsSpan().SequenceEqual(onDisk[k]), $"file differs: {k}"); }

        var reloaded = Project.LoadFolder(s.Folder);
        Assert.True(Project.FilesEqual(expected, reloaded.Serialize(), out var diff), $"reload changed {diff}");
        Assert.Equal(s.Project.Theme.Id, reloaded.Theme.Id);
        Assert.Equal(s.Project.GetDocument("hero").Def.Palette, reloaded.GetDocument("hero").Def.Palette);
        var a = Compositor.Render(s.Project.GetDocument("hero"), 0, s.Project.Theme);
        var b = Compositor.Render(reloaded.GetDocument("hero"), 0, reloaded.Theme);
        Assert.Equal(a, b);
    }

    [Fact]
    public void SaveTwiceGivesIdenticalFiles()
    {
        using var s = TestSupport.RichSession();
        s.Save(); var first = ReadAll(s.Folder);
        s.Save(); var second = ReadAll(s.Folder);
        Assert.True(Project.FilesEqual(first, second, out var d), d);
    }

    [Fact]
    public void ProjectWithEveryBundledThemeRoundTrips()
    {
        foreach (var id in BundledThemes.Ids())
        {
            var p = Project.CreateWithBundledTheme("t", "T", id);
            string dir = TestSupport.TempDir("theme");
            using var s = ProjectSession.CreateNew(dir, p);
            s.Execute(new CreateDocumentCommand("a", "canvas", 8, 8));
            s.Execute(new PaintCommand("a", "layer_1", 0, [new(0, 0)], p.Theme.File.Colors[0].Id));
            s.Save();
            var re = Project.LoadFolder(dir);
            Assert.True(Project.FilesEqual(p.Serialize(), re.Serialize(), out var diff), $"{id}: {diff}");
        }
    }

    [Fact]
    public void RemovedDocumentFilesAreDeletedOnSave()
    {
        using var s = TestSupport.RichSession();
        s.Save();
        Assert.True(File.Exists(Path.Combine(s.Folder, "sprites", "hero.doc.json")));
        s.Execute(new DeleteDocumentCommand("hero"));
        s.Save();
        Assert.False(File.Exists(Path.Combine(s.Folder, "sprites", "hero.doc.json")));
        Assert.False(Directory.Exists(Path.Combine(s.Folder, "sprites", "hero")));
    }

    [Fact]
    public void SourcesFolderIsNeverTouched()
    {
        using var s = TestSupport.RichSession();
        Directory.CreateDirectory(Path.Combine(s.Folder, "sources"));
        var f = Path.Combine(s.Folder, "sources", "photo.png"); File.WriteAllBytes(f, [1, 2, 3]);
        s.Save();
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(f));
    }

    public static Dictionary<string, byte[]> ReadAll(string dir)
    {
        var d = new Dictionary<string, byte[]>();
        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(dir, f).Replace('\\', '/');
            if (rel.StartsWith(".gridsmith/")) continue;
            d[rel] = File.ReadAllBytes(f);
        }
        return d;
    }
}

public class SessionTests
{
    [Fact]
    public void SecondOpenIsRefused()
    {
        using var s = TestSupport.RichSession();
        s.Save();
        var e = Assert.Throws<CommandException>(() => ProjectSession.Open(s.Folder));
        Assert.Contains("already open", e.Message);
    }

    [Fact]
    public void AutosaveSurvivesACrashAndRecovers()
    {
        string dir;
        {
            var s = TestSupport.RichSession();
            s.Save();
            dir = s.Folder;
            s.Execute(new PaintCommand("hero", "layer_1", 0, [new(9, 9)], s.Project.Theme.File.Colors[3].Id));
            Assert.True(s.Autosave());
            // simulate a crash: release the lock handle without a clean close
            typeof(ProjectSession).GetField("_lock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(s)
                .GetType().GetMethod("Dispose", Type.EmptyTypes)!.Invoke(typeof(ProjectSession).GetField("_lock", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(s), null);
        }
        using var again = ProjectSession.Open(dir);
        Assert.True(again.RecoveryAvailable);
        Assert.Equal(0, again.Project.GetDocument("hero").GetCel("layer_1", 0)!.Pixels[9 * 16 + 9]);
        again.Recover();
        Assert.NotEqual(0, again.Project.GetDocument("hero").GetCel("layer_1", 0)!.Pixels[9 * 16 + 9]);
        Assert.True(again.Dirty);
    }

    [Fact]
    public void CleanCloseLeavesNothingToRecover()
    {
        string dir;
        using (var s = TestSupport.RichSession()) { s.Save(); dir = s.Folder; s.Execute(new PaintCommand("hero", "layer_1", 0, [new(9, 9)], null)); s.Autosave(); }
        using var again = ProjectSession.Open(dir);
        Assert.False(again.RecoveryAvailable);
    }

    [Fact]
    public void CheckpointRestoreBringsBackEarlierState()
    {
        using var s = TestSupport.RichSession();
        var before = s.Project.Serialize();
        s.Checkpoint("before_paint");
        s.Execute(new PaintCommand("hero", "layer_1", 0, [new(7, 7)], s.Project.Theme.File.Colors[2].Id));
        Assert.False(Project.FilesEqual(before, s.Project.Serialize(), out _));
        s.RestoreCheckpoint("before_paint");
        Assert.True(Project.FilesEqual(before, s.Project.Serialize(), out var d), d);
        Assert.Contains("before_paint", s.Checkpoints());
    }
}

public class CommandTests
{
    private static SortedDictionary<string, byte[]> Snap(ProjectSession s) => s.Project.Serialize();

    /// <summary>Applies the command, undoes it, and demands byte-identical state; then redoes and demands the post-apply state.</summary>
    private static void AssertUndoRestores(ProjectSession s, Command c)
    {
        var before = Snap(s);
        s.Execute(c);
        var after = Snap(s);
        Assert.False(Project.FilesEqual(before, after, out _), $"{c.Name} changed nothing");
        Assert.True(s.Undo());
        Assert.True(Project.FilesEqual(before, Snap(s), out var d1), $"undo of '{c.Name}' left a difference in {d1}");
        Assert.True(s.Redo());
        Assert.True(Project.FilesEqual(after, Snap(s), out var d2), $"redo of '{c.Name}' left a difference in {d2}");
        Assert.True(s.Undo());
        Assert.True(Project.FilesEqual(before, Snap(s), out var d3), $"second undo of '{c.Name}' left a difference in {d3}");
    }

    [Fact]
    public void EveryCommandUndoesToIdenticalBytes()
    {
        using var s = TestSupport.RichSession();
        string c3 = s.Project.Theme.File.Colors[3].Id, c4 = s.Project.Theme.File.Colors[4].Id;
        var cmds = new List<Command>
        {
            new CreateDocumentCommand("tiles", "tileset", 32, 32, 3, 80),
            new PaintCommand("hero", "layer_1", 0, [new(10, 10), new(11, 10)], c3),              // new colour joins palette
            new PaintCommand("hero", "layer_1", 0, [new(1, 1)], null),                           // erase
            new PaintCommand("hero", "layer_1", 1, [new(4, 4)], c3),                             // creates a cel
            new FillCommand("hero", "layer_1", 0, 0, 0, c4),                                     // fill empty area
            new FillCommand("hero", "layer_1", 0, 1, 1, c4, contiguous: false),
            new AddLayerCommand("hero", "extra", "Extra", "pixel", 0),
            new AddLayerCommand("hero", "grp", "Group", "group"),
            new RemoveLayerCommand("hero", "outline_l"),
            new SetLayerPropertiesCommand("hero", "layer_1", name: "Body", visible: false, locked: true, opacity: 0.5),
            new MoveLayerCommand("hero", "layer_1", 1),
            new AddFrameCommand("hero", 1, 90, copyPrevious: true),
            new AddFrameCommand("hero"),
            new RemoveFrameCommand("hero", 0),
            new SetFrameDurationCommand("hero", 0, 333),
            new AddTagCommand("hero", new TagDef { Name = "walk", From = 0, To = 1, Direction = "pingpong" }),
            new RemoveTagCommand("hero", "field_idle_s"),
            new AddSliceCommand("hero", new SliceDef { Name = "pivot", Rect = [0, 0, 1, 1], Kind = "pivot" }),
            new RemoveSliceCommand("hero", "hitbox"),
            new AddPaletteColorCommand("hero", c4),
            new SetPaletteColorCommand("hero", 0, c4),
            new SetProjectInfoCommand(i => { i.Tile.Size = 8; i.Name = "Renamed"; }),
            new DeleteDocumentCommand("hero"),
            new BatchCommand("batch", [new CreateDocumentCommand("b1", "canvas", 4, 4), new PaintCommand("b1", "layer_1", 0, [new(1, 1)], c3)]),
        };
        foreach (var c in cmds) AssertUndoRestores(s, c);
    }

    [Fact]
    public void AddingAFrameShiftsCelsAndTagsAndUndoesCleanly()
    {
        using var s = TestSupport.RichSession();
        var d = s.Project.GetDocument("hero");
        Assert.NotNull(d.GetCel("outline_l", 1));
        s.Execute(new AddFrameCommand("hero", 0));
        Assert.NotNull(d.GetCel("outline_l", 2));
        Assert.Null(d.GetCel("outline_l", 1));
        Assert.Equal(2, d.Def.Tags![0].To);
        Assert.Equal(1, d.Def.Tags![0].From);
    }

    [Fact]
    public void BatchIsAllOrNothing()
    {
        using var s = TestSupport.RichSession();
        var before = Snap(s);
        string c = s.Project.Theme.File.Colors[3].Id;
        var batch = new List<Command>
        {
            new PaintCommand("hero", "layer_1", 0, [new(3, 3)], c),
            new AddLayerCommand("hero", "second"),
            new PaintCommand("hero", "layer_1", 0, [new(99, 99)], c),   // outside the canvas: fails at apply time
        };
        var e = Assert.Throws<CommandException>(() => s.Bus.ExecuteBatch("bad", batch));
        Assert.Contains("(99,99)", e.Message);
        Assert.True(Project.FilesEqual(before, Snap(s), out var d), $"batch left a trace in {d}");
        Assert.Equal(0, s.Bus.RedoCount);
    }

    [Fact]
    public void FailedCommandLeavesStateAndHistoryAlone()
    {
        using var s = TestSupport.RichSession();
        var before = Snap(s); int undo = s.Bus.UndoCount;
        Assert.Throws<CommandException>(() => s.Execute(new PaintCommand("hero", "layer_1", 5, [new(1, 1)], null)));
        Assert.Equal(undo, s.Bus.UndoCount);
        Assert.True(Project.FilesEqual(before, Snap(s), out _));
    }

    [Fact]
    public void ErrorsNameTheFieldAndRange()
    {
        using var s = TestSupport.RichSession();
        var e1 = Assert.Throws<CommandException>(() => s.Execute(new PaintCommand("hero", "layer_1", 0, [new(16, 0)], null)));
        Assert.Contains("0 to 15", e1.Message);
        var e2 = Assert.Throws<CommandException>(() => s.Execute(new PaintCommand("hero", "nope", 0, [new(0, 0)], null)));
        Assert.Contains("layer", e2.Message); Assert.Contains("layer_1", e2.Message);
        var e3 = Assert.Throws<CommandException>(() => s.Execute(new PaintCommand("hero", "layer_1", 0, [new(0, 0)], "not_a_colour")));
        Assert.Contains("not_a_colour", e3.Message);
        var e4 = Assert.Throws<CommandException>(() => s.Execute(new CreateDocumentCommand("Bad Id", "sprite", 8, 8)));
        Assert.Contains("lower_snake_case", e4.Message);
        var e5 = Assert.Throws<CommandException>(() => s.Execute(new CreateDocumentCommand("x", "sprite", 0, 8)));
        Assert.Contains("1 to 4096", e5.Message);
    }

    [Fact]
    public void LockedLayerCannotBePainted()
    {
        using var s = TestSupport.RichSession();
        s.Execute(new SetLayerPropertiesCommand("hero", "layer_1", locked: true));
        var e = Assert.Throws<CommandException>(() => s.Execute(new PaintCommand("hero", "layer_1", 0, [new(0, 0)], null)));
        Assert.Contains("locked", e.Message);
    }

    [Fact]
    public void RedoIsClearedByANewCommand()
    {
        using var s = TestSupport.RichSession();
        s.Undo();
        Assert.Equal(1, s.Bus.RedoCount);
        s.Execute(new AddFrameCommand("hero"));
        Assert.Equal(0, s.Bus.RedoCount);
    }

    [Fact]
    public void BusRaisesAnEventForEveryChange()
    {
        using var s = TestSupport.RichSession();
        var seen = new List<CommandEventKind>();
        s.Bus.Changed += e => seen.Add(e.Kind);
        s.Execute(new AddFrameCommand("hero")); s.Undo(); s.Redo();
        Assert.Equal([CommandEventKind.Do, CommandEventKind.Undo, CommandEventKind.Redo], seen);
    }

    [Fact]
    public void UndoWholeHistoryReturnsToTheEmptyProject()
    {
        var p = TestSupport.NewProject();
        using var s = ProjectSession.CreateNew(TestSupport.TempDir("hist"), p);
        var empty = Snap(s);
        s.Execute(new CreateDocumentCommand("a", "sprite", 16, 16));
        for (int i = 0; i < 20; i++) s.Execute(new PaintCommand("a", "layer_1", 0, [new(i % 16, i / 16)], p.Theme.File.Colors[i % 5].Id));
        s.Execute(new AddFrameCommand("a", copyPrevious: true));
        while (s.Undo()) { }
        Assert.True(Project.FilesEqual(empty, Snap(s), out var d), d);
    }
}

public class RasterTests
{
    [Fact]
    public void LineIncludesBothEnds()
    {
        var l = Raster.Line(0, 0, 4, 2);
        Assert.Equal(new Pt(0, 0), l[0]); Assert.Equal(new Pt(4, 2), l[^1]);
        Assert.Equal(5, l.Count);
    }

    [Fact]
    public void PixelPerfectRemovesLCorners()
    {
        var path = new List<Pt> { new(0, 0), new(1, 0), new(1, 1), new(2, 1), new(2, 2) };
        var pp = Raster.PixelPerfect(path);
        Assert.Equal([new Pt(0, 0), new Pt(1, 1), new Pt(2, 2)], pp);
    }

    [Fact]
    public void PixelPerfectKeepsStraightRuns()
    {
        var path = new List<Pt> { new(0, 0), new(1, 0), new(2, 0), new(3, 0) };
        Assert.Equal(path, Raster.PixelPerfect(path));
    }

    [Fact]
    public void ContiguousFillStopsAtWalls()
    {
        // 5x3 with a wall at x=2
        byte[] px = new byte[15]; for (int y = 0; y < 3; y++) px[y * 5 + 2] = 1;
        var left = Raster.FloodRegion(px, 5, 3, 0, 0, true);
        Assert.Equal(6, left.Count);
        var all = Raster.FloodRegion(px, 5, 3, 0, 0, false);
        Assert.Equal(12, all.Count);
    }

    [Fact]
    public void OpacityBlendsDeterministically()
    {
        using var s = TestSupport.RichSession();
        var p = s.Project; var d = p.GetDocument("hero");
        s.Execute(new SetLayerPropertiesCommand("hero", "layer_1", opacity: 0.5));
        var a = Compositor.Render(d, 0, p.Theme); var b = Compositor.Render(d, 0, p.Theme);
        Assert.Equal(a, b);
        int o = (1 * 16 + 1) * 4;
        Assert.Equal(128, a[o + 3]);
    }

    [Fact]
    public void PngExportScalesWithNearestNeighbour()
    {
        using var s = TestSupport.RichSession();
        var png = PngExport.RenderFrame(s.Project, s.Project.GetDocument("hero"), 0, 4);
        using var bmp = SkiaSharp.SKBitmap.Decode(png);
        Assert.Equal((64, 128), (bmp.Width, bmp.Height));
        Assert.Equal(bmp.GetPixel(4, 4), bmp.GetPixel(7, 7));
        Assert.NotEqual(bmp.GetPixel(4, 4), bmp.GetPixel(8, 8));
    }
}

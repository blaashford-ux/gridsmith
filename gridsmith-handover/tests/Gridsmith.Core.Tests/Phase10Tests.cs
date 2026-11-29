using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Conversion;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Export;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Settings;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

public class HardwareExportTests
{
    /// <summary>A sprite whose palette is exactly the theme colours given, painted from rows of digits (0 = transparent).</summary>
    private static (ProjectSession S, Document D) Pic(string[] rows, params string[] colors)
    {
        var s = ProjectSession.CreateNew(TestSupport.TempDir("hw"), TestSupport.NewProject("snes"));
        int w = rows[0].Length, h = rows.Length; s.Execute(new CreateDocumentCommand("pic", "sprite", w, h));
        for (int c = 0; c < colors.Length; c++)
        {
            var pts = new List<Pt>(); for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) if (rows[y][x] == (char)('1' + c)) pts.Add(new(x, y));
            if (pts.Count > 0) s.Execute(new PaintCommand("pic", "layer_1", 0, pts, colors[c]));
        }
        return (s, s.Project.GetDocument("pic"));
    }

    private static string[] Colors(ProjectSession s, int n) => Enumerable.Range(0, n).Select(i => s.Project.Theme.File.Colors[i + 1].Id).ToArray();

    [Fact]
    public void SnesTilesArePlanarWithTheFirstPixelInBit7AndTheirPaletteIs15Bit()
    {
        using var s0 = ProjectSession.CreateNew(TestSupport.TempDir("hw"), TestSupport.NewProject("snes")); var cols = Colors(s0, 4);
        var (s, d) = Pic(["12345678".Replace('5', '1').Replace('6', '2').Replace('7', '3').Replace('8', '4'), "........", "........", "........", "........", "........", "........", "........"], cols);
        using var _ = s; var r = HardwareExport.Build(s.Project, d, "snes");
        Assert.Equal(32, r.Tiles.Length); Assert.Equal(1, r.TileCount);
        // row 0 is colours 1 2 3 4 1 2 3 4 (the dots are transparent: '.' is not a colour digit)
        int[] row = [1, 2, 3, 4, 1, 2, 3, 4]; int b0 = 0, b1 = 0, b2 = 0, b3 = 0;
        for (int x = 0; x < 8; x++) { b0 |= (row[x] & 1) << (7 - x); b1 |= (row[x] >> 1 & 1) << (7 - x); b2 |= (row[x] >> 2 & 1) << (7 - x); b3 |= (row[x] >> 3 & 1) << (7 - x); }
        Assert.Equal([(byte)b0, (byte)b1], r.Tiles[0..2]); Assert.Equal([(byte)b2, (byte)b3], r.Tiles[16..18]);
        Assert.Equal([0xAA, 0x66, 0x11, 0x00], [r.Tiles[0], r.Tiles[1], r.Tiles[16], r.Tiles[17]]); // 1 2 3 4 1 2 3 4: plane 0 is 10101010, plane 1 is 01100110, plane 2 is 00010001, plane 3 is empty
        Assert.All(r.Tiles[2..16], b => Assert.Equal(0, b)); // transparent rows
        Assert.Equal(32, r.Palette.Length);
        var c1 = s.Project.Theme.Resolve(cols[0]); int w = BitConverter.ToUInt16(r.Palette, 2); Assert.Equal((c1.R >> 3, c1.G >> 3, c1.B >> 3), (w & 31, w >> 5 & 31, w >> 10 & 31)); // entry 1 is the first colour used
        Assert.Equal(0, BitConverter.ToUInt16(r.Palette, 0)); // entry 0 is the transparent colour
    }

    [Fact]
    public void MegaDriveTilesPackTwoPixelsAByteAndPalettesAre9BitBigEndian()
    {
        var s0 = ProjectSession.CreateNew(TestSupport.TempDir("hw"), TestSupport.NewProject("megadrive")); var cols = Colors(s0, 3); s0.Dispose();
        var rows = Enumerable.Repeat("........", 8).ToArray(); rows[0] = "12312312";
        var (s, d) = Pic(rows, cols); using var _ = s; s.Project.Theme.Id.GetHashCode();
        var r = HardwareExport.Build(s.Project, d, "megadrive");
        Assert.Equal([0x12, 0x31, 0x23, 0x12], r.Tiles[0..4]); Assert.Equal(32, r.Tiles.Length);
        var c1 = s.Project.Theme.Resolve(cols[0]); Assert.Equal((byte)(((c1.B >> 5) << 1) & 0x0E), r.Palette[2]); Assert.Equal((byte)(((c1.G >> 5) << 5) | ((c1.R >> 5) << 1)), r.Palette[3]);
        Assert.Equal(0, r.Palette[2] & 0xF1); // the high byte is 0000BBB0
    }

    [Fact]
    public void RepeatedAndFlippedTilesAreSharedAndTheTilemapSaysHow()
    {
        var s0 = ProjectSession.CreateNew(TestSupport.TempDir("hw"), TestSupport.NewProject("snes")); var cols = Colors(s0, 2); s0.Dispose();
        // 16x16: tile A at the top left, A again at the top right, A flipped horizontally bottom left, an empty tile bottom right
        string[] a = ["11111111", "12222221", "12111121", "12122121", "12122221", "12111111", "12222222", "11111111"];
        var rows = new string[16]; for (int y = 0; y < 8; y++) { rows[y] = a[y] + a[y]; rows[y + 8] = new string(a[y].Reverse().ToArray()) + "........"; }
        var (s, d) = Pic(rows, cols); using var _ = s; var r = HardwareExport.Build(s.Project, d, "snes");
        Assert.Equal((2, 2, 4, 1), (r.Columns, r.Rows, r.TileCount, 1)); Assert.Equal(2, r.UniqueTiles); Assert.Equal(64, r.Tiles.Length); // A and the empty tile
        ushort E(int i) => BitConverter.ToUInt16(r.Tilemap, i * 2);
        Assert.Equal((0, false), (E(0) & 0x3FF, (E(0) & 0x4000) != 0)); Assert.Equal(0, E(1) & 0x3FF); Assert.Equal((0, true), (E(2) & 0x3FF, (E(2) & 0x4000) != 0)); Assert.Equal(1, E(3) & 0x3FF);
        var plain = HardwareExport.Build(s.Project, d, "snes", 0, dedupe: false); Assert.Equal(128, plain.Tiles.Length); Assert.Equal(4, plain.UniqueTiles);
        var md = HardwareExport.Build(s.Project, d, "megadrive"); Assert.Equal(0x0800, md.Tilemap[4] << 8 & 0x0800 | (md.Tilemap[4] << 8 & 0x0800)); // big-endian horizontal flip bit
        Assert.Equal(0x08, md.Tilemap[4] & 0xF8);
    }

    [Fact]
    public void HardwareExportRefusesWhatCannotBeRepresentedAndPadsToWholeTiles()
    {
        var s0 = ProjectSession.CreateNew(TestSupport.TempDir("hw"), TestSupport.NewProject("snes")); var cols = Colors(s0, 4); s0.Dispose();
        var (s, d) = Pic(["1234", "1234", "1234"], cols); using var _ = s;
        var r = HardwareExport.Build(s.Project, d, "snes"); Assert.Equal(1, r.TileCount); Assert.Contains(r.Warnings, w => w.Contains("padded"));
        Assert.Throws<CommandException>(() => HardwareExport.Build(s.Project, d, "gba"));
        // a picture with 16 colours is refused with the fix named
        s.Execute(new CreateDocumentCommand("wide", "sprite", 16, 1)); var many = s.Project.Theme.File.Colors.Take(17).Skip(1).Select(c => c.Id).ToList();
        for (int i = 0; i < 16; i++) s.Execute(new PaintCommand("wide", "layer_1", 0, [new Pt(i, 0)], many[i]));
        Assert.Contains("quantize", Assert.Throws<CommandException>(() => HardwareExport.Build(s.Project, s.Project.GetDocument("wide"), "snes")).Message);
        s.Execute(new SetLayerPropertiesCommand("pic", "layer_1", opacity: 0.5)); Assert.Contains("partly transparent", Assert.Throws<CommandException>(() => HardwareExport.Build(s.Project, s.Project.GetDocument("pic"), "megadrive")).Message);
    }
}

public class PresetAndPreviewTests
{
    private static (ProjectSession S, Document D) Walker()
    {
        var s = Phase8Tests.Hero(); s.Execute(new AnimateCommand("hero", ["field_walk"], ["s", "e"])); return (s, s.Project.GetDocument("hero.field_walk"));
    }

    [Fact]
    public void EachEnginePresetWritesASheetAndTheDataThatEngineNeeds()
    {
        var (s, d) = Walker(); using var _ = s;
        var web = Presets.Build(s.Project, d, "web").ToDictionary(f => f.Name, f => f.Bytes);
        Assert.Equal(["hero.field_walk.html", "hero.field_walk.json", "hero.field_walk.png"], web.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        string html = Encoding.UTF8.GetString(web["hero.field_walk.html"]); Assert.Contains("hero.field_walk.png", html); Assert.Contains("frameTags", html); Assert.Contains("image-rendering:pixelated", html);
        var godot = Presets.Build(s.Project, d, "godot", "res://art/sprites").ToDictionary(f => f.Name, f => Encoding.UTF8.GetString(f.Bytes)); string tres = godot["hero.field_walk.tres"];
        Assert.StartsWith("[gd_resource type=\"SpriteFrames\"", tres); Assert.Contains("path=\"res://art/sprites/hero.field_walk.png\"", tres); Assert.Equal(8, tres.Split("type=\"AtlasTexture\"").Length - 1);
        Assert.Contains("&\"field_walk_s\"", tres); Assert.Contains("&\"field_walk_e\"", tres); Assert.Contains("\"speed\": 8.333", tres); Assert.Contains("\"loop\": true", tres); Assert.Contains("Rect2(48, 0, 48, 48)", tres);
        var unity = Presets.Build(s.Project, d, "unity").ToDictionary(f => f.Name, f => f.Bytes); var uj = JsonNode.Parse(unity["hero.field_walk.unity.json"])!;
        Assert.Equal(8, uj["sprites"]!.AsArray().Count); Assert.Equal(16, uj["pixelsPerUnit"]!.GetValue<int>()); Assert.Equal(2, uj["animations"]!.AsArray().Count);
        int sheetH = Png.ReadRgba(unity["hero.field_walk.png"]).H; Assert.Equal(sheetH - 48, uj["sprites"]![0]!["rect"]!["y"]!.GetValue<int>()); // Unity counts rows from the bottom
        Assert.Contains("AssetPostprocessor", Encoding.UTF8.GetString(unity["GridsmithSpriteImporter.cs"])); Assert.Contains("SpriteImportMode.Multiple", Encoding.UTF8.GetString(unity["GridsmithSpriteImporter.cs"]));
        Assert.Throws<CommandException>(() => Presets.Build(s.Project, d, "gamemaker"));
    }

    [Fact]
    public void ACrtPreviewHasScanlinesAMaskAndBloomAndIsTheSameEveryTime()
    {
        var px = new byte[4 * 4 * 4]; for (int i = 0; i < 16; i++) { px[i * 4] = 220; px[i * 4 + 1] = 200; px[i * 4 + 2] = 90; px[i * 4 + 3] = 255; } px[3] = 0; // one transparent pixel
        var (a, w, h) = CrtFilter.Apply(px, 4, 4, 6); var (b, _, _) = CrtFilter.Apply(px, 4, 4, 6); Assert.Equal((24, 24), (w, h)); Assert.Equal(a, b);
        int Lum(int x, int y) => a[(y * w + x) * 4] + a[(y * w + x) * 4 + 1] + a[(y * w + x) * 4 + 2];
        Assert.True(Lum(10, 9) > Lum(10, 6) + 20, "a line centre should be brighter than the gap between lines"); // row 9 is mid-line, row 6 the top edge
        Assert.NotEqual(a[(9 * w + 12) * 4], a[(9 * w + 13) * 4]); // the phosphor mask alternates colour across pixels
        Assert.True(a[(1 * w + 1) * 4 + 3] == 255 && Lum(1, 1) < 60, "transparent shows the dark screen"); Assert.Throws<CommandException>(() => CrtFilter.Apply(px, 4, 4, 1));
    }
}

public class ShortcutTests
{
    [Fact]
    public void EveryCommandHasAUniqueDefaultAndGesturesAreTidied()
    {
        var defaults = Shortcuts.Commands.Where(c => c.Default != null).Select(c => c.Default).ToList(); Assert.Equal(defaults.Count, defaults.Distinct().Count());
        Assert.Empty(new Shortcuts().Conflicts()); Assert.Equal("Ctrl+Shift+P", Shortcuts.Normalize("shift + ctrl + p")); Assert.Equal("F1", Shortcuts.Normalize("f1")); Assert.Equal("Ctrl+PageUp", Shortcuts.Normalize("ctrl+pageup"));
        Assert.Throws<FormatException>(() => Shortcuts.Normalize("Hyper+K")); Assert.Throws<FormatException>(() => Shortcuts.Normalize("Ctrl+Banana")); Assert.Throws<FormatException>(() => Shortcuts.Normalize("Ctrl+Ctrl+S")); Assert.Throws<FormatException>(() => Shortcuts.Normalize(""));
    }

    [Fact]
    public void ChangingAKeyRefusesAClashUnlessTakenOverAndEverythingSavesAndReloads()
    {
        var s = new Shortcuts(); s.Set("tool.pencil", "P"); Assert.Equal("P", s.Gesture("tool.pencil")); Assert.Equal("Ctrl+S", s.Gesture("project.save"));
        var ex = Assert.Throws<InvalidOperationException>(() => s.Set("tool.fill", "ctrl+s")); Assert.Contains("Save", ex.Message); Assert.Equal("G", s.Gesture("tool.fill"));
        s.Set("tool.fill", "ctrl+s", takeOver: true); Assert.Equal("Ctrl+S", s.Gesture("tool.fill")); Assert.Null(s.Gesture("project.save")); Assert.Empty(s.Conflicts());
        s.Set("help.open", null); Assert.Null(s.Gesture("help.open")); s.Reset("help.open"); Assert.Equal("F1", s.Gesture("help.open"));
        string path = Path.Combine(TestSupport.TempDir("sc"), "shortcuts.json"); s.Save(path); var back = Shortcuts.Load(path);
        Assert.Equal(s.Overrides, back.Overrides); Assert.Equal("Ctrl+S", back.Gesture("tool.fill"));
        File.WriteAllText(path, "{ \"Overrides\": { \"nope.cmd\": \"Ctrl+Q\", \"edit.undo\": \"Hyper+Z\", \"edit.redo\": \"ctrl+shift+z\" } }");
        var fixedUp = Shortcuts.Load(path); Assert.Equal("Ctrl+Z", fixedUp.Gesture("edit.undo")); Assert.Equal("Ctrl+Shift+Z", fixedUp.Gesture("edit.redo")); Assert.DoesNotContain("nope.cmd", fixedUp.Overrides.Keys);
        File.WriteAllText(path, "not json"); Assert.Empty(Shortcuts.Load(path).Overrides); s.ResetAll(); Assert.Empty(s.Overrides);
        Assert.Throws<ArgumentException>(() => s.Set("nope", "A"));
    }
}

public class HelpTests
{
    [Fact]
    public void TheHelpShipsInsideTheAppAndTellsHowToConnectClaudeAndMakeASpriteAndAMap()
    {
        var ids = HelpTopics.All.Select(t => t.Id).ToList(); foreach (var id in new[] { "getting-started", "connect-claude", "first-sprite", "first-map", "characters", "shortcuts", "troubleshooting" }) Assert.Contains(id, ids);
        var connect = HelpTopics.Get("connect-claude").Markdown; foreach (var must in new[] { ".mcpb", "Settings", "Extensions", "get_state", "Approve a folder", "GRIDSMITH_APPROVED_FOLDERS", "Pause" }) Assert.Contains(must, connect);
        Assert.Contains("Ctrl+Z", HelpTopics.Get("getting-started").Markdown); Assert.Contains("walk test", HelpTopics.Get("first-map").Markdown, StringComparison.OrdinalIgnoreCase); Assert.Contains("16x32", HelpTopics.Get("first-sprite").Markdown);
        Assert.All(HelpTopics.All, t => Assert.StartsWith("# ", t.Markdown.TrimStart()));
        // the shortcut table agrees with the defaults
        string sc = HelpTopics.Get("shortcuts").Markdown; foreach (var c in Shortcuts.Commands.Where(c => c.Id is "project.save" or "edit.undo" or "view.assets" or "help.open")) Assert.Contains(c.Default!, sc);
        Assert.Contains("Avalonia", HelpTopics.Notices); Assert.Contains("SkiaSharp", HelpTopics.Notices); Assert.Contains("not been decided", HelpTopics.Notices); Assert.Contains("yours to use", HelpTopics.Get("getting-started").Markdown);
    }

    [Fact]
    public void EveryToolInTheContractIsMentionedInTheDocsAndEveryHelpedMenuItemExists()
    {
        string tools = File.ReadAllText(Path.Combine(TestSupport.RepoRoot, "docs", "mcp-tools.md"));
        var missing = Gridsmith.Core.Api.ToolHost.ToolNames.Where(n => !tools.Contains(n)).ToList(); Assert.True(missing.Count == 0, "tools missing from docs/mcp-tools.md: " + string.Join(", ", missing));
        string main = File.ReadAllText(Path.Combine(TestSupport.RepoRoot, "src", "Gridsmith.App", "MainWindow.cs"));
        foreach (var item in new[] { "Save Claude connector (.mcpb)", "Approve a folder for Claude", "Pause Claude's edits", "Activity log", "Open convert workspace", "Set _projects folder" }) Assert.Contains(item, main);
    }
}

public class PerformanceTests
{
    [Fact]
    public void TheCharacterPipelineIsFastEnoughToUseWhileDrawing()
    {
        using var s = Phase8Tests.Hero(); var c = s.Project.Characters["hero"];
        // best of several runs: the tests run in parallel, so one slow run says nothing about the code
        double best = double.MaxValue;
        for (int rep = 0; rep < 6; rep++) { var sw = Stopwatch.StartNew(); for (int i = 0; i < 5; i++) foreach (var f in Facing.All) CharacterRenderer.Render(s.Project, c, f); sw.Stop(); best = Math.Min(best, sw.Elapsed.TotalMilliseconds / (5 * 8)); }
        var anim = Stopwatch.StartNew(); s.Execute(new AnimateCommand("hero", Animations.For("player"))); anim.Stop();
        var export = Stopwatch.StartNew(); LayeredExport.Build(s.Project, [c]); export.Stop();
        Console.WriteLine($"render one facing {best:F2} ms (best of 6); animate all 130 frames {anim.ElapsedMilliseconds} ms; layered export {export.ElapsedMilliseconds} ms");
        Assert.True(best < 12, $"a facing took {best:F1} ms even at its best");
        Assert.True(anim.ElapsedMilliseconds < 30000, $"animating the whole player took {anim.ElapsedMilliseconds} ms"); Assert.True(export.ElapsedMilliseconds < 60000, $"layered export took {export.ElapsedMilliseconds} ms");
    }
}

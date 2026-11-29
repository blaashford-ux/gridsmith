using Gridsmith.Core.Commands;
using Gridsmith.Core.Projects;
namespace Gridsmith.Core.Tests;

public static class TestSupport
{
    static TestSupport()
    {
        // Never talk to a Gridsmith window the user has open: tests get their own pipe name.
        Environment.SetEnvironmentVariable("GRIDSMITH_PIPE_NAME", "gridsmith-test-" + Guid.NewGuid().ToString("N")[..10]);
    }

    public static string RepoRoot { get; } = FindRoot();
    private static string FindRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "CLAUDE.md"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("repo root (CLAUDE.md) not found");
    }

    public static string TempDir(string tag = "gs")
    {
        string d = Path.Combine(Path.GetTempPath(), "gridsmith-tests", tag + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(d);
        return d;
    }

    public static Project NewProject(string theme = "megadrive") =>
        Project.CreateWithBundledTheme("demo", "Demo", theme);

    /// <summary>A project with a sprite that has painted pixels on two layers and two frames, tags and a slice.</summary>
    public static ProjectSession RichSession(string theme = "forest_test")
    {
        string themeId = theme;
        var proj = themeId == "forest_test"
            ? Project.Create("demo", "Demo", Formats.GsJson.Read<Formats.ThemeFile>(File.ReadAllBytes(Path.Combine(RepoRoot, "examples", "forest-test.theme.json")), "theme", 1, "forest"))
            : Project.CreateWithBundledTheme("demo", "Demo", themeId);
        var s = ProjectSession.CreateNew(TempDir("rich"), proj);
        s.Execute(new CreateDocumentCommand("hero", "sprite", 16, 32, frames: 2, frameMs: 120));
        s.Execute(new AddLayerCommand("hero", "outline_l", "Outline"));
        string c1 = proj.Theme.File.Colors[1].Id, c2 = proj.Theme.File.Colors[2].Id;
        s.Execute(new PaintCommand("hero", "layer_1", 0, [new(1, 1), new(2, 1), new(3, 1), new(3, 2)], c1));
        s.Execute(new PaintCommand("hero", "outline_l", 1, [new(5, 5)], c2));
        s.Execute(new AddTagCommand("hero", new Formats.TagDef { Name = "field_idle_s", From = 0, To = 1 }));
        s.Execute(new AddSliceCommand("hero", new Formats.SliceDef { Name = "hitbox", Rect = [2, 2, 8, 8], Kind = "hitbox" }));
        return s;
    }
}

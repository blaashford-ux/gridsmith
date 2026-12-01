using System.Text.RegularExpressions;
using Gridsmith.Core.Api;
using Xunit;

namespace Gridsmith.Core.Tests;

/// <summary>The agent skills (skills/) must stay true to the tools: every skill is well formed and every tool it names exists.</summary>
public class SkillsTests
{
    private static readonly string Dir = Path.Combine(TestSupport.RepoRoot, "skills");
    private static IEnumerable<string> SkillFiles => Directory.GetDirectories(Dir).Select(d => Path.Combine(d, "SKILL.md")).Where(File.Exists);

    [Fact]
    public void EverySkillHasAMatchingNameAndADescription()
    {
        var files = SkillFiles.ToList();
        Assert.True(files.Count >= 8, "expected the eight Gridsmith skills");
        foreach (var f in files)
        {
            string t = File.ReadAllText(f).Replace("\r\n", "\n");
            Assert.StartsWith("---\n", t);
            var m = Regex.Match(t, @"^---\nname: (?<n>[a-z0-9-]+)\ndescription: (?<d>.+)\n---\n");
            Assert.True(m.Success, f + ": needs name and description in the frontmatter");
            Assert.Equal(Path.GetFileName(Path.GetDirectoryName(f)), m.Groups["n"].Value);
            Assert.InRange(m.Groups["d"].Value.Length, 80, 1024);
        }
    }

    [Fact]
    public void EveryToolNamedInASkillExists()
    {
        var tools = ToolHost.ToolNames.ToHashSet();
        // snake_case words in backticks that start like a tool name. Enum values and check names (field_walk, loop_jump) do not.
        string[] verbs = ["get", "list", "set", "create", "edit", "check", "preview", "render", "save", "run", "build", "add", "delete", "rename", "import", "export", "publish", "plan", "generate", "place", "define", "assemble", "suggest", "spin", "fit", "adjust", "compare", "read", "select", "manage", "override", "convert", "validate", "link", "play", "analyze", "cancel", "regenerate", "job", "open", "make", "animate", "draw", "quantize", "undo", "redo", "checkpoint", "pack", "preview", "describe"];
        var bad = new List<string>();
        foreach (var f in SkillFiles)
            foreach (Match m in Regex.Matches(File.ReadAllText(f), @"`([a-z]+(?:_[a-z]+)*)[ `{]"))
            {
                string w = m.Groups[1].Value;
                if (verbs.Contains(w.Split('_')[0]) && !tools.Contains(w) && w is not ("set_props" or "set_ms" or "add_layer" or "set_layer") && w.Contains('_')) bad.Add($"{Path.GetFileName(Path.GetDirectoryName(f))}: {w}");
            }
        Assert.True(bad.Count == 0, "tools named in skills that do not exist: " + string.Join(", ", bad.Distinct()));
        // and the other way: every tool is mentioned by some skill, so none is left without guidance
        string all = string.Join("\n", SkillFiles.Select(File.ReadAllText));
        var unmentioned = tools.Where(t => !all.Contains(t)).OrderBy(t => t).ToList();
        Assert.True(unmentioned.Count == 0, "tools no skill mentions: " + string.Join(", ", unmentioned));
    }
}

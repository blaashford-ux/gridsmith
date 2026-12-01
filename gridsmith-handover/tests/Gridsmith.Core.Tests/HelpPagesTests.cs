using System.Text.RegularExpressions;
using Gridsmith.Core.Api;
using Gridsmith.Core.Settings;
using Xunit;

namespace Gridsmith.Core.Tests;

/// <summary>The help is a set of pages that link to each other, can be searched, covers every kind of asset, and names only tools that exist.</summary>
public class HelpPagesTests
{
    private static readonly string[] AssetPages = ["sprites", "convert", "recipes", "tilesets", "maps", "world", "backgrounds", "characters", "bodies-and-pieces", "rigs", "animation", "portraits", "sounds", "export"];

    [Fact]
    public void EveryAssetTypeHasAPageWithAWithClaudeSection()
    {
        var ids = HelpTopics.All.Select(t => t.Id).ToList();
        foreach (var id in AssetPages.Concat(["window", "themes", "using-claude", "skills", "tool-reference", "files", "connect-claude"])) Assert.Contains(id, ids);
        foreach (var id in AssetPages) Assert.True(HelpTopics.Get(id).Markdown.Contains("## With Claude"), id + " needs a With Claude section (how to work with it over MCP)");
        Assert.Contains("Ctrl+Z", HelpTopics.Get("window").Markdown);
    }

    [Fact]
    public void EveryLinkGoesSomewhereAndEveryPageCanBeReached()
    {
        var ids = HelpTopics.All.Select(t => t.Id).ToHashSet();
        var incoming = ids.ToDictionary(i => i, _ => 0);
        foreach (var t in HelpTopics.All)
        {
            Assert.True(t.Links.Count > 0, t.Id + " links to no other page");
            foreach (var l in t.Links) { Assert.True(ids.Contains(l), $"{t.Id} links to '{l}', which is not a page"); if (l != t.Id) incoming[l]++; }
        }
        Assert.All(incoming, kv => Assert.True(kv.Value > 0, kv.Key + " is not linked from any other page"));
        // getting-started leads to every asset page
        var start = HelpTopics.Get("getting-started").Links; foreach (var a in AssetPages) Assert.Contains(a, start);
    }

    [Fact]
    public void SearchFindsPagesByWordAndRanksTitlesFirst()
    {
        Assert.Equal("sounds", HelpTopics.Search("birdsong").First().Topic.Id);
        Assert.Equal("maps", HelpTopics.Search("walk test").First().Topic.Id);
        Assert.Equal("sounds", HelpTopics.Search("sounds").First().Topic.Id);   // a word in the title ranks first
        Assert.Empty(HelpTopics.Search("zzzqqqxx"));
        Assert.Empty(HelpTopics.Search("   "));
        var two = HelpTopics.Search("tileset terrain"); Assert.All(two, h => { string m = (h.Topic.Title + h.Topic.Markdown).ToLowerInvariant(); Assert.Contains("tileset", m); Assert.Contains("terrain", m); });
        Assert.DoesNotContain("**", HelpTopics.Search("pixel perfect").First().Snippet);
        Assert.Contains("onion", HelpTopics.Search("onion skin").First().Snippet, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ToolsNamedInTheHelpExistAndTheReferenceListsEveryTool()
    {
        var tools = ToolHost.ToolNames.ToHashSet();
        string[] verbs = ["get", "list", "set", "create", "edit", "check", "preview", "render", "save", "run", "build", "add", "delete", "rename", "import", "export", "publish", "plan", "generate", "place", "define", "assemble", "suggest", "spin", "fit", "adjust", "compare", "read", "select", "manage", "override", "convert", "validate", "link", "play", "analyze", "cancel", "regenerate", "job", "open", "make", "animate", "draw", "quantize", "undo", "redo", "checkpoint", "pack", "describe"];
        var bad = new List<string>();
        foreach (var t in HelpTopics.All)
            foreach (Match m in Regex.Matches(t.Markdown, @"`([a-z]+(?:_[a-z]+)*)[ `{(]"))
            {
                string w = m.Groups[1].Value;
                // check_world, link_maps and get_world are planned (see the world page), so they may be named only there
                if (verbs.Contains(w.Split('_')[0]) && w.Contains('_') && !tools.Contains(w) && !(t.Id == "world" && w is "check_world" or "link_maps" or "get_world")) bad.Add($"{t.Id}: {w}");
            }
        Assert.True(bad.Count == 0, "tools named in the help that do not exist: " + string.Join(", ", bad.Distinct()));
        string reference = HelpTopics.Get("tool-reference").Markdown;
        var missing = tools.Where(n => !reference.Contains("`" + n + "`")).ToList();
        Assert.True(missing.Count == 0, "tool-reference lacks: " + string.Join(", ", missing));
    }
}

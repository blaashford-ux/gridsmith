using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Api;
using Gridsmith.Ipc;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;
namespace Gridsmith.Core.Tests;

/// <summary>Runs the real stdio server as a child process and drives it like Claude Code would.</summary>
public class McpStdioTests
{
    private static string ServerExe()
    {
        var cand = Directory.EnumerateFiles(Path.Combine(TestSupport.RepoRoot, "src", "Gridsmith.Mcp", "bin"), "gridsmith-mcp.exe", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        return cand ?? throw new FileNotFoundException("gridsmith-mcp.exe was not built");
    }

    private static async Task<McpClient> Connect(string approve)
    {
        var t = new StdioClientTransport(new StdioClientTransportOptions { Name = "gridsmith", Command = ServerExe(), Arguments = ["--approve", approve], EnvironmentVariables = new Dictionary<string, string?> { ["GRIDSMITH_PIPE_NAME"] = "gridsmith-test-headless-" + Guid.NewGuid().ToString("N")[..8] } });
        return await McpClient.CreateAsync(t);
    }

    private static JsonObject Text(CallToolResult r) => JsonNode.Parse(r.Content.OfType<TextContentBlock>().First().Text)!.AsObject();
    private static async Task<CallToolResult> Call(McpClient c, string tool, string json) =>
        await c.CallToolAsync(tool, JsonSerializer.Deserialize<Dictionary<string, object?>>(json)!);

    [Fact]
    public async Task ServerListsEveryContractToolWithADescriptionAndExample()
    {
        var root = TestSupport.TempDir("e2e");
        await using var c = await Connect(root);
        var tools = await c.ListToolsAsync();
        var names = tools.Select(t => t.Name).ToHashSet();
        foreach (var n in ToolHost.ToolNames) Assert.Contains(n, names);
        foreach (var t in tools) Assert.Contains("Example:", t.Description ?? "", StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClaudeAsksForALoopingBirdsongOverStdio()
    {
        var w = new ToolWorld(); await using var c = await Connect(w.Root);
        await Call(c, "create_project", $"{{\"name\":\"Birds\",\"path\":\"{w.P("game")}\",\"themeId\":\"endesga32\"}}");
        var list = await Call(c, "list_sound_recipes", "{\"query\":\"bird\"}"); Assert.Contains("birdsong", Text(list)["sounds"]!.ToJsonString());
        var saved = await Call(c, "save_sound", "{\"from\":\"birdsong\",\"id\":\"forest_birds\",\"params\":{\"calls\":14},\"seed\":3}");
        Assert.True(saved.IsError != true, string.Join(" ", saved.Content.OfType<TextContentBlock>().Select(t => t.Text)));
        Assert.Contains(saved.Content, b => b is ImageContentBlock); Assert.Empty(Text(saved)["report"]!["problems"]!.AsArray());
        var bad = await Call(c, "render_sound", "{\"id\":\"birdsong\",\"params\":{\"calls\":999}}");
        Assert.True(bad.IsError == true); Assert.Contains("calls", bad.Content.OfType<TextContentBlock>().First().Text);
        var play = await Call(c, "play_sound", "{\"id\":\"forest_birds\",\"loop\":true}"); Assert.True(play.IsError != true);
    }

    [Fact]
    public async Task ClaudeCreatesAProjectConvertsAPhotoToA16x32SpriteEditsItAndChecksItsPreview()
    {
        var w = new ToolWorld(); // only used for the photo and folder
        await using var c = await Connect(w.Root);
        string P(string rel) => w.P(rel);

        var created = await Call(c, "create_project", $"{{\"name\":\"Villagers\",\"path\":\"{P("game")}\",\"themeId\":\"endesga32\"}}");
        Assert.True(created.IsError != true, string.Join(" ", created.Content.OfType<TextContentBlock>().Select(t => t.Text)));
        Assert.Equal("villagers", Text(created)["projectId"]!.GetValue<string>());

        var imp = await Call(c, "import_image", $"{{\"path\":\"{P("villager photo.png")}\",\"outputSize\":[16,32]}}");
        Assert.True(imp.IsError != true, string.Join(" ", imp.Content.OfType<TextContentBlock>().Select(t => t.Text)));
        Assert.Contains(imp.Content, b => b is ImageContentBlock);
        string doc = Text(imp)["documentId"]!.GetValue<string>(), layer = Text(imp)["layerId"]!.GetValue<string>();

        await Call(c, "set_adjustments", $"{{\"documentId\":\"{doc}\",\"layerId\":\"{layer}\",\"remove\":{{\"method\":\"flood\",\"seeds\":[[1,1]],\"tolerance\":0.1}}}}");
        await Call(c, "set_sampling", $"{{\"documentId\":\"{doc}\",\"layerId\":\"{layer}\",\"method\":\"median\"}}");
        await Call(c, "manage_layers", $"{{\"documentId\":\"{doc}\",\"action\":\"add\",\"layer\":\"touchup\"}}");
        var draw = await Call(c, "draw", $"{{\"documentId\":\"{doc}\",\"layer\":\"touchup\",\"frame\":0,\"ops\":[{{\"op\":\"rect\",\"rect\":[2,2,4,4],\"color\":\"endesga32.01\",\"fill\":true}}]}}");
        Assert.True(draw.IsError != true, string.Join(" ", draw.Content.OfType<TextContentBlock>().Select(t => t.Text)));

        var preview = await Call(c, "render_preview", $"{{\"documentId\":\"{doc}\",\"scale\":16,\"labels\":true}}");
        var img = preview.Content.OfType<ImageContentBlock>().First();
        Assert.Equal("image/png", img.MimeType);
        Assert.True(Convert.FromBase64String(System.Text.Encoding.ASCII.GetString(img.Data.ToArray())).Length > 500);

        var read = Text(await Call(c, "read_pixels", $"{{\"documentId\":\"{doc}\",\"rect\":[0,0,8,8]}}"));
        Assert.Equal(8, read["rows"]!.AsArray().Count);

        // an error comes back as a structured result Claude can act on
        var bad = await Call(c, "draw", $"{{\"documentId\":\"{doc}\",\"layer\":\"touchup\",\"frame\":0,\"ops\":[{{\"op\":\"pixels\",\"points\":[[40,40]],\"color\":\"endesga32.01\"}}]}}");
        Assert.True(bad.IsError);
        var err = Text(bad);
        Assert.Equal("out_of_range", err["code"]!.GetValue<string>());
        Assert.Contains("canvas", err["message"]!.GetValue<string>());

        var save = await Call(c, "save", "{}");
        Assert.True(save.IsError != true, string.Join(" ", save.Content.OfType<TextContentBlock>().Select(t => t.Text)));
        Assert.True(File.Exists(Path.Combine(P("game"), "project.json")));
        Assert.True(File.Exists(Path.Combine(P("game"), "sources", "villager_photo.png")));
    }

    [Fact]
    public async Task UnapprovedFoldersAreRefusedOverTheWire()
    {
        var w = new ToolWorld(); var other = TestSupport.TempDir("elsewhere");
        await using var c = await Connect(w.Root);
        var r = await Call(c, "create_project", $"{{\"name\":\"x\",\"path\":\"{other.Replace("\\", "/")}/p\",\"themeId\":\"pico8\"}}");
        Assert.True(r.IsError);
        Assert.Equal("locked", Text(r)["code"]!.GetValue<string>());
    }
}

public class PipeTests
{
    [Fact]
    public async Task AppAndServerShareOneEngineOverTheNamedPipe()
    {
        var w = new ToolWorld();
        using var appHost = w.Host; // the "app": owns the open project and the activity log
        using var server = new PipeServer(appHost);
        server.Start();
        using var client = await Task.Run(() => { for (int i = 0; i < 50; i++) { var c = PipeClient.Connect(200); if (c != null) return c; Thread.Sleep(50); } return null; })
            ?? throw new Exception("pipe did not come up");
        var created = client.Call("create_project", JsonNode.Parse($"{{\"name\":\"Piped\",\"path\":\"{w.P("pp")}\",\"themeId\":\"pico8\"}}")!.AsObject());
        Assert.Equal("piped", created.Data["projectId"]!.GetValue<string>());
        Assert.NotNull(appHost.Session); // the app's own session now holds the project
        client.Call("create_document", JsonNode.Parse("{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[8,8]}")!.AsObject());
        var r = client.Call("render_preview", JsonNode.Parse("{\"documentId\":\"a\"}")!.AsObject());
        Assert.NotEmpty(r.Images);
        Assert.Contains(appHost.Activity, e => e.Tool == "create_document");
        // errors cross the pipe with their code and field
        var e = Assert.Throws<ToolError>(() => client.Call("render_preview", JsonNode.Parse("{\"documentId\":\"zzz\"}")!.AsObject()));
        Assert.Equal("not_found", e.Code); Assert.Equal("documentId", e.Field);
        // pause set in the app blocks edits arriving over the pipe
        appHost.Paused = true;
        Assert.Equal("paused_by_user", Assert.Throws<ToolError>(() => client.Call("create_document", JsonNode.Parse("{\"kind\":\"sprite\",\"id\":\"b\"}")!.AsObject())).Code);
    }
}

using System.IO.Compression;
using System.Text.Json.Nodes;
using Gridsmith.Core.Api;
using Gridsmith.Core.Util;
using SkiaSharp;
namespace Gridsmith.Core.Export;

/// <summary>
/// Builds the .mcpb file (an MCP Bundle: a zip with a manifest.json and the server) that Claude Desktop installs by drop-in.
/// The server folder must be self-contained so it runs on a machine with no .NET installed.
/// </summary>
public static class McpBundle
{
    public const string ServerExe = "gridsmith-mcp.exe";

    public static JsonObject Manifest(string version, string defaultProjectsFolder)
    {
        var tools = new JsonArray();
        foreach (var t in ToolHost.ToolNames) tools.Add(new JsonObject { ["name"] = t, ["description"] = "Gridsmith: " + t.Replace('_', ' ') });
        return new JsonObject
        {
            ["manifest_version"] = "0.2",
            ["name"] = "gridsmith",
            ["display_name"] = "Gridsmith",
            ["version"] = version,
            ["description"] = "Make 16-bit sprites, tilesets and portraits with Claude: convert photos to pixel art, draw, recolour, run recipes and publish an asset pack to your game.",
            ["long_description"] = "Gridsmith is a free Windows studio for 16-bit game art. This connector lets Claude create projects, convert images through an adjustable grid, draw with batched operations, run recipes, check hardware profiles and publish asset packs. If the Gridsmith app is open, Claude works live in it; if not, the same engine runs in the background. Claude can only touch your projects folder and folders you approve.",
            ["author"] = new JsonObject { ["name"] = "Gridsmith" },
            ["icon"] = "icon.png",
            ["server"] = new JsonObject
            {
                ["type"] = "binary",
                ["entry_point"] = "server/" + ServerExe,
                ["mcp_config"] = new JsonObject
                {
                    ["command"] = "${__dirname}/server/" + ServerExe,
                    ["args"] = new JsonArray("--approve", "${user_config.projects_folder}"),
                },
            },
            ["tools"] = tools,
            ["tools_generated"] = false,
            ["user_config"] = new JsonObject
            {
                ["projects_folder"] = new JsonObject
                {
                    ["type"] = "directory", ["title"] = "Projects folder",
                    ["description"] = "The folder that holds your Gridsmith projects. Claude may create and edit projects here and read images from here.",
                    ["required"] = true, ["default"] = defaultProjectsFolder,
                },
            },
            ["compatibility"] = new JsonObject { ["platforms"] = new JsonArray("win32") },
            ["keywords"] = new JsonArray("pixel art", "sprites", "game art", "tilemap", "16-bit"),
            ["license"] = "UNLICENSED",
        };
    }

    /// <summary>A 128x128 icon: a pixel grid with a few lit squares, drawn here so no image file has to ship.</summary>
    public static byte[] Icon()
    {
        using var surface = SKSurface.Create(new SKImageInfo(128, 128, SKColorType.Rgba8888, SKAlphaType.Premul));
        var c = surface.Canvas; c.Clear(new SKColor(32, 34, 46));
        using var paint = new SKPaint { IsAntialias = false };
        uint[] cols = [0xFF3E7C45, 0xFF5FA85A, 0xFF9AD16B, 0xFFD6A24A, 0xFFB5563F, 0xFF4B5E8F];
        var rnd = new Pcg32(7);
        for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++)
        {
            paint.Color = new SKColor(rnd.NextInt(0, 3) == 0 ? 0xFF2A2D3C : cols[rnd.NextInt(0, cols.Length - 1)]);
            c.DrawRect(8 + x * 14, 8 + y * 14, 12, 12, paint);
        }
        using var snap = surface.Snapshot(); using var data = snap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>Writes the bundle. serverDir is the published, self-contained server folder.</summary>
    public static (int Files, long Bytes) Build(string serverDir, string outPath, string version, string defaultProjectsFolder, bool overwrite = true)
    {
        if (!File.Exists(Path.Combine(serverDir, ServerExe))) throw new CommandException($"server: '{Path.Combine(serverDir, ServerExe)}' was not found. Build Gridsmith so the server folder is created next to the app.");
        if (File.Exists(outPath) && !overwrite) throw new CommandException($"needs overwrite: '{outPath}' already exists.");
        string tmp = outPath + ".tmp"; int n = 0;
        var stamp = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            void Add(string name, byte[] bytes) { var e = zip.CreateEntry(name, CompressionLevel.Optimal); e.LastWriteTime = stamp; using var s = e.Open(); s.Write(bytes); n++; }
            Add("manifest.json", Formats.GsJson.NodeToBytes(Manifest(version, defaultProjectsFolder)));
            Add("icon.png", Icon());
            foreach (var f in Directory.EnumerateFiles(serverDir, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            {
                string rel = Path.GetRelativePath(serverDir, f).Replace('\\', '/');
                if (rel.EndsWith(".pdb")) continue; // debug symbols only make the download bigger
                Add("server/" + rel, File.ReadAllBytes(f));
            }
        }
        File.Move(tmp, outPath, overwrite: true);
        return (n, new FileInfo(outPath).Length);
    }
}

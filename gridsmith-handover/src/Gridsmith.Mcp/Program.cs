using System.ComponentModel;
using System.Reflection;
using Gridsmith.Core.Api;
using Gridsmith.Core.Themes;
using Gridsmith.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;

// Optional: --approve <folder> (repeatable) approves a folder for this server. The user sets this, never Claude.
var approved = ApprovedFolders.FromEnvironment();
for (int i = 0; i < args.Length - 1; i++) if (args[i] == "--approve") approved.Add(args[i + 1]);

var builder = Host.CreateApplicationBuilder(args.Where(a => a != "--approve").ToArray());
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace); // stdout belongs to the protocol
builder.Services.AddSingleton(new Backend(new ToolHost(approved)));
builder.Services.AddMcpServer().WithStdioServerTransport().WithTools<GridsmithTools>().WithResources<GridsmithResources>();
await builder.Build().RunAsync();

namespace Gridsmith.Mcp
{
    /// <summary>Readable help Claude can pull in: formats and rules, served from the same files the app uses.</summary>
    [McpServerResourceType]
    public sealed class GridsmithResources(Backend backend)
    {
        private static string Embedded(string name)
        {
            var asm = typeof(GridsmithResources).Assembly;
            using var s = asm.GetManifestResourceStream(name) ?? throw new InvalidOperationException("missing resource " + name);
            using var r = new StreamReader(s); return r.ReadToEnd();
        }

        [McpServerResource(UriTemplate = "gridsmith://recipe-format", Name = "recipe-format", MimeType = "text/markdown"), Description("How recipes are written (declarative JSON). Available from phase 5; this is the format reference.")]
        public string RecipeFormat() => Embedded("docs/recipes.md") + "\n\n## JSON schema\n\n```json\n" + Embedded("schemas/recipe.schema.json") + "\n```\n";

        [McpServerResource(UriTemplate = "gridsmith://sound-format", Name = "sound-format", MimeType = "text/markdown"), Description("How sounds are written (declarative JSON), what the ops do, and how to check a sound you cannot hear.")]
        public string SoundFormat() => Embedded("docs/sounds.md") + "\n\n## JSON schema\n\n```json\n" + Embedded("schemas/sound.schema.json") + "\n```\n";

        [McpServerResource(UriTemplate = "gridsmith://draw-ops", Name = "draw-ops", MimeType = "application/json"), Description("JSON schema of the arguments of the draw tool.")]
        public string DrawOps() => Embedded("schemas/draw-ops.schema.json");

        [McpServerResource(UriTemplate = "gridsmith://profiles", Name = "profiles", MimeType = "text/markdown"), Description("The 16-bit profiles and their limits.")]
        public string Profiles() => """
            # Profiles
            | Profile | Master colours | Sub-palettes | Usual sprite and tile sizes |
            | --- | --- | --- | --- |
            | free (default) | 24-bit, soft cap 256 per document | optional | any; 16x16 tiles, 16x32 characters |
            | snes | 15-bit (32,768) | up to 8 sprite palettes of 15 colours plus transparent | sprites 8, 16, 32 or 64 square, two sizes at a time; tiles 8 or 16 |
            | megadrive | 9-bit (512) | 4 palettes of 15 colours plus transparent | sprites 8 to 32 per side in steps of 8; tiles 8 |
            | custom | user-defined | user-defined | user-defined |
            Breaches warn by default and can be set to block. The validator arrives in a later phase.
            """;

        [McpServerResource(UriTemplate = "gridsmith://animation-list", Name = "animation-list", MimeType = "text/markdown"), Description("The fixed animation set (built in a later phase).")]
        public string AnimationList() => """
            # Animation set
            field idle (4 x 200 ms, loop), field walk (4 or 8 x 120 ms, loop), use tool (5 x 80-160 ms), mob move (4 x 140 ms),
            battle idle (4 x 180 ms), attack (5), skill (6), defend (3), hurt (3), collapse (5).
            Field animations use eight facings; battle animations use a pure side view.
            """;

        [McpServerResource(UriTemplate = "gridsmith://theme", Name = "theme", MimeType = "application/json"), Description("The current project's colour theme with its ramps, or the list of built-in themes if no project is open.")]
        public string Theme()
        {
            var r = backend.Call(backend.Local.Session == null ? "list_themes" : "get_state", new System.Text.Json.Nodes.JsonObject());
            return r.Data.ToJsonString();
        }
    }
}

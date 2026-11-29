using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

// Phase 8: random characters.
public sealed partial class ToolHost
{
    private ToolResponse SetGenerationRulesTool(Args a)
    {
        var s = Need(); string kind = a.OneOf("kind", "player", "woman", "townsfolk", "mob"); var rules = a.Obj("rules") ?? throw new ToolError("invalid_argument", "set_generation_rules: 'rules' is required: {bodies:{male:1}, slots:{hair:[{id,weight}]}, swatches:{hair:[names]}}.", "rules");
        var file = s.Project.CharacterRules == null ? new CharacterRulesFile() : TileJson.Clone(s.Project.CharacterRules);
        file.Rules[kind] = JsonSerializer.Deserialize<KindRules>(rules.ToJsonString(), GsJson.Options)!;
        if (a.Obj("swatches") is { } sw)
        {
            file.Swatches ??= new();
            foreach (var (role, names) in sw) foreach (var (name, cols) in names!.AsObject()) { if (!file.Swatches.TryGetValue(role, out var d)) file.Swatches[role] = d = new(); d[name] = cols!.AsArray().Select(c => c!.GetValue<string>()).ToList(); }
        }
        s.Execute(new SetGenerationRulesCommand(file));
        return new ToolResponse { Data = Ok(new JsonObject { ["kind"] = kind, ["kinds"] = new JsonArray(file.Rules.Keys.Select(k => (JsonNode?)k).ToArray()) }, ["characters.json"]) };
    }

    private ToolResponse PreviewRandomCharactersTool(Args a)
    {
        var s = Need(); string kind = a.OneOf("kind", "player", "woman", "townsfolk", "mob"); int count = a.Int("count"); long seed = (long)(a.OptNum("seed") ?? 1);
        if (count < 1 || count > 64) throw new ToolError("out_of_range", $"preview_random_characters: 'count' is {count} but must be 1 to 64.", "count");
        var rules = s.Project.CharacterRules ?? throw new ToolError("not_ready", "preview_random_characters: no generation rules yet. Call set_generation_rules first.", "kind");
        var specs = new JsonArray(); var rgbas = new List<byte[]>(); var warnings = new List<string>();
        for (int i = 0; i < count; i++)
        {
            long sd = seed + i; CharacterSpec spec;
            try { spec = RandomCharacters.Generate(rules, kind, sd); } catch (CommandException e) { throw new ToolError("invalid_argument", e.Message, "kind"); }
            var c = RandomCharacters.ToCharacter(s.Project, spec); foreach (var w in CharacterRenderer.Compose(s.Project, c, "s").Warnings) warnings.Add($"seed {sd}: {w}");
            var img = CharacterRenderer.Render(s.Project, c, "s"); rgbas.Add(RandomCharacters.Recolor(s.Project, img, RandomCharacters.SwatchColors(rules, s.Project.Theme, spec)));
            specs.Add(new JsonObject { ["seed"] = sd, ["body"] = spec.Body, ["items"] = JsonSerializer.SerializeToNode(spec.Items), ["swatches"] = JsonSerializer.SerializeToNode(spec.Swatches) });
        }
        var (w2, h2) = CharacterRenderer.FrameSize(s.Project); int scale = 2, cols = Math.Min(8, count), rows = (count + cols - 1) / cols; int sw2 = cols * w2 * scale;
        var sheet = new byte[sw2 * rows * h2 * scale * 4];
        for (int i = 0; i < sheet.Length; i += 4) { sheet[i] = 104; sheet[i + 1] = 132; sheet[i + 2] = 108; sheet[i + 3] = 255; }
        for (int n = 0; n < count; n++) for (int y = 0; y < h2; y++) for (int x = 0; x < w2; x++)
        {
            int o = (y * w2 + x) * 4; if (rgbas[n][o + 3] == 0) continue;
            for (int dy = 0; dy < scale; dy++) for (int dx = 0; dx < scale; dx++) { int t = (((n / cols) * h2 * scale + y * scale + dy) * sw2 + (n % cols) * w2 * scale + x * scale + dx) * 4; Buffer.BlockCopy(rgbas[n], o, sheet, t, 4); }
        }
        var r = new ToolResponse { Data = Ok(new JsonObject { ["kind"] = kind, ["specs"] = specs }, null, warnings.Distinct().Take(10)) };
        r.Images.Add(new ToolImage { Label = $"{count} random {kind} characters from seed {seed}", Png = Previews.Render(sheet, sw2, rows * h2 * scale, null, 1, false) }); return r;
    }
}

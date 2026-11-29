using System.Text.Json.Nodes;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

// Phase 9: portraits.
public sealed partial class ToolHost
{
    private CharacterFile SpecToCharacter(JsonObject spec, out Dictionary<string, string[]>? previewSwatches)
    {
        previewSwatches = null; var s = Need(); var c = new CharacterFile { Id = "portrait_preview", Kind = "player", Body = spec["body"]?.GetValue<string>() ?? "male" };
        BodyLibrary.Get(s.Project, c.Body, "spec.body");
        if (spec["items"] is JsonObject items) foreach (var (slot, v) in items) { string? id = v?.GetValue<string>(); if (id != null) { if (!s.Project.Pieces.ContainsKey(id)) throw new ToolError("not_found", $"spec.items.{slot}: piece '{id}' does not exist. Pieces: {string.Join(", ", s.Project.Pieces.Keys)}.", "spec", s.Project.Pieces.Keys); c.Pieces.Add(id); } }
        if (spec["swatches"] is JsonObject sw)
        {
            c.Swatches = new();
            foreach (var (role, v) in sw)
            {
                string name = v!.GetValue<string>(); string? mat = SwapRoles.MaterialOf(role) ?? throw new ToolError("invalid_argument", $"spec.swatches: role '{role}' must be one of {string.Join(", ", SwapRoles.All)}.", "spec", SwapRoles.All);
                var rules = s.Project.CharacterRules; string[]? cols = rules?.Swatches != null && rules.Swatches.TryGetValue(role, out var all) && all.TryGetValue(name, out var l) ? l.ToArray() : null;
                if (cols == null) throw new ToolError("not_found", $"spec.swatches.{role}: swatch '{name}' is not defined. Define it with set_generation_rules.", "spec");
                // the portrait preview recolours with the exact swatch colours below
                (previewSwatches ??= new())[role] = cols!;
            }
        }
        return c;
    }

    private ToolResponse PreviewPortraitTool(Args a)
    {
        var s = Need(); var spec = a.Obj("spec") ?? throw new ToolError("invalid_argument", "preview_portrait: 'spec' is required: {body, items:{hair,outfit,accessory}, swatches:{hair,skin,main}}.", "spec");
        var c = SpecToCharacter(spec, out var sw); var expr = a.Opt("expression");
        if (expr != null && !BustLibrary.Expressions.Contains(expr)) throw new ToolError("invalid_argument", $"preview_portrait: 'expression' is '{expr}' but must be one of {string.Join(", ", BustLibrary.Expressions)}.", "expression", BustLibrary.Expressions);
        var list = expr != null ? [expr] : BustLibrary.Expressions.ToList(); var warnings = new List<string>(); var items = new List<(string, Img)>();
        foreach (var e in list) items.Add((e, PortraitRender.Render(s.Project, c, e, warnings)));
        var r = new ToolResponse { Data = Ok(new JsonObject { ["body"] = c.Body, ["bust"] = BustLibrary.BustFor(c.Body), ["expressions"] = new JsonArray(list.Select(x => (JsonNode?)x).ToArray()), ["pieces"] = new JsonArray(c.Pieces.Select(x => (JsonNode?)x).ToArray()) }, null, warnings.Distinct()) };
        if (sw is { Count: > 0 }) r.Images.Add(new ToolImage { Label = "portrait", Png = RecolouredSheet(s.Project, items, sw) }); else r.Images.Add(SheetOf(s.Project, "portrait", items, 2, 3));
        return r;
    }

    private static byte[] RecolouredSheet(Projects.Project p, IReadOnlyList<(string Label, Img Image)> items, Dictionary<string, string[]> swatches)
    {
        int cols = Math.Min(3, items.Count), rows = (items.Count + cols - 1) / cols; int w = items[0].Image.W, h = items[0].Image.H, sc = 2; int sw = cols * w * sc; var sheet = new byte[sw * rows * h * sc * 4];
        for (int i = 0; i < sheet.Length; i += 4) { sheet[i] = 104; sheet[i + 1] = 132; sheet[i + 2] = 108; sheet[i + 3] = 255; }
        for (int n = 0; n < items.Count; n++)
        {
            var rgba = RandomCharacters.Recolor(p, items[n].Image, swatches);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int o = (y * w + x) * 4; if (rgba[o + 3] == 0) continue; for (int dy = 0; dy < sc; dy++) for (int dx = 0; dx < sc; dx++) Buffer.BlockCopy(rgba, o, sheet, (((n / cols) * h * sc + y * sc + dy) * sw + (n % cols) * w * sc + x * sc + dx) * 4, 4); }
        }
        return Previews.Render(sheet, sw, rows * h * sc, null, 1, false);
    }

    private ToolResponse SetExpressionTool(Args a)
    {
        var s = Need(); string id = a.Str("documentId"); string e = a.Str("expression");
        if (!BustLibrary.Expressions.Contains(e)) throw new ToolError("invalid_argument", $"set_expression: 'expression' is '{e}' but must be one of {string.Join(", ", BustLibrary.Expressions)}.", "expression", BustLibrary.Expressions);
        var c = s.Project.Characters.GetValueOrDefault(id) ?? throw new ToolError("not_found", $"documentId: character '{id}' does not exist. Characters: {string.Join(", ", s.Project.Characters.Keys)}.", "documentId", s.Project.Characters.Keys);
        var n = TileJson.Clone(c); n.Expression = e; s.Execute(new SaveCharacterCommand(n)); var warnings = new List<string>();
        var r = new ToolResponse { Data = Ok(new JsonObject { ["characterId"] = id, ["expression"] = e, ["note"] = "In the game the face is swapped by changing the portrait's frame to this name." }, [id], warnings) };
        r.Images.Add(SheetOf(s.Project, $"{id}: {e}", [(e, PortraitRender.Render(s.Project, n, e, warnings))], 3, 1)); return r;
    }
}

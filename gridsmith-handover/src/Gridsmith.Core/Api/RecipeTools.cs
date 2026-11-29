using Gridsmith.Core.Projects;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

public sealed partial class ToolHost
{
    private ToolResponse ListRecipeOps(Args a)
    {
        string? group = a.Opt("group");
        var groups = RecipeOps.Table.Values.Select(o => o.Group).Distinct().ToList();
        if (group != null && !groups.Contains(group)) throw new ToolError("invalid_argument", $"group: '{group}' must be one of {string.Join(", ", groups)}.", "group", groups);
        var arr = new JsonArray(RecipeOps.Table.Values.Where(o => group == null || o.Group == group).Select(o => (JsonNode?)new JsonObject { ["op"] = o.Name, ["group"] = o.Group, ["description"] = o.Doc, ["example"] = JsonNode.Parse(o.Example) }).ToArray());
        var unsupported = RecipeJson.SchemaOps.Where(o => !RecipeOps.Table.ContainsKey(o)).ToList();
        return new ToolResponse { Data = new JsonObject
        {
            ["ops"] = arr, ["groups"] = new JsonArray(groups.Select(g => (JsonNode?)g).ToArray()),
            ["notYetAvailable"] = new JsonArray(unsupported.Select(g => (JsonNode?)g).ToArray()),
            ["notes"] = "Materials name theme ramps; level counts from darkest. '$name' takes a value from params. id names the area a step made; mask limits a later step to it; into draws on a named layer.",
            ["warnings"] = new JsonArray(),
        } };
    }

    private ToolResponse ListRecipes(Args a)
    {
        string? q = a.Opt("query"); var arr = new JsonArray();
        foreach (var id in RecipeLibrary.Ids().Where(i => q == null || i.Contains(q, StringComparison.OrdinalIgnoreCase)))
        { var r = RecipeLibrary.Get(id)!; arr.Add(new JsonObject { ["id"] = id, ["name"] = r.Name, ["size"] = new JsonArray(r.Size[0], r.Size[1]), ["output"] = r.Output.Kind, ["source"] = "library", ["params"] = new JsonArray((r.Params ?? []).Keys.Select(k => (JsonNode?)k).ToArray()) }); }
        if (Session != null)
            foreach (var (id, r) in Session.Project.Recipes.Where(kv => q == null || kv.Key.Contains(q, StringComparison.OrdinalIgnoreCase)))
                arr.Add(new JsonObject { ["id"] = id, ["name"] = r.Name, ["size"] = new JsonArray(r.Size[0], r.Size[1]), ["output"] = r.Output.Kind, ["source"] = "project", ["params"] = new JsonArray((r.Params ?? []).Keys.Select(k => (JsonNode?)k).ToArray()) });
        return new ToolResponse { Data = new JsonObject { ["recipes"] = arr, ["warnings"] = new JsonArray() } };
    }

    private static RecipeFile ParseRecipe(JsonObject o)
    {
        try { return RecipeJson.Read(System.Text.Encoding.UTF8.GetBytes(o.ToJsonString()), "recipe"); }
        catch (FormatException2 e) { throw new ToolError("invalid_argument", e.Message, "recipe"); }
    }

    private ToolResponse SaveRecipe(Args a)
    {
        var s = Need(); var r = ParseRecipe(a.Obj("recipe") ?? throw new ToolError("invalid_argument", "save_recipe: 'recipe' is required (see gridsmith://recipe-format).", "recipe"));
        s.Execute(new SaveRecipeCommand(r, a.OptBool("overwrite") ?? false));
        return new ToolResponse { Data = Ok(new JsonObject { ["recipeId"] = r.Id }, [$"recipe:{r.Id}"]) };
    }

    private ToolResponse RunRecipe(Args a)
    {
        var s = Need(); RecipeFile r;
        if (a.Obj("recipe") is { } inline) r = ParseRecipe(inline);
        else
        {
            string id = a.Str("id");
            r = s.Project.FindRecipe(id) ?? throw new ToolError("not_found", $"id: recipe '{id}' does not exist. Call list_recipes. Library: {string.Join(", ", RecipeLibrary.Ids())}.", "id", RecipeLibrary.Ids());
        }
        string into = a.Opt("into") ?? r.Id;
        var ov = a.Obj("params")?.ToDictionary(kv => kv.Key, kv => kv.Value);
        long? seed = a.OptNum("seed") is { } sd ? (long)sd : null;
        int? count = a.OptInt("count");
        if (count is < 1 or > 256) throw new ToolError("out_of_range", "count: must be 1 to 256.", "count");
        var cmd = new RunRecipeCommand(r, UniqueDocId(s, into), seed, ov, count);
        s.Execute(cmd);
        var docs = cmd.CreatedIds.Select(i => s.Project.GetDocument(i)).ToList();
        var resp = new ToolResponse { Data = Ok(new JsonObject { ["documentIds"] = new JsonArray(cmd.CreatedIds.Select(x => (JsonNode?)x).ToArray()), ["variants"] = cmd.Result!.Variants.Count }, cmd.CreatedIds, cmd.Result.Warnings) };
        resp.Images.Add(new ToolImage { Label = $"{r.Id}", Png = Previews.ContactSheet(s.Project, docs.Take(16).ToList(), Math.Min(4, docs.Count)) });
        return resp;
    }

    private static string UniqueDocId(ProjectSession s, string baseId) => UniqueId(baseId, id => s.Project.Documents.ContainsKey(id) || s.Project.Documents.Keys.Any(k => k.StartsWith(id + "_") && char.IsDigit(k[^1]) && k[..k.LastIndexOf('_')] == id));

    private ToolResponse SetParameters(Args a)
    {
        var s = Need(); var d = Doc(a); string layer = a.Str("layer");
        var ov = a.Obj("params")?.ToDictionary(kv => kv.Key, kv => kv.Value);
        long? seed = a.OptNum("seed") is { } sd ? (long)sd : null;
        if (ov == null && seed == null) throw new ToolError("invalid_argument", "set_parameters: give params and/or seed.", "params");
        s.Execute(new SetRecipeParametersCommand(d.Id, layer, ov, seed));
        return WithPreview(d, new JsonObject(), [d.Id]);
    }

    private ToolResponse SetStyle(Args a)
    {
        var s = Need();
        string? light = a.Opt("light"), outline = a.Opt("outline"), detail = a.Opt("detail"); int? steps = a.OptInt("shadeSteps");
        if (light is not null && !new[] { "top_left", "top_right", "left", "right", "top", "bottom" }.Contains(light)) throw new ToolError("invalid_argument", $"light: '{light}' must be top_left, top_right, left, right, top or bottom.", "light");
        if (outline is not null && !new[] { "ink", "selective", "none" }.Contains(outline)) throw new ToolError("invalid_argument", $"outline: '{outline}' must be ink, selective or none.", "outline");
        if (detail is not null && !new[] { "low", "normal", "high" }.Contains(detail)) throw new ToolError("invalid_argument", $"detail: '{detail}' must be low, normal or high.", "detail");
        if (steps is < 2 or > 8) throw new ToolError("out_of_range", "shadeSteps: must be 2 to 8.", "shadeSteps");
        if (light == null && outline == null && detail == null && steps == null) throw new ToolError("invalid_argument", "set_style: give at least one of light, outline, shadeSteps, detail.", "light");
        s.Execute(new SetProjectInfoCommand(i =>
        {
            i.Style ??= new StyleInfo(); if (light != null) i.Style.Light = light; if (outline != null) i.Style.Outline = outline; if (detail != null) i.Style.Detail = detail; if (steps != null) i.Style.ShadeSteps = steps;
        }, "Set style sheet"));
        return new ToolResponse { Data = Ok(new JsonObject { ["style"] = JsonSerializer.SerializeToNode(s.Project.Info.Style, GsJson.Options) }, ["project"]) };
    }
}

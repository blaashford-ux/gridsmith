using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Recipes;

/// <summary>Stores a recipe in the project. A trial run first, so a recipe with a bad argument is refused with the step and field named.</summary>
public sealed class SaveRecipeCommand(RecipeFile recipe, bool overwrite = false) : Command
{
    private RecipeFile? _old;
    public override string Name => $"Save recipe {recipe.Id}";
    public override void Validate(Project p)
    {
        RecipeEngine.Validate(recipe);
        if (p.Recipes.ContainsKey(recipe.Id) && !overwrite) throw new CommandException($"needs overwrite: recipe '{recipe.Id}' already exists in this project. Pass overwrite: true to replace it.");
        RecipeEngine.Run(recipe, p.Theme, p.Info.Style, null, null, 1, p.FindRecipe); // surfaces argument errors now
    }
    public override void Apply(Project p) { p.Recipes.TryGetValue(recipe.Id, out _old); p.Recipes[recipe.Id] = recipe; }
    public override void Undo(Project p) { if (_old == null) p.Recipes.Remove(recipe.Id); else p.Recipes[recipe.Id] = _old; }
}

/// <summary>Runs a recipe and makes documents from the result. All variants appear together as one undo step.</summary>
public sealed class RunRecipeCommand(RecipeFile recipe, string into, long? seed = null, IReadOnlyDictionary<string, JsonNode?>? paramOverrides = null, int? count = null) : Command
{
    private List<string> _created = [];
    private List<Command> _applied = [];
    public RecipeResult? Result { get; private set; }
    public IReadOnlyList<string> CreatedIds => _created;
    public override string Name => $"Run recipe {recipe.Id}";
    public override void Validate(Project p)
    {
        Ids.Require(into, "into");
        RecipeEngine.Validate(recipe);
    }
    public override void Apply(Project p)
    {
        Result = RecipeEngine.Run(recipe, p.Theme, p.Info.Style, seed, paramOverrides, count, p.FindRecipe);
        string kind = recipe.Output.Kind;
        var cmds = new List<Command>(); _created = [];
        string docKind = kind == "object" ? "map_object" : kind is "tile_variants" or "terrain16" ? "tileset" : "canvas";
        var v0 = Result.Variants[0];
        List<(string Id, IReadOnlyList<RecipeVariant> Frames)> docs = kind is "frames" or "terrain16"
            ? [(into, Result.Variants)]
            : Result.Variants.Select((v, i) => (Result.Variants.Count == 1 ? into : $"{into}_{i + 1}", (IReadOnlyList<RecipeVariant>)[v])).ToList();
        foreach (var (id, frames) in docs)
        {
            if (p.Documents.ContainsKey(id)) throw new CommandException($"into: document '{id}' already exists. Choose another name.");
            cmds.Add(new CreateDocumentCommand(id, docKind, v0.W, v0.H, frames.Count, frames[0].DurationMs));
            for (int f = 0; f < frames.Count; f++)
            {
                var writes = new List<(Pt, string?)>();
                for (int i = 0; i < frames[f].Colors.Length; i++) if (frames[f].Colors[i] is { } c) writes.Add((new Pt(i % v0.W, i / v0.W), c));
                if (writes.Count > 0) cmds.Add(new WritePixelsCommand(id, "layer_1", f, writes, "Recipe pixels"));
            }
            _created.Add(id);
        }
        _applied = [];
        try { foreach (var c in cmds) { c.Validate(p); c.Apply(p); p.Version++; _applied.Add(c); } }
        catch { Undo(p); throw; }
    }
    public override void Undo(Project p) { for (int i = _applied.Count - 1; i >= 0; i--) { _applied[i].Undo(p); p.Version++; } _applied = []; }
}

/// <summary>Adds a live recipe layer to a document: the layer re-runs the recipe whenever parameters or seed change. Hand edits go on a pixel layer above.</summary>
public sealed class AddRecipeLayerCommand(string docId, string layerId, string recipeId, long? seed = null, IReadOnlyDictionary<string, JsonNode?>? parameters = null) : Command
{
    public override string Name => $"Add recipe layer {layerId}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        var d = p.GetDocument(docId); Ids.Require(layerId, "layerId");
        if (d.FindLayer(layerId) != null) throw new CommandException($"layerId: '{layerId}' already exists.");
        var r = p.FindRecipe(recipeId) ?? throw new CommandException($"recipe: '{recipeId}' does not exist. Call list_recipes.");
        RecipeEngine.ResolveParams(r, parameters);
    }
    public override void Apply(Project p)
    {
        var d = p.GetDocument(docId);
        d.Def.Layers.Insert(0, new LayerDef { Id = layerId, Name = layerId, Type = "recipe", Recipe = new RecipeRef { Id = recipeId, Seed = seed, Params = parameters?.ToDictionary(kv => kv.Key, kv => JsonSerializer.SerializeToElement(kv.Value)) } });
    }
    public override void Undo(Project p) => p.GetDocument(docId).Def.Layers.RemoveAll(l => l.Id == layerId);
}

public sealed class SetRecipeParametersCommand(string docId, string layerId, IReadOnlyDictionary<string, JsonNode?>? parameters, long? seed) : Command
{
    private string? _old;
    public override string Name => "Set recipe parameters";
    public override string? DocumentId => docId;
    private static LayerDef L(Project p, string d, string l)
    {
        var layer = p.GetDocument(d).GetLayer(l);
        return layer.Type == "recipe" && layer.Recipe != null ? layer : throw new CommandException($"layer: '{l}' is a {layer.Type} layer, not a recipe layer.");
    }
    public override void Validate(Project p)
    {
        var l = L(p, docId, layerId); var r = p.FindRecipe(l.Recipe!.Id) ?? throw new CommandException($"recipe: '{l.Recipe.Id}' does not exist.");
        var merged = (l.Recipe.Params ?? []).ToDictionary(kv => kv.Key, kv => (JsonNode?)JsonNode.Parse(kv.Value.GetRawText()));
        foreach (var (k, v) in parameters ?? new Dictionary<string, JsonNode?>()) merged[k] = v;
        RecipeEngine.ResolveParams(r, merged);
    }
    public override void Apply(Project p)
    {
        var l = L(p, docId, layerId); _old = JsonSerializer.Serialize(l.Recipe, GsJson.Options);
        var d = l.Recipe!.Params ?? [];
        foreach (var (k, v) in parameters ?? new Dictionary<string, JsonNode?>()) d[k] = JsonSerializer.SerializeToElement(v);
        l.Recipe.Params = d.Count == 0 ? null : d; if (seed != null) l.Recipe.Seed = seed;
    }
    public override void Undo(Project p) => L(p, docId, layerId).Recipe = JsonSerializer.Deserialize<RecipeRef>(_old!, GsJson.Options);
}

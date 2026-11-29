using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Commands;

/// <summary>Removes a background and its layer pictures. Undo puts both back.</summary>
public sealed class DeleteBackgroundCommand(string id) : Command
{
    private BackgroundFile? _old; private Dictionary<string, byte[]> _assets = [];
    public override string Name => $"Delete background {id}";
    public override void Validate(Project p) { if (!p.Backgrounds.ContainsKey(id)) throw new CommandException($"id: background '{id}' does not exist."); }
    public override void Apply(Project p)
    {
        _old = p.Backgrounds[id]; p.Backgrounds.Remove(id);
        _assets = p.Assets.Where(kv => kv.Key.StartsWith($"backgrounds/{id}/")).ToDictionary(kv => kv.Key, kv => kv.Value);
        foreach (var k in _assets.Keys) p.Assets.Remove(k);
    }
    public override void Undo(Project p) { p.Backgrounds[id] = _old!; foreach (var (k, v) in _assets) p.Assets[k] = v; }
}

/// <summary>Removes a recipe saved in the project. The built-in library is read-only and cannot be deleted.</summary>
public sealed class DeleteRecipeCommand(string id) : Command
{
    private RecipeFile? _old;
    public override string Name => $"Delete recipe {id}";
    public override void Validate(Project p)
    {
        if (!p.Recipes.ContainsKey(id)) throw new CommandException($"id: recipe '{id}' is not saved in this project (built-in recipes cannot be deleted).");
        var users = AssetUsage.RecipeUsers(p, id);
        if (users.Count > 0) throw new CommandException($"recipe '{id}' is used by {AssetUsage.Join(users)}. Remove those first.");
    }
    public override void Apply(Project p) { _old = p.Recipes[id]; p.Recipes.Remove(id); }
    public override void Undo(Project p) => p.Recipes[id] = _old!;
}

/// <summary>Adds an image to the project's sources folder on its own, so it can be turned into sprites, tiles or portraits later. Originals are never replaced.</summary>
public sealed class AddSourceCommand(string fileName, byte[] bytes) : Command
{
    private bool _added;
    public static string PathFor(string fileName) => "sources/" + Path.GetFileName(fileName).Replace(' ', '_');
    public override string Name => $"Add source image {fileName}";
    public override void Validate(Project p)
    {
        if (string.IsNullOrWhiteSpace(Path.GetFileName(fileName))) throw new CommandException("fileName: must not be empty.");
        if (p.Assets.TryGetValue(PathFor(fileName), out var e) && !e.AsSpan().SequenceEqual(bytes))
            throw new CommandException($"fileName: '{PathFor(fileName)}' already exists with different content. Source images are never replaced; use another name.");
        Conversion.SourceImage.Decode(bytes); // a clear error for files that are not images
    }
    public override void Apply(Project p) { string path = PathFor(fileName); _added = !p.Assets.ContainsKey(path); if (_added) p.Assets[path] = bytes; }
    public override void Undo(Project p) { if (_added) p.Assets.Remove(PathFor(fileName)); }
}

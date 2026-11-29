using Gridsmith.Core.Formats;
namespace Gridsmith.Core.Recipes;

/// <summary>The starter recipes shipped with the app: terrain, trees, rocks, plants. Read-only; copy one into a project to change it.</summary>
public static class RecipeLibrary
{
    private static readonly System.Reflection.Assembly Asm = typeof(RecipeLibrary).Assembly;
    private static readonly Dictionary<string, RecipeFile> Cache = new();

    public static IReadOnlyList<string> Ids() =>
        Asm.GetManifestResourceNames().Where(n => n.StartsWith("recipes/") && n.EndsWith(".recipe.json")).Select(n => n["recipes/".Length..^".recipe.json".Length]).OrderBy(s => s, StringComparer.Ordinal).ToList();

    public static RecipeFile? Get(string id)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(id, out var r)) return r;
            using var s = Asm.GetManifestResourceStream($"recipes/{id}.recipe.json"); if (s == null) return null;
            using var ms = new MemoryStream(); s.CopyTo(ms);
            return Cache[id] = RecipeJson.Read(ms.ToArray(), $"library recipe {id}");
        }
    }
}

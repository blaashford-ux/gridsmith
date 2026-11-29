using Gridsmith.Core.Projects;
namespace Gridsmith.App;

/// <summary>Everything the project holds is an asset of one of these kinds. Each kind has a folder (the same name on disk), an editor, and a New entry.</summary>
public enum AssetKind { Sprite, Tile, Portrait, Canvas, Object, Tileset, Map, Background, Recipe, Source }

public sealed record AssetRef(AssetKind Kind, string Id)
{
    public bool IsDocument => Kind is AssetKind.Sprite or AssetKind.Tile or AssetKind.Portrait or AssetKind.Canvas or AssetKind.Object;
}

public static class AssetModel
{
    public static readonly AssetKind[] Order = [AssetKind.Sprite, AssetKind.Tile, AssetKind.Portrait, AssetKind.Canvas, AssetKind.Object, AssetKind.Tileset, AssetKind.Map, AssetKind.Background, AssetKind.Recipe, AssetKind.Source];

    /// <summary>The folder name in the project (and in the browser tree).</summary>
    public static string Folder(AssetKind k) => k switch
    {
        AssetKind.Sprite => "sprites", AssetKind.Tile => "tiles", AssetKind.Portrait => "portraits", AssetKind.Canvas => "canvases", AssetKind.Object => "objects",
        AssetKind.Tileset => "tilesets", AssetKind.Map => "maps", AssetKind.Background => "backgrounds", AssetKind.Recipe => "recipes", _ => "sources",
    };
    public static string Label(AssetKind k) => k.ToString();
    public static string Plural(AssetKind k) => k switch { AssetKind.Canvas => "Canvases", AssetKind.Source => "Sources", AssetKind.Sprite => "Sprites", _ => k + "s" };

    /// <summary>The prefix for names of new assets, e.g. sprite_1.</summary>
    public static string Stem(AssetKind k) => k.ToString().ToLowerInvariant();

    public static AssetKind? KindOfDocument(Project p, Core.Documents.Document d)
    {
        if (p.Tilesets.ContainsKey(d.Id)) return null;            // the art sheet of a tileset belongs to the tileset
        return d.Def.Kind switch
        {
            "sprite" => AssetKind.Sprite, "tileset" => AssetKind.Tile, "portrait" => AssetKind.Portrait, "map_object" => AssetKind.Object, _ => AssetKind.Canvas,
        };
    }

    public static string DocumentKind(AssetKind k) => k switch { AssetKind.Sprite => "sprite", AssetKind.Tile => "tileset", AssetKind.Portrait => "portrait", AssetKind.Object => "map_object", _ => "canvas" };

    public static (int W, int H) DefaultSize(Project p, AssetKind k) => k switch
    {
        AssetKind.Sprite => (p.Info.Character.Size[0], p.Info.Character.Size[1]),
        AssetKind.Tile => (p.Tilesets.Values.FirstOrDefault()?.TileSize ?? 16, p.Tilesets.Values.FirstOrDefault()?.TileSize ?? 16),
        AssetKind.Portrait => (96, 96), AssetKind.Object => (32, 48), _ => (64, 64),
    };

    public static string NewId(Project p, AssetKind k)
    {
        string stem = Stem(k); int n = 1;
        bool Taken(string id) => p.Documents.ContainsKey(id) || p.Tilesets.ContainsKey(id) || p.Maps.ContainsKey(id) || p.Backgrounds.ContainsKey(id) || p.Recipes.ContainsKey(id);
        while (Taken($"{stem}_{n}")) n++;
        return $"{stem}_{n}";
    }

    public static bool Exists(Project p, AssetRef r) => r.Kind switch
    {
        AssetKind.Tileset => p.Tilesets.ContainsKey(r.Id),
        AssetKind.Map => p.Maps.ContainsKey(r.Id),
        AssetKind.Background => p.Backgrounds.ContainsKey(r.Id),
        AssetKind.Recipe => p.FindRecipe(r.Id) != null,
        AssetKind.Source => p.Assets.ContainsKey(r.Id),
        _ => p.Documents.ContainsKey(r.Id),
    };

    /// <summary>Where the asset's file lives, relative to the project folder.</summary>
    public static string FilePath(Project p, AssetRef r) => r.Kind switch
    {
        AssetKind.Tileset => $"tilesets/{r.Id}.tileset.json",
        AssetKind.Map => $"maps/{r.Id}.map.json",
        AssetKind.Background => $"backgrounds/{r.Id}.background.json",
        AssetKind.Recipe => p.Recipes.ContainsKey(r.Id) ? $"recipes/{r.Id}.recipe.json" : "(built in)",
        AssetKind.Source => r.Id,
        _ => p.Documents.TryGetValue(r.Id, out var d) ? $"{p.FolderOf(d.Def)}/{r.Id}.doc.json" : "",
    };

    /// <summary>Tilesets that hold this asset: tiles collected from a document, objects that use one as art.</summary>
    public static List<string> TilesetsHolding(Project p, string documentId)
    {
        var l = new List<string>();
        foreach (var ts in p.Tilesets.Values)
        {
            var tiles = ts.Tiles.Where(t => t.Source == documentId).Select(t => $"tile '{t.Name}'").ToList();
            var objs = ts.Objects.Where(o => o.Document == documentId).Select(o => $"object '{o.Id}'").ToList();
            foreach (var what in tiles.Concat(objs)) l.Add($"{ts.Id} ({what})");
        }
        return l;
    }
}

using Gridsmith.Core.Projects;
namespace Gridsmith.App;

/// <summary>Everything the project holds is an asset of one of these kinds. Each kind has a folder (the same name on disk), an editor, and a New entry.</summary>
public enum AssetKind { Sprite, Tile, Portrait, Canvas, Object, Rig, Body, Piece, Character, Animation, Face, Tileset, Map, Background, Recipe, Sound, Source }

public sealed record AssetRef(AssetKind Kind, string Id)
{
    public bool IsDocument => Kind is AssetKind.Sprite or AssetKind.Tile or AssetKind.Portrait or AssetKind.Canvas or AssetKind.Object;
}

public static class AssetModel
{
    public static readonly AssetKind[] Order = [AssetKind.Sprite, AssetKind.Tile, AssetKind.Portrait, AssetKind.Canvas, AssetKind.Object, AssetKind.Rig, AssetKind.Body, AssetKind.Piece, AssetKind.Character, AssetKind.Animation, AssetKind.Face, AssetKind.Tileset, AssetKind.Map, AssetKind.Background, AssetKind.Recipe, AssetKind.Sound, AssetKind.Source];

    /// <summary>The folder name in the project (and in the browser tree).</summary>
    public static string Folder(AssetKind k) => k switch
    {
        AssetKind.Sprite => "sprites", AssetKind.Tile => "tiles", AssetKind.Portrait => "portraits", AssetKind.Canvas => "canvases", AssetKind.Object => "objects",
        AssetKind.Tileset => "tilesets", AssetKind.Map => "maps", AssetKind.Background => "backgrounds", AssetKind.Recipe => "recipes", AssetKind.Sound => "sounds",
        AssetKind.Rig => "rigs", AssetKind.Body => "bodies", AssetKind.Piece => "pieces", AssetKind.Character => "characters", AssetKind.Animation => "animations", AssetKind.Face => "faces", _ => "sources",
    };
    public static string Label(AssetKind k) => k switch { AssetKind.Face => "Character portrait", _ => k.ToString() };
    public static string Plural(AssetKind k) => k switch { AssetKind.Canvas => "Canvases", AssetKind.Source => "Sources", AssetKind.Sprite => "Sprites", AssetKind.Body => "Bodies", AssetKind.Face => "Character portraits", _ => k + "s" };
    /// <summary>The kinds whose editor is a studio for a character, rig or body rather than a picture.</summary>
    public static bool IsStudio(AssetKind k) => k is AssetKind.Rig or AssetKind.Body or AssetKind.Piece or AssetKind.Character or AssetKind.Animation or AssetKind.Face;

    /// <summary>The prefix for names of new assets, e.g. sprite_1.</summary>
    public static string Stem(AssetKind k) => k switch { AssetKind.Face => "face", _ => k.ToString().ToLowerInvariant() };

    public static AssetKind? KindOfDocument(Project p, Core.Documents.Document d)
    {
        if (p.Tilesets.ContainsKey(d.Id)) return null;            // the art sheet of a tileset belongs to the tileset
        if (d.Def.Kind == "piece_art") return null;               // a piece's art belongs to the piece
        int dot = d.Id.IndexOf('.');
        if (dot > 0 && d.Def.Kind == "sprite" && p.Characters.ContainsKey(d.Id[..dot]) && Core.Characters.Animations.All.Any(a => a.Name == d.Id[(dot + 1)..])) return null; // an animation's frames belong to the character's animation studio
        return d.Def.Kind switch
        {
            "sprite" => AssetKind.Sprite, "tileset" => AssetKind.Tile, "portrait" => AssetKind.Portrait, "map_object" => AssetKind.Object, _ => AssetKind.Canvas,
        };
    }

    /// <summary>A picture with named animations (frame tags), or a sprite with several frames: it appears under Animations and opens in the clip viewer. Characters' built animations are handled by the animation studio instead.</summary>
    public static bool IsClipPicture(Project p, Core.Documents.Document d) =>
        KindOfDocument(p, d) is { } k && (d.Def.Tags is { Count: > 0 } || (k == AssetKind.Sprite && d.FrameCount > 1));

    /// <summary>True when an Animation reference is a plain picture (not a character): it opens the clip viewer and cannot be renamed or deleted from the Animations folder.</summary>
    public static bool IsPictureAnimation(Project p, AssetRef r) => r.Kind == AssetKind.Animation && !p.Characters.ContainsKey(r.Id) && p.Documents.ContainsKey(r.Id);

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
        bool Taken(string id) => p.Documents.ContainsKey(id) || p.Tilesets.ContainsKey(id) || p.Maps.ContainsKey(id) || p.Backgrounds.ContainsKey(id) || p.Recipes.ContainsKey(id) || p.Sounds.ContainsKey(id)
            || p.Bodies.ContainsKey(id) || p.Pieces.ContainsKey(id) || p.Characters.ContainsKey(id) || p.Rigs.ContainsKey(id) || Core.Characters.BodyLibrary.BuiltInIds.Contains(id);
        while (Taken($"{stem}_{n}")) n++;
        return $"{stem}_{n}";
    }

    public static bool Exists(Project p, AssetRef r) => r.Kind switch
    {
        AssetKind.Tileset => p.Tilesets.ContainsKey(r.Id),
        AssetKind.Map => p.Maps.ContainsKey(r.Id),
        AssetKind.Background => p.Backgrounds.ContainsKey(r.Id),
        AssetKind.Recipe => p.FindRecipe(r.Id) != null,
        AssetKind.Sound => p.FindSound(r.Id) != null,
        AssetKind.Source => p.Assets.ContainsKey(r.Id),
        AssetKind.Rig => p.Rigs.ContainsKey(r.Id),
        AssetKind.Body => Core.Characters.BodyLibrary.Find(p, r.Id) != null,
        AssetKind.Piece => p.Pieces.ContainsKey(r.Id),
        AssetKind.Animation => p.Characters.ContainsKey(r.Id) || (p.Documents.TryGetValue(r.Id, out var ad) && IsClipPicture(p, ad)),
        AssetKind.Character or AssetKind.Face => p.Characters.ContainsKey(r.Id),
        _ => p.Documents.ContainsKey(r.Id),
    };

    /// <summary>Where the asset's file lives, relative to the project folder.</summary>
    public static string FilePath(Project p, AssetRef r) => r.Kind switch
    {
        AssetKind.Tileset => $"tilesets/{r.Id}.tileset.json",
        AssetKind.Map => $"maps/{r.Id}.map.json",
        AssetKind.Background => $"backgrounds/{r.Id}.background.json",
        AssetKind.Recipe => p.Recipes.ContainsKey(r.Id) ? $"recipes/{r.Id}.recipe.json" : "(built in)",
        AssetKind.Sound => p.Sounds.ContainsKey(r.Id) ? $"sounds/{r.Id}.sound.json" : "(built in)",
        AssetKind.Source => r.Id,
        AssetKind.Rig => $"rigs/{r.Id}.rig.json",
        AssetKind.Body => p.Bodies.ContainsKey(r.Id) ? $"bodies/{r.Id}.body.json" : "(built in)",
        AssetKind.Piece => $"pieces/{r.Id}.piece.json",
        AssetKind.Animation when IsPictureAnimation(p, r) => p.Documents.TryGetValue(r.Id, out var ad) ? $"{p.FolderOf(ad.Def)}/{r.Id}.doc.json" : "",
        AssetKind.Character or AssetKind.Animation or AssetKind.Face => $"characters/{r.Id}.character.json",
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

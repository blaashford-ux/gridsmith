using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Gridsmith.Core.Formats;
namespace Gridsmith.Core.Tiles;

// ---------- tileset/1 : the tiles of a set, how terrains join, and the multi-tile objects that go with it ----------

public sealed class TilesetFile
{
    public string Format { get; set; } = "tileset/1";
    public string Id { get; set; } = "";
    public int TileSize { get; set; } = 16;
    /// <summary>Tile art lives in the document with the same id: one frame per tile frame. Frames are only ever appended.</summary>
    public List<TileDef> Tiles { get; set; } = [];
    public List<TerrainDef> Terrains { get; set; } = [];
    public List<CliffDef> Cliffs { get; set; } = [];
    public List<ObjectDef> Objects { get; set; } = [];
}

public sealed class TileDef
{
    public string Name { get; set; } = "";
    /// <summary>Document frames that make up this tile: one for a still tile, several for an animated one.</summary>
    public List<int> Frames { get; set; } = [];
    public int? Ms { get; set; }
    /// <summary>The document this tile was collected from, if it was added by hand. Lets the asset browser say which tileset an asset belongs to.</summary>
    public string? Source { get; set; }
}

public sealed class TerrainDef
{
    public string Id { get; set; } = "";
    public string Material { get; set; } = "grass";
    /// <summary>Higher draws over lower. Equal to the order terrains were defined.</summary>
    public int Priority { get; set; }
    public List<string> Base { get; set; } = [];
    /// <summary>Sixteen corner tiles, index = TL*8 + TR*4 + BL*2 + BR. Entry 0 is empty and is stored as an empty string.</summary>
    public List<string>? Edges { get; set; }
    public List<string>? Over { get; set; }
    /// <summary>Extra looks for the edge tiles (named like the edge plus _v1, _v2). The map picks one per place so long borders do not repeat.</summary>
    public List<string>? Alts { get; set; }
    public string? Collision { get; set; }
}

public sealed class CliffDef
{
    public string Id { get; set; } = "";
    public int Priority { get; set; } = 100;
    public List<string> Top { get; set; } = [];       // 47 tiles, index from Autotile.Blob47Index
    public List<string> Faces { get; set; } = [];     // left, mid, right, each FaceHeight rows tall: <id>_face_<side><row>
    public int FaceHeight { get; set; } = 2;
    public string? Collision { get; set; } = "full";
}

public sealed class ObjectDef
{
    public string Id { get; set; } = "";
    /// <summary>The map_object document that holds the art.</summary>
    public string Document { get; set; } = "";
    public int[] Footprint { get; set; } = [1, 1];
    /// <summary>Anchor inside the object art, in pixels: bottom centre of the footprint.</summary>
    public int[] Anchor { get; set; } = [0, 0];
    public List<int[]>? Collision { get; set; }
    /// <summary>Whether characters are stopped by this object. Off lets them walk through (flowers, grass). Unset follows <see cref="Collision"/>: blocking if it has rectangles.</summary>
    public bool? Blocks { get; set; }
    /// <summary>Draws a soft shadow on the ground under the object (trees, rocks, bushes).</summary>
    public bool? Shadow { get; set; }
    public int? SortY { get; set; }
    public List<PlacementMarkerDef>? Markers { get; set; }
}
public sealed class PlacementMarkerDef { public string Name { get; set; } = ""; public int[] At { get; set; } = [0, 0]; }

// ---------- map/1 ----------

public sealed class MapFile
{
    public string Format { get; set; } = "map/1";
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public int[] Size { get; set; } = [8, 8];
    public int TileSize { get; set; } = 16;
    public List<string> Tilesets { get; set; } = [];
    public long? Seed { get; set; }
    /// <summary>True for a map the player can legitimately start in, so the world checks do not call it an orphan when no exit leads to it.</summary>
    public bool? Entry { get; set; }
    public MapTerrain Terrain { get; set; } = new();
    public List<MapLayer> Layers { get; set; } = [];
    public List<MapObject> Objects { get; set; } = [];
    public List<MapMarker> Markers { get; set; } = [];
}
public sealed class MapTerrain
{
    public OrderedDictionary<string, string> Legend { get; set; } = new();
    public List<string> Rows { get; set; } = [];
}
public sealed class MapLayer
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "ground";
    public List<MapTile>? Tiles { get; set; }
}
public sealed class MapTile { public int X { get; set; } public int Y { get; set; } public string Tile { get; set; } = ""; }
public sealed class MapObject
{
    public string Id { get; set; } = "";
    public string Asset { get; set; } = "";
    public int[] At { get; set; } = [0, 0];
    public bool? FlipX { get; set; }
    public List<int[]>? Collision { get; set; }
    /// <summary>Overrides the object's Blocks for this one placement. Unset follows the object.</summary>
    public bool? Blocks { get; set; }
    public Dictionary<string, System.Text.Json.JsonElement>? Properties { get; set; }
}
public sealed class MapMarker
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "spawn";
    public int[]? At { get; set; }
    public int[]? Area { get; set; }
    public Dictionary<string, System.Text.Json.JsonElement>? Properties { get; set; }
}

// ---------- background/1 ----------

public sealed class BackgroundFile
{
    public string Format { get; set; } = "background/1";
    public string Id { get; set; } = "";
    public int[] Size { get; set; } = [640, 360];
    /// <summary>The part of the picture that is always visible (bottom centre 480x270 of 640x360): [x, y, w, h].</summary>
    public int[] Safe { get; set; } = [80, 90, 480, 270];
    public List<BackgroundLayer> Layers { get; set; } = [];
    public BackgroundPositions Positions { get; set; } = new();
}
public sealed class BackgroundLayer
{
    public string Id { get; set; } = "";
    public string Image { get; set; } = "";
    public double[]? Scroll { get; set; }
    public int? Frames { get; set; }
    public int? Ms { get; set; }
}
public sealed class BackgroundPositions
{
    public int GroundY { get; set; } = 300;
    public List<int[]> Party { get; set; } = [];
    public List<int[]> Enemies { get; set; } = [];
}

// ---------- blueprint/1 ----------

public sealed class BlueprintFile
{
    public string Format { get; set; } = "blueprint/1";
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int TileSize { get; set; } = 16;
    public List<string>? Materials { get; set; }
    public BlueprintStyle? Style { get; set; }
    public List<BlueprintGroup> Groups { get; set; } = [];
    public List<string> Checks { get; set; } = [];
    public BlueprintSampleMap? SampleMap { get; set; }
}
public sealed class BlueprintStyle { public string? Light { get; set; } public string? Outline { get; set; } public int? ShadeSteps { get; set; } public string? Detail { get; set; } }
public sealed class BlueprintGroup { public string Id { get; set; } = ""; public List<BlueprintItem> Items { get; set; } = []; }
public sealed class BlueprintItem
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "tile";
    public string? Recipe { get; set; }
    public int? Variants { get; set; }
    public int? Frames { get; set; }
    public int[]? Size { get; set; }
    public List<string>? Over { get; set; }
    public string? Collision { get; set; }
    public string? Notes { get; set; }
}
public sealed class BlueprintSampleMap { public int[] Size { get; set; } = [30, 17]; public long? Seed { get; set; } public List<string>? Features { get; set; } }

public static class TileJson
{
    public static TilesetFile ReadTileset(byte[] b, string what = "tileset") => GsJson.Read<TilesetFile>(b, "tileset", 1, what);
    public static MapFile ReadMap(byte[] b, string what = "map") => GsJson.Read<MapFile>(b, "map", 1, what);
    public static BackgroundFile ReadBackground(byte[] b, string what = "background") => GsJson.Read<BackgroundFile>(b, "background", 1, what);
    public static BlueprintFile ReadBlueprint(byte[] b, string what = "blueprint") => GsJson.Read<BlueprintFile>(b, "blueprint", 1, what);
    /// <summary>A modified copy of a recipe (the original, possibly from the read-only library, is never changed).</summary>
    public static Recipes.RecipeFile CloneRecipe(Recipes.RecipeFile r, Action<Recipes.RecipeFile> edit) { var c = Recipes.RecipeJson.Read(Recipes.RecipeJson.ToBytes(r)); edit(c); return c; }
    public static T Clone<T>(T v) where T : class => System.Text.Json.JsonSerializer.Deserialize<T>(System.Text.Json.JsonSerializer.Serialize(v, GsJson.Options), GsJson.Options)!;
}

public static partial class TileJsonExt { }

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Recipes;

public sealed class RecipeFile
{
    public string Format { get; set; } = "recipe/1";
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public int[] Size { get; set; } = [16, 16];
    public long Seed { get; set; }
    public bool? Tileable { get; set; }
    public OrderedDictionary<string, RecipeParam>? Params { get; set; }
    public RecipeOutput Output { get; set; } = new();
    public List<JsonObject> Steps { get; set; } = [];
    public RecipePlacement? Placement { get; set; }
}
public sealed class RecipeParam
{
    public string Type { get; set; } = "number";
    public JsonNode? Default { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
    public List<string>? Values { get; set; }
    public string? Label { get; set; }
}
public sealed class RecipeOutput
{
    public string Kind { get; set; } = "image";
    public int? Count { get; set; }
    public int? Ms { get; set; }
    /// <summary>Animation frames per tile for tile_variants and terrain16: each variant is drawn once per frame (variant-major order).</summary>
    public int? Frames { get; set; }
}
public sealed class RecipePlacement
{
    public int[] Footprint { get; set; } = [1, 1];
    public int[] Anchor { get; set; } = [0, 0];
    public List<int[]>? Collision { get; set; }
    public int? SortY { get; set; }
    public List<PlacementMarker>? Markers { get; set; }
}
public sealed class PlacementMarker { public string Name { get; set; } = ""; public int[] At { get; set; } = [0, 0]; }

public static class RecipeJson
{
    public static RecipeFile Read(byte[] bytes, string what = "recipe") => GsJson.Read<RecipeFile>(bytes, "recipe", 1, what);
    public static RecipeFile Parse(string json) => Read(System.Text.Encoding.UTF8.GetBytes(json));
    public static byte[] ToBytes(RecipeFile r) => GsJson.ToBytes(r);

    public static readonly string[] SchemaOps =
    [
        "fill", "rect", "ellipse", "polygon", "line", "curve", "blob", "combine", "subtract", "noise", "cells", "scatter", "bricks", "planks", "shingles", "grain", "speckle",
        "mirror", "repeat", "radial", "grow", "shrink", "jitter_edges", "light", "ramp_shade", "bevel", "rim_light", "drop_shadow", "dither_gradient", "outline", "selective_outline",
        "palette_map", "cleanup", "layer", "mask", "call", "stamp", "grass_tufts", "terrain_edge", "water_ripples", "leaf_clumps", "leaf_dapple", "conifer_tiers", "trunk",
        "rock_facets", "moss_cap", "blade_cluster", "flower_cluster", "log_body", "ring_end", "flame",
    ];
}

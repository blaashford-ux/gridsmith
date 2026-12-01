using System.Text.Json;
using System.Text.Json.Serialization;
namespace Gridsmith.Core.Formats;

// Property order here is the on-disk key order. Keep it matching the schemas and examples.

public sealed class ProjectFile
{
    public string Format { get; set; } = "project/1";
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public TileInfo Tile { get; set; } = new();
    public CharacterInfo Character { get; set; } = new();
    public PortraitInfo Portrait { get; set; } = new();
    public ScreenInfo Screen { get; set; } = new();
    public ProfileInfo Profile { get; set; } = new();
    /// <summary>Path of the theme file relative to project.json. New projects use "theme.json".</summary>
    public string Theme { get; set; } = "theme.json";
    public StyleInfo? Style { get; set; }
    /// <summary>The sound style (profile, brightness, grit, room). Read by every sound.</summary>
    public Gridsmith.Core.Audio.SoundStyle? Sound { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? GameFolder { get; set; }
    public bool? AutoPublish { get; set; }
    /// <summary>Where each map sits in the World window. Editor-only: never published, no effect on the game.</summary>
    public WorldInfo? World { get; set; }
}
public sealed class WorldInfo
{
    /// <summary>Map id to its [x, y] in the World window.</summary>
    public SortedDictionary<string, int[]> Layout { get; set; } = new(StringComparer.Ordinal);
}
public sealed class TileInfo { public int Size { get; set; } = 16; }
public sealed class CharacterInfo
{
    public int[] Size { get; set; } = [16, 32];
    public int[] Frame { get; set; } = [48, 48];
    public int[] Anchor { get; set; } = [24, 48];
}
public sealed class PortraitInfo { public int[] Size { get; set; } = [96, 96]; }
public sealed class ScreenInfo
{
    public int[] Base { get; set; } = [480, 270];
    public int[] Max { get; set; } = [640, 360];
}
public sealed class ProfileInfo
{
    public string Id { get; set; } = "free";
    public string? Enforce { get; set; } = "warn";
    public Dictionary<string, JsonElement>? Limits { get; set; }
}
public sealed class StyleInfo
{
    public string? Light { get; set; }
    public string? Outline { get; set; }
    public int? ShadeSteps { get; set; }
    public string? Detail { get; set; }
}

public sealed class ThemeFile
{
    public string Format { get; set; } = "theme/1";
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string ColorSpace { get; set; } = "rgb24";
    public string? Credit { get; set; }
    public List<ThemeColor> Colors { get; set; } = [];
    public OrderedDictionary<string, string[]> Ramps { get; set; } = new();
    public string? Outline { get; set; }
}
public sealed class ThemeColor
{
    public string Id { get; set; } = "";
    public string Hex { get; set; } = "#000000";
    public bool? Locked { get; set; }
}

public sealed class DocumentFile
{
    public string Format { get; set; } = "document/1";
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "sprite";
    public int[] Size { get; set; } = [16, 16];
    public List<string> Palette { get; set; } = [];
    public List<LayerDef> Layers { get; set; } = [];
    public List<FrameDef> Frames { get; set; } = [];
    public List<CelDef>? Cels { get; set; }
    public List<TagDef>? Tags { get; set; }
    public List<SliceDef>? Slices { get; set; }
    public SpriteInfo? Sprite { get; set; }
}
public sealed class LayerDef
{
    public string Id { get; set; } = "";
    public string? Name { get; set; }
    public string Type { get; set; } = "pixel";
    public string? Parent { get; set; }
    public bool? Visible { get; set; }
    public bool? Locked { get; set; }
    public double? Opacity { get; set; }
    public string? Blend { get; set; }
    public ConversionDef? Conversion { get; set; }
    public RecipeRef? Recipe { get; set; }

    [JsonIgnore] public bool IsVisible => Visible ?? true;
    [JsonIgnore] public bool IsLocked => Locked ?? false;
    [JsonIgnore] public double EffectiveOpacity => Opacity ?? 1.0;
    public LayerDef Clone() => (LayerDef)MemberwiseClone();
}
public sealed class ConversionDef
{
    public string Source { get; set; } = "";
    public GridDef Grid { get; set; } = new();
    public string Sampling { get; set; } = "average";
    public List<CellSamplingDef>? CellSampling { get; set; }
    public bool? LinearLight { get; set; }
    public double? AlphaThreshold { get; set; }
    public AdjustDef? Adjust { get; set; }
    public string? RemovalMask { get; set; }
    public QuantizeDef? Quantize { get; set; }
    public CleanupDef? Cleanup { get; set; }
    public List<OverrideDef>? Overrides { get; set; }
}
public sealed class GridDef
{
    public double OriginX { get; set; }
    public double OriginY { get; set; }
    public double CellW { get; set; } = 1;
    public double CellH { get; set; } = 1;
    public int Cols { get; set; } = 1;
    public int Rows { get; set; } = 1;
}
public sealed class CellSamplingDef { public int X { get; set; } public int Y { get; set; } public string Method { get; set; } = "average"; }
public sealed class AdjustDef
{
    public int[]? Crop { get; set; }
    public double? Rotate { get; set; }
    public bool? FlipX { get; set; }
    public bool? FlipY { get; set; }
    public double? Brightness { get; set; }
    public double? Contrast { get; set; }
    public double? Saturation { get; set; }
    public double? Sharpen { get; set; }
}
public sealed class CleanupDef
{
    /// <summary>Remove pixels with no opaque neighbour.</summary>
    public bool? StrayPixels { get; set; }
    /// <summary>Smooth jagged edges: drop spurs, fill notches.</summary>
    public bool? Smooth { get; set; }
    /// <summary>outer (around the shape) or inner (along its edge).</summary>
    public string? Outline { get; set; }
    /// <summary>Theme colour id for the outline; default is the theme outline colour or its darkest colour.</summary>
    public string? OutlineColor { get; set; }
}
public sealed class QuantizeDef
{
    public string Mode { get; set; } = "theme";
    public int? Count { get; set; }
    public string? Dither { get; set; }
    public double? Strength { get; set; }
}
public sealed class OverrideDef
{
    public int X { get; set; }
    public int Y { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Color { get; set; }
}
public sealed class RecipeRef
{
    public string Id { get; set; } = "";
    public long? Seed { get; set; }
    public Dictionary<string, JsonElement>? Params { get; set; }
}
public sealed class FrameDef { public int Ms { get; set; } = 100; }
public sealed class CelDef
{
    public string Layer { get; set; } = "";
    public int Frame { get; set; }
    public string? Image { get; set; }
    public CelLink? Link { get; set; }
    public int? X { get; set; }
    public int? Y { get; set; }
}
public sealed class CelLink { public int Frame { get; set; } }
public sealed class TagDef
{
    public string Name { get; set; } = "";
    public int From { get; set; }
    public int To { get; set; }
    public string? Direction { get; set; }
    public int? Repeat { get; set; }
    public TagDef Clone() => (TagDef)MemberwiseClone();
}
public sealed class SliceDef
{
    public string Name { get; set; } = "";
    public int[] Rect { get; set; } = [0, 0, 1, 1];
    public int[]? Pivot { get; set; }
    public int[]? Center { get; set; }
    public string? Kind { get; set; }
    public SliceDef Clone() => (SliceDef)MemberwiseClone();
}
public sealed class SpriteInfo
{
    public bool? HasWeapon { get; set; }
    public string? Rig { get; set; }
    public string? Body { get; set; }
    public List<string>? Facings { get; set; }
    /// <summary>Hit, cast, impact and footstep frames of an animation set: tag, frame inside the tag and name. They go into the pack manifest.</summary>
    public List<EventDef>? Events { get; set; }
}
public sealed class EventDef { public string Tag { get; set; } = ""; public int Frame { get; set; } public string Name { get; set; } = ""; }

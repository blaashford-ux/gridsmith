using System.Text.Json;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Projects;

public sealed record SuggestedFix(string Action, string Description, Dictionary<string, object?>? Args = null);

public sealed record Breach(string Code, string Severity, string DocumentId, string Message, string? Layer = null, int? Frame = null, int? X = null, int? Y = null, SuggestedFix? Fix = null);

/// <summary>What a hardware profile allows. Built from the project's profile id and, for custom, its limits.</summary>
public sealed class ProfileRules
{
    public string Id { get; init; } = "free";
    public int ColorBits { get; init; } = 8;                 // bits per channel
    public int MaxColorsPerSprite { get; init; } = 256;      // opaque colours in one sprite palette (SNES/MD: 15 + transparent)
    public int MaxColorsPerTile { get; init; } = 256;
    public int HardwareTile { get; init; } = 8;              // tiles are made of 8x8 cells
    public int[] TileSizes { get; init; } = [];              // allowed tile sizes; empty = any
    public int SpriteStep { get; init; } = 1;                // sprite sides must be multiples of this
    public int MaxPalettes { get; init; } = int.MaxValue;    // sprite palettes available on the hardware

    public static ProfileRules For(Formats.ProfileInfo p)
    {
        int? L(string k) => p.Limits != null && p.Limits.TryGetValue(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
        return p.Id switch
        {
            "snes" => new ProfileRules { Id = "snes", ColorBits = 5, MaxColorsPerSprite = L("maxColors") ?? 15, MaxColorsPerTile = L("maxColors") ?? 15, TileSizes = [8, 16], SpriteStep = 8, MaxPalettes = L("maxPalettes") ?? 8 },
            "megadrive" => new ProfileRules { Id = "megadrive", ColorBits = 3, MaxColorsPerSprite = L("maxColors") ?? 15, MaxColorsPerTile = L("maxColors") ?? 15, TileSizes = [8], SpriteStep = 8, MaxPalettes = L("maxPalettes") ?? 4 },
            "custom" => new ProfileRules { Id = "custom", ColorBits = L("colorBits") ?? 8, MaxColorsPerSprite = L("maxColors") ?? 256, MaxColorsPerTile = L("maxColorsPerTile") ?? L("maxColors") ?? 256, TileSizes = [], SpriteStep = L("spriteStep") ?? 1, MaxPalettes = L("maxPalettes") ?? int.MaxValue },
            _ => new ProfileRules { Id = "free", MaxColorsPerSprite = L("maxColors") ?? 256, MaxColorsPerTile = L("maxColors") ?? 256 },
        };
    }

    /// <summary>True when a channel value is exactly representable with this many bits (common expansions accepted).</summary>
    public bool ChannelFits(byte c)
    {
        if (ColorBits >= 8) return true;
        int levels = (1 << ColorBits) - 1;
        for (int k = 0; k <= levels; k++)
        {
            if (c == (int)Math.Round(k * 255.0 / levels)) return true;
            if (c == ((k << (8 - ColorBits)) | (k >> Math.Max(0, 2 * ColorBits - 8)))) return true;
        }
        return false;
    }
}

public static class Validator
{
    public static List<Breach> Validate(Project p, IEnumerable<string>? ids = null)
    {
        var rules = ProfileRules.For(p.Info.Profile);
        string sev = p.Info.Profile.Enforce ?? "warn";
        var docs = (ids == null ? p.Documents.Values : ids.Select(p.GetDocument)).ToList();
        var res = new List<Breach>();

        foreach (var d in docs)
        {
            // 1. colours inside the profile's colour space
            foreach (var cid in UsedColors(d))
            {
                var c = p.Theme.Resolve(cid);
                if (!rules.ChannelFits(c.R) || !rules.ChannelFits(c.G) || !rules.ChannelFits(c.B))
                    res.Add(new Breach("colour_space", sev, d.Id, $"colour {cid} ({c.ToHex()}) cannot be shown with {rules.ColorBits} bits per channel in the {rules.Id} profile.",
                        Fix: new SuggestedFix("snap_theme_colors", $"Snap theme colours to {rules.ColorBits}-bit values (edit_palette)", new() { ["colorId"] = cid })));
            }
            // 2. colours per sprite / document
            int used = UsedColors(d).Count();
            bool isTiles = d.Def.Kind == "tileset";
            int limit = isTiles ? int.MaxValue : rules.MaxColorsPerSprite;
            if (used > limit)
                res.Add(new Breach("too_many_colors", sev, d.Id, $"{d.Id} uses {used} colours but a {rules.Id} sprite palette holds {rules.MaxColorsPerSprite} plus transparent.",
                    Fix: new SuggestedFix("reduce_colors", $"Reduce {d.Id} to {rules.MaxColorsPerSprite} colours", new() { ["documentId"] = d.Id, ["count"] = rules.MaxColorsPerSprite })));
            // 3. colours per tile
            if (isTiles && rules.HardwareTile > 1)
                foreach (var (layer, frame, cel) in d.Cels.Select(kv => (kv.Key.Layer, kv.Key.Frame, kv.Value)))
                    for (int ty = 0; ty < d.Height; ty += rules.HardwareTile) for (int tx = 0; tx < d.Width; tx += rules.HardwareTile)
                    {
                        var set = new HashSet<byte>();
                        for (int y = ty; y < Math.Min(d.Height, ty + rules.HardwareTile); y++) for (int x = tx; x < Math.Min(d.Width, tx + rules.HardwareTile); x++) { byte v = cel.Pixels[y * d.Width + x]; if (v != 0) set.Add(v); }
                        if (set.Count > rules.MaxColorsPerTile)
                            res.Add(new Breach("too_many_colors_in_tile", sev, d.Id, $"tile at ({tx},{ty}) uses {set.Count} colours; the limit is {rules.MaxColorsPerTile} plus transparent.", layer, frame, tx, ty,
                                new SuggestedFix("reduce_colors", $"Reduce {d.Id} to {rules.MaxColorsPerTile} colours", new() { ["documentId"] = d.Id, ["layer"] = layer, ["count"] = rules.MaxColorsPerTile })));
                    }
            // 4. sizes
            if (!isTiles && rules.SpriteStep > 1 && d.Def.Kind is "sprite" or "map_object" && (d.Width % rules.SpriteStep != 0 || d.Height % rules.SpriteStep != 0))
            {
                int nw = (d.Width + rules.SpriteStep - 1) / rules.SpriteStep * rules.SpriteStep, nh = (d.Height + rules.SpriteStep - 1) / rules.SpriteStep * rules.SpriteStep;
                res.Add(new Breach("sprite_size", sev, d.Id, $"{d.Id} is {d.Width}x{d.Height}; {rules.Id} sprites must be multiples of {rules.SpriteStep} on each side (larger sprites are joined from {rules.SpriteStep}-multiple pieces).",
                    Fix: new SuggestedFix("resize_canvas", $"Resize the canvas to {nw}x{nh}", new() { ["documentId"] = d.Id, ["width"] = nw, ["height"] = nh })));
            }
            if (isTiles && rules.TileSizes.Length > 0 && !rules.TileSizes.Contains(p.Info.Tile.Size))
                res.Add(new Breach("tile_size", sev, d.Id, $"tile size {p.Info.Tile.Size} is not allowed in the {rules.Id} profile (allowed: {string.Join(", ", rules.TileSizes)}).",
                    Fix: new SuggestedFix("set_tile_size", $"Set the project tile size to {rules.TileSizes[^1]}", new() { ["tileSize"] = rules.TileSizes[^1] })));
        }

        // 5. number of sprite palettes the hardware offers
        if (rules.MaxPalettes < int.MaxValue)
        {
            var sets = p.Documents.Values.Where(d => d.Def.Kind is "sprite" or "map_object" or "portrait")
                .Select(d => string.Join(",", UsedColors(d).OrderBy(s => s, StringComparer.Ordinal))).Where(s => s.Length > 0).Distinct().ToList();
            if (sets.Count > rules.MaxPalettes)
                res.Add(new Breach("too_many_palettes", sev, "(project)", $"the sprites need {sets.Count} different palettes but the {rules.Id} hardware has {rules.MaxPalettes}. Share colours between sprites to fit."));
        }
        return res;
    }

    public static IEnumerable<string> UsedColors(Document d)
    {
        var used = new HashSet<int>();
        foreach (var c in d.Cels.Values) foreach (var v in c.Pixels) if (v != 0) used.Add(v);
        return used.OrderBy(v => v).Select(v => d.Def.Palette[v - 1]);
    }

    /// <summary>One-click fixes. Returns the command to run, or null when the fix needs a decision from the user.</summary>
    public static Command? FixCommand(Project p, SuggestedFix fix)
    {
        object? A(string k) => fix.Args != null && fix.Args.TryGetValue(k, out var v) ? v : null;
        switch (fix.Action)
        {
            case "reduce_colors": return new QuantizeDocumentCommand((string)A("documentId")!, A("layer") as string, Convert.ToInt32(A("count")), "none");
            case "resize_canvas": return new ResizeCanvasCommand((string)A("documentId")!, Convert.ToInt32(A("width")), Convert.ToInt32(A("height")));
            case "set_tile_size": return new SetProjectInfoCommand(i => i.Tile.Size = Convert.ToInt32(A("tileSize")), "Set tile size");
            default: return null;
        }
    }
}

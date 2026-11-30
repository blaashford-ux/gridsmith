using System.Text.Json;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
namespace Gridsmith.Core.Maps;

/// <summary>
/// One join between two maps, read from an exit or door marker that names a map in its "to" property.
/// <see cref="Facing"/> is how the player stands on arrival, so it is the target marker's facing (null when the target is unknown or has none).
/// </summary>
public sealed record WorldLink(string FromMap, string FromMarker, string Kind, string ToMap, string? ToMarker, bool OneWay, string? Facing);

/// <summary>The strip of edge cells an exit covers: which side of the map, where along that side it starts and how many cells long it is.</summary>
public sealed record EdgeStrip(char Side, int Start, int Length);

/// <summary>The network of maps. Exit and door markers are the only source of truth; nothing here is stored.</summary>
public static class WorldGraph
{
    public static readonly string[] Facings = ["up", "down", "left", "right"];

    /// <summary>A marker property as text (booleans as "true" or "false"), or null when it is absent.</summary>
    public static string? Str(MapMarker mk, string key) =>
        mk.Properties != null && mk.Properties.TryGetValue(key, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.True => "true", JsonValueKind.False => "false", _ => v.ToString() }
            : null;

    public static bool Flag(MapMarker mk, string key) => Str(mk, key) is { } s && s.Equals("true", StringComparison.OrdinalIgnoreCase);

    /// <summary>What is wrong with the world properties on a marker, or null. Used wherever markers are written, so a bad value never reaches a file.</summary>
    public static string? ValidateProps(MapMarker mk)
    {
        if (Str(mk, "facing") is { } f && !Facings.Contains(f)) return $"facing '{f}' must be one of {string.Join(", ", Facings)}.";
        if (mk.Properties != null && mk.Properties.TryGetValue("oneWay", out var ow) && ow.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return "oneWay must be true or false.";
        return null;
    }

    public static (int X, int Y) Step(string facing) => facing switch { "up" => (0, -1), "down" => (0, 1), "left" => (-1, 0), _ => (1, 0) };

    /// <summary>The cell a marker stands in (the middle cell of an area), or null when it has no position.</summary>
    public static (int X, int Y)? CellOf(MapFile m, MapMarker mk)
    {
        int t = m.TileSize;
        if (mk.At is { Length: 2 } a) return (a[0] / t, a[1] / t);
        if (mk.Area is { Length: 4 } r) return ((r[0] + r[2] / 2) / t, (r[1] + r[3] / 2) / t);
        return null;
    }

    /// <summary>
    /// The map edge a marker sits on. A marker taller than it is wide runs along a west or east edge, wider than tall along north or south,
    /// and a single cell is tried against west and east first. Markers away from the edge (doors, spawns) have no strip.
    /// </summary>
    public static EdgeStrip? Strip(MapFile m, MapMarker mk)
    {
        int t = m.TileSize, w = m.Size[0], h = m.Size[1], x0, y0, x1, y1;
        if (mk.Area is { Length: 4 } a) { x0 = a[0] / t; y0 = a[1] / t; x1 = Math.Max(x0, (a[0] + a[2] - 1) / t); y1 = Math.Max(y0, (a[1] + a[3] - 1) / t); }
        else if (mk.At is { Length: 2 } at) { x0 = x1 = at[0] / t; y0 = y1 = at[1] / t; }
        else return null;
        int cw = x1 - x0 + 1, ch = y1 - y0 + 1;
        if (ch >= cw) { if (x0 == 0) return new('w', y0, ch); if (x1 == w - 1) return new('e', y0, ch); }
        if (cw >= ch) { if (y0 == 0) return new('n', x0, cw); if (y1 == h - 1) return new('s', x0, cw); }
        return null;
    }

    public static char Opposite(char side) => side switch { 'n' => 's', 's' => 'n', 'e' => 'w', _ => 'e' };

    public static string SideName(char side) => side switch { 'n' => "north", 's' => "south", 'e' => "east", _ => "west" };

    /// <summary>The map cell at position i along a strip, on the strip's own edge.</summary>
    public static (int X, int Y) StripCell(MapFile m, EdgeStrip s, int i) => s.Side switch
    {
        'w' => (0, s.Start + i), 'e' => (m.Size[0] - 1, s.Start + i), 'n' => (s.Start + i, 0), _ => (s.Start + i, m.Size[1] - 1),
    };

    /// <summary>Every link in the project, ordered by map id then marker id (ordinal) so output never depends on file or dictionary order.</summary>
    public static List<WorldLink> Links(Project p)
    {
        var res = new List<WorldLink>();
        foreach (var (mapId, m) in p.Maps)
            foreach (var mk in m.Markers.OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                if (mk.Type is not ("exit" or "door")) continue;
                string? to = Str(mk, "to"); if (string.IsNullOrEmpty(to)) continue;
                string? target = Str(mk, "marker"); string? facing = null;
                if (target != null && p.Maps.TryGetValue(to, out var tm) && tm.Markers.FirstOrDefault(x => x.Id == target) is { } tk) facing = Str(tk, "facing");
                res.Add(new WorldLink(mapId, mk.Id, mk.Type, to, target, Flag(mk, "oneWay"), facing));
            }
        return res;
    }
}

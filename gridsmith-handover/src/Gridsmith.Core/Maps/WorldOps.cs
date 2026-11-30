using System.Text.Json;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Maps;

/// <summary>
/// One end of a link. If the marker already exists it keeps its place and type unless you give a new position.
/// A marker that does not exist is created at <see cref="At"/>, <see cref="Area"/>, or <see cref="Edge"/> ('n','s','e','w') plus <see cref="Offset"/> and <see cref="Length"/> in cells;
/// with none of those it is placed on the opposite edge, in line with the other end. <see cref="Facing"/> is how the player stands on arriving at this marker.
/// </summary>
public sealed record LinkEnd(string MapId, string MarkerId, string? Type = null, int[]? At = null, int[]? Area = null, char? Edge = null, int? Offset = null, int? Length = null, string? Facing = null);

/// <summary>A link ready to run: the command (one undo step) and what it will do, as "map/marker" names.</summary>
public sealed record LinkPlan(Command Command, List<string> Created, List<string> Updated, List<string> Replaced);

/// <summary>Commands that edit the network of maps. They go through the command bus like every other change.</summary>
public static class WorldOps
{
    private enum Role { Source, TwoWayTarget, OneWayTarget }
    private sealed record Placed(LinkEnd End, MapFile Map, MapMarker? Existing, string Type, int[]? At, int[]? Area, EdgeStrip? Strip);

    /// <summary>
    /// Joins two maps. Creates or updates both markers (the second only as a landing spot when <paramref name="twoWay"/> is false: a spawn),
    /// sets their "to" and "marker" properties, and puts a new marker on the opposite edge in line with the other end. Other marker properties are kept.
    /// Fails before changing anything if an end cannot be placed; once built, both maps change together or not at all, as one undo step.
    /// </summary>
    public static LinkPlan LinkMaps(Project p, LinkEnd from, LinkEnd to, bool twoWay = true)
    {
        Ids.Require(from.MarkerId, "from.marker"); Ids.Require(to.MarkerId, "to.marker");
        var mf = EditMapCommand.Get(p, from.MapId); var mt = EditMapCommand.Get(p, to.MapId);
        if (from.MapId == to.MapId && from.MarkerId == to.MarkerId) throw new CommandException($"to.marker: '{to.MarkerId}' is the same marker as the one it links from. A marker cannot lead to itself.");
        foreach (var (e, side) in new[] { (from, "from"), (to, "to") })
            if (e.Facing != null && !WorldGraph.Facings.Contains(e.Facing)) throw new CommandException($"{side}.facing: '{e.Facing}' must be one of {string.Join(", ", WorldGraph.Facings)}.");

        var tRole = twoWay ? Role.TwoWayTarget : Role.OneWayTarget;
        bool fHas = HasPosition(mf, from), tHas = HasPosition(mt, to);
        Placed pf, pt;
        if (fHas) { pf = Place(from, mf, Role.Source, null); pt = Place(to, mt, tRole, pf.Strip, "from"); }
        else if (tHas) { pt = Place(to, mt, tRole, null); pf = Place(from, mf, Role.Source, pt.Strip, "to"); }
        else throw new CommandException($"from.marker, to.marker: neither '{from.MarkerId}' in '{from.MapId}' nor '{to.MarkerId}' in '{to.MapId}' exists yet. Give one of them a place with at, area, or edge and offset, and the other is put in line with it.");

        var created = new List<string>(); var updated = new List<string>(); var replaced = new List<string>();
        foreach (var (pl, linksTo) in new[] { (pf, pt), (pt, pf) })
        {
            string name = $"{pl.End.MapId}/{pl.End.MarkerId}";
            (pl.Existing == null ? created : updated).Add(name);
            if (ReferenceEquals(pl, pt) && !twoWay) continue;
            if (pl.Existing != null && WorldGraph.Str(pl.Existing, "to") is { Length: > 0 } oldTo && (oldTo != linksTo.End.MapId || WorldGraph.Str(pl.Existing, "marker") != linksTo.End.MarkerId))
                replaced.Add($"{name}: {oldTo}/{WorldGraph.Str(pl.Existing, "marker")} -> {linksTo.End.MapId}/{linksTo.End.MarkerId}");
        }

        var fromProps = new Dictionary<string, JsonElement> { ["to"] = Str(to.MapId), ["marker"] = Str(to.MarkerId) }; var fromRemove = new List<string>();
        if (from.Facing != null) fromProps["facing"] = Str(from.Facing);
        if (twoWay) fromRemove.Add("oneWay"); else fromProps["oneWay"] = JsonSerializer.SerializeToElement(true);
        var toProps = new Dictionary<string, JsonElement>(); var toRemove = new List<string>();
        if (twoWay) { toProps["to"] = Str(from.MapId); toProps["marker"] = Str(from.MarkerId); toRemove.Add("oneWay"); }
        if (to.Facing != null) toProps["facing"] = Str(to.Facing);

        var cmds = new List<Command>
        {
            new EditMapCommand(from.MapId, $"Link {from.MapId}/{from.MarkerId}", (m, _) => Apply(m, pf, fromProps, fromRemove)),
            new EditMapCommand(to.MapId, $"Link {to.MapId}/{to.MarkerId}", (m, _) => Apply(m, pt, toProps, toRemove)),
        };
        return new LinkPlan(new BatchCommand($"Link {from.MapId}/{from.MarkerId} to {to.MapId}/{to.MarkerId}", cmds), created, updated, replaced);
    }

    private static JsonElement Str(string s) => JsonSerializer.SerializeToElement(s);

    private static void Apply(MapFile m, Placed pl, Dictionary<string, JsonElement> add, List<string> remove)
    {
        var mk = m.Markers.FirstOrDefault(x => x.Id == pl.End.MarkerId);
        if (mk == null) { mk = new MapMarker { Id = pl.End.MarkerId, Type = pl.Type }; m.Markers.Add(mk); }
        if (pl.At != null || pl.Area != null) { mk.At = pl.At?.ToArray(); mk.Area = pl.Area?.ToArray(); }
        foreach (var (k, v) in add) { mk.Properties ??= []; mk.Properties[k] = v; }
        foreach (var k in remove) mk.Properties?.Remove(k);
        if (mk.Properties is { Count: 0 }) mk.Properties = null;
    }

    private static bool HasPosition(MapFile m, LinkEnd e) => e.At != null || e.Area != null || e.Edge != null || m.Markers.Any(x => x.Id == e.MarkerId);

    private static Placed Place(LinkEnd e, MapFile m, Role role, EdgeStrip? hint, string? other = null)
    {
        string where = $"'{e.MarkerId}' in '{e.MapId}'";
        var existing = m.Markers.FirstOrDefault(x => x.Id == e.MarkerId);
        int[]? at = e.At, area = e.Area;
        if (at != null && area != null) throw new CommandException($"{where}: give at or area, not both.");
        if (at is { Length: not 2 } || area is { Length: not 4 }) throw new CommandException($"{where}: at needs 2 numbers [x, y] and area needs 4 [x, y, w, h], in pixels.");
        if (e.Edge != null && (at != null || area != null)) throw new CommandException($"{where}: give an edge or an explicit at/area, not both.");
        if (e.Edge != null) area = EdgeArea(m, e.Edge.Value, e.Offset ?? throw new CommandException($"{where}: an edge needs an offset (the first cell along it)."), e.Length ?? 1, where);
        bool explicitPos = at != null || area != null;
        if (!explicitPos && existing == null)
        {
            if (hint == null) throw new CommandException($"{where}: does not exist, and the {other} end is not on a map edge to line it up with. Give at, area, or edge and offset.");
            area = EdgeArea(m, WorldGraph.Opposite(hint.Side), hint.Start, hint.Length, where);
        }
        if (explicitPos) CheckInside(m, at, area, where);

        var geometry = new MapMarker { At = at ?? (area == null ? existing?.At : null), Area = area ?? (at == null ? existing?.Area : null) };
        var strip = WorldGraph.Strip(m, geometry);
        string type;
        if (existing != null)
        {
            if (e.Type != null && e.Type != existing.Type) throw new CommandException($"{where}: is already a {existing.Type}, so it cannot be made a {e.Type}. Leave the type out, or delete the marker first.");
            type = existing.Type;
            if (role != Role.OneWayTarget && type is not ("exit" or "door") && !(role == Role.TwoWayTarget && type == "spawn"))
                throw new CommandException($"{where}: is a {type}. A link needs an exit or door here.");
            if (role == Role.TwoWayTarget && type == "spawn") throw new CommandException($"{where}: is a spawn, which cannot link back. Use twoWay false to arrive at it, or pick an exit or door.");
            if (role == Role.OneWayTarget && type is not ("exit" or "door" or "spawn")) throw new CommandException($"{where}: is a {type}, which cannot be arrived at. Arrive at an exit, door or spawn.");
        }
        else
        {
            type = e.Type ?? (role == Role.OneWayTarget ? "spawn" : strip != null ? "exit" : "door");
            bool ok = role == Role.OneWayTarget ? type is "exit" or "door" or "spawn" : type is "exit" or "door";
            if (!ok) throw new CommandException($"{where}: type '{type}' cannot be used here. {(role == Role.OneWayTarget ? "Use exit, door or spawn." : "A link that leads somewhere needs an exit or a door.")}");
        }
        return new Placed(e, m, existing, type, at, area, strip);
    }

    private static int[] EdgeArea(MapFile m, char side, int offset, int length, string where)
    {
        int T = m.TileSize, W = m.Size[0], H = m.Size[1];
        if (side is not ('n' or 's' or 'e' or 'w')) throw new CommandException($"{where}: edge '{side}' must be n, s, e or w.");
        int extent = side is 'e' or 'w' ? H : W;
        if (length < 1 || offset < 0 || offset + length > extent) throw new CommandException($"{where}: the {WorldGraph.SideName(side)} edge of '{m.Id}' is {extent} cells long, so offset {offset} with length {length} does not fit.");
        return side switch
        {
            'w' => [0, offset * T, T, length * T],
            'e' => [(W - 1) * T, offset * T, T, length * T],
            'n' => [offset * T, 0, length * T, T],
            _ => [offset * T, (H - 1) * T, length * T, T],
        };
    }

    private static void CheckInside(MapFile m, int[]? at, int[]? area, string where)
    {
        int pw = m.Size[0] * m.TileSize, ph = m.Size[1] * m.TileSize;
        if (at != null && (at[0] < 0 || at[1] < 0 || at[0] >= pw || at[1] >= ph)) throw new CommandException($"{where}: at ({at[0]},{at[1]}) is outside the {pw}x{ph} pixel map.");
        if (area != null && (area[2] < 1 || area[3] < 1 || area[0] < 0 || area[1] < 0 || area[0] + area[2] > pw || area[1] + area[3] > ph)) throw new CommandException($"{where}: area [{string.Join(",", area)}] must be at least 1x1 and inside the {pw}x{ph} pixel map.");
    }
}

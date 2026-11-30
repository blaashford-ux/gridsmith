using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
namespace Gridsmith.Core.Maps;

public sealed record WorldProblem(string Check, string Detail, string MapId, string? Marker = null, int? X = null, int? Y = null);

/// <summary>
/// The checks that need more than one map: whether links resolve, whether the other end links back, whether the road at the join lines up,
/// whether the player lands somewhere they can stand and face, and whether any map is cut off from the rest.
/// Single-map checks stay in <see cref="MapChecks"/>. Results come out grouped by map id, then marker id, in ordinal order.
/// </summary>
public static class WorldChecks
{
    public static List<WorldProblem> Check(Project p)
    {
        var res = new List<WorldProblem>();
        var solid = new Dictionary<string, bool[]>(); var cells = new Dictionary<string, string[,]>();
        bool[] Solid(string id) => solid.TryGetValue(id, out var s) ? s : solid[id] = MapChecks.SolidCells(p, p.Maps[id]);
        string[,] Cells(string id) => cells.TryGetValue(id, out var c) ? c : cells[id] = MapLayers.Cells(p.Maps[id]);
        var seams = new HashSet<string>(StringComparer.Ordinal); var landings = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (mapId, m) in p.Maps)
            foreach (var mk in m.Markers.OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                if (WorldGraph.Str(mk, "facing") is { } f && !WorldGraph.Facings.Contains(f))
                    res.Add(new("bad_facing", $"{mk.Type} '{mk.Id}' has facing '{f}', which must be one of {string.Join(", ", WorldGraph.Facings)}", mapId, mk.Id));
                if (mk.Type == "exit" && string.IsNullOrEmpty(WorldGraph.Str(mk, "to")))
                    res.Add(new("broken_exit", $"exit '{mk.Id}' has no 'to' map", mapId, mk.Id));
            }

        foreach (var link in WorldGraph.Links(p))
        {
            var from = p.Maps[link.FromMap]; var mk = from.Markers.First(x => x.Id == link.FromMarker);
            string what = $"{link.Kind} '{link.FromMarker}' in '{link.FromMap}'";
            if (!p.Maps.TryGetValue(link.ToMap, out var to)) { res.Add(new("broken_exit", $"{what} leads to map '{link.ToMap}', which does not exist in this project", link.FromMap, link.FromMarker)); continue; }
            if (link.ToMarker == null) { res.Add(new("no_target_marker", $"{what} names map '{link.ToMap}' but no 'marker' to arrive at", link.FromMap, link.FromMarker)); continue; }
            var tk = to.Markers.FirstOrDefault(x => x.Id == link.ToMarker);
            if (tk == null) { res.Add(new("broken_exit", $"{what} leads to marker '{link.ToMarker}' in '{link.ToMap}', which does not exist", link.FromMap, link.FromMarker)); continue; }
            if (tk.Type is not ("exit" or "door" or "spawn")) { res.Add(new("bad_target", $"{what} arrives at '{link.ToMarker}' in '{link.ToMap}', which is a {tk.Type}; arrive at an exit, door or spawn", link.FromMap, link.FromMarker)); continue; }

            // the other end should link back, unless it cannot (a spawn) or this link is meant to be one way
            if (tk.Type != "spawn" && !link.OneWay && !(WorldGraph.Str(tk, "to") == link.FromMap && WorldGraph.Str(tk, "marker") == link.FromMarker))
                res.Add(new("one_way", $"{what} leads to '{link.ToMarker}' in '{link.ToMap}', which does not lead back. Add the return link, or set oneWay on this one", link.FromMap, link.FromMarker));

            // an exit on a map edge must meet the opposite edge of the other map, in the same place, over the same ground
            if (mk.Type == "exit" && WorldGraph.Strip(from, mk) is { } a)
            {
                string pair = string.CompareOrdinal($"{link.FromMap}/{link.FromMarker}", $"{link.ToMap}/{link.ToMarker}") <= 0 ? $"{link.FromMap}/{link.FromMarker}|{link.ToMap}/{link.ToMarker}" : $"{link.ToMap}/{link.ToMarker}|{link.FromMap}/{link.FromMarker}";
                if (seams.Add(pair))
                {
                    var b = WorldGraph.Strip(to, tk);
                    if (b == null || b.Side != WorldGraph.Opposite(a.Side))
                        res.Add(new("seam_edge", $"{what} is on the {WorldGraph.SideName(a.Side)} edge, so '{link.ToMarker}' in '{link.ToMap}' should be on its {WorldGraph.SideName(WorldGraph.Opposite(a.Side))} edge", link.FromMap, link.FromMarker));
                    else if (a.Start != b.Start || a.Length != b.Length)
                        res.Add(new("seam_alignment", $"{what} covers {a.Length} cell(s) from {a.Start}, but '{link.ToMarker}' in '{link.ToMap}' covers {b.Length} from {b.Start}, so the join does not line up", link.FromMap, link.FromMarker));
                    else
                    {
                        for (int i = 0; i < a.Length; i++)
                        {
                            var ca = WorldGraph.StripCell(from, a, i); var cb = WorldGraph.StripCell(to, b, i);
                            string ta = Cells(link.FromMap)[ca.X, ca.Y], tb = Cells(link.ToMap)[cb.X, cb.Y];
                            if (ta == tb) continue;
                            res.Add(new("seam_terrain", $"{what} meets '{link.ToMarker}' in '{link.ToMap}' with {(ta.Length == 0 ? "no terrain" : ta)} at ({ca.X},{ca.Y}) against {(tb.Length == 0 ? "no terrain" : tb)} at ({cb.X},{cb.Y})", link.FromMap, link.FromMarker, ca.X, ca.Y));
                            break;
                        }
                    }
                }
            }

            // where the player arrives: somewhere they can stand, facing somewhere they can step
            if (landings.Add($"{link.ToMap}/{link.ToMarker}") && WorldGraph.CellOf(to, tk) is { } cell)
            {
                int w = to.Size[0], h = to.Size[1]; var sol = Solid(link.ToMap);
                if (cell.X < 0 || cell.Y < 0 || cell.X >= w || cell.Y >= h) continue;
                if (sol[cell.Y * w + cell.X])
                    res.Add(new("blocked_landing", $"{tk.Type} '{tk.Id}' in '{link.ToMap}' sits on a blocked cell, so a player arriving from '{link.FromMap}' would be stuck", link.ToMap, tk.Id, cell.X, cell.Y));
                else if (WorldGraph.Str(tk, "facing") is { } face && WorldGraph.Facings.Contains(face))
                {
                    var (dx, dy) = WorldGraph.Step(face); int nx = cell.X + dx, ny = cell.Y + dy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h || sol[ny * w + nx])
                        res.Add(new("facing_blocked", $"{tk.Type} '{tk.Id}' in '{link.ToMap}' faces {face}, but ({nx},{ny}) is {(nx < 0 || ny < 0 || nx >= w || ny >= h ? "off the map" : "blocked")}", link.ToMap, tk.Id, cell.X, cell.Y));
                }
            }
        }

        // a map nothing leads to is unreachable by walking, unless it is somewhere the player can start
        if (p.Maps.Count > 1)
        {
            var reached = WorldGraph.Links(p).Where(l => l.FromMap != l.ToMap).Select(l => l.ToMap).ToHashSet(StringComparer.Ordinal);
            foreach (var (mapId, m) in p.Maps)
                if (m.Entry != true && !reached.Contains(mapId))
                    res.Add(new("orphan", $"no exit or door leads to map '{mapId}'. Link it from another map, or mark it as an entry map if the player can start there", mapId));
        }

        return res.OrderBy(x => x.MapId, StringComparer.Ordinal).ThenBy(x => x.Marker ?? "", StringComparer.Ordinal).ThenBy(x => x.Check, StringComparer.Ordinal).ToList();
    }
}

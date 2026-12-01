using System.Text.Json.Nodes;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Maps;

/// <summary>
/// world.json: the network of maps for the game (world/1). It is derived from the exit and door markers every time you publish and never edited by hand,
/// so deleting an exit and publishing again removes its link. Same project, same bytes. Gridsmith stores and checks links; what happens when the player uses one is the game's.
/// </summary>
public static class WorldExport
{
    public const string File = "world.json";

    /// <summary>The links whose target map and marker both exist: the ones a game can resolve. Broken ones are for check_world to report.</summary>
    public static List<WorldLink> ResolvableLinks(Project p) =>
        WorldGraph.Links(p).Where(l => l.ToMarker != null && p.Maps.TryGetValue(l.ToMap, out var m) && m.Markers.Any(x => x.Id == l.ToMarker))
            .OrderBy(l => l.FromMap, StringComparer.Ordinal).ThenBy(l => l.FromMarker, StringComparer.Ordinal).ToList();

    public static JsonObject Build(Project p)
    {
        var maps = new JsonArray(p.Maps.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => (JsonNode?)k).ToArray());
        var entries = new JsonArray(p.Maps.Where(kv => kv.Value.Entry == true).Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal).Select(k => (JsonNode?)k).ToArray());
        var links = new JsonArray();
        foreach (var l in ResolvableLinks(p))
        {
            var o = new JsonObject { ["from"] = l.FromMap, ["marker"] = l.FromMarker, ["kind"] = l.Kind, ["to"] = l.ToMap, ["target"] = l.ToMarker };
            if (l.OneWay) o["oneWay"] = true;
            if (l.Facing != null) o["facing"] = l.Facing;
            links.Add(o);
        }
        return new JsonObject { ["format"] = "world/1", ["maps"] = maps, ["entries"] = entries, ["links"] = links };
    }

    public static byte[] Json(Project p) => GsJson.NodeToBytes(Build(p));
}

/// <summary>Where maps sit in the World window. A convenience for people: it never reaches the game.</summary>
public sealed class SetWorldLayoutCommand(IReadOnlyDictionary<string, int[]> positions) : Command
{
    private byte[]? _old;
    public override string Name => "Move maps in the world view";
    public override void Validate(Project p)
    {
        foreach (var (id, at) in positions)
        {
            if (!p.Maps.ContainsKey(id)) throw new CommandException($"positions: map '{id}' does not exist. Maps: {string.Join(", ", p.Maps.Keys)}.");
            if (at.Length != 2) throw new CommandException($"positions.{id}: must be [x, y].");
        }
    }
    public override void Apply(Project p)
    {
        _old = GsJson.ToBytes(p.Info);
        p.Info.World ??= new WorldInfo();
        foreach (var (id, at) in positions) p.Info.World.Layout[id] = [at[0], at[1]];
    }
    public override void Undo(Project p) => p.Info = GsJson.Read<ProjectFile>(_old!, "project", 1, "project");
}

/// <summary>A tidy starting layout for the World window: maps sit where their exits point (an exit on the east edge puts its target to the east; a door puts its target below).</summary>
public static class WorldLayout
{
    public const int StepX = 240, StepY = 150;

    private static (int X, int Y) Direction(Project p, WorldLink l)
    {
        var m = p.Maps[l.FromMap]; var mk = m.Markers.First(x => x.Id == l.FromMarker);
        return WorldGraph.Strip(m, mk)?.Side switch { 'e' => (1, 0), 'w' => (-1, 0), 'n' => (0, -1), 's' => (0, 1), _ => (0, 1) };
    }

    public static Dictionary<string, int[]> Auto(Project p)
    {
        var adj = p.Maps.Keys.ToDictionary(k => k, _ => new List<(string To, int X, int Y)>(), StringComparer.Ordinal);
        var hasIn = new HashSet<string>(StringComparer.Ordinal);
        foreach (var l in WorldGraph.Links(p).Where(l => l.FromMap != l.ToMap && p.Maps.ContainsKey(l.ToMap)))
        {
            var d = Direction(p, l); adj[l.FromMap].Add((l.ToMap, d.X, d.Y)); adj[l.ToMap].Add((l.FromMap, -d.X, -d.Y)); hasIn.Add(l.ToMap);
        }
        var order = p.Maps.Where(kv => kv.Value.Entry == true).Select(kv => kv.Key).OrderBy(k => k, StringComparer.Ordinal)
            .Concat(p.Maps.Keys.Where(k => !hasIn.Contains(k)).OrderBy(k => k, StringComparer.Ordinal)).Concat(p.Maps.Keys.OrderBy(k => k, StringComparer.Ordinal)).Distinct().ToList();
        var cell = new Dictionary<string, (int X, int Y)>(StringComparer.Ordinal); var used = new HashSet<(int, int)>(); int nextRow = 0;
        foreach (var root in order)
        {
            if (cell.ContainsKey(root)) continue;
            var start = (X: 0, Y: nextRow); while (used.Contains(start)) start.Y++;
            cell[root] = start; used.Add(start); var queue = new Queue<string>(); queue.Enqueue(root); int maxY = start.Y;
            while (queue.Count > 0)
            {
                var a = queue.Dequeue();
                foreach (var (to, dx, dy) in adj[a].OrderBy(x => x.To, StringComparer.Ordinal))
                {
                    if (cell.ContainsKey(to)) continue;
                    var c = (X: cell[a].X + dx, Y: cell[a].Y + dy);
                    while (used.Contains(c)) c = (c.X + (dx == 0 ? 1 : 0), c.Y + (dx == 0 ? 0 : 1));   // somebody is already there: slide along
                    cell[to] = c; used.Add(c); queue.Enqueue(to); maxY = Math.Max(maxY, c.Y);
                }
            }
            nextRow = maxY + 2;
        }
        int minX = cell.Count == 0 ? 0 : cell.Values.Min(c => c.X), minY = cell.Count == 0 ? 0 : cell.Values.Min(c => c.Y);
        return cell.ToDictionary(kv => kv.Key, kv => new[] { (kv.Value.X - minX) * StepX, (kv.Value.Y - minY) * StepY }, StringComparer.Ordinal);
    }
}

using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
namespace Gridsmith.Core.Api;

/// <summary>Links between maps and the checks that need more than one map; edits to background layers. The same commands the World window and the map and background editors use.</summary>
public sealed partial class ToolHost
{
    private static JsonObject LinkJson(WorldLink l) => new()
    {
        ["from"] = l.FromMap, ["marker"] = l.FromMarker, ["kind"] = l.Kind, ["to"] = l.ToMap, ["target"] = l.ToMarker, ["oneWay"] = l.OneWay, ["facing"] = l.Facing,
    };

    private ToolResponse GetWorld()
    {
        var s = Need(); var p = s.Project; var probs = WorldChecks.Check(p);
        var maps = new JsonArray();
        foreach (var (id, m) in p.Maps.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            var o = new JsonObject { ["id"] = id, ["size"] = new JsonArray(m.Size[0], m.Size[1]), ["entry"] = m.Entry == true, ["problems"] = probs.Count(x => x.MapId == id) };
            if (p.Info.World?.Layout.TryGetValue(id, out var at) == true) o["layout"] = new JsonArray(at[0], at[1]);
            maps.Add(o);
        }
        var links = new JsonArray(WorldGraph.Links(p).Select(l => (JsonNode?)LinkJson(l)).ToArray());
        return new ToolResponse { Data = new JsonObject { ["maps"] = maps, ["links"] = links, ["problemCount"] = probs.Count, ["ok"] = probs.Count == 0 } };
    }

    private ToolResponse CheckWorld()
    {
        var s = Need(); var probs = WorldChecks.Check(s.Project);
        return new ToolResponse { Data = new JsonObject
        {
            ["ok"] = probs.Count == 0, ["maps"] = s.Project.Maps.Count,
            ["problems"] = new JsonArray(probs.Select(x => (JsonNode?)new JsonObject { ["check"] = x.Check, ["detail"] = x.Detail, ["map"] = x.MapId, ["marker"] = x.Marker, ["x"] = x.X, ["y"] = x.Y }).ToArray()),
        } };
    }

    private LinkEnd EndOf(Args a, string side)
    {
        string map = a.Str(side + "Map"), marker = a.Str(side + "Marker");
        char? edge = null;
        if (a.Opt(side + "Edge") is { } e) { if (e is not ("n" or "s" or "e" or "w")) throw new ToolError("invalid_argument", $"{side}Edge: '{e}' must be n, s, e or w.", side + "Edge", ["n", "s", "e", "w"]); edge = e[0]; }
        return new LinkEnd(map, marker, a.Opt(side + "Type"), a.IntArr(side + "At", 2), a.IntArr(side + "Area", 4), edge, a.OptInt(side + "Offset"), a.OptInt(side + "Length"), a.Opt(side + "Facing"));
    }

    private ToolResponse LinkMapsTool(Args a)
    {
        var s = Need(); var from = EndOf(a, "from"); var to = EndOf(a, "to");
        foreach (var id in new[] { from.MapId, to.MapId }) if (!s.Project.Maps.ContainsKey(id)) throw new ToolError("not_found", $"map '{id}' does not exist. Maps: {string.Join(", ", s.Project.Maps.Keys)}.", "fromMap");
        var plan = WorldOps.LinkMaps(s.Project, from, to, a.OptBool("twoWay") ?? true);
        s.Execute(plan.Command);
        JsonArray L(List<string> l) => new(l.Select(x => (JsonNode?)x).ToArray());
        var probs = WorldChecks.Check(s.Project).Where(x => x.MapId == from.MapId || x.MapId == to.MapId).ToList();
        return new ToolResponse { Data = Ok(new JsonObject
        {
            ["created"] = L(plan.Created), ["updated"] = L(plan.Updated), ["replaced"] = L(plan.Replaced),
            ["problemsOnTheseMaps"] = new JsonArray(probs.Select(x => (JsonNode?)new JsonObject { ["check"] = x.Check, ["detail"] = x.Detail, ["map"] = x.MapId, ["marker"] = x.Marker }).ToArray()),
        }, [from.MapId, to.MapId]) };
    }

    private ToolResponse SetWorldLayoutTool(Args a)
    {
        var s = Need(); var pos = new Dictionary<string, int[]>();
        if (a.OptBool("auto") == true) pos = WorldLayout.Auto(s.Project);
        else
        {
        var o = a.Obj("positions") ?? throw new ToolError("invalid_argument", "set_world_layout: give positions {mapId: [x, y]}, or auto true for a tidy layout.", "positions");
        foreach (var (id, v) in o) pos[id] = v is JsonArray arr && arr.Count == 2 ? [(int)arr[0]!.AsNum(), (int)arr[1]!.AsNum()] : throw new ToolError("invalid_argument", $"positions.{id}: must be [x, y].", "positions");
        }
        s.Execute(new SetWorldLayoutCommand(pos));
        return new ToolResponse { Data = Ok(new JsonObject { ["moved"] = pos.Count }, pos.Keys) };
    }

    private ToolResponse EditBackgroundTool(Args a)
    {
        var s = Need(); string id = a.Str("backgroundId"); string action = a.OneOf("action", "add_layer", "remove_layer", "move_layer", "set_layer");
        var bg = s.Project.Backgrounds.GetValueOrDefault(id) ?? throw new ToolError("not_found", $"backgroundId: background '{id}' does not exist. Backgrounds: {string.Join(", ", s.Project.Backgrounds.Keys)}.", "backgroundId");
        string layer = a.Str("layer"); double[]? scroll = a.Arr("scroll")?.Select(x => x!.AsNum()).ToArray();
        switch (action)
        {
            case "add_layer":
                byte[]? img = null;
                if (a.Opt("image") is { } path) { string full = CheckPath(path, "image"); if (!File.Exists(full)) throw new ToolError("not_found", $"image: '{path}' does not exist.", "image"); img = File.ReadAllBytes(full); }
                int given = new[] { a.Opt("recipe"), a.Opt("documentId"), a.Opt("image") }.Count(x => x != null);
                if (given != 1) throw new ToolError("invalid_argument", "add_layer: give exactly one of recipe, documentId or image.", "recipe");
                var png = BackgroundLayerOps.Render(s.Project, a.Opt("recipe"), a.Opt("documentId"), img, bg.Size[0], bg.Size[1], (long)(a.OptNum("seed") ?? 1));
                s.Execute(BackgroundLayerOps.Add(id, layer, png, scroll, a.OptInt("frames"), a.OptInt("ms"), a.OptInt("index"))); break;
            case "remove_layer": s.Execute(BackgroundLayerOps.Remove(id, layer)); break;
            case "move_layer": s.Execute(BackgroundLayerOps.Move(id, layer, a.Int("index"))); break;
            default: s.Execute(BackgroundLayerOps.Set(id, layer, scroll, a.OptInt("frames"), a.OptInt("ms"))); break;
        }
        return BackgroundResponse(s.Project, s.Project.Backgrounds[id], [id]);
    }
}

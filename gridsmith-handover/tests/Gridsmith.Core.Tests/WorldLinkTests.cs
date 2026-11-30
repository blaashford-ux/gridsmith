using System.Text.Json;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Xunit;
namespace Gridsmith.Core.Tests;

/// <summary>World links, step 1: the link graph and the cross-map checks (docs/proposal-world-links.md). Fixtures are small hand-built maps, no generated tilesets.</summary>
public class WorldLinkTests
{
    internal const int T = 16, W = 10, H = 6;

    internal static Project NewProject()
    {
        var p = TestSupport.NewProject("megadrive");
        // grass and road walk; water blocks
        p.Tilesets["t"] = new TilesetFile
        {
            Id = "t", Terrains = [new TerrainDef { Id = "grass", Priority = 0, Base = ["g"] }, new TerrainDef { Id = "road", Priority = 1 }, new TerrainDef { Id = "water", Priority = 2, Collision = "full" }],
        };
        return p;
    }

    internal static JsonElement J(object v) => JsonSerializer.SerializeToElement(v);

    /// <summary>A W x H map of grass with a road along row 3.</summary>
    internal static MapFile AddMap(Project p, string id, int roadRow = 3, int w = W, int h = H)
    {
        var m = new MapFile { Id = id, Size = [w, h], TileSize = T, Tilesets = ["t"] };
        char g = MapOps.LegendChar(m, "grass"), r = MapOps.LegendChar(m, "road"); MapOps.LegendChar(m, "water");
        for (int y = 0; y < h; y++) m.Terrain.Rows.Add(new string(y == roadRow ? r : g, w));
        p.Maps[id] = m; return m;
    }

    internal static void SetCell(MapFile m, int x, int y, string terrain)
    {
        char c = MapOps.LegendChar(m, terrain); var row = m.Terrain.Rows[y].ToCharArray(); row[x] = c; m.Terrain.Rows[y] = new string(row);
    }

    internal static MapMarker Mark(MapFile m, string id, string type, int[] area, string? to = null, string? marker = null, string? facing = null, bool? oneWay = null)
    {
        var mk = new MapMarker { Id = id, Type = type, Area = area };
        if (to != null || marker != null || facing != null || oneWay != null)
        {
            mk.Properties = [];
            if (to != null) mk.Properties["to"] = J(to);
            if (marker != null) mk.Properties["marker"] = J(marker);
            if (facing != null) mk.Properties["facing"] = J(facing);
            if (oneWay != null) mk.Properties["oneWay"] = J(oneWay.Value);
        }
        m.Markers.RemoveAll(x => x.Id == id); m.Markers.Add(mk); return mk;
    }

    /// <summary>forest and village joined end to end along the road: forest's east exit meets village's west exit.</summary>
    private static Project RoadPair(Action<MapFile, MapFile>? tweak = null)
    {
        var p = NewProject(); var a = AddMap(p, "forest"); var b = AddMap(p, "village");
        Mark(a, "east", "exit", [(W - 1) * T, 3 * T, T, T], "village", "west", facing: "left");
        Mark(b, "west", "exit", [0, 3 * T, T, T], "forest", "east", facing: "right");
        a.Entry = true;
        tweak?.Invoke(a, b); return p;
    }

    private static List<WorldProblem> Check(Project p) => WorldChecks.Check(p);
    private static List<string> Ids(Project p) => Check(p).Select(x => x.Check).ToList();

    // ---------- graph ----------

    [Fact]
    public void LinksAreReadFromExitAndDoorMarkersThatNameAMapInAStableOrder()
    {
        var p = RoadPair();
        var village = p.Maps["village"]; Mark(village, "house_door", "door", [4 * T, 2 * T, T, T], "house", "inside", oneWay: true);
        Mark(village, "decor_door", "door", [6 * T, 2 * T, T, T]);                 // no target: scenery, not a link
        Mark(village, "start", "spawn", [T, T, T, T]);
        var links = WorldGraph.Links(p);
        Assert.Equal(["forest/east", "village/house_door", "village/west"], links.Select(l => $"{l.FromMap}/{l.FromMarker}"));
        var east = links[0]; Assert.Equal(("village", "west", "exit", false), (east.ToMap, east.ToMarker, east.Kind, east.OneWay));
        Assert.Equal("right", east.Facing);                  // a link's facing is how the player stands on arrival: the target marker's facing
        Assert.Equal("left", links[2].Facing);
        Assert.True(links[1].OneWay);
        Assert.Equal(links, WorldGraph.Links(p));
    }

    [Fact]
    public void AnEdgeExitIsFoundOnTheEdgeItTouches()
    {
        var m = new MapFile { Id = "m", Size = [W, H], TileSize = T };
        Assert.Equal(new EdgeStrip('e', 3, 2), WorldGraph.Strip(m, new MapMarker { Id = "a", Type = "exit", Area = [(W - 1) * T, 3 * T, T, 2 * T] }));
        Assert.Equal(new EdgeStrip('w', 1, 1), WorldGraph.Strip(m, new MapMarker { Id = "a", Type = "exit", Area = [0, T, T, T] }));
        Assert.Equal(new EdgeStrip('n', 4, 3), WorldGraph.Strip(m, new MapMarker { Id = "a", Type = "exit", Area = [4 * T, 0, 3 * T, T] }));
        Assert.Equal(new EdgeStrip('s', 2, 1), WorldGraph.Strip(m, new MapMarker { Id = "a", Type = "exit", At = [2 * T + 4, (H - 1) * T + 4] }));
        Assert.Null(WorldGraph.Strip(m, new MapMarker { Id = "a", Type = "door", Area = [4 * T, 2 * T, T, T] }));
    }

    // ---------- checks ----------

    [Fact]
    public void AMatchingRoadJoinIsClean()
    {
        Assert.Empty(Check(RoadPair()));
    }

    [Fact]
    public void AnExitMovedAlongTheEdgeWarnsAboutAlignmentOnce()
    {
        var p = RoadPair((a, b) => Mark(b, "west", "exit", [0, 4 * T, T, T], "forest", "east", facing: "right"));
        var probs = Check(p).Where(x => x.Check == "seam_alignment").ToList();
        var one = Assert.Single(probs);
        Assert.Contains("forest", one.Detail); Assert.Contains("village", one.Detail); Assert.Contains("3", one.Detail); Assert.Contains("4", one.Detail);
        Assert.DoesNotContain("seam_terrain", Ids(p));        // terrain is only compared once the strips line up
    }

    [Fact]
    public void AnExitWhoseTargetIsNotOnTheOppositeEdgeWarns()
    {
        var p = RoadPair((a, b) => Mark(b, "west", "exit", [5 * T, 3 * T, T, T], "forest", "east", facing: "right"));
        Assert.Contains("seam_edge", Ids(p));
    }

    [Fact]
    public void ARemovedReturnExitWarnsUnlessTheLinkIsOneWay()
    {
        var p = RoadPair((a, b) => b.Markers.RemoveAll(x => x.Id == "west"));
        Assert.Contains(Check(p), x => x.Check == "broken_exit" && x.MapId == "forest");   // the target marker is gone
        var q = RoadPair((a, b) => Mark(b, "west", "spawn", [0, 3 * T, T, T]));             // a spawn cannot link back, so it is fine
        Assert.Empty(Check(q));
        var r = RoadPair((a, b) => { b.Markers.First(x => x.Id == "west").Properties!.Remove("to"); b.Markers.First(x => x.Id == "west").Properties!.Remove("marker"); });
        Assert.Contains(Check(r), x => x.Check == "one_way" && x.MapId == "forest" && x.Marker == "east");
        var s = RoadPair((a, b) =>
        {
            b.Markers.First(x => x.Id == "west").Properties!.Remove("to"); b.Markers.First(x => x.Id == "west").Properties!.Remove("marker");
            a.Markers.First(x => x.Id == "east").Properties!["oneWay"] = J(true);
        });
        Assert.DoesNotContain("one_way", Ids(s));
    }

    [Fact]
    public void RoadMeetingWaterAtTheJoinWarns()
    {
        var p = RoadPair((a, b) => SetCell(b, 0, 3, "water"));
        var ids = Ids(p);
        Assert.Contains("seam_terrain", ids);
        Assert.Contains("blocked_landing", ids);              // the arrival cell is now water
        Assert.Empty(Check(RoadPair((a, b) => SetCell(b, 0, 3, "road"))));
    }

    [Fact]
    public void MismatchedTerrainAcrossTheSeamNamesBothCells()
    {
        var p = RoadPair((a, b) => SetCell(b, 0, 3, "grass"));
        var probs = Check(p).Where(x => x.Check == "seam_terrain").ToList();
        var one = Assert.Single(probs);
        Assert.Contains("road", one.Detail); Assert.Contains("grass", one.Detail);
    }

    [Fact]
    public void ADoorPairIsCleanAndAMissingInteriorDoorWarns()
    {
        var p = RoadPair(); var house = AddMap(p, "house", 3, 6, 5); house.Entry = null;
        Mark(p.Maps["village"], "house_door", "door", [4 * T, 2 * T, T, T], "house", "front", facing: "down");
        Mark(house, "front", "door", [2 * T, 4 * T, T, T], "village", "house_door", facing: "up");
        Assert.Empty(Check(p));
        house.Markers.Clear();
        Assert.Contains(Check(p), x => x.Check == "broken_exit" && x.MapId == "village" && x.Marker == "house_door");
        Mark(house, "front", "door", [2 * T, 4 * T, T, T]);     // a door with no way back
        var probs = Check(p);
        Assert.Contains(probs, x => x.Check == "one_way" && x.Marker == "house_door");
        Assert.DoesNotContain(probs, x => x.Check.StartsWith("seam"));     // doors have no edge to align
    }

    [Fact]
    public void FacingTowardAWallAtTheLandingSpotWarnsAndNoFacingDoesNot()
    {
        var p = RoadPair((a, b) => SetCell(b, 1, 3, "water"));
        var probs = Check(p).Where(x => x.Check == "facing_blocked").ToList();
        var one = Assert.Single(probs); Assert.Equal(("village", "west"), (one.MapId, one.Marker));
        var q = RoadPair((a, b) => { SetCell(b, 1, 3, "water"); b.Markers.First(x => x.Id == "west").Properties!.Remove("facing"); });
        Assert.DoesNotContain("facing_blocked", Ids(q));
        // facing off the map is blocked too
        var r = RoadPair((a, b) => b.Markers.First(x => x.Id == "west").Properties!["facing"] = J("left"));
        Assert.Contains("facing_blocked", Ids(r));
    }

    [Fact]
    public void AFacingThatIsNotAnAllowedDirectionIsReportedFromAHandEditedFile()
    {
        var p = RoadPair((a, b) => b.Markers.First(x => x.Id == "west").Properties!["facing"] = J("north"));
        Assert.Contains("bad_facing", Ids(p));
    }

    [Fact]
    public void AMapNothingLeadsToIsAnOrphanUnlessMarkedAsAnEntry()
    {
        var p = RoadPair(); var cave = AddMap(p, "cave");
        var orphan = Assert.Single(Check(p), x => x.Check == "orphan");
        Assert.Equal("cave", orphan.MapId);
        cave.Entry = true; Assert.DoesNotContain("orphan", Ids(p));
        // forest has no entry flag now: village leads to it, so it is still reachable
        p.Maps["forest"].Entry = null; Assert.DoesNotContain(Check(p), x => x.Check == "orphan" && x.MapId == "forest");
        // a project with a single map has nothing to be orphaned from
        var one = NewProject(); AddMap(one, "only"); Assert.Empty(Check(one));
    }

    [Fact]
    public void LinksToMissingMapsAndMarkersAreBroken()
    {
        var p = RoadPair((a, b) => Mark(a, "north", "exit", [4 * T, 0, T, T], "nowhere", "x"));
        Assert.Contains(Check(p), x => x.Check == "broken_exit" && x.Marker == "north" && x.Detail.Contains("nowhere"));
        var q = RoadPair((a, b) => a.Markers.First(x => x.Id == "east").Properties!["marker"] = J("missing"));
        Assert.Contains(Check(q), x => x.Check == "broken_exit" && x.Detail.Contains("missing"));
        var r = RoadPair((a, b) => a.Markers.First(x => x.Id == "east").Properties!.Remove("marker"));
        Assert.Contains("no_target_marker", Ids(r));
        var s = RoadPair((a, b) => Mark(a, "north", "exit", [4 * T, 0, T, T]));       // an exit with no destination at all
        Assert.Contains(Check(s), x => x.Check == "broken_exit" && x.Marker == "north");
        var t = RoadPair((a, b) => Mark(a, "north", "exit", [4 * T, 0, T, T], "village", "start"));
        Mark(t.Maps["village"], "start", "trigger", [T, T, T, T]);
        Assert.Contains(Check(t), x => x.Check == "bad_target" && x.Marker == "north");
    }

    [Fact]
    public void ChecksAreDeterministic()
    {
        var p = RoadPair((a, b) => { Mark(b, "west", "exit", [0, 4 * T, T, T], "forest", "east", facing: "right"); SetCell(b, 1, 4, "water"); });
        AddMap(p, "cave");
        string Dump() => string.Join("\n", Check(p).Select(x => $"{x.Check}|{x.MapId}|{x.Marker}|{x.Detail}"));
        Assert.NotEmpty(Check(p)); Assert.Equal(Dump(), Dump());
        var order = Check(p).Select(x => (x.MapId, x.Check)).ToList();
        Assert.Equal(order.OrderBy(x => x.MapId, StringComparer.Ordinal).Select(x => x.MapId), order.Select(x => x.MapId));   // grouped by map id, ordinal
    }

    // ---------- the tool that writes markers ----------

    [Fact]
    public void SetMarkersRefusesAFacingThatIsNotUpDownLeftOrRightAndAnOneWayThatIsNotABoolean()
    {
        using var w = new ToolWorld(); w.NewProject("megadrive");
        var p = w.Host.Session!.Project; p.Tilesets["t"] = NewProject().Tilesets["t"]; AddMap(p, "forest");
        string Call(string props) => $"{{\"mapId\":\"forest\",\"markers\":[{{\"id\":\"east\",\"type\":\"exit\",\"area\":[144,48,16,16],\"properties\":{props}}}]}}";
        var bad = w.Fail("set_markers", Call("{\"to\":\"village\",\"facing\":\"north\"}")); Assert.Contains("facing", bad.Message);
        var bad2 = w.Fail("set_markers", Call("{\"to\":\"village\",\"oneWay\":\"yes\"}")); Assert.Contains("oneWay", bad2.Message);
        w.Call("set_markers", Call("{\"to\":\"village\",\"marker\":\"west\",\"facing\":\"left\",\"oneWay\":false}"));
        Assert.Equal("left", p.Maps["forest"].Markers.Single().Properties!["facing"].GetString());
    }

    [Fact]
    public void AMapKeepsItsEntryFlagThroughSaveAndLoad()
    {
        var m = new MapFile { Id = "m", Size = [4, 4], Entry = true };
        var back = TileJson.ReadMap(Formats.GsJson.ToBytes(m));
        Assert.True(back.Entry);
        Assert.DoesNotContain("entry", System.Text.Encoding.UTF8.GetString(Formats.GsJson.ToBytes(new MapFile { Id = "m", Size = [4, 4] })));
    }
}

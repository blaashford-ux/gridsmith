using System.Text;
using System.Text.Json.Nodes;
using Gridsmith.Core.Api;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Xunit;
using System.Threading;
using static Gridsmith.Core.Tests.WorldLinkTests;
namespace Gridsmith.Core.Tests;

/// <summary>World links, step 3: the tools (get_world, check_world, link_maps, set_world_layout), world.json in the pack, and background layer edits.</summary>
public class WorldToolTests
{
    /// <summary>A saved project with two unlinked maps, opened through the tools.</summary>
    private static ToolWorld Open(Action<Gridsmith.Core.Tiles.MapFile, Gridsmith.Core.Tiles.MapFile>? tweak = null)
    {
        var tw = new ToolWorld(); var p = NewProject(); var a = AddMap(p, "forest"); var b = AddMap(p, "village"); tweak?.Invoke(a, b);
        string dir = tw.P("world"); using (var s = ProjectSession.CreateNew(dir, p)) s.Save();
        tw.Call("open_project", $"{{\"path\":\"{dir}\"}}"); return tw;
    }

    private const string Join = "{\"fromMap\":\"forest\",\"fromMarker\":\"east\",\"fromEdge\":\"e\",\"fromOffset\":3,\"toMap\":\"village\",\"toMarker\":\"west\"}";

    [Fact]
    public void GetWorldAndCheckWorldSeeUnlinkedMapsLinkMapsJoinsThemAndOneUndoSeparatesThem()
    {
        using var tw = Open();
        var w0 = tw.Call("get_world").Data; Assert.Equal(2, w0["maps"]!.AsArray().Count); Assert.Empty(w0["links"]!.AsArray());
        var c0 = tw.Call("check_world").Data; Assert.False(c0["ok"]!.GetValue<bool>());
        Assert.Contains(c0["problems"]!.AsArray(), x => x!["check"]!.GetValue<string>() == "orphan");

        var r = tw.Call("link_maps", Join).Data;
        Assert.Equal(["forest/east", "village/west"], r["created"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal(2, tw.Call("get_world").Data["links"]!.AsArray().Count);
        var ok = tw.Call("check_world").Data; Assert.True(ok["ok"]!.GetValue<bool>(), ok.ToJsonString());

        tw.Call("undo"); Assert.Empty(tw.Call("get_world").Data["links"]!.AsArray());   // both maps came back in one step
    }

    [Fact]
    public void LinkMapsReportsWhatIsWrongAndNamesTheField()
    {
        using var tw = Open();
        Assert.Equal("not_found", tw.Fail("link_maps", "{\"fromMap\":\"nope\",\"fromMarker\":\"a\",\"toMap\":\"village\",\"toMarker\":\"b\"}").Code);
        Assert.Equal("invalid_argument", tw.Fail("link_maps", Join.Replace("\"e\"", "\"x\"")).Code);
        Assert.Contains("neither", tw.Fail("link_maps", "{\"fromMap\":\"forest\",\"fromMarker\":\"a\",\"toMap\":\"village\",\"toMarker\":\"b\"}").Message);
        Assert.Equal("invalid_argument", tw.Fail("link_maps", Join.Replace("}", ",\"fromFacing\":\"sideways\"}")).Code);
    }

    [Fact]
    public void TheWorldLayoutIsSavedWithTheProjectUndoableAndNeverPublished()
    {
        using var tw = Open();
        tw.Call("set_world_layout", "{\"positions\":{\"forest\":[10,20],\"village\":[300,40]}}");
        var maps = tw.Call("get_world").Data["maps"]!.AsArray(); Assert.Equal(10, maps.First(m => m!["id"]!.GetValue<string>() == "forest")!["layout"]![0]!.GetValue<int>());
        Assert.Contains("nope", tw.Fail("set_world_layout", "{\"positions\":{\"nope\":[0,0]}}").Message);
        tw.Call("save"); tw.Call("undo");
        Assert.Null(tw.Call("get_world").Data["maps"]!.AsArray()[0]!["layout"]);
    }

    [Fact]
    public void WorldJsonIsDerivedFromTheMarkersAndIsIdenticalEveryTime()
    {
        var p = NewProject(); var a = AddMap(p, "forest"); var b = AddMap(p, "village");
        using var s = ProjectSession.CreateNew(TestSupport.TempDir("wj"), p);
        s.Execute(WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "east", Edge: 'e', Offset: 3, Facing: "left"), new LinkEnd("village", "west", Facing: "right")).Command);
        s.Execute(new EditMapCommand("village", "entry", (m, _) => m.Entry = true));
        var json = WorldExport.Json(s.Project); Assert.Equal(json, WorldExport.Json(s.Project));
        var o = JsonNode.Parse(json)!;
        Assert.Equal("world/1", o["format"]!.GetValue<string>()); Assert.Equal(["forest", "village"], o["maps"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal(["village"], o["entries"]!.AsArray().Select(x => x!.GetValue<string>()));
        var first = o["links"]![0]!; Assert.Equal(("forest", "east", "village", "west", "right"), (first["from"]!.GetValue<string>(), first["marker"]!.GetValue<string>(), first["to"]!.GetValue<string>(), first["target"]!.GetValue<string>(), first["facing"]!.GetValue<string>()));
        // deleting an exit removes its link; a broken link is not exported
        s.Execute(new EditMapCommand("forest", "del", (m, _) => m.Markers.RemoveAll(x => x.Id == "east")));
        Assert.Empty(WorldExport.ResolvableLinks(s.Project));
    }

    [Fact]
    public void AProjectWithOneMapStillGetsAValidWorldJson()
    {
        var p = NewProject(); AddMap(p, "only");
        var o = JsonNode.Parse(WorldExport.Json(p))!; Assert.Equal(["only"], o["maps"]!.AsArray().Select(x => x!.GetValue<string>())); Assert.Empty(o["links"]!.AsArray());
    }

    [Fact]
    public void PublishWritesWorldJsonAndNamesItInThePackAndRepublishRemovesADeletedLink()
    {
        using var tw = new ToolWorld(); tw.NewProject(); string game = tw.P("game"); Directory.CreateDirectory(game);
        var plan = tw.Call("plan_set", "{\"blueprintId\":\"outdoor_forest\"}");
        string job = tw.Call("generate_set", $"{{\"planId\":\"{plan.Data["planId"]!.GetValue<string>()}\"}}").Data["jobId"]!.GetValue<string>();
        for (int i = 0; i < 600 && tw.Call("job_status", $"{{\"jobId\":\"{job}\"}}").Data["status"]!.GetValue<string>() == "running"; i++) Thread.Sleep(50);
        foreach (var id in new[] { "forest", "village" }) tw.Call("create_map", $"{{\"id\":\"{id}\",\"size\":[30,17],\"tilesets\":[\"forest_ground\"],\"fill\":\"grass\"}}");
        tw.Call("link_game_folder", $"{{\"path\":\"{game}\"}}"); tw.Call("link_maps", Join);
        var r = tw.Call("publish", "{\"ids\":[\"forest\",\"village\"]}").Data; Assert.Contains("world.json", r.ToJsonString());
        string root = Path.Combine(game, "assets", "gfx"); var world = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "world.json")))!;
        Assert.Equal(2, world["links"]!.AsArray().Count);
        var pack = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "pack.json")))!; Assert.Equal("world.json", pack["world"]!["path"]!.GetValue<string>()); Assert.StartsWith("sha256:", pack["world"]!["hash"]!.GetValue<string>());
        // publishing again changes nothing
        Assert.DoesNotContain("world.json", tw.Call("publish", "{\"ids\":[\"forest\",\"village\"],\"dryRun\":true}").Data["written"]!.ToJsonString());
        // delete the east exit and republish: the link goes, and the manifest hash follows
        tw.Call("set_markers", "{\"mapId\":\"forest\",\"markers\":[]}"); tw.Call("publish", "{\"ids\":[\"forest\",\"village\"]}");
        Assert.Empty(JsonNode.Parse(File.ReadAllText(Path.Combine(root, "world.json")))!["links"]!.AsArray());
        Assert.NotEqual(pack["world"]!["hash"]!.GetValue<string>(), JsonNode.Parse(File.ReadAllText(Path.Combine(root, "pack.json")))!["world"]!["hash"]!.GetValue<string>());
    }

    [Fact]
    public void BackgroundLayersCanBeAddedMovedChangedAndRemovedAsOneUndoEach()
    {
        using var tw = new ToolWorld(); tw.NewProject();
        tw.Call("create_background", "{\"id\":\"bg\",\"scene\":\"village\"}");
        var first = tw.Call("edit_background", "{\"backgroundId\":\"bg\",\"action\":\"add_layer\",\"layer\":\"mist\",\"recipe\":\"bg_sky_dusk\",\"scroll\":[0.3,0],\"index\":1}").Data["layers"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray();
        Assert.Equal("mist", first[1]);
        var moved = tw.Call("edit_background", "{\"backgroundId\":\"bg\",\"action\":\"move_layer\",\"layer\":\"mist\",\"index\":0}").Data["layers"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray(); Assert.Equal("mist", moved[0]);
        tw.Call("edit_background", "{\"backgroundId\":\"bg\",\"action\":\"set_layer\",\"layer\":\"mist\",\"scroll\":[0.5,0.1]}");
        var gone = tw.Call("edit_background", "{\"backgroundId\":\"bg\",\"action\":\"remove_layer\",\"layer\":\"mist\"}").Data["layers"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray(); Assert.DoesNotContain("mist", gone);
        tw.Call("undo"); Assert.Contains("mist", tw.Call("edit_background", "{\"backgroundId\":\"bg\",\"action\":\"set_layer\",\"layer\":\"mist\",\"frames\":1}").Data["layers"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal("not_found", tw.Fail("edit_background", "{\"backgroundId\":\"nope\",\"action\":\"remove_layer\",\"layer\":\"x\"}").Code);
        Assert.Contains("exactly one", tw.Fail("edit_background", "{\"backgroundId\":\"bg\",\"action\":\"add_layer\",\"layer\":\"z\"}").Message);
        Assert.Contains("not a layer", tw.Fail("edit_background", "{\"backgroundId\":\"bg\",\"action\":\"remove_layer\",\"layer\":\"nope\"}").Message);
        tw.Call("create_background", "{\"id\":\"one\",\"layers\":[{\"id\":\"sky\",\"recipe\":\"bg_sky_day\"}]}");
        Assert.Contains("at least one", tw.Fail("edit_background", "{\"backgroundId\":\"one\",\"action\":\"remove_layer\",\"layer\":\"sky\"}").Message);
    }

    private static (string Out, int Code) Node(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("node", string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))) { WorkingDirectory = Path.Combine(TestSupport.RepoRoot, "loader"), RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using var p = System.Diagnostics.Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        if (!p.WaitForExit(180000)) { p.Kill(); throw new TimeoutException(o); }
        return (o, p.ExitCode);
    }

    [Fact]
    public void TwoMapsJoinedByARoadAndAVillageToHouseDoorPairResolveInPhaserThroughLoadWorld()
    {
        using var tw = new ToolWorld(); tw.NewProject(); string game = tw.P("game"); Directory.CreateDirectory(game);
        var plan = tw.Call("plan_set", "{\"blueprintId\":\"outdoor_forest\"}");
        string job = tw.Call("generate_set", $"{{\"planId\":\"{plan.Data["planId"]!.GetValue<string>()}\"}}").Data["jobId"]!.GetValue<string>();
        for (int i = 0; i < 600 && tw.Call("job_status", $"{{\"jobId\":\"{job}\"}}").Data["status"]!.GetValue<string>() == "running"; i++) Thread.Sleep(50);
        foreach (var (id, w, h) in new[] { ("forest", 30, 17), ("village", 30, 17), ("house", 10, 8) }) tw.Call("create_map", $"{{\"id\":\"{id}\",\"size\":[{w},{h}],\"tilesets\":[\"forest_ground\"],\"fill\":\"grass\"}}");
        tw.Call("link_game_folder", $"{{\"path\":\"{game}\"}}");
        tw.Call("link_maps", Join.Replace("}", ",\"fromFacing\":\"left\",\"toFacing\":\"right\"}"));
        tw.Call("link_maps", "{\"fromMap\":\"village\",\"fromMarker\":\"cottage_door\",\"fromType\":\"door\",\"fromAt\":[96,64],\"fromFacing\":\"down\",\"toMap\":\"house\",\"toMarker\":\"door_out\",\"toType\":\"door\",\"toAt\":[64,96],\"toFacing\":\"up\"}");
        var check = tw.Call("check_world").Data; Assert.True(check["ok"]!.GetValue<bool>(), check.ToJsonString());
        tw.Call("publish", "{\"all\":true}"); string root = Gridsmith.Core.Export.PackPublisher.PackRoot(game);
        var (o, code) = Node("test/run-phaser.mjs", "--mode", "world", "--pack", root, "--asset", "forest", "--marker", "east", "--expect", "village/west", "--facing", "right");
        Console.WriteLine("Phaser: " + o.Trim()); Assert.Equal(0, code); Assert.True(JsonNode.Parse(o.Split('\n').Last(l => l.TrimStart().StartsWith("{")))!["ok"]!.GetValue<bool>(), o);
        var (o2, c2) = Node("test/run-phaser.mjs", "--mode", "world", "--pack", root, "--asset", "village", "--marker", "cottage_door", "--expect", "house/door_out", "--facing", "up");
        Console.WriteLine("Phaser: " + o2.Trim()); Assert.Equal(0, c2); Assert.True(JsonNode.Parse(o2.Split('\n').Last(l => l.TrimStart().StartsWith("{")))!["ok"]!.GetValue<bool>(), o2);
    }

    [Fact]
    public void TidyLayoutPutsMapsWhereTheirExitsPointAndIsDeterministic()
    {
        var p = NewProject(); AddMap(p, "forest"); AddMap(p, "village"); AddMap(p, "cave");
        using var s = ProjectSession.CreateNew(TestSupport.TempDir("wlay"), p);
        s.Execute(WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "east", Edge: 'e', Offset: 3), new LinkEnd("village", "west")).Command);
        s.Execute(WorldOps.LinkMaps(s.Project, new LinkEnd("village", "south", Edge: 's', Offset: 5), new LinkEnd("cave", "north")).Command);
        var a = WorldLayout.Auto(s.Project); var b = WorldLayout.Auto(s.Project);
        Assert.Equal(a.Keys.OrderBy(x => x), b.Keys.OrderBy(x => x)); foreach (var k in a.Keys) Assert.Equal(a[k], b[k]);
        Assert.True(a["village"][0] > a["forest"][0] && a["village"][1] == a["forest"][1], "east of forest, same row");
        Assert.True(a["cave"][1] > a["village"][1] && a["cave"][0] == a["village"][0], "south of village, same column");
        s.Execute(new SetWorldLayoutCommand(a)); Assert.Equal(3, s.Project.Info.World!.Layout.Count);
        s.Undo(); Assert.Null(s.Project.Info.World);
    }
}

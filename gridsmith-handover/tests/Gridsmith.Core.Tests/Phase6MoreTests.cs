using System.Text.Json.Nodes;
using Gridsmith.Core.Api;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Export;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

public class AutotileTests
{
    [Fact]
    public void ThereAreExactly47BlobTilesAndEveryMaskMapsToOne()
    {
        Assert.Equal(47, Autotile.Blob47Masks.Count);
        var seen = new HashSet<int>();
        for (int m = 0; m < 256; m++) { int i = Autotile.Blob47Index(m); Assert.InRange(i, 0, 46); seen.Add(i); }
        Assert.Equal(47, seen.Count);
        // a corner without both of its sides does not change the tile; with both sides it does
        Assert.Equal(Autotile.Blob47Index(Autotile.N | Autotile.E), Autotile.Blob47Index(Autotile.N | Autotile.E | Autotile.SW | Autotile.NW));
        Assert.NotEqual(Autotile.Blob47Index(Autotile.N | Autotile.E), Autotile.Blob47Index(Autotile.N | Autotile.E | Autotile.NE));
    }

    [Fact]
    public void CornerIndexFollowsTheDocumentedFormula()
    {
        Assert.Equal(0, Autotile.CornerIndex(false, false, false, false)); Assert.Equal(15, Autotile.CornerIndex(true, true, true, true));
        Assert.Equal(8, Autotile.CornerIndex(true, false, false, false)); Assert.Equal(1, Autotile.CornerIndex(false, false, false, true)); Assert.Equal(6, Autotile.CornerIndex(false, true, true, false));
    }

    [Fact]
    public void CornerIndexAtCopiesTheNearestCellOutsideTheMap()
    {
        for (int j = 0; j <= 3; j++) for (int i = 0; i <= 3; i++) Assert.Equal(15, Autotile.CornerIndexAt(i, j, 3, 3, (x, y) => 1, 1));
        Assert.Equal(15, Autotile.CornerIndexAt(0, 0, 3, 3, (x, y) => x == 0 && y == 0 ? 1 : 0, 1));
        Assert.Equal(1, Autotile.CornerIndexAt(1, 1, 3, 3, (x, y) => x == 1 && y == 1 ? 1 : 0, 1));
    }

    [Fact]
    public void HigherPriorityTerrainCountsAsThisTerrainOrHigher()
    {
        Func<int, int, int> pri = (x, y) => x == 0 ? 2 : 0;
        Assert.Equal(15, Autotile.CornerIndexAt(0, 1, 2, 3, pri, 1));
        Assert.Equal(10, Autotile.CornerIndexAt(1, 1, 2, 3, pri, 1)); // TL and BL are in column 0 (priority 2 >= 1), TR and BR are not
    }
}

public class SetWorkflowTests
{
    private static ToolWorld World(string theme = "megadrive") { var w = new ToolWorld(); w.NewProject(theme); return w; }

    private static JsonObject Await(ToolWorld w, string jobId)
    {
        for (int i = 0; i < 600; i++)
        {
            var st = w.Call("job_status", $"{{\"jobId\":\"{jobId}\"}}").Data;
            if (st["status"]!.GetValue<string>() != "running") return st;
            Thread.Sleep(50);
        }
        throw new TimeoutException("job did not finish");
    }

    private static string Generate(ToolWorld w, string json = "{\"blueprintId\":\"outdoor_forest\"}")
    {
        var plan = w.Call("plan_set", json);
        return Await(w, w.Call("generate_set", $"{{\"planId\":\"{plan.Data["planId"]!.GetValue<string>()}\"}}").Data["jobId"]!.GetValue<string>())["status"]!.GetValue<string>();
    }

    [Fact]
    public void PlanGenerateAndUndoTheWholeSetAsOneStep()
    {
        var w = World();
        var plan = w.Call("plan_set", "{\"blueprintId\":\"outdoor_forest\"}");
        Assert.Equal(32, plan.Data["toMake"]!.GetValue<int>()); // every item of the forest blueprint Assert.Empty(plan.Data["missingRecipes"]!.AsArray());
        string pid = plan.Data["planId"]!.GetValue<string>();
        var before = w.Host.Session!.Project.Serialize(); int steps = w.Host.Session.Bus.UndoCount;
        var job = w.Call("generate_set", $"{{\"planId\":\"{pid}\"}}");
        var done = Await(w, job.Data["jobId"]!.GetValue<string>());
        Assert.Equal("done", done["status"]!.GetValue<string>()); Assert.Empty(done["failed"]!.AsArray());
        Assert.Equal(steps + 1, w.Host.Session.Bus.UndoCount);
        Assert.True(w.Host.Session.Project.Tilesets["forest_ground"].Terrains.Count >= 5);
        w.Host.Session.Undo();
        Assert.True(Project.FilesEqual(before, w.Host.Session.Project.Serialize(), out var d), "undoing the set restored the project: " + d);
        w.Host.Session.Redo();
        w.Host.Session.RestoreCheckpoint(done["checkpoint"]!.GetValue<string>());
        Assert.Empty(w.Host.Session.Project.Tilesets);
        w.Dispose();
    }

    [Fact]
    public void ChangesOmitGroupsSwapMaterialsAndAddItems()
    {
        var w = World();
        var plan = w.Call("plan_set", "{\"blueprintId\":\"outdoor_forest\",\"changes\":{\"omitGroups\":[\"water\"],\"swapMaterials\":{\"grass\":\"foliage\"},\"addItems\":[{\"id\":\"cabin_stump\",\"kind\":\"object\",\"recipe\":\"stump\"}]}}");
        var ids = plan.Data["items"]!.AsArray().Select(i => i!["id"]!.GetValue<string>()).ToList();
        Assert.DoesNotContain("shallow_water", ids); Assert.Contains("cabin_stump", ids);
        var done = Await(w, w.Call("generate_set", $"{{\"planId\":\"{plan.Data["planId"]}\"}}").Data["jobId"]!.GetValue<string>());
        Assert.Equal("done", done["status"]!.GetValue<string>());
        Assert.DoesNotContain(w.Host.Session!.Project.Tilesets["forest_ground"].Terrains, t => t.Id == "shallow_water");
        Assert.Contains(w.Host.Session.Project.Tilesets["forest_ground"].Objects, o => o.Id.StartsWith("cabin_stump"));
        w.Dispose();
    }

    [Fact]
    public void ExistingItemsAreSkippedAndOneItemCanBeRedoneKeepingItsSlots()
    {
        var w = World();
        Assert.Equal("done", Generate(w));
        var again = w.Call("plan_set", "{\"blueprintId\":\"outdoor_forest\"}");
        Assert.Equal(0, again.Data["toMake"]!.GetValue<int>()); Assert.True(again.Data["skipped"]!.AsArray().Count > 30);
        var p = w.Host.Session!.Project; var ts = p.Tilesets["forest_ground"];
        var framesBefore = ts.Tiles.ToDictionary(t => t.Name, t => t.Frames.ToList());
        string rockBefore = Convert.ToHexString(p.Documents["rock_large_0"].GetCel("layer_1", 0)!.Pixels);
        w.Call("regenerate_item", "{\"blueprintId\":\"outdoor_forest\",\"itemId\":\"rock_large\",\"seed\":99}");
        Assert.NotEqual(rockBefore, Convert.ToHexString(p.Documents["rock_large_0"].GetCel("layer_1", 0)!.Pixels));
        foreach (var (name, frames) in framesBefore) Assert.Equal(frames, p.Tilesets["forest_ground"].Tiles.First(t => t.Name == name).Frames);
        w.Dispose();
    }

    [Fact]
    public void CancelledGenerationWritesNothing()
    {
        using var s = Forest.NewProject(); var bp = Forest.Blueprint(); s.Execute(new SaveBlueprintCommand(bp, true));
        var before = s.Project.Serialize(); using var cts = new CancellationTokenSource(); cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => BlueprintGenerator.Generate(s.Project, bp, "forest_ground", null, false, 0, cts.Token, null));
        Assert.True(Project.FilesEqual(before, s.Project.Serialize(), out _));
    }

    [Fact]
    public void MissingRecipesAreReportedAndBlockGeneration()
    {
        var w = World();
        w.Call("save_blueprint", "{\"blueprint\":{\"format\":\"blueprint/1\",\"id\":\"mini\",\"name\":\"Mini\",\"tileSize\":16,\"groups\":[{\"id\":\"g\",\"items\":[{\"id\":\"grass\",\"kind\":\"terrain\"},{\"id\":\"unicorn\",\"kind\":\"object\"}]}],\"checks\":[\"missing_items\"]}}");
        var plan = w.Call("plan_set", "{\"blueprintId\":\"mini\"}");
        Assert.Contains("unicorn", plan.Data["missingRecipes"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.Equal("not_ready", w.Fail("generate_set", $"{{\"planId\":\"{plan.Data["planId"]}\"}}").Code);
        w.Dispose();
    }

    [Fact]
    public void MapToolsBuildPaintCheckAndPreview()
    {
        var w = World(); Assert.Equal("done", Generate(w));
        w.Call("create_map", "{\"id\":\"yard\",\"size\":[14,9],\"tilesets\":[\"forest_ground\"],\"fill\":\"grass\"}");
        w.Call("edit_tilemap", "{\"mapId\":\"yard\",\"ops\":[{\"op\":\"terrain_path\",\"terrain\":\"dirt_path\",\"points\":[[0,4],[13,4]],\"width\":2},{\"op\":\"terrain_rect\",\"terrain\":\"shallow_water\",\"rect\":[8,6,4,2]},{\"op\":\"scatter\",\"terrain\":\"forest_floor\",\"density\":0.1,\"seed\":3}]}");
        var p = w.Host.Session!.Project;
        Assert.Contains("dirt_path", p.Maps["yard"].Terrain.Legend.Values); Assert.Contains("shallow_water", p.Maps["yard"].Terrain.Legend.Values);
        w.Call("place_object", "{\"mapId\":\"yard\",\"objects\":[{\"asset\":\"oak_large_0\",\"at\":[40,70]},{\"asset\":\"rock_small_0\",\"at\":[170,100],\"flipX\":true}]}");
        w.Call("set_markers", "{\"mapId\":\"yard\",\"markers\":[{\"id\":\"start\",\"type\":\"spawn\",\"at\":[24,40]},{\"id\":\"east\",\"type\":\"exit\",\"area\":[208,56,16,16],\"properties\":{\"to\":\"nowhere\"}}]}");
        var prev = w.Call("preview_map", "{\"mapId\":\"yard\",\"frames\":\"game\",\"scale\":3}"); Assert.Single(prev.Images);
        var chk = w.Call("check_map", "{\"mapId\":\"yard\"}");
        Assert.Contains(chk.Data["problems"]!.AsArray(), q => q!["check"]!.GetValue<string>() == "broken_exit");
        // fence off an area: the open cells inside cannot be reached from the spawn
        w.Call("edit_tilemap", "{\"mapId\":\"yard\",\"ops\":[{\"op\":\"terrain_rect\",\"terrain\":\"shallow_water\",\"rect\":[2,5,5,4],\"outlineOnly\":true}]}");
        var chk2 = w.Call("check_map", "{\"mapId\":\"yard\"}");
        Assert.Contains(chk2.Data["problems"]!.AsArray(), q => q!["check"]!.GetValue<string>() == "unreachable");
        // the whole edit undoes
        var snap = p.Serialize(); int n = w.Host.Session.Bus.UndoCount;
        w.Call("edit_tilemap", "{\"mapId\":\"yard\",\"ops\":[{\"op\":\"terrain_cells\",\"terrain\":\"grass\",\"cells\":[[0,0]]}]}");
        Assert.Equal(n + 1, w.Host.Session.Bus.UndoCount); w.Host.Session.Undo();
        Assert.True(Project.FilesEqual(snap, p.Serialize(), out _));
        w.Dispose();
    }

    [Fact]
    public void CheckMapFlagsATerrainDrawnInAnotherMaterialsColours()
    {
        var w = World(); Assert.Equal("done", Generate(w));
        w.Call("create_map", "{\"id\":\"yard\",\"size\":[14,9],\"tilesets\":[\"forest_ground\"],\"fill\":\"grass\"}");
        w.Call("edit_tilemap", "{\"mapId\":\"yard\",\"ops\":[{\"op\":\"terrain_rect\",\"terrain\":\"dirt_path\",\"rect\":[2,2,5,3]}]}");
        var ok = w.Call("check_map", "{\"mapId\":\"yard\"}");
        Assert.DoesNotContain(ok.Data["problems"]!.AsArray(), q => q!["check"]!.GetValue<string>() == "wrong_material");
        // the terrain now claims to be water while its tiles are still dirt: the map would show brown "water", or (the real bug) water drawn as grass
        w.Host.Session!.Project.Tilesets["forest_ground"].Terrains.First(t => t.Id == "dirt_path").Material = "water";
        var bad = w.Call("check_map", "{\"mapId\":\"yard\"}");
        Assert.Contains(bad.Data["problems"]!.AsArray(), q => q!["check"]!.GetValue<string>() == "wrong_material" && q["detail"]!.GetValue<string>().Contains("dirt_path"));
        w.Dispose();
    }

    [Fact]
    public void DeleteAssetRemovesUnusedThingsRefusesUsedOnesAndUndoes()
    {
        var w = World(); Assert.Equal("done", Generate(w));
        w.Call("create_map", "{\"id\":\"yard\",\"size\":[6,6],\"tilesets\":[\"forest_ground\"],\"fill\":\"grass\"}");
        var p = w.Host.Session!.Project;
        // a tileset a map still uses, and a document that is a tileset object's art, are refused with the reason
        Assert.Contains("yard", w.Fail("delete_asset", "{\"kind\":\"tileset\",\"id\":\"forest_ground\"}").Message);
        var art = p.Tilesets["forest_ground"].Objects.First().Document;
        Assert.Equal("invalid_argument", w.Fail("delete_asset", $"{{\"kind\":\"document\",\"id\":\"{art}\"}}").Code);
        Assert.True(p.Documents.ContainsKey(art));
        // an unused map goes, and comes back on undo
        var before = p.Serialize();
        w.Call("delete_asset", "{\"kind\":\"map\",\"id\":\"yard\"}");
        Assert.False(p.Maps.ContainsKey("yard"));
        w.Call("undo", "{}");
        Assert.True(p.Maps.ContainsKey("yard")); Assert.True(Project.FilesEqual(before, p.Serialize(), out _));
        Assert.Equal("invalid_argument", w.Fail("delete_asset", "{\"kind\":\"sandwich\",\"id\":\"x\"}").Code);
        w.Dispose();
    }

    [Fact]
    public void BuildingAssemblerMakesAPlaceableObject()
    {
        var w = World(); Assert.Equal("done", Generate(w));
        var r = w.Call("assemble_building", "{\"tilesetId\":\"forest_ground\",\"id\":\"cottage\",\"width\":5,\"storeys\":2,\"roof\":\"gable\",\"openings\":[{\"type\":\"door\",\"x\":2},{\"type\":\"window\",\"x\":0,\"floor\":1},{\"type\":\"window\",\"x\":4,\"floor\":1}]}");
        Assert.Single(r.Images);
        var obj = w.Host.Session!.Project.Tilesets["forest_ground"].Objects.First(o => o.Id == "cottage");
        var doc = w.Host.Session.Project.Documents["cottage"]; Assert.Equal(80, doc.Width); Assert.True(doc.Height >= 7 * 16);
        Assert.Equal("door", obj.Markers![0].Name); Assert.Equal(2 * 16 + 8, obj.Markers[0].At[0]);
        Assert.Equal(2, obj.Collision!.Count);                    // walls left and right of the door; the door tile is not blocked
        Assert.All(obj.Collision!, c => Assert.DoesNotContain(true, new[] { c[0] <= 2 * 16 + 8 && 2 * 16 + 8 < c[0] + c[2] }));
        Assert.Equal("out_of_range", w.Fail("assemble_building", "{\"tilesetId\":\"forest_ground\",\"id\":\"x\",\"width\":40}").Code == "out_of_range" ? "out_of_range" : "x");
        Assert.Equal("invalid_argument", w.Fail("assemble_building", "{\"tilesetId\":\"forest_ground\",\"id\":\"x\",\"width\":4,\"roof\":\"dome\"}").Code);
        w.Dispose();
    }

    [Fact]
    public void BackgroundsHaveLayersASafeAreaAndPositions()
    {
        var w = World();
        var r = w.Call("create_background", "{\"id\":\"forest_day\",\"scene\":\"forest_day\"}");
        Assert.Equal(5, r.Data["layers"]!.AsArray().Count); Assert.Equal(new[] { 80, 90, 480, 270 }, r.Data["safe"]!.AsArray().Select(x => x!.GetValue<int>()).ToArray());
        Assert.Single(r.Images);
        w.Call("set_battle_positions", "{\"backgroundId\":\"forest_day\",\"groundY\":310,\"party\":[[200,310]],\"enemies\":[[450,310]]}");
        Assert.Equal(310, w.Host.Session!.Project.Backgrounds["forest_day"].Positions.GroundY);
        Assert.Equal("out_of_range", w.Fail("set_battle_positions", "{\"backgroundId\":\"forest_day\",\"groundY\":999,\"party\":[[1,1]],\"enemies\":[[2,2]]}").Code);
        Assert.Equal("needs_overwrite", w.Fail("create_background", "{\"id\":\"forest_day\",\"scene\":\"cave\"}").Code);
        foreach (var scene in new[] { "forest_dusk", "cave", "village" }) w.Call("create_background", $"{{\"id\":\"bg_{scene}\",\"scene\":\"{scene}\"}}");
        w.Call("save"); var re = Project.LoadFolder(w.Host.Session.Folder);
        Assert.True(Project.FilesEqual(w.Host.Session.Project.Serialize(), re.Serialize(), out var diff), diff);
        w.Dispose();
    }

    [Fact]
    public void TileAndTerrainEditingTools()
    {
        var w = World(); Assert.Equal("done", Generate(w));
        w.Call("create_document", "{\"kind\":\"tileset\",\"id\":\"moss\",\"size\":[16,16]}");
        w.Call("draw", "{\"documentId\":\"moss\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{\"op\":\"rect\",\"rect\":[0,0,16,16],\"color\":\"" + w.Host.Session!.Project.Theme.File.Colors[3].Id + "\",\"fill\":true}]}");
        w.Call("edit_tileset", "{\"tilesetId\":\"forest_ground\",\"action\":\"add\",\"tiles\":[{\"name\":\"moss_1\",\"documentId\":\"moss\"}]}");
        Assert.Contains(w.Host.Session.Project.Tilesets["forest_ground"].Tiles, t => t.Name == "moss_1");
        w.Call("define_terrain", "{\"tilesetId\":\"forest_ground\",\"terrain\":\"sand\",\"material\":\"dirt\",\"priority\":2,\"collision\":\"none\"}");
        Assert.Contains(w.Host.Session.Project.Tilesets["forest_ground"].Terrains, t => t.Id == "sand");
        w.Call("create_object", "{\"tilesetId\":\"forest_ground\",\"id\":\"moss_stone\",\"documentId\":\"moss\"}");
        w.Call("set_footprint", "{\"objectId\":\"moss_stone\",\"footprint\":[1,1],\"anchor\":[8,15],\"collision\":[[0,8,16,8]],\"sortY\":14}");
        Assert.Equal(14, w.Host.Session.Project.Tilesets["forest_ground"].Objects.First(o => o.Id == "moss_stone").SortY);
        Assert.Equal("out_of_range", w.Fail("set_footprint", "{\"objectId\":\"moss_stone\",\"anchor\":[99,99]}").Code);
        Assert.True(w.Call("check_tiles", "{\"tilesetId\":\"forest_ground\"}").Data["ok"]!.GetValue<bool>());
        w.Call("set_slices", "{\"documentId\":\"moss\",\"slices\":[{\"name\":\"hit\",\"rect\":[0,0,8,8],\"kind\":\"hitbox\"}]}");
        Assert.Single(w.Host.Session.Project.Documents["moss"].Def.Slices!);
        var b = w.Call("build_autotile", "{\"tilesetId\":\"forest_ground\",\"terrain\":\"dirt_path\",\"set\":16}"); Assert.NotNull(b);
        w.Dispose();
    }
}

public class SlotAndExportTests
{
    [Fact]
    public void TileSlotsNeverMoveWhenTilesAreAddedOrRedrawn()
    {
        using var s = Forest.NewProject(); Forest.Generate(s);
        s.Execute(new CreateMapCommand(SampleMapBuilder.Build(s.Project, "forest_ground", "m", 12, 8, 1)));
        TiledExport.Build(s.Project, s.Project.Maps["m"]);
        var slots1 = s.Project.Publish.TileSlots.ToDictionary(kv => kv.Key, kv => kv.Value);
        var extra = new TileImage("moss_patch", [Enumerable.Repeat<string?>(s.Project.Theme.File.Colors[3].Id, 256).ToArray()], 100);
        s.Execute(new UpsertTilesCommand("forest_ground", 16, [extra]));
        var item = Forest.Blueprint().Groups.SelectMany(g => g.Items).First(i => i.Id == "grass");
        s.Execute(BlueprintGenerator.ToCommand(s.Project, "forest_ground", TilesetBuilder.Build(s.Project, item, 5, "forest_ground")));
        TiledExport.Build(s.Project, s.Project.Maps["m"]);
        foreach (var (k, v) in slots1) Assert.Equal(v, s.Project.Publish.TileSlots[k]);
        Assert.True(s.Project.Publish.TileSlots["forest_ground/moss_patch"] > slots1.Values.Max());
        Assert.Equal(slots1.Values.Distinct().Count(), slots1.Count);
    }

    [Fact]
    public void SlotsSurviveSaveAndReload()
    {
        using var s = Forest.NewProject(); Forest.Generate(s);
        s.Execute(new CreateMapCommand(SampleMapBuilder.Build(s.Project, "forest_ground", "m", 12, 8, 1)));
        TiledExport.Build(s.Project, s.Project.Maps["m"]); s.Save();
        var re = Project.LoadFolder(s.Folder);
        Assert.Equal(s.Project.Publish.TileSlots, re.Publish.TileSlots);
        Assert.True(Project.FilesEqual(s.Project.Serialize(), re.Serialize(), out var d), d);
        Assert.Equal(s.Project.Maps["m"].Objects.Count, re.Maps["m"].Objects.Count);
    }

    [Fact]
    public void TiledJsonHasTheLayersOffsetsAnimationsAndOneImage()
    {
        using var s = Forest.NewProject(); Forest.Generate(s);
        s.Execute(new CreateMapCommand(SampleMapBuilder.Build(s.Project, "forest_ground", "m", 20, 12, 3)));
        var r = TiledExport.Build(s.Project, s.Project.Maps["m"]);
        var j = JsonNode.Parse(r.MapJson)!; var layers = j["layers"]!.AsArray();
        Assert.Equal(20, j["width"]!.GetValue<int>());
        var names = layers.Select(l => l!["name"]!.GetValue<string>()).ToList();
        Assert.Equal("ground", names[0]); Assert.Contains("collision", names); Assert.Contains("objects", names); Assert.Contains("markers", names);
        var terr = layers.First(l => l!["name"]!.GetValue<string>().StartsWith("terrain_shallow_water"))!;
        Assert.Equal(-8, terr["offsetx"]!.GetValue<int>()); Assert.Equal(21, terr["width"]!.GetValue<int>()); Assert.Equal(13, terr["height"]!.GetValue<int>());
        var ts = j["tilesets"]![0]!; Assert.Equal(1, ts["margin"]!.GetValue<int>()); Assert.Equal(2, ts["spacing"]!.GetValue<int>()); Assert.Single(j["tilesets"]!.AsArray());
        var anim = ts["tiles"]!.AsArray(); Assert.NotEmpty(anim);
        Assert.Contains(anim, t => t!["animation"]!.AsArray().Count == 4);
        using var bmp = SkiaSharp.SKBitmap.Decode(r.TilesetPng); Assert.Equal((ts["imagewidth"]!.GetValue<int>(), ts["imageheight"]!.GetValue<int>()), (bmp.Width, bmp.Height));
        int slot = s.Project.Publish.TileSlots["forest_ground/grass_0"]; int ox = 1 + slot % 16 * 18, oy = 1 + slot / 16 * 18;
        Assert.Equal(bmp.GetPixel(ox, oy), bmp.GetPixel(ox - 1, oy));                       // one pixel of extrude on every side
        Assert.Equal(bmp.GetPixel(ox + 15, oy + 15), bmp.GetPixel(ox + 16, oy + 16));
        int maxGid = layers.Where(l => l!["type"]!.GetValue<string>() == "tilelayer").SelectMany(l => l!["data"]!.AsArray()).Max(x => x!.GetValue<int>());
        Assert.InRange(maxGid, 1, ts["tilecount"]!.GetValue<int>());
    }

    [Fact]
    public void ObjectAtlasCarriesPlacementData()
    {
        using var s = Forest.NewProject(); Forest.Generate(s);
        var atlas = TiledExport.BuildAtlas(s.Project, "forest_ground");
        var meta = JsonNode.Parse(atlas.Json)!["meta"]!["objects"]!;
        Assert.NotNull(meta["oak_large_0"]); Assert.Equal(60, meta["oak_large_0"]!["sortY"]!.GetValue<int>());
        Assert.Equal(4, meta["campfire"]!["frames"]!.AsArray().Count);
        using var bmp = SkiaSharp.SKBitmap.Decode(atlas.Png); Assert.True(bmp.Width >= 256);
        Assert.Contains(JsonNode.Parse(atlas.Json)!["frames"]!.AsArray(), f => f!["filename"]!.GetValue<string>() == "campfire#3");
    }

    [Fact]
    public void PublishWritesTilesetObjectsMapsAndBackgroundsIntoThePack()
    {
        using var s = Forest.NewProject(); Forest.Generate(s);
        s.Execute(new CreateMapCommand(SampleMapBuilder.Build(s.Project, "forest_ground", "sample", 20, 12, 3)));
        var (bg, pngs) = BackgroundBuilder.Build(s.Project, "forest_day", "forest_day", 1); s.Execute(new CreateBackgroundCommand(bg, pngs));
        string game = TestSupport.TempDir("pk6"); s.Execute(new SetProjectInfoCommand(i => i.GameFolder = game, "Link"));
        PackPublisher.Publish(s, null); string root = PackPublisher.PackRoot(game);
        var assets = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "pack.json")))!["assets"]!.AsArray();
        Assert.Contains(assets, a => a!["id"]!.GetValue<string>() == "sample" && a["type"]!.GetValue<string>() == "map");
        Assert.Contains(assets, a => a!["id"]!.GetValue<string>() == "forest_ground" && a["type"]!.GetValue<string>() == "tileset");
        var oak = assets.First(a => a!["id"]!.GetValue<string>() == "oak_large_0")!;
        Assert.Equal("object", oak["type"]!.GetValue<string>()); Assert.Equal(60, oak["sortY"]!.GetValue<int>()); Assert.NotNull(oak["collision"]);
        Assert.Equal(5, assets.First(a => a!["id"]!.GetValue<string>() == "forest_day")!["background"]!["layers"]!.AsArray().Count);
        foreach (var f in new[] { "tiles/forest_ground.png", "maps/sample.json", "backgrounds/forest_day/sky.png", "autotile.ts", "world.ts" }) Assert.True(File.Exists(Path.Combine(root, f)), f);
        Assert.Empty(PackPublisher.Publish(s, null).Written);
        s.Execute(new EditMapCommand("sample", "edit", (m, p) => m.Markers.Add(new MapMarker { Id = "extra", Type = "trigger", At = [20, 20] })));
        var after = PackPublisher.Publish(s, ["sample"]);
        Assert.Contains("maps/sample.json", after.Written); Assert.DoesNotContain("tiles/forest_ground.png", after.Written);
    }
}

public class InteriorAndBattlePhaserTests
{
    private static (string Out, int Code) Node(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("node", string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))) { WorkingDirectory = Path.Combine(TestSupport.RepoRoot, "loader"), RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = System.Diagnostics.Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        if (!p.WaitForExit(180000)) { p.Kill(); throw new TimeoutException(o); }
        return (o, p.ExitCode);
    }
    private static JsonNode Last(string o) => JsonNode.Parse(o.Split('\n').Last(l => l.TrimStart().StartsWith("{")))!;

    [Fact]
    public void AnInteriorMapAndABattleBackgroundLoadInPhaser()
    {
        var w = new ToolWorld(); w.NewProject("megadrive");
        var plan = w.Call("plan_set", "{\"blueprintId\":\"interior_house\"}");
        for (int i = 0; i < 400; i++) { var st = w.Call("job_status", $"{{\"jobId\":\"{w.Call("generate_set", $"{{\"planId\":\"{plan.Data["planId"]}\"}}").Data["jobId"]}\"}}").Data; break; }
        Thread.Sleep(10);
        for (int i = 0; i < 300 && w.Host.Session!.Project.Tilesets.Count == 0; i++) { foreach (var j in new[] { "job1", "job2" }) { try { w.Call("job_status", $"{{\"jobId\":\"{j}\"}}"); } catch (ToolError) { } } Thread.Sleep(50); }
        var p = w.Host.Session!.Project; Assert.True(p.Tilesets.ContainsKey("interior_house_tiles"), "interior set generated");
        w.Call("create_map", "{\"id\":\"house_inside\",\"size\":[14,10],\"tilesets\":[\"interior_house_tiles\"],\"fill\":\"wood_floor\"}");
        w.Call("edit_tilemap", "{\"mapId\":\"house_inside\",\"ops\":[{\"op\":\"terrain_rect\",\"terrain\":\"plaster_wall\",\"rect\":[0,0,14,10],\"outlineOnly\":true}]}");
        w.Call("place_object", "{\"mapId\":\"house_inside\",\"objects\":[{\"asset\":\"door\",\"at\":[104,159]},{\"asset\":\"window\",\"at\":[56,32]}]}");
        w.Call("set_markers", "{\"mapId\":\"house_inside\",\"markers\":[{\"id\":\"start\",\"type\":\"spawn\",\"at\":[112,80]},{\"id\":\"door\",\"type\":\"door\",\"area\":[96,144,16,16],\"properties\":{\"to\":\"village\"}}]}");
        w.Call("create_background", "{\"id\":\"battle_forest\",\"scene\":\"forest_day\"}");
        string game = TestSupport.TempDir("phint"); w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"dummy\"}");
        w.Host.Session.Execute(new SetProjectInfoCommand(i => i.GameFolder = game, "Link"));
        PackPublisher.Publish(w.Host.Session, ["house_inside", "battle_forest"]); string root = PackPublisher.PackRoot(game);
        string shot = Path.Combine(TestSupport.TempDir("shotint"), "interior.png");
        var (o, code) = Node("test/run-phaser.mjs", "--mode", "map", "--pack", root, "--asset", "house_inside", "--w", "224", "--h", "160", "--shot", shot);
        Assert.True(code == 0, o); var m = Last(o)["map"]!;
        Assert.Equal(2, m["objects"]!.GetValue<int>()); Assert.True(m["blockedCells"]!.GetValue<int>() >= 40);
        Assert.Contains(m["markers"]!.AsArray(), k => k!["type"]!.GetValue<string>() == "door");
        string shot2 = Path.Combine(TestSupport.TempDir("shotbg"), "battle.png");
        var (o2, c2) = Node("test/run-phaser.mjs", "--mode", "background", "--pack", root, "--asset", "battle_forest", "--w", "640", "--h", "360", "--shot", shot2);
        Assert.True(c2 == 0, o2); var b = Last(o2)["background"]!;
        Assert.Equal(5, b["layers"]!.GetValue<int>()); Assert.Equal(new[] { 80, 90, 480, 270 }, b["safe"]!.AsArray().Select(x => x!.GetValue<int>()).ToArray());
        using var bmp = SkiaSharp.SKBitmap.Decode(shot2); Assert.Equal((640, 360), (bmp.Width, bmp.Height));
        string outDir = Path.Combine(TestSupport.RepoRoot, "tests", "golden", "out"); File.Copy(shot, Path.Combine(outDir, "interior_phaser.png"), true); File.Copy(shot2, Path.Combine(outDir, "battle_phaser.png"), true);
        w.Dispose();
    }
}

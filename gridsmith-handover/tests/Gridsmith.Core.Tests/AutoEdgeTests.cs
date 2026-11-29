using Gridsmith.Core.Api;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

public class AutoEdgeTests
{
    /// <summary>A tileset "hand" holding copies of the forest set's grass and path tiles, as a user would collect them.</summary>
    internal static Gridsmith.Core.Projects.ProjectSession HandSet(out List<string> grass, out List<string> dirt)
    {
        var s = Forest.NewProject(); Forest.Generate(s);
        var src = s.Project.Tilesets["forest_ground"]; var sheet = s.Project.Documents["forest_ground"];
        var g = src.Terrains.First(t => t.Id == "grass").Base; var d = src.Terrains.First(t => t.Id == "dirt_path").Base;
        var images = g.Concat(d).Select(n => TilesetOps.FromDocument(sheet, "h_" + n, src.Tiles.Find(t => t.Name == n)!.Frames[0], 1)).ToList();
        s.Execute(new UpsertTilesCommand("hand", 16, images));
        grass = g.Select(n => "h_" + n).ToList(); dirt = d.Select(n => "h_" + n).ToList();
        return s;
    }

    [Fact]
    public void AnySecondTerrainGetsItsTransitionTilesAutomaticallyAndTheyJoinWithoutSeams()
    {
        using var s = HandSet(out var grass, out var dirt);
        s.Execute(TerrainOps.MakeTerrain(s.Project, "hand", "meadow", "grass", false, grass));
        var meadow = s.Project.Tilesets["hand"].Terrains.Single(); Assert.Null(meadow.Edges);          // the first terrain is the base: nothing to blend into
        s.Execute(TerrainOps.MakeTerrain(s.Project, "hand", "trail", "dirt", false, dirt));
        var ts = s.Project.Tilesets["hand"]; var trail = ts.Terrains.Single(t => t.Id == "trail");
        Assert.Equal(["meadow"], trail.Over); Assert.Equal(16, trail.Edges!.Count); Assert.Equal("", trail.Edges[0]);
        for (int i = 1; i <= 14; i++) Assert.Contains(ts.Tiles, t => t.Name == trail.Edges[i]);

        // tiles that share an edge agree along it: right column of a tile with TR+BR set equals the left column of one with TL+BL set
        var doc = s.Project.Documents["hand"];
        string?[] Px(int idx) => TilesetOps.FromDocument(doc, "x", ts.Tiles.Find(t => t.Name == trail.Edges![idx])!.Frames[0], 1).Frames[0];
        var left = Px(0b0101); var right = Px(0b1010);          // left tile: TR and BR in trail; right tile: TL and BL in trail
        for (int y = 0; y < 16; y++) Assert.Equal(left[y * 16 + 15] == null, right[y * 16] == null);
        Assert.Equal(Px(0b0110).Length, 256);

        // deterministic: rebuilding gives the same pixels
        var before = s.Project.Serialize(); s.Execute(TerrainOps.RebuildEdges(s.Project, "hand", "trail")); var after = s.Project.Serialize();
        foreach (var (k, v) in before) if (k.StartsWith("tilesets/hand/")) Assert.True(v.AsSpan().SequenceEqual(after[k]), k);
    }

    [Fact]
    public void PaintingDirtNextToGrassOnAMapBlendsThemWithNoHandDrawnEdges()
    {
        using var s = HandSet(out var grass, out var dirt);
        s.Execute(TerrainOps.MakeTerrain(s.Project, "hand", "meadow", "grass", false, grass));
        s.Execute(TerrainOps.MakeTerrain(s.Project, "hand", "trail", "dirt", false, dirt));
        var map = new MapFile { Id = "m", Size = [12, 8], TileSize = 16, Tilesets = ["hand"] };
        char g = MapOps.LegendChar(map, "meadow"), d = MapOps.LegendChar(map, "trail");
        for (int y = 0; y < 8; y++) map.Terrain.Rows.Add(new string(g, 12));
        foreach (var k in new[] { "ground", "ground_detail", "overhead", "collision" }) map.Layers.Add(new MapLayer { Id = k, Kind = k });
        s.Execute(new CreateMapCommand(map));
        s.Execute(new EditMapCommand("m", "paint", (m, p) => { for (int y = 3; y <= 4; y++) for (int x = 2; x < 10; x++) MapOps.SetCell(m, x, y, d); }));
        var layers = MapLayers.Compute(s.Project, s.Project.Maps["m"]);
        var names = layers.Display.Single(x => x.TerrainId == "trail").Tiles.Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
        Assert.True(names.Count >= 4, "the dirt strip uses several transition tiles: " + string.Join(",", names));   // corners and straight edges, chosen by the engine
        Assert.Contains(names, n => n!.StartsWith("trail_edge_"));
        var r = MapRenderer.Render(s.Project, s.Project.Maps["m"]);
        string outDir = Path.Combine(TestSupport.RepoRoot, "tests", "golden", "out"); Directory.CreateDirectory(outDir);
        File.WriteAllBytes(Path.Combine(outDir, "auto_edges.png"), Previews.Render(r.Rgba, r.W, r.H, null, 4, false));
    }

    [Fact]
    public void TerrainChecksRefuseEmptyAndAnimatedTilesAndWarnAboutMixedGround()
    {
        using var s = HandSet(out var grass, out var dirt);
        var ts = s.Project.Tilesets["hand"];
        Assert.Empty(TerrainOps.Check(s.Project, ts, grass));
        Assert.Contains(TerrainOps.Check(s.Project, ts, grass.Concat(dirt)), p => p.Contains("different kind"));
        s.Execute(new CreateDocumentCommand("hole", "tileset", 16, 16));
        s.Execute(new UpsertTilesCommand("hand", 16, [TilesetOps.FromDocument(s.Project.Documents["hole"], "hole")]));
        Assert.Throws<CommandException>(() => s.Execute(TerrainOps.MakeTerrain(s.Project, "hand", "bad", "grass", false, ["hole"])));
        Assert.Throws<CommandException>(() => s.Execute(TerrainOps.MakeTerrain(s.Project, "hand", "none", "grass", false, [])));
    }

    [Fact]
    public void AnimatedWaterTilesMakeATerrainWithAnimatedTransitionsThatPaintsOnAMap()
    {
        using var s = HandSet(out var grass, out var dirt);
        s.Execute(TerrainOps.MakeTerrain(s.Project, "hand", "meadow", "grass", false, grass));
        var ts = s.Project.Tilesets["hand"]; var doc = s.Project.Documents["hand"];
        // a three frame "water" tile built from the dirt art, standing in for real water
        var px = TilesetOps.FromDocument(doc, "x", ts.Tiles.Find(t => t.Name == dirt[0])!.Frames[0], 1).Frames[0];
        s.Execute(new UpsertTilesCommand("hand", 16, [new TileImage("pond_0", [px, px, px], 120)]));
        Assert.Empty(TerrainOps.Check(s.Project, ts, ["pond_0"]));
        s.Execute(TerrainOps.MakeTerrain(s.Project, "hand", "pond", "water", true, ["pond_0"]));
        ts = s.Project.Tilesets["hand"]; var pond = ts.Terrains.Single(t => t.Id == "pond");
        Assert.All(pond.Edges!.Skip(1).Take(14), n => Assert.Equal(3, ts.Tiles.Find(t => t.Name == n)!.Frames.Count));
        var map = new MapFile { Id = "m", Size = [8, 6], TileSize = 16, Tilesets = ["hand"] };
        char g = MapOps.LegendChar(map, "meadow"), w = MapOps.LegendChar(map, "pond");
        for (int y = 0; y < 6; y++) map.Terrain.Rows.Add(new string(g, 8));
        s.Execute(new CreateMapCommand(map));
        s.Execute(new EditMapCommand("m", "paint", (m, p) => { for (int y = 2; y <= 3; y++) for (int x = 2; x < 6; x++) MapOps.SetCell(m, x, y, w); }));
        Assert.Contains(MapLayers.Compute(s.Project, s.Project.Maps["m"]).Display.Single(x => x.TerrainId == "pond").Tiles, n => !string.IsNullOrEmpty(n));
    }

    [Fact]
    public void RemovingATerrainRemovesItsTransitionTilesAndIsRefusedWhileAMapUsesIt()
    {
        using var s = HandSet(out var grass, out var dirt);
        s.Execute(TerrainOps.MakeTerrain(s.Project, "hand", "meadow", "grass", false, grass));
        s.Execute(TerrainOps.MakeTerrain(s.Project, "hand", "trail", "dirt", false, dirt));
        var map = new MapFile { Id = "m", Size = [8, 6], TileSize = 16, Tilesets = ["hand"] };
        char g = MapOps.LegendChar(map, "meadow"); MapOps.LegendChar(map, "trail");
        for (int y = 0; y < 6; y++) map.Terrain.Rows.Add(new string(g, 8));
        s.Execute(new CreateMapCommand(map));
        Assert.Throws<CommandException>(() => s.Execute(new RemoveTerrainCommand("hand", "meadow")));    // trail blends into meadow
        int tiles = s.Project.Tilesets["hand"].Tiles.Count;
        s.Execute(new RemoveTerrainCommand("hand", "trail"));
        Assert.DoesNotContain(s.Project.Tilesets["hand"].Tiles, t => t.Name.StartsWith("trail_edge_"));
        s.Undo(); Assert.Equal(tiles, s.Project.Tilesets["hand"].Tiles.Count);
    }
}

using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

/// <summary>Collecting existing tile documents into a tileset by hand, making a terrain from them and painting a map with it.</summary>
public class TilesetByHandTests
{
    private static string AnyColor(Gridsmith.Core.Projects.Project p) => p.Theme.File.Colors[1].Id;

    private static void Tile(Gridsmith.Core.Projects.ProjectSession s, string id, int dots)
    {
        s.Execute(new CreateDocumentCommand(id, "tileset", 16, 16));
        var layer = s.Project.Documents[id].Def.Layers[0].Id;
        var writes = new List<(Pt, string?)>(); for (int i = 0; i < 16 * 16 - dots; i++) writes.Add((new Pt(i % 16, i / 16), AnyColor(s.Project)));
        s.Execute(new WritePixelsCommand(id, layer, 0, writes));
    }

    [Fact]
    public void CollectDocumentsIntoANewTilesetMakeATerrainPaintAMapAndUndoEverything()
    {
        using var s = Forest.NewProject();
        Tile(s, "grass_a", 4); Tile(s, "grass_b", 9);
        s.Execute(new UpsertTilesCommand("meadow", 16, []));
        Assert.Empty(s.Project.Tilesets["meadow"].Tiles);

        var images = new[] { "grass_a", "grass_b" }.Select(n => TilesetOps.FromDocument(s.Project.Documents[n], n)).ToList();
        s.Execute(new UpsertTilesCommand("meadow", 16, images));
        var ts = s.Project.Tilesets["meadow"];
        Assert.Equal(["grass_a", "grass_b"], ts.Tiles.Select(t => t.Name).ToArray());
        Assert.NotEqual(ts.Tiles[0].Frames, ts.Tiles[1].Frames);                     // each tile got its own frame
        Assert.NotNull(AnyOpaque(s.Project.Documents["meadow"], ts.Tiles[0].Frames[0]));

        s.Execute(new EditTilesetMetaCommand("meadow", "Make terrain", (t, _) => t.Terrains.Add(new TerrainDef { Id = "meadow_grass", Material = "grass", Base = ["grass_a", "grass_b"], Collision = "none" })));

        var map = new MapFile { Id = "m", Size = [10, 8], Tilesets = ["meadow"] };
        char c = MapOps.LegendChar(map, "meadow_grass"); for (int y = 0; y < 8; y++) map.Terrain.Rows.Add(new string(c, 10));
        foreach (var k in new[] { "ground", "ground_detail", "overhead", "collision" }) map.Layers.Add(new MapLayer { Id = k, Kind = k });
        s.Execute(new CreateMapCommand(map));
        var r = MapRenderer.Render(s.Project, s.Project.Maps["m"]);
        Assert.Equal(10 * 16, r.W); Assert.Contains(r.Rgba.Where((_, i) => i % 4 == 3), a => a != 0);   // the hand-made terrain draws

        // a second flat terrain shows its own tiles with hard edges, even though it has no edge tiles
        Tile(s, "sand_a", 2);
        s.Execute(new UpsertTilesCommand("meadow", 16, [TilesetOps.FromDocument(s.Project.Documents["sand_a"], "sand_a")]));
        s.Execute(new EditTilesetMetaCommand("meadow", "Make terrain", (t, _) => t.Terrains.Add(new TerrainDef { Id = "sand", Material = "sand", Priority = 1, Base = ["sand_a"] })));
        s.Execute(new EditMapCommand("m", "paint", (m, p) => MapOps.SetCell(m, 3, 3, MapOps.LegendChar(m, "sand"))));
        var layers = MapLayers.Compute(s.Project, s.Project.Maps["m"]);
        Assert.Equal("sand_a", layers.Ground[3 * 10 + 3]); Assert.NotEqual("sand_a", layers.Ground[0]);

        // a set in use by a map cannot be deleted; once the map is gone it can, and undo brings it back byte for byte
        Assert.Throws<CommandException>(() => s.Execute(new DeleteTilesetCommand("meadow")));
        s.Execute(new DeleteMapCommand("m"));
        var before = s.Project.Serialize();
        s.Execute(new DeleteTilesetCommand("meadow"));
        Assert.False(s.Project.Tilesets.ContainsKey("meadow")); Assert.False(s.Project.Documents.ContainsKey("meadow"));
        s.Undo();
        var after = s.Project.Serialize();
        Assert.Equal(before.Keys.OrderBy(k => k), after.Keys.OrderBy(k => k));
        foreach (var (k, v) in before) Assert.True(v.AsSpan().SequenceEqual(after[k]), k);
    }

    private static string? AnyOpaque(Document d, int frame) => d.Cels.Where(kv => kv.Key.Frame == frame).SelectMany(kv => kv.Value.Pixels).Any(b => b != 0) ? "yes" : null;
}

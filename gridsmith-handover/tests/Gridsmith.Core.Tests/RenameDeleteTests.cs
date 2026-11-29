using Gridsmith.Core.Commands;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

public class RenameDeleteTests
{
    internal static Gridsmith.Core.Projects.ProjectSession Setup(out MapFile map)
    {
        var s = AutoEdgeTests.HandSet(out var grass, out var dirt);
        s.Execute(TerrainOps.MakeTerrain(s.Project, "hand", "meadow", "grass", false, grass));
        s.Execute(TerrainOps.MakeTerrain(s.Project, "hand", "trail", "dirt", false, dirt));
        s.Execute(new CreateDocumentCommand("tree_art", "map_object", 32, 48));
        s.Execute(new EditTilesetMetaCommand("hand", "obj", (t, p) => t.Objects.Add(TilesetOps.ObjectFromDocument(p.Documents["tree_art"], "tree", 16))));
        map = new MapFile { Id = "m", Size = [8, 6], TileSize = 16, Tilesets = ["hand"] };
        char g = MapOps.LegendChar(map, "meadow"), d = MapOps.LegendChar(map, "trail");
        for (int y = 0; y < 6; y++) map.Terrain.Rows.Add(new string(g, 8));
        foreach (var k in new[] { "ground", "ground_detail", "overhead", "collision" }) map.Layers.Add(new MapLayer { Id = k, Kind = k });
        s.Execute(new CreateMapCommand(map));
        s.Execute(new EditMapCommand("m", "x", (m, p) => { MapOps.SetCell(m, 2, 2, d); m.Objects.Add(new MapObject { Id = "tree_1", Asset = "tree", At = [40, 60] }); m.Layers[1].Tiles = [new MapTile { X = 1, Y = 1, Tile = "h_" + grass[0][2..] }]; }));
        return s;
    }

    private static void Same(SortedDictionary<string, byte[]> a, SortedDictionary<string, byte[]> b)
    {
        Assert.Equal(a.Keys, b.Keys); foreach (var (k, v) in a) Assert.True(v.AsSpan().SequenceEqual(b[k]), k);
    }

    [Fact]
    public void RenamingEveryKindOfAssetRewritesItsReferencesAndUndoRestoresTheProjectExactly()
    {
        using var s = Setup(out _);
        var p = s.Project; var start = p.Serialize();

        s.Execute(new RenameCommand(RenameKind.Terrain, "trail", "dirt_path_2", "hand"));
        Assert.Contains(p.Maps["m"].Terrain.Legend.Values, v => v == "dirt_path_2");
        Assert.Equal(["meadow"], p.Tilesets["hand"].Terrains.Single(t => t.Id == "dirt_path_2").Over);
        Assert.All(p.Tilesets["hand"].Terrains.Single(t => t.Id == "dirt_path_2").Edges!.Skip(1).Take(14), n => Assert.StartsWith("dirt_path_2_edge_", n));
        Assert.Contains(p.Tilesets["hand"].Tiles, t => t.Name == "dirt_path_2_edge_5");
        s.Undo(); Same(start, p.Serialize());

        s.Execute(new RenameCommand(RenameKind.Object, "tree", "oak", "hand"));
        Assert.Equal("oak", p.Maps["m"].Objects.Single().Asset); s.Undo(); Same(start, p.Serialize());

        string tile = p.Maps["m"].Layers[1].Tiles![0].Tile;
        s.Execute(new RenameCommand(RenameKind.Tile, tile, "plain_grass", "hand"));
        Assert.Equal("plain_grass", p.Maps["m"].Layers[1].Tiles![0].Tile); Assert.Contains("plain_grass", p.Tilesets["hand"].Terrains.First(t => t.Id == "meadow").Base);
        s.Undo(); Same(start, p.Serialize());

        s.Execute(new RenameCommand(RenameKind.Document, "tree_art", "oak_art"));
        Assert.Equal("oak_art", p.Tilesets["hand"].Objects.Single().Document); Assert.True(p.Documents.ContainsKey("oak_art"));
        s.Undo(); Same(start, p.Serialize());

        s.Execute(new RenameCommand(RenameKind.Tileset, "hand", "meadow_set"));
        Assert.Equal(["meadow_set"], p.Maps["m"].Tilesets); Assert.True(p.Documents.ContainsKey("meadow_set")); Assert.False(p.Documents.ContainsKey("hand"));
        Assert.Equal("meadow_set", p.Documents["meadow_set"].Id);
        s.Undo(); Same(start, p.Serialize());

        s.Execute(new RenameCommand(RenameKind.Map, "m", "village"));
        Assert.True(p.Maps.ContainsKey("village")); Assert.Equal("village", p.Maps["village"].Id); s.Undo(); Same(start, p.Serialize());

        // saved and reloaded under the new name
        s.Execute(new RenameCommand(RenameKind.Tileset, "hand", "meadow_set")); s.Save();
        var again = Gridsmith.Core.Projects.Project.LoadFolder(s.Folder);
        Assert.Contains("meadow_set", again.Tilesets.Keys); Assert.DoesNotContain("hand", again.Tilesets.Keys);
        Assert.False(File.Exists(Path.Combine(s.Folder, "tilesets", "hand.tileset.json")));
    }

    [Fact]
    public void BackgroundsAndRecipesRenameAndRecipesInUseAreRefused()
    {
        using var s = TestSupport.RichSession();
        var (bg, pngs) = BackgroundBuilder.Build(s.Project, "sky", "forest_day", 1); s.Execute(new CreateBackgroundCommand(bg, pngs));
        var before = s.Project.Serialize();
        s.Execute(new RenameCommand(RenameKind.Background, "sky", "dusk"));
        Assert.All(s.Project.Backgrounds["dusk"].Layers, l => Assert.StartsWith("dusk/", l.Image));
        Assert.Contains(s.Project.Assets.Keys, k => k.StartsWith("backgrounds/dusk/")); Assert.DoesNotContain(s.Project.Assets.Keys, k => k.StartsWith("backgrounds/sky/"));
        s.Undo(); Same(before, s.Project.Serialize());

        var r = Recipes.RecipeLibrary.Get("oak")!; r.Id = "my_oak"; s.Execute(new Recipes.SaveRecipeCommand(r));
        s.Execute(new CreateDocumentCommand("t1", "sprite", 16, 16)); s.Execute(new Recipes.AddRecipeLayerCommand("t1", "tree_layer", "my_oak"));
        var ex = Assert.Throws<CommandException>(() => s.Execute(new RenameCommand(RenameKind.Recipe, "my_oak", "oak_two")));
        Assert.Contains("t1", ex.Message);
        Assert.Contains("t1", Assert.Throws<CommandException>(() => s.Execute(new DeleteRecipeCommand("my_oak"))).Message);
        Assert.Throws<CommandException>(() => s.Execute(new RenameCommand(RenameKind.Recipe, "my_oak", "oak")));           // clashes with a built-in
    }

    [Fact]
    public void DeletingSomethingInUseIsRefusedAndTheUsersAreListed()
    {
        using var s = Setup(out _);
        var tile = s.Project.Tilesets["hand"].Terrains.First(t => t.Id == "meadow").Base[0];
        var e1 = Assert.Throws<CommandException>(() => s.Execute(new RemoveTilesCommand("hand", [tile]))); Assert.Contains("terrain 'meadow'", e1.Message); Assert.Contains("map 'm'", e1.Message);
        var e2 = Assert.Throws<CommandException>(() => s.Execute(new RemoveObjectCommand("hand", "tree"))); Assert.Contains("map 'm'", e2.Message);
        var e3 = Assert.Throws<CommandException>(() => s.Execute(new DeleteDocumentCommand("tree_art"))); Assert.Contains("object 'tree'", e3.Message);
        Assert.Throws<CommandException>(() => s.Execute(new DeleteTilesetCommand("hand")));

        s.Execute(new EditMapCommand("m", "clear", (m, p) => { m.Objects.Clear(); }));
        var before = s.Project.Serialize();
        s.Execute(new RemoveObjectCommand("hand", "tree")); s.Execute(new DeleteDocumentCommand("tree_art"));
        s.Undo(); s.Undo(); Same(before, s.Project.Serialize());
        // several deletions are one undo step
        s.Execute(new CreateDocumentCommand("a", "tileset", 16, 16)); s.Execute(new CreateDocumentCommand("b", "tileset", 16, 16));
        s.Execute(new BatchCommand("Delete 2", [new DeleteDocumentCommand("a"), new DeleteDocumentCommand("b")]));
        Assert.False(s.Project.Documents.ContainsKey("a")); s.Undo(); Assert.True(s.Project.Documents.ContainsKey("a") && s.Project.Documents.ContainsKey("b"));
    }

    [Fact]
    public void NamesMustBeUniqueAndValid()
    {
        using var s = Setup(out _);
        Assert.Throws<CommandException>(() => s.Execute(new RenameCommand(RenameKind.Map, "m", "m")));
        Assert.Throws<CommandException>(() => s.Execute(new RenameCommand(RenameKind.Document, "tree_art", "hand")));      // tileset names share the namespace
        Assert.Throws<CommandException>(() => s.Execute(new RenameCommand(RenameKind.Document, "hand", "x")));              // a tileset's art is renamed with the tileset
        Assert.Throws<CommandException>(() => s.Execute(new RenameCommand(RenameKind.Terrain, "trail", "meadow", "hand")));
        Assert.Throws<CommandException>(() => s.Execute(new RenameCommand(RenameKind.Object, "tree", "Not A Valid Id", "hand")));
    }
}

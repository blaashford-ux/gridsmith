using Gridsmith.Core.Commands;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

/// <summary>The project folder is laid out by what an asset is: sprites/, tiles/, portraits/, canvases/, objects/, tilesets/, maps/ ...</summary>
public class FolderLayoutTests
{
    [Fact]
    public void DocumentsAreStoredInAFolderForTheirKindAndTilesetSheetsBesideTheTileset()
    {
        using var s = TestSupport.RichSession();
        s.Execute(new CreateDocumentCommand("grass", "tileset", 16, 16));
        s.Execute(new CreateDocumentCommand("face", "portrait", 96, 96));
        s.Execute(new CreateDocumentCommand("poster", "canvas", 64, 64));
        s.Execute(new CreateDocumentCommand("tree", "map_object", 32, 48));
        s.Execute(new UpsertTilesCommand("meadow", 16, []));
        s.Save();
        foreach (var rel in new[] { "sprites/hero.doc.json", "tiles/grass.doc.json", "portraits/face.doc.json", "canvases/poster.doc.json", "objects/tree.doc.json", "tilesets/meadow.tileset.json", "tilesets/meadow.doc.json" })
            Assert.True(File.Exists(Path.Combine(s.Folder, rel)), rel);
        Assert.False(Directory.Exists(Path.Combine(s.Folder, "documents")));
        var again = Project.LoadFolder(s.Folder);
        Assert.Equal(s.Project.Documents.Keys.OrderBy(k => k), again.Documents.Keys.OrderBy(k => k));
    }

    [Fact]
    public void AProjectInTheOldDocumentsFolderStillLoadsAndIsMigratedOnSave()
    {
        using var s = TestSupport.RichSession();
        s.Save();
        string old = Path.Combine(s.Folder, "documents"); Directory.CreateDirectory(old);
        File.Move(Path.Combine(s.Folder, "sprites", "hero.doc.json"), Path.Combine(old, "hero.doc.json"));
        Directory.Move(Path.Combine(s.Folder, "sprites", "hero"), Path.Combine(old, "hero"));
        var before = s.Project.Serialize();

        var loaded = Project.LoadFolder(s.Folder);
        Assert.True(loaded.Documents.ContainsKey("hero"));
        loaded.SaveTo(s.Folder);
        Assert.True(File.Exists(Path.Combine(s.Folder, "sprites", "hero.doc.json")));
        Assert.False(File.Exists(Path.Combine(old, "hero.doc.json")));
        Assert.False(Directory.Exists(old));
        var after = loaded.Serialize();
        foreach (var (k, v) in before) Assert.True(v.AsSpan().SequenceEqual(after[k]), k);   // migrating changes where files live, never their content
    }

    [Fact]
    public void ATileRemembersWhichDocumentItCameFrom()
    {
        using var s = TestSupport.RichSession();
        s.Execute(new CreateDocumentCommand("grass", "tileset", 16, 16));
        s.Execute(new UpsertTilesCommand("meadow", 16, [TilesetOps.FromDocument(s.Project.Documents["grass"], "grass_tile")]));
        Assert.Equal("grass", s.Project.Tilesets["meadow"].Tiles.Single().Source);
        s.Save();
        Assert.Equal("grass", Project.LoadFolder(s.Folder).Tilesets["meadow"].Tiles.Single().Source);
    }

    [Fact]
    public void BackgroundsRecipesAndSourcesCanBeAddedAndRemovedWithUndo()
    {
        using var s = TestSupport.RichSession();
        var (bg, pngs) = Maps.BackgroundBuilder.Build(s.Project, "sky", "forest_day", 1);
        s.Execute(new Maps.CreateBackgroundCommand(bg, pngs));
        var before = s.Project.Serialize();
        s.Execute(new DeleteBackgroundCommand("sky"));
        Assert.False(s.Project.Backgrounds.ContainsKey("sky")); Assert.DoesNotContain(s.Project.Assets.Keys, k => k.StartsWith("backgrounds/sky/"));
        s.Undo();
        var after = s.Project.Serialize(); Assert.Equal(before.Keys, after.Keys);

        var r = Recipes.RecipeLibrary.Get("oak")!; r.Id = "my_oak";
        s.Execute(new Recipes.SaveRecipeCommand(r));
        Assert.Throws<CommandException>(() => s.Execute(new DeleteRecipeCommand("oak")));      // built-ins cannot be deleted
        s.Execute(new DeleteRecipeCommand("my_oak")); Assert.False(s.Project.Recipes.ContainsKey("my_oak")); s.Undo(); Assert.True(s.Project.Recipes.ContainsKey("my_oak"));

        var png = Formats.Png.WriteRgba(4, 4, new byte[64]);
        s.Execute(new AddSourceCommand("my pic.png", png)); Assert.True(s.Project.Assets.ContainsKey("sources/my_pic.png"));
        Assert.Throws<CommandException>(() => s.Execute(new AddSourceCommand("my pic.png", Formats.Png.WriteRgba(4, 4, new byte[64].Select(_ => (byte)9).ToArray()))));
        Assert.Throws<CommandException>(() => s.Execute(new AddSourceCommand("junk.png", [1, 2, 3])));
        s.Undo(); Assert.False(s.Project.Assets.ContainsKey("sources/my_pic.png"));
    }
}

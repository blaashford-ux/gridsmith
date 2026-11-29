using Gridsmith.Core.Commands;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Tiles;
using Xunit;
namespace Gridsmith.Core.Tests;

public class BlockMovementTests
{
    [Theory]
    [InlineData("forest_birch", true)]
    [InlineData("forest_rock_mossy", true)]
    [InlineData("forest_log_mossy", true)]
    [InlineData("oak_large_2", true)]
    [InlineData("forest_flowers", false)]
    [InlineData("forest_tall_grass", false)]
    public void ShadowsFollowTheWordsInAnObjectsName(string id, bool shadow) =>
        Assert.Equal(shadow, Gridsmith.Core.Tiles.ObjectOps.CastsShadow(new Gridsmith.Core.Tiles.ObjectDef { Id = id }));

    [Fact]
    public void ObjectsBlockByDefaultAndTheDefaultBlockedAreaIsTheBottomOfTheFootprint()
    {
        using var s = RenameDeleteTests.Setup(out var map);
        var def = s.Project.Tilesets["hand"].Objects.Single(); var art = s.Project.Documents["tree_art"];
        Assert.True(def.Blocks); Assert.True(ObjectOps.Blocks(def));
        var rects = ObjectOps.Collision(def, art.Width, art.Height, 16)!;
        Assert.Equal([[0, 32, 32, 16]], rects);                                    // the bottom row of a 2-tile-wide footprint, under the art
        var (_, r) = MapRenderer.Collision(s.Project, s.Project.Maps["m"]);
        Assert.Contains(r, x => x.Object == "tree_1" && x.W == 32 && x.H == 16);
    }

    [Fact]
    public void TurningItOffLetsCharactersWalkThroughAndAPlacementCanOverrideEitherWay()
    {
        using var s = RenameDeleteTests.Setup(out _);
        var art = s.Project.Documents["tree_art"]; var def = s.Project.Tilesets["hand"].Objects.Single();
        s.Execute(new EditTilesetMetaCommand("hand", "off", (t, _) => t.Objects[0].Blocks = false));
        Assert.Null(ObjectOps.Collision(s.Project.Tilesets["hand"].Objects[0], art.Width, art.Height, 16));
        Assert.DoesNotContain(MapRenderer.Collision(s.Project, s.Project.Maps["m"]).Rects, x => x.Object == "tree_1");
        // this one placement blocks anyway
        s.Execute(new EditMapCommand("m", "override", (m, p) => m.Objects[0].Blocks = true));
        Assert.Contains(MapRenderer.Collision(s.Project, s.Project.Maps["m"]).Rects, x => x.Object == "tree_1");
        // and the walker really is stopped by it, then walks through when the override is removed
        var walk = new MapWalk(s.Project, s.Project.Maps["m"]);
        Assert.False(walk.CanStand(40, 60));
        s.Execute(new EditMapCommand("m", "override", (m, p) => m.Objects[0].Blocks = null));
        Assert.True(new MapWalk(s.Project, s.Project.Maps["m"]).CanStand(40, 60));
        s.Execute(new EditTilesetMetaCommand("hand", "on", (t, _) => t.Objects[0].Blocks = true));
        s.Execute(new EditMapCommand("m", "override", (m, p) => m.Objects[0].Blocks = false));
        Assert.DoesNotContain(MapRenderer.Collision(s.Project, s.Project.Maps["m"]).Rects, x => x.Object == "tree_1");
    }

    [Fact]
    public void ObjectsMadeBeforeTheToggleKeepTheirBehaviour()
    {
        var withRects = new ObjectDef { Id = "a", Footprint = [1, 1], Anchor = [8, 15], Collision = [[0, 8, 16, 8]] };
        var none = new ObjectDef { Id = "b", Footprint = [1, 1], Anchor = [8, 15] };
        Assert.True(ObjectOps.Blocks(withRects)); Assert.Equal([[0, 8, 16, 8]], ObjectOps.Collision(withRects, 16, 16, 16));
        Assert.False(ObjectOps.Blocks(none)); Assert.Null(ObjectOps.Collision(none, 16, 16, 16));
    }

    [Fact]
    public void TheMcpToolCanSwitchItOff()
    {
        using var s = RenameDeleteTests.Setup(out _);
        var host = new Api.ToolHost(); host.AttachSession(s, disposeOld: false);
        host.Invoke("set_footprint", new System.Text.Json.Nodes.JsonObject { ["objectId"] = "tree", ["blocksMovement"] = false });
        Assert.False(s.Project.Tilesets["hand"].Objects.Single().Blocks);
        Assert.DoesNotContain(MapRenderer.Collision(s.Project, s.Project.Maps["m"]).Rects, x => x.Object == "tree_1");
    }
}

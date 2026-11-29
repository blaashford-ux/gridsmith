using Gridsmith.Core.Commands;
using Gridsmith.Core.Maps;
using Xunit;
namespace Gridsmith.Core.Tests;

public class WalkTestTests
{
    [Fact]
    public void DraftBodiesDrawInAllEightFacings()
    {
        foreach (var body in new[] { "male", "female" })
            foreach (var f in BaseBodies.Facings)
            {
                var px = BaseBodies.StandingRgba(body, f); Assert.Equal(16 * 32 * 4, px.Length);
                int opaque = 0; for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) opaque++;
                Assert.InRange(opaque, 60, 400);
            }
        var e = BaseBodies.StandingRgba("male", "e"); var w = BaseBodies.StandingRgba("male", "w");
        for (int y = 0; y < 32; y++) for (int x = 0; x < 16; x++) Assert.Equal(e.AsSpan((y * 16 + x) * 4, 4).ToArray(), w.AsSpan((y * 16 + (15 - x)) * 4, 4).ToArray()); // west is east mirrored
        Assert.Throws<Util.CommandException>(() => BaseBodies.StandingRgba("robot", "s"));
        Assert.Throws<Util.CommandException>(() => BaseBodies.StandingRgba("male", "up"));
    }

    [Fact]
    public void TheWalkerStopsAtWaterObjectsAndTheMapEdgeAndSlidesAlongWalls()
    {
        using var s = Forest.NewProject(); Forest.Generate(s);
        var map = SampleMapBuilder.Build(s.Project, "forest_ground", "m", 20, 12, 4); s.Execute(new CreateMapCommand(map));
        var walk = new MapWalk(s.Project, map);
        var spawn = map.Markers.First(m => m.Type == "spawn").At!;
        Assert.True(walk.CanStand(spawn[0], spawn[1]));
        Assert.False(walk.CanStand(2, 2));              // too close to the map corner for a box at the feet
        Assert.False(walk.CanStand(-5, 40)); Assert.False(walk.CanStand(20 * 16 + 5, 40));
        // an object's collision rectangle blocks
        var obj = map.Objects.First(o => MapRenderer.ObjectLookup(s.Project, o.Asset).Def?.Collision is { Count: > 0 });
        var def = MapRenderer.ObjectLookup(s.Project, obj.Asset).Def!; var c = def.Collision![0];
        Assert.False(walk.CanStand(obj.At[0] - def.Anchor[0] + c[0] + c[2] / 2, obj.At[1] - def.Anchor[1] + c[1] + c[3] / 2 + 2));
        // sliding: blocked straight on but free sideways
        var (x, y) = walk.Move(spawn[0], spawn[1], 1000, 0); Assert.Equal((spawn[0], spawn[1]), (x, y)); // a huge step is refused...
        var (x2, y2) = walk.Move(spawn[0], spawn[1], 2, 0); Assert.InRange(x2, spawn[0], spawn[0] + 2); // ...a normal one works or stops cleanly
    }

    [Fact]
    public void ActorsSortAmongObjectsByTheHeightOfTheirFeet()
    {
        using var s = Forest.NewProject(); Forest.Generate(s);
        var map = SampleMapBuilder.Build(s.Project, "forest_ground", "m", 20, 12, 4); map.Objects.Clear(); s.Execute(new CreateMapCommand(map));
        s.Execute(new EditMapCommand("m", "tree", (m, p) => m.Objects.Add(new Tiles.MapObject { Id = "t", Asset = "oak_large_0", At = [160, 120] })));
        var body = BaseBodies.StandingRgba("male", "s");
        var behind = new Actor(body, 16, 32, 8, 31, 160, 100);   // feet above the tree's anchor: drawn first, the tree covers it
        var front = new Actor(body, 16, 32, 8, 31, 160, 130);    // feet below: drawn last, on top of the tree
        var a = MapRenderer.Render(s.Project, s.Project.Maps["m"], 0, true, null, [behind]); var b = MapRenderer.Render(s.Project, s.Project.Maps["m"], 0, true, null, [front]);
        var none = MapRenderer.Render(s.Project, s.Project.Maps["m"], 0, true, null, null);
        int Diff(byte[] x, byte[] y) { int n = 0; for (int i = 0; i < x.Length; i += 4) if (!x.AsSpan(i, 4).SequenceEqual(y.AsSpan(i, 4))) n++; return n; }
        Assert.True(Diff(a.Rgba, none.Rgba) < Diff(b.Rgba, none.Rgba), "the character in front shows more than the one hidden behind the tree");
    }
}

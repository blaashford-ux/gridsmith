using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
using Xunit;
using static Gridsmith.Core.Tests.WorldLinkTests;
namespace Gridsmith.Core.Tests;

/// <summary>World links, step 2: the command that joins two maps (docs/proposal-world-links.md).</summary>
public class WorldLinkCommandTests
{
    private static ProjectSession TwoMaps(Action<Gridsmith.Core.Tiles.MapFile, Gridsmith.Core.Tiles.MapFile>? tweak = null)
    {
        var p = NewProject(); var a = AddMap(p, "forest"); var b = AddMap(p, "village"); tweak?.Invoke(a, b);
        return ProjectSession.CreateNew(TestSupport.TempDir("wl"), p);
    }

    private static Gridsmith.Core.Tiles.MapMarker Marker(ProjectSession s, string map, string id) => s.Project.Maps[map].Markers.Single(x => x.Id == id);

    [Fact]
    public void LinkingFromOneEdgePlacesTheOtherEndOppositeAndInLine()
    {
        using var s = TwoMaps();
        var plan = WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "east", Edge: 'e', Offset: 3, Facing: "left"), new LinkEnd("village", "west", Facing: "right"));
        Assert.Equal(["forest/east", "village/west"], plan.Created); Assert.Empty(plan.Updated); Assert.Empty(plan.Replaced);
        s.Execute(plan.Command);

        var east = Marker(s, "forest", "east"); var west = Marker(s, "village", "west");
        Assert.Equal(("exit", "exit"), (east.Type, west.Type));
        Assert.Equal([(W - 1) * T, 3 * T, T, T], east.Area); Assert.Equal([0, 3 * T, T, T], west.Area);
        Assert.Equal(("village", "west", "left"), (WorldGraph.Str(east, "to"), WorldGraph.Str(east, "marker"), WorldGraph.Str(east, "facing")));
        Assert.Equal(("forest", "east", "right"), (WorldGraph.Str(west, "to"), WorldGraph.Str(west, "marker"), WorldGraph.Str(west, "facing")));
        Assert.False(east.Properties!.ContainsKey("oneWay"));
        Assert.Empty(WorldChecks.Check(s.Project));          // lined up over the same road, both facing into open ground
    }

    [Fact]
    public void ALongStripKeepsItsLengthAcrossTheJoinAndAnyEdgeWorks()
    {
        using var s = TwoMaps();
        s.Execute(WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "south", Edge: 's', Offset: 2, Length: 3), new LinkEnd("village", "north")).Command);
        Assert.Equal([2 * T, (H - 1) * T, 3 * T, T], Marker(s, "forest", "south").Area);
        Assert.Equal([2 * T, 0, 3 * T, T], Marker(s, "village", "north").Area);
    }

    [Fact]
    public void LinkingIsOneUndoStepThatRestoresBothMaps()
    {
        using var s = TwoMaps();
        var before = s.Project.Serialize(); int n = s.Bus.UndoCount;
        s.Execute(WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "east", Edge: 'e', Offset: 3), new LinkEnd("village", "west")).Command);
        Assert.Equal(n + 1, s.Bus.UndoCount);
        Assert.False(Project.FilesEqual(before, s.Project.Serialize(), out _));
        s.Undo();
        Assert.True(Project.FilesEqual(before, s.Project.Serialize(), out var why), why);
        s.Bus.Redo(); Assert.Equal(2, WorldGraph.Links(s.Project).Count);
    }

    [Fact]
    public void LinkingTwiceChangesNothingTheSecondTime()
    {
        using var s = TwoMaps();
        Gridsmith.Core.Commands.Command Link() => WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "east", Edge: 'e', Offset: 3, Facing: "left"), new LinkEnd("village", "west", Facing: "right")).Command;
        s.Execute(Link()); var once = s.Project.Serialize();
        var again = WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "east", Facing: "left"), new LinkEnd("village", "west", Facing: "right"));
        Assert.Empty(again.Created); Assert.Equal(["forest/east", "village/west"], again.Updated); Assert.Empty(again.Replaced);
        s.Execute(again.Command);
        Assert.True(Project.FilesEqual(once, s.Project.Serialize(), out var why), why);
    }

    [Fact]
    public void ExistingMarkersKeepTheirPlaceTypeAndOtherProperties()
    {
        using var s = TwoMaps((a, b) =>
        {
            var e = Mark(a, "gate", "door", [4 * T, 2 * T, T, T], "elsewhere", "x"); e.Properties!["note"] = J("old gate");
            Mark(b, "gate_in", "exit", [0, 2 * T, T, 2 * T]);
        });
        var plan = WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "gate"), new LinkEnd("village", "gate_in"));
        Assert.Equal(["forest/gate: elsewhere/x -> village/gate_in"], plan.Replaced);
        s.Execute(plan.Command);
        var gate = Marker(s, "forest", "gate");
        Assert.Equal(("door", "village", "gate_in", "old gate"), (gate.Type, WorldGraph.Str(gate, "to"), WorldGraph.Str(gate, "marker"), WorldGraph.Str(gate, "note")));
        Assert.Equal([4 * T, 2 * T, T, T], gate.Area);
        Assert.Equal([0, 2 * T, T, 2 * T], Marker(s, "village", "gate_in").Area);
        Assert.Equal("forest", WorldGraph.Str(Marker(s, "village", "gate_in"), "to"));
    }

    [Fact]
    public void ADoorPairIsMadeFromTwoPositionsInTheMiddleOfMaps()
    {
        using var s = TwoMaps();
        s.Execute(WorldOps.LinkMaps(s.Project, new LinkEnd("village", "house_door", Area: [4 * T, 2 * T, T, T], Facing: "up"), new LinkEnd("forest", "cabin", Area: [2 * T, 4 * T, T, T], Facing: "up")).Command);
        Assert.Equal(("door", "door"), (Marker(s, "village", "house_door").Type, Marker(s, "forest", "cabin").Type));
        Assert.DoesNotContain(WorldChecks.Check(s.Project), x => x.Check.StartsWith("seam"));
    }

    [Fact]
    public void AOneWayLinkLeavesALandingSpawnAndNeedsNoReturn()
    {
        using var s = TwoMaps();
        var plan = WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "cliff_path", Area: [3 * T, 3 * T, T, T]), new LinkEnd("village", "landing", At: [5 * T, 3 * T], Facing: "right"), twoWay: false);
        s.Execute(plan.Command);
        var from = Marker(s, "forest", "cliff_path"); var land = Marker(s, "village", "landing");
        Assert.Equal(("door", "spawn"), (from.Type, land.Type));
        Assert.Equal("true", WorldGraph.Str(from, "oneWay"));
        Assert.Null(WorldGraph.Str(land, "to")); Assert.Equal("right", WorldGraph.Str(land, "facing"));
        Assert.DoesNotContain(WorldChecks.Check(s.Project), x => x.Check is "one_way");
        // linking it two-way later drops the one-way mark
        s.Execute(WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "cliff_path"), new LinkEnd("village", "back", Area: [6 * T, 3 * T, T, T])).Command);
        Assert.Null(WorldGraph.Str(Marker(s, "forest", "cliff_path"), "oneWay"));
    }

    [Fact]
    public void ALinkWithinOneMapIsAllowed()
    {
        using var s = TwoMaps();
        s.Execute(WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "cave_mouth", Area: [T, T, T, T]), new LinkEnd("forest", "cave_exit", Area: [8 * T, 4 * T, T, T])).Command);
        Assert.Equal(2, s.Project.Maps["forest"].Markers.Count);
    }

    [Fact]
    public void BadRequestsAreRefusedBeforeAnythingChanges()
    {
        using var s = TwoMaps(); var before = s.Project.Serialize(); int n = s.Bus.UndoCount;
        void Refused(string messagePart, LinkEnd from, LinkEnd to, bool twoWay = true)
        {
            var ex = Assert.Throws<CommandException>(() => s.Execute(WorldOps.LinkMaps(s.Project, from, to, twoWay).Command));
            Assert.Contains(messagePart, ex.Message);
        }
        Refused("does not exist", new LinkEnd("nowhere", "a", Edge: 'e', Offset: 1), new LinkEnd("village", "b"));
        Refused("neither", new LinkEnd("forest", "a"), new LinkEnd("village", "b"));                                       // nothing exists, nothing positioned
        Refused("same marker", new LinkEnd("forest", "a", Edge: 'e', Offset: 1), new LinkEnd("forest", "a"));
        Refused("not a valid id", new LinkEnd("forest", "Bad Id", Edge: 'e', Offset: 1), new LinkEnd("village", "b"));
        Refused("facing", new LinkEnd("forest", "a", Edge: 'e', Offset: 1, Facing: "north"), new LinkEnd("village", "b"));
        Refused("does not fit", new LinkEnd("forest", "a", Edge: 'e', Offset: 5, Length: 3), new LinkEnd("village", "b"));  // the edge is 6 cells tall
        Refused("inside the", new LinkEnd("forest", "a", Area: [W * T, 0, T, T]), new LinkEnd("village", "b", Area: [0, 0, T, T]));
        Refused("not both", new LinkEnd("forest", "a", At: [1, 1], Area: [0, 0, T, T]), new LinkEnd("village", "b"));
        Refused("not on a map edge", new LinkEnd("forest", "a", Area: [3 * T, 3 * T, T, T]), new LinkEnd("village", "b"));     // a mid-map door cannot line the other end up
        Refused("cannot be used here", new LinkEnd("forest", "a", Type: "spawn", Edge: 'e', Offset: 1), new LinkEnd("village", "b"));
        Assert.Equal(n, s.Bus.UndoCount); Assert.True(Project.FilesEqual(before, s.Project.Serialize(), out var why), why);
    }

    [Fact]
    public void ExistingMarkersOfTheWrongKindAreRefused()
    {
        using var s = TwoMaps((a, b) => { Mark(a, "start", "spawn", [T, T, T, T]); Mark(b, "tripwire", "trigger", [T, T, T, T]); Mark(b, "camp", "spawn", [2 * T, 2 * T, T, T]); });
        Assert.Contains("needs an exit or door", Assert.Throws<CommandException>(() => WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "start"), new LinkEnd("village", "west", Edge: 'w', Offset: 1))).Message);
        Assert.Contains("cannot be arrived at", Assert.Throws<CommandException>(() => WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "east", Edge: 'e', Offset: 1), new LinkEnd("village", "tripwire"), twoWay: false)).Message);
        Assert.Contains("cannot link back", Assert.Throws<CommandException>(() => WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "east", Edge: 'e', Offset: 1), new LinkEnd("village", "camp"))).Message);
        Assert.Contains("already a spawn", Assert.Throws<CommandException>(() => WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "east", Edge: 'e', Offset: 1), new LinkEnd("village", "camp", Type: "exit"), twoWay: false)).Message);
        // arriving at an existing spawn one way is fine
        s.Execute(WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "east", Edge: 'e', Offset: 3), new LinkEnd("village", "camp"), twoWay: false).Command);
        Assert.Equal("camp", WorldGraph.Str(Marker(s, "forest", "east"), "marker"));
    }

    [Fact]
    public void AFailureWhileApplyingLeavesBothMapsUntouched()
    {
        // the second map vanishes between planning and running: the first edit is rolled back
        using var s = TwoMaps();
        var plan = WorldOps.LinkMaps(s.Project, new LinkEnd("forest", "east", Edge: 'e', Offset: 3), new LinkEnd("village", "west"));
        var before = s.Project.Serialize(); var village = s.Project.Maps["village"]; s.Project.Maps.Remove("village");
        Assert.Throws<CommandException>(() => s.Execute(plan.Command));
        s.Project.Maps["village"] = village;
        Assert.True(Project.FilesEqual(before, s.Project.Serialize(), out var why), why);        // forest's edit was rolled back
    }
}

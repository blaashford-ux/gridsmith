using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Export;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

public class Phase8Tests
{
    internal static ProjectSession Hero(string kind = "player", bool weapon = true)
    {
        var s = ProjectSession.CreateNew(TestSupport.TempDir("p8"), TestSupport.NewProject("megadrive"));
        foreach (var id in new[] { "short_hair", "sword", "tunic", "trousers" }) s.Execute(StarterPieces.Create(s.Project, id));
        s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "hero", Kind = kind, Body = "male", HasWeapon = weapon, Pieces = weapon ? ["short_hair", "tunic", "trousers", "sword"] : ["short_hair", "tunic", "trousers"] }));
        return s;
    }

    /// <summary>A slime: a blob drawn in five facings (frames 0 to 4 are S SE E NE N), 16x16.</summary>
    internal static void AddSlime(ProjectSession s, string id = "slime", int size = 16)
    {
        s.Execute(new CreateDocumentCommand(id, "sprite", size, size, frames: 5));
        var th = s.Project.Theme; string body = th.RampColor("grass", 2), light = th.RampColor("grass", 3), dark = th.RampColor("grass", 0), outline = th.File.Outline ?? "outline.0";
        for (int f = 0; f < 5; f++)
        {
            var w = new List<(Pt, string?)>();
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                double dx = (x - (size - 1) / 2.0) / (size / 2.0 - 1), dy = (y - (size - 2) * 0.62) / (size * 0.36); double r = dx * dx + dy * dy;
                if (r > 1.0 || y < 3) continue;
                string c = r > 0.78 ? outline : (x < size / 2 - 1 && y < size / 2 + 1 ? light : (r > 0.5 ? dark : body));
                if (f is 2 && x > size - 6) c = outline == c ? c : dark; // a different side view
                w.Add((new Pt(x, y), c));
            }
            s.Execute(new WritePixelsCommand(id, "layer_1", f, w));
        }
    }

    private static string Key(Img i) => string.Join(",", i.C.Select(c => c ?? "-"));

    // ---------- the set and its counts ----------

    [Theory]
    [InlineData("player", 130)]
    [InlineData("woman", 64)]
    [InlineData("townsfolk", 64)]
    public void EachKindGetsItsAnimationsAtTheSpecFrameCounts(string kind, int total)
    {
        using var s = Hero(kind); Assert.Equal(total, Animations.TotalFrames(kind));
        var anims = Animations.For(kind).ToList(); s.Execute(new AnimateCommand("hero", anims));
        int sum = 0;
        foreach (var a in anims)
        {
            var d = s.Project.GetDocument($"hero.{a}"); var info = Animations.Get(a); int facings = info.Group == "battle" ? 1 : 8;
            Assert.Equal(info.Frames * facings, d.FrameCount); Assert.Equal(facings, d.Def.Tags!.Count); sum += d.FrameCount;
            Assert.Equal([48, 48], d.Def.Size);
        }
        Assert.Equal(total, sum);
        // the tags are the names the pack and Phaser use
        Assert.Contains(s.Project.GetDocument("hero.field_walk").Def.Tags!, t => t.Name == "field_walk_ne" && t.To - t.From == 3);
        if (kind == "player") { Assert.Contains(s.Project.GetDocument("hero.battle_attack").Def.Tags!, t => t.Name == "battle_attack"); Assert.Contains(s.Project.GetDocument("hero.tool_use").Def.Tags!, t => t.Name == "tool_use_s" && t.To - t.From == 4); }
        Assert.Throws<CommandException>(() => s.Execute(new AnimateCommand("hero", ["mob_move"])));
        if (kind != "player") Assert.Throws<CommandException>(() => s.Execute(new AnimateCommand("hero", ["battle_attack"])));
    }

    [Fact]
    public void ACreatureHasTheMobSetAndAFrameSizeOfItsOwn()
    {
        using var s = Hero(); AddSlime(s);
        s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "slime_mob", Kind = "mob", Source = "slime", BodyType = "blob" }));
        Assert.Equal(49, Animations.TotalFrames("mob")); s.Execute(new AnimateCommand("slime_mob", Animations.For("mob")));
        Assert.Equal(32, s.Project.GetDocument("slime_mob.mob_move").FrameCount); Assert.Equal(17, Animations.For("mob").Where(a => a.StartsWith("battle")).Sum(a => Animations.Get(a).Frames));
        var d = s.Project.GetDocument("slime_mob.battle_attack"); Assert.Equal([32, 32], d.Def.Size); Assert.Equal("battle_attack", d.Def.Tags![0].Name); Assert.Equal(["w"], d.Def.Sprite!.Facings);
        // every facing exists: sw, w, nw are the mirrored se, e, ne
        foreach (var f in Facing.All) Assert.True(CharacterRenderer.Render(s.Project, s.Project.Characters["slime_mob"], f).Count > 30);
        // bounce moves the creature, squash changes its height
        var frames = Animator.Frames(s.Project, s.Project.Characters["slime_mob"], "s", Animator.MotionFor(s.Project, s.Project.Characters["slime_mob"], "mob_move"));
        Assert.True(frames.Select(Key).Distinct().Count() >= 3);
        Assert.Contains(s.Project.GetDocument("slime_mob.battle_attack").Def.Sprite!.Events!, e => e.Name == "hit" && e.Tag == "battle_attack" && e.Frame == 2);
        // creatures of other body types
        foreach (var bt in new[] { "quadruped", "bird", "object" })
        {
            s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "m_" + bt, Kind = "mob", Source = "slime", BodyType = bt })); s.Execute(new AnimateCommand("m_" + bt, ["mob_move", "battle_collapse"]));
            Assert.Equal(32, s.Project.GetDocument($"m_{bt}.mob_move").FrameCount);
        }
    }

    // ---------- the motion ----------

    [Fact]
    public void TheSameCharacterAndSettingsAlwaysGiveTheSameFramesAndSettingsChangeThem()
    {
        using var s = Hero(); var c = s.Project.Characters["hero"]; var m = Animator.MotionFor(s.Project, c, "field_walk");
        foreach (var f in new[] { "s", "e", "nw" }) Assert.Equal(Animator.Frames(s.Project, c, f, m).Select(Key), Animator.Frames(s.Project, c, f, Animator.MotionFor(s.Project, c, "field_walk")).Select(Key));
        var calm = Animator.Frames(s.Project, c, "e", m); var wide = MotionLibrary.Template("field_walk", "humanoid"); wide.Params!["stride"] = 2; var wideF = Animator.Frames(s.Project, c, "e", wide);
        Assert.NotEqual(calm.Select(Key), wideF.Select(Key));
        var still = MotionLibrary.Template("field_walk", "humanoid"); still.Params!["stride"] = 0; still.Params["swing"] = 0; still.Params["bob"] = 0; var stillF = Animator.Frames(s.Project, c, "s", still);
        Assert.Single(stillF.Select(Key).Distinct()); // no stride, swing or bob: every frame is the standing pose
        Assert.Equal(Key(CharacterRenderer.Render(s.Project, c, "s")), Key(stillF[0]));
    }

    [Fact]
    public void AStandingFrameIsTheStandingPoseExactly()
    {
        using var s = Hero(); var c = s.Project.Characters["hero"];
        foreach (var f in new[] { "s", "se", "ne", "n", "sw", "nw" }) Assert.Equal(Key(CharacterRenderer.Render(s.Project, c, f)), Key(Animator.Frames(s.Project, c, f, Animator.MotionFor(s.Project, c, "field_walk"))[1])); // frame 1 of the walk has no parts moved
    }

    [Fact]
    public void WestIsEastMirroredWithTheSameShapeInEveryFrame()
    {
        using var s = Hero("townsfolk", weapon: false); var c = s.Project.Characters["hero"]; var m = Animator.MotionFor(s.Project, c, "field_walk");
        var e = Animator.Frames(s.Project, c, "e", m); var w = Animator.Frames(s.Project, c, "w", m); var (ox, oy) = CharacterRenderer.BodyOffset(s.Project, BodyLibrary.Get(s.Project, "male")); _ = oy;
        int axis = 2 * ox + 16 - 1; int differing = 0;
        for (int i = 0; i < 4; i++) for (int y = 0; y < 48; y++) for (int x = 0; x < 48; x++) if (e[i].Opaque(x, y) != w[i].Opaque(axis - x, y)) differing++;
        Assert.True(differing <= 12, $"{differing} pixels of the mirrored silhouette differ from east");
    }

    [Fact]
    public void EveryAnimationOfAPlayerPassesItsOwnChecksAndMovesSomething()
    {
        using var s = Hero(); var c = s.Project.Characters["hero"];
        foreach (var a in Animations.For("player"))
        {
            var probs = AnimationChecks.Check(s.Project, c, a).Where(p => p.Check is not ("new_colours" or "stray_pixels" or "holes")).ToList();
            Assert.True(probs.Count == 0, $"{a}: " + string.Join(" | ", probs.Take(4).Select(p => $"{p.Check} {p.Facing} f{p.Frame}: {p.Detail}")));
            var frames = Animator.Frames(s.Project, c, Animations.FacingsFor(a, "player")[0], Animator.MotionFor(s.Project, c, a));
            Assert.True(frames.Select(Key).Distinct().Count() >= 2, $"{a} barely moves");
        }
    }

    [Fact]
    public void ChecksCatchALoopJumpAFrameLeavingTheCanvasAndASlidingFoot()
    {
        using var s = Hero(); var c = s.Project.Characters["hero"];
        var jump = MotionLibrary.Template("field_idle", "humanoid"); jump.Id = "hero.field_idle"; jump.Facings["default"][3].Parts["head"] = new MotionPart { Dx = 3 };
        jump.Facings["default"][3].Root = [3, -4]; s.Execute(new SaveMotionCommand(jump));
        Assert.Contains(AnimationChecks.Check(s.Project, c, "field_idle", ["s"]), p => p.Check == "loop_jump");
        var out_ = MotionLibrary.Template("field_idle", "humanoid"); out_.Id = "hero.field_idle"; out_.Facings["default"][1].Root = [-18, 0]; s.Execute(new SaveMotionCommand(out_));
        Assert.Contains(AnimationChecks.Check(s.Project, c, "field_idle", ["s"]), p => p.Check == "leaves_frame" && p.Frame == 1);
        var slide = MotionLibrary.Template("field_walk", "humanoid"); slide.Id = "hero.field_walk"; slide.Facings["e"][1].Root = [8, 0]; s.Execute(new SaveMotionCommand(slide));
        Assert.Contains(AnimationChecks.Check(s.Project, c, "field_walk", ["e"]), p => p.Check == "foot_slide");
        s.Execute(new DeleteMotionCommand("hero.field_walk")); Assert.DoesNotContain(AnimationChecks.Check(s.Project, c, "field_walk", ["e"]), p => p.Check == "foot_slide");
    }

    // ---------- editing: poses, timing, overrides, files ----------

    [Fact]
    public void AdjustedPosesAndTimingAreStoredAndHandEditsSurviveARebuild()
    {
        using var s = Hero(); var c = s.Project.Characters["hero"]; s.Execute(new AnimateCommand("hero", ["field_idle"], ["s", "e"]));
        var d0 = s.Project.GetDocument("hero.field_idle"); Assert.Equal(8, d0.FrameCount); Assert.Equal(["s", "e"], d0.Def.Sprite!.Facings);
        var before = Key(DocImg.Of(d0, 0));
        // move the head of frame 0 of the s facing, slow the animation
        var mo = Animator.MotionFor(s.Project, c, "field_idle"); mo.Facings["s"] = TileJsonCopy(mo.Facings["default"]); mo.Facings["s"][0].Parts["head"] = new MotionPart { Dy = -1 };
        foreach (var f in mo.Facings["s"]) f.Ms = 300; s.Execute(new SaveMotionCommand(mo));
        s.Execute(new AddLayerCommand("hero.field_idle", "overrides", "Overrides")); s.Execute(new PaintCommand("hero.field_idle", "overrides", 2, [new Pt(3, 3)], "red.1"));
        s.Execute(new AnimateCommand("hero", ["field_idle"], ["s", "e"]));
        var d1 = s.Project.GetDocument("hero.field_idle"); Assert.NotEqual(before, Key(DocImg.Of(d1, 0))); Assert.Equal(300, d1.Def.Frames[0].Ms); Assert.Equal(200, d1.Def.Frames[4].Ms);
        Assert.NotEqual(0, d1.GetCel("overrides", 2)!.Pixels[3 * 48 + 3]); // the hand edit is still there
        s.Bus.Undo(); Assert.True(s.Project.GetDocument("hero.field_idle").FindLayer("overrides") != null);
        Assert.Throws<CommandException>(() => s.Execute(new AnimateCommand("hero", ["field_idle"], ["xx"])));
    }

    private static List<MotionFrame> TileJsonCopy(List<MotionFrame> l) => System.Text.Json.JsonSerializer.Deserialize<List<MotionFrame>>(System.Text.Json.JsonSerializer.Serialize(l, GsJson.Options), GsJson.Options)!;

    [Fact]
    public void MotionsAndAnimationDocumentsSurviveSaveAndReload()
    {
        using var s = Hero(); AddSlime(s); s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "slime_mob", Kind = "mob", Source = "slime", BodyType = "blob" }));
        s.Execute(new AnimateCommand("hero", ["field_walk", "battle_attack"])); s.Execute(new AnimateCommand("slime_mob", ["mob_move"]));
        var mo = Animator.MotionFor(s.Project, s.Project.Characters["hero"], "field_walk"); mo.Params!["amplitude"] = 1.5; s.Execute(new SaveMotionCommand(mo));
        s.Save(); var before = s.Project.Serialize(); var back = Project.LoadFolder(s.Folder);
        Assert.True(Project.FilesEqual(before, back.Serialize(), out var diff), "differs at " + diff);
        Assert.Contains("motion/hero.field_walk.motion.json", before.Keys); Assert.Equal(1.5, back.Motions["hero.field_walk"].Params!["amplitude"]);
        Assert.Equal(Key(DocImg.Of(s.Project.GetDocument("hero.field_walk"), 5)), Key(DocImg.Of(back.GetDocument("hero.field_walk"), 5)));
    }

    // ---------- shipped templates ----------

    [Fact]
    public void EveryShippedTemplateReadsAndMatchesTheSchemaEnumsAndTheSpecFrameCounts()
    {
        foreach (var a in Animations.All)
        {
            var types = a.Name == "mob_move" ? new[] { "quadruped", "bird", "blob", "object" } : a.Name.StartsWith("battle") ? new[] { "humanoid", "quadruped", "bird", "blob", "object" } : new[] { "humanoid" };
            foreach (var t in types)
            {
                if (t != "humanoid" && a.Name is "battle_skill" or "battle_defend") continue;
                var m = MotionLibrary.Template(a.Name, t); Assert.Equal(a.Frames, m.FrameCount); Assert.Equal(a.Loop, m.Loop); Assert.Equal(a.HoldLast, m.HoldLast ?? false);
                foreach (var f in m.Facings.Values.SelectMany(x => x)) Assert.InRange(f.Ms, 60, 200);
                foreach (var kv in m.Facings) Assert.True(kv.Key == "default" || Facing.All.Contains(kv.Key));
            }
        }
        Assert.Throws<CommandException>(() => MotionLibrary.Template("battle_skill", "bird"));
    }

    // ---------- GIF ----------

    [Fact]
    public void AnAnimationExportsAsAGifOfItsTag()
    {
        using var s = Hero(); s.Execute(new AnimateCommand("hero", ["field_walk"], ["e"]));
        var d = s.Project.GetDocument("hero.field_walk"); var frames = Enumerable.Range(0, d.FrameCount).Select(f => Compositor.Render(d, f, s.Project.Theme, null, s.Project)).ToList();
        var gif = GifWriter.Write(48, 48, frames, d.Def.Frames.Select(f => f.Ms).ToList());
        Assert.Equal("GIF89a", System.Text.Encoding.ASCII.GetString(gif, 0, 6)); Assert.True(gif.Length > 500);
        int images = 0; for (int i = 0; i < gif.Length; i++) if (gif[i] == 0x2C) images++; Assert.True(images >= 4);
    }
}

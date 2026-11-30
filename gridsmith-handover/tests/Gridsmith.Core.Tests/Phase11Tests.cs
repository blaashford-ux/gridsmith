using Gridsmith.Core.Api;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

/// <summary>The commands and tools behind the body, rig, piece, character, animation and portrait windows: whatever the windows can change, Claude can change too.</summary>
public class Phase11Tests
{
    private static ProjectSession Session() => ProjectSession.CreateNew(TestSupport.TempDir("p11"), TestSupport.NewProject("megadrive"));

    private static ProjectSession WithGuardBody()
    {
        var s = Session(); s.Execute(new SaveBodyCommand("guard", BodyLibrary.Copy(BodyLibrary.Get(s.Project, "male"), "guard"))); return s;
    }

    // ---------- bodies ----------

    [Fact]
    public void PaintingABodyChangesPixelsPartsAndAnchorsAndUndoes()
    {
        var s = WithGuardBody(); var b = BodyLibrary.Get(s.Project, "guard"); char ink = b.File.Palette.Keys.First()[0];
        var before = b.Render(s.Project.Theme, "s");
        Assert.Null(before[0, 0]);
        s.Execute(new EditBodyCommand("guard", new BodyEdit("s", Pixels: [(0, 0, ink, null)], Anchors: new() { ["head"] = [7, 4] })));
        var now = BodyLibrary.Get(s.Project, "guard"); var after = now.Render(s.Project.Theme, "s");
        Assert.NotNull(after[0, 0]); Assert.NotEqual('\0', after.PartAt(0, 0));                    // a new pixel joins the nearest part, so the body stays consistent
        Assert.Equal(7, now.AnchorOf("head", "s")![0]); Assert.Empty(now.Problems());
        s.Execute(new EditBodyCommand("guard", new BodyEdit("s", Pixels: [(0, 0, '.', null)])));
        Assert.Null(BodyLibrary.Get(s.Project, "guard").Render(s.Project.Theme, "s")[0, 0]);
        s.Undo(); Assert.NotNull(BodyLibrary.Get(s.Project, "guard").Render(s.Project.Theme, "s")[0, 0]);
        s.Undo(); Assert.Null(BodyLibrary.Get(s.Project, "guard").Render(s.Project.Theme, "s")[0, 0]); Assert.NotEqual(7, BodyLibrary.Get(s.Project, "guard").AnchorOf("head", "s")![0]);
    }

    [Fact]
    public void PartPaintingMovesAPixelToAnotherPart()
    {
        var s = WithGuardBody(); var b = BodyLibrary.Get(s.Project, "guard"); var img = b.Render(s.Project.Theme, "s");
        var (x, y) = Enumerable.Range(0, b.H).SelectMany(yy => Enumerable.Range(0, b.W).Select(xx => (xx, yy))).First(p => img.PartAt(p.xx, p.yy) == b.PartKey("torso"));
        s.Execute(new EditBodyCommand("guard", new BodyEdit("s", Parts: [(x, y, b.PartKey("head"))])));
        Assert.Equal(b.PartKey("head"), BodyLibrary.Get(s.Project, "guard").Render(s.Project.Theme, "s").PartAt(x, y));
    }

    [Fact]
    public void BodyEditsAreRefusedWhereTheyWouldBreakTheBody()
    {
        var s = WithGuardBody();
        Assert.Contains("read-only", Assert.Throws<CommandException>(() => s.Execute(new EditBodyCommand("male", new BodyEdit("s", Anchors: new() { ["head"] = [1, 1] })))).Message);
        Assert.Contains("outside", Assert.Throws<CommandException>(() => s.Execute(new EditBodyCommand("guard", new BodyEdit("s", Pixels: [(99, 0, 'a', null)])))).Message);
        Assert.Contains("palette", Assert.Throws<CommandException>(() => s.Execute(new EditBodyCommand("guard", new BodyEdit("s", Pixels: [(0, 0, '~', null)])))).Message);
        Assert.Contains("no drawn", Assert.Throws<CommandException>(() => s.Execute(new EditBodyCommand("guard", new BodyEdit("sw", Anchors: new() { ["head"] = [1, 1] })))).Message);
        Assert.Contains("not a part", Assert.Throws<CommandException>(() => s.Execute(new EditBodyCommand("guard", new BodyEdit("s", Parts: [(1, 1, '~')])))).Message);
    }

    // ---------- pieces ----------

    [Fact]
    public void ASpecificPieceSettingCanBeChangedAndUndone()
    {
        var s = Session(); s.Execute(StarterPieces.Create(s.Project, "sword"));
        s.Execute(new EditPieceCommand("sword", new PieceEdit(Name: "Old sword", GripPoint: [2, 9], GripAngles: new() { ["e"] = -40, ["w"] = 40 }, Hides: ["hair"], Bodies: ["male"], Roles: new() { ["blade"] = new PieceRole { Swatch = "metal", Levels = 2 } })));
        var p = s.Project.Pieces["sword"];
        Assert.Equal("Old sword", p.Name); Assert.Equal([2, 9], p.Grip!.Point); Assert.Equal(-40, p.Grip.Angles!["e"]); Assert.Equal(["hair"], p.Hides); Assert.Equal(["male"], p.Bodies); Assert.Equal(2, p.Roles["blade"].Levels);
        s.Undo(); Assert.NotEqual("Old sword", s.Project.Pieces["sword"].Name); Assert.Null(s.Project.Pieces["sword"].Hides);
    }

    [Fact]
    public void PieceSettingsThatDoNotMakeSenseAreRefused()
    {
        var s = Session(); s.Execute(StarterPieces.Create(s.Project, "sword"));
        Assert.Contains("does not exist", Assert.Throws<CommandException>(() => s.Execute(new EditPieceCommand("nope", new PieceEdit()))).Message);
        Assert.Contains("bodies", Assert.Throws<CommandException>(() => s.Execute(new EditPieceCommand("sword", new PieceEdit(Bodies: ["ghost"])))).Message);
        Assert.Contains("hides", Assert.Throws<CommandException>(() => s.Execute(new EditPieceCommand("sword", new PieceEdit(Hides: ["elbow"])))).Message);
        Assert.Contains("gripPoint", Assert.Throws<CommandException>(() => s.Execute(new EditPieceCommand("sword", new PieceEdit(GripPoint: [1])))).Message);
        Assert.Contains("not in the theme", Assert.Throws<CommandException>(() => s.Execute(new EditPieceCommand("sword", new PieceEdit(Roles: new() { ["x"] = new PieceRole { Colors = ["nosuch.1"] } })))).Message);
    }

    [Fact]
    public void APieceCanGetPortraitArtAndABackLayerLater()
    {
        var s = Session(); s.Execute(StarterPieces.Create(s.Project, "trousers"));
        Assert.Null(s.Project.Pieces["trousers"].Portrait?.Image);
        Assert.Contains("front", Assert.Throws<CommandException>(() => s.Execute(new AddPiecePortraitCommand("trousers", back: true))).Message);
        s.Execute(new AddPiecePortraitCommand("trousers"));
        var d = s.Project.Documents["trousers.portrait"]; Assert.Equal((96, 96), (d.Width, d.Height)); Assert.Equal("trousers.portrait", s.Project.Pieces["trousers"].Portrait!.Image);
        Assert.Contains("already", Assert.Throws<CommandException>(() => s.Execute(new AddPiecePortraitCommand("trousers"))).Message);
        s.Execute(new AddPiecePortraitCommand("trousers", back: true)); Assert.True(s.Project.Documents.ContainsKey("trousers.portrait.back"));
        s.Undo(); Assert.False(s.Project.Documents.ContainsKey("trousers.portrait.back")); s.Undo(); Assert.False(s.Project.Documents.ContainsKey("trousers.portrait"));
    }

    // ---------- rigs and directions ----------

    private static ProjectSession WithRiggedFigure()
    {
        var s = Session(); s.Execute(new CreateDocumentCommand("figure", "sprite", 16, 32));
        var pts = new List<Pt>(); void Box(int x0, int y0, int w, int h) { for (int y = y0; y < y0 + h; y++) for (int x = x0; x < x0 + w; x++) pts.Add(new Pt(x, y)); }
        Box(5, 2, 6, 6); Box(4, 8, 8, 9); Box(2, 8, 2, 8); Box(12, 8, 2, 8); Box(4, 17, 3, 11); Box(9, 17, 3, 11);
        s.Execute(new PaintCommand("figure", s.Project.Documents["figure"].Def.Layers[0].Id, 0, pts, s.Project.Theme.File.Colors[3].Id, "Pencil"));
        var (rig, _) = Rigging.Suggest(s.Project.Documents["figure"], "humanoid", "figure");
        s.Execute(new BatchCommand("rig", [new SaveRigCommand(rig), new SetSpriteInfoCommand("figure", x => x.Rig = rig.Id, "Set rig")]));
        return s;
    }

    [Fact]
    public void ARigCanBeDeletedAndTheSpriteLosesItsLink()
    {
        var s = WithRiggedFigure(); Assert.Equal("figure", s.Project.Documents["figure"].Def.Sprite!.Rig);
        s.Execute(new DeleteRigCommand("figure")); Assert.False(s.Project.Rigs.ContainsKey("figure")); Assert.Null(s.Project.Documents["figure"].Def.Sprite!.Rig);
        s.Undo(); Assert.True(s.Project.Rigs.ContainsKey("figure")); Assert.Equal("figure", s.Project.Documents["figure"].Def.Sprite!.Rig);
        Assert.Contains("does not exist", Assert.Throws<CommandException>(() => s.Execute(new DeleteRigCommand("nope"))).Message);
    }

    [Fact]
    public void ARiggedSpriteBecomesACharacterWithEightFacings()
    {
        var s = WithRiggedFigure(); var plan = DirectionBuilder.Make(s.Project, "figure", "male", null, null);
        s.Execute(new BatchCommand("Build directions", plan.Commands));
        Assert.True(s.Project.Characters.ContainsKey("figure")); var doc = s.Project.Documents["figure_facings"]; Assert.Equal(8, doc.FrameCount);
        Assert.Contains("neither", Assert.Throws<CommandException>(() => DirectionBuilder.Make(s.Project, "nothing", null, null, null)).Message);
        var bare = Session(); bare.Execute(new CreateDocumentCommand("plain", "sprite", 16, 32));
        Assert.Contains("no rig", Assert.Throws<CommandException>(() => DirectionBuilder.Make(bare.Project, "plain", null, null, null)).Message);
    }

    [Fact]
    public void BackLayersAndHideMasksCanBeAddedPaintedAndRemoved()
    {
        var w = new ToolWorld(); w.NewProject("megadrive");
        w.Call("create_piece", "{\"id\":\"cap\",\"from\":\"starter:short_hair\"}");
        var s = w.Host.Session!; var pf = s.Project.Pieces["cap"].Facings["s"];
        var r = w.Call("set_piece_layer", "{\"pieceId\":\"cap\",\"facing\":\"s\",\"layer\":\"hide\"}");
        Assert.Equal("cap.s.hide", pf.HideMask); Assert.True(s.Project.Documents.ContainsKey("cap.s.hide"));
        w.Call("set_piece_layer", "{\"pieceId\":\"cap\",\"facing\":\"s\",\"layer\":\"back\"}");
        Assert.Equal("cap.s.back", pf.BackImage);
        Assert.Contains("already has", w.Fail("set_piece_layer", "{\"pieceId\":\"cap\",\"facing\":\"s\",\"layer\":\"back\"}").Message);
        string ink = s.Project.Theme.File.Colors[0].Id;
        w.Call("draw", "{\"documentId\":\"piece:cap:s.back\",\"layer\":\"art\",\"frame\":0,\"ops\":[{\"op\":\"rect\",\"rect\":[0,0,2,2],\"color\":\"" + ink + "\",\"fill\":true}]}");
        Assert.NotNull(s.Project.Documents["cap.s.back"]);
        s.Undo(); s.Undo(); s.Undo(); Assert.Null(s.Project.Pieces["cap"].Facings["s"].BackImage);
        s.Redo(); s.Redo(); s.Redo(); Assert.Equal("cap.s.back", s.Project.Pieces["cap"].Facings["s"].BackImage);
        w.Call("set_piece_layer", "{\"pieceId\":\"cap\",\"facing\":\"s\",\"layer\":\"back\",\"remove\":true}");
        Assert.False(s.Project.Documents.ContainsKey("cap.s.back")); Assert.Null(s.Project.Pieces["cap"].Facings["s"].BackImage);
        Assert.Equal("invalid_argument", w.Fail("set_piece_layer", "{\"pieceId\":\"cap\",\"facing\":\"s\",\"layer\":\"banana\"}").Code);
        Assert.Equal("invalid_argument", w.Fail("set_piece_layer", "{\"pieceId\":\"cap\",\"facing\":\"s\",\"layer\":\"back\",\"remove\":true}").Code);
        Assert.Equal("invalid_argument", w.Fail("set_piece_layer", "{\"pieceId\":\"cap\",\"facing\":\"sw\",\"layer\":\"back\"}").Code);
    }

    [Fact]
    public void BodiesPiecesAndCharactersCanBeRenamedWithEverythingThatNamesThem()
    {
        var w = new ToolWorld(); w.NewProject("megadrive"); var s = w.Host.Session!; var p = s.Project;
        w.Call("create_body", "{\"id\":\"guard\",\"from\":\"male\"}");
        foreach (var sp in new[] { "short_hair", "sword" }) s.Execute(StarterPieces.Create(p, sp, sp));
        s.Execute(new EditPieceCommand("short_hair", new PieceEdit(Bodies: ["guard"])));
        s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "hero", Kind = "player", Body = "guard", HasWeapon = true, Pieces = ["short_hair", "sword"] }));
        s.Execute(new AnimateCommand("hero", ["field_idle"]));
        s.Execute(new SetPieceLayerCommand("short_hair", "s", "back"));

        s.Execute(new SaveMotionCommand(new MotionFile { Id = "hero.field_idle", Animation = "field_idle", Facings = new() { ["default"] = [new MotionFrame()] } }));
        w.Call("rename_character_asset", "{\"kind\":\"body\",\"id\":\"guard\",\"newId\":\"knight\"}");
        Assert.True(p.Bodies.ContainsKey("knight")); Assert.Equal("knight", p.Characters["hero"].Body); Assert.Contains("knight", p.Pieces["short_hair"].Bodies!);
        w.Call("rename_character_asset", "{\"kind\":\"piece\",\"id\":\"short_hair\",\"newId\":\"crop\"}");
        var crop = p.Pieces["crop"]; Assert.False(p.Pieces.ContainsKey("short_hair")); Assert.Contains("crop", p.Characters["hero"].Pieces);
        Assert.Equal("crop.s", crop.Facings["s"].Image); Assert.Equal("crop.s.back", crop.Facings["s"].BackImage); Assert.Equal("crop.portrait", crop.Portrait!.Image);
        Assert.True(p.Documents.ContainsKey("crop.s.back")); Assert.Equal("crop.s", p.Documents["crop.s"].Id); Assert.False(p.Documents.ContainsKey("short_hair.s"));
        w.Call("rename_character_asset", "{\"kind\":\"character\",\"id\":\"hero\",\"newId\":\"knight_a\"}");
        Assert.True(p.Documents.ContainsKey("knight_a.field_idle")); Assert.True(p.Motions.ContainsKey("knight_a.field_idle")); Assert.Equal("knight_a.field_idle", p.Motions["knight_a.field_idle"].Id);
        Assert.NotNull(CharacterRenderer.Render(p, p.Characters["knight_a"], "s"));
        for (int i = 0; i < 3; i++) Assert.True(s.Undo());
        Assert.True(p.Bodies.ContainsKey("guard") && p.Characters.ContainsKey("hero") && p.Pieces.ContainsKey("short_hair") && p.Documents.ContainsKey("short_hair.s.back") && p.Motions.ContainsKey("hero.field_idle") && p.Documents.ContainsKey("hero.field_idle"));
        Assert.Equal("short_hair.portrait", p.Pieces["short_hair"].Portrait!.Image);
        Assert.Contains("built-in", Assert.Throws<CommandException>(() => s.Execute(new RenameCharacterAssetCommand(CharacterAssetKind.Body, "male", "man"))).Message);
        Assert.Contains("already used", Assert.Throws<CommandException>(() => s.Execute(new RenameCharacterAssetCommand(CharacterAssetKind.Piece, "sword", "short_hair"))).Message);
        Assert.Contains("already used", Assert.Throws<CommandException>(() => s.Execute(new RenameCharacterAssetCommand(CharacterAssetKind.Body, "guard", "female"))).Message);
    }

    // ---------- the tools ----------

    [Fact]
    public void TheToolsDoWhatTheWindowsDo()
    {
        var w = new ToolWorld(); w.NewProject("megadrive");
        w.Call("create_piece", "{\"id\":\"sabre\",\"from\":\"starter:sword\"}");
        var r = w.Call("set_piece", "{\"pieceId\":\"sabre\",\"name\":\"Sabre\",\"gripPoint\":[2,8],\"gripAngles\":{\"e\":-30},\"hides\":[\"hair\"],\"roles\":{\"blade\":{\"swatch\":\"metal\",\"levels\":3}}}");
        Assert.Equal("Sabre", r.Data["data"]?["name"]?.GetValue<string>() ?? r.Data["name"]?.GetValue<string>());
        Assert.Equal(3, w.Host.Session!.Project.Pieces["sabre"].Roles["blade"].Levels);
        w.Call("create_body", "{\"id\":\"guard\",\"from\":\"male\"}");
        var e = w.Call("edit_body", "{\"bodyId\":\"guard\",\"facing\":\"s\",\"anchors\":{\"head\":[7,4]}}");
        Assert.Empty(e.Data["data"]?["problems"]?.AsArray() ?? e.Data["problems"]!.AsArray()); Assert.NotEmpty(e.Images);
        w.Call("add_piece_portrait", "{\"pieceId\":\"sabre\"}"); Assert.True(w.Host.Session.Project.Documents.ContainsKey("sabre.portrait"));
        w.Call("delete_character_asset", "{\"kind\":\"piece\",\"id\":\"sabre\"}"); Assert.False(w.Host.Session.Project.Pieces.ContainsKey("sabre"));
        w.Call("delete_character_asset", "{\"kind\":\"body\",\"id\":\"guard\"}"); Assert.False(w.Host.Session.Project.Bodies.ContainsKey("guard"));
    }

    [Fact]
    public void TheToolsSayWhyWhenTheyRefuse()
    {
        var w = new ToolWorld(); w.NewProject("megadrive");
        Assert.Equal("invalid_argument", w.Fail("edit_body", "{\"bodyId\":\"male\",\"facing\":\"s\",\"anchors\":{\"head\":[1,1]}}").Code);
        Assert.Equal("invalid_argument", w.Fail("edit_body", "{\"bodyId\":\"male\",\"facing\":\"sw\",\"anchors\":{\"head\":[1,1]}}").Code);
        Assert.Equal("invalid_argument", w.Fail("edit_body", "{\"bodyId\":\"male\",\"facing\":\"s\"}").Code);
        Assert.Equal("invalid_argument", w.Fail("delete_character_asset", "{\"kind\":\"body\",\"id\":\"male\"}").Code);
        Assert.Equal("invalid_argument", w.Fail("delete_character_asset", "{\"kind\":\"banana\",\"id\":\"x\"}").Code);
        Assert.Equal("not_found", w.Fail("set_piece", "{\"pieceId\":\"nope\",\"hides\":[\"elbow\"]}").Code);
    }
}

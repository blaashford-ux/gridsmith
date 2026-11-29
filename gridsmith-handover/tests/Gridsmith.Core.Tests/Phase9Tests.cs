using System.Diagnostics;
using System.Text.Json.Nodes;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Export;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

public class Phase9Tests
{
    private static string Key(Img i) => string.Join(",", i.C.Select(c => c ?? "-"));

    [Fact]
    public void TheBaseBustsHaveSixExpressionsAndShareOneHead()
    {
        var f = BustLibrary.File; Assert.Equal(["neutral", "happy", "sad", "angry", "surprised", "embarrassed"], f.Expressions); Assert.Equal([96, 96], f.Size);
        var p = TestSupport.NewProject(); var m = PortraitRender.Body(p, "male"); var w = PortraitRender.Body(p, "female");
        // above the shoulders the two busts have the same head, so hair drawn once fits both
        for (int y = 0; y < 56; y++) for (int x = 0; x < 96; x++) Assert.Equal(m.Opaque(x, y), w.Opaque(x, y));
        Assert.NotEqual(Key(m), Key(w)); // but the shoulders differ
        // each expression changes only the face, and each differs from the others
        foreach (var bust in BustLibrary.Ids)
        {
            var seen = new HashSet<string>();
            foreach (var e in f.Expressions) { var face = PortraitRender.Expression(p, bust, e); Assert.InRange(face.Count, 30, 600); Assert.True(seen.Add(Key(face)), $"{bust} {e} duplicates another expression"); var bb = face.Bounds()!.Value; Assert.True(bb.Y0 >= 20 && bb.Y1 <= 64, $"{bust} {e} draws outside the face ({bb.Y0}..{bb.Y1})"); }
        }
        Assert.Throws<CommandException>(() => PortraitRender.Expression(p, "male", "smug"));
    }

    private static ProjectSession Session(string theme = "megadrive")
    {
        var s = ProjectSession.CreateNew(TestSupport.TempDir("p9"), TestSupport.NewProject(theme));
        foreach (var id in new[] { "short_hair", "tunic", "trousers", "sword" }) s.Execute(StarterPieces.Create(s.Project, id));
        s.Execute(new FitPieceCommand("tunic", "female")); s.Execute(new FitPieceCommand("trousers", "female"));
        return s;
    }

    [Fact]
    public void APortraitIsLayeredAndTheSameItemIdGivesTheSameHairOnBothBusts()
    {
        using var s = Session(); var p = s.Project;
        Assert.NotNull(p.Pieces["short_hair"].Portrait!.Image); Assert.Null(p.Pieces["sword"].Portrait);
        var cm = new CharacterFile { Id = "m", Body = "male", Pieces = ["short_hair", "tunic"] }; var cf = new CharacterFile { Id = "f", Body = "female", Pieces = ["short_hair", "tunic"] };
        var lm = PortraitRender.Layers(p, cm, "neutral"); var lf = PortraitRender.Layers(p, cf, "neutral");
        Assert.Equal(["body", "expression", "short_hair", "tunic"], lm.Select(l => l.Name).ToArray());
        Assert.Equal(Key(lm.Single(l => l.Name == "short_hair").Image), Key(lf.Single(l => l.Name == "short_hair").Image)); // the hair is drawn once
        var img = PortraitRender.Render(p, cm, "neutral"); Assert.InRange(img.Count, 2500, 7000); var bb = img.Bounds()!.Value; Assert.Equal(95, bb.Y1);
        // hair is over the face layer, behind-the-shoulders hair is under the body
        var longHair = new PieceFile { Id = "bob", Slot = "hair", Kind = "rigid", Facings = { ["s"] = new PieceFacing { Image = "", Anchor = [8, 2] } } };
        var back = new Img(96, 96); back.Set(48, 80, "hair.2"); var front = new Img(96, 96); front.Set(48, 20, "hair.3");
        s.Execute(new CreatePieceCommand(longHair, [24, 24], null, new Dictionary<string, Img> { ["portrait"] = front, ["portrait.back"] = back }));
        var order = PortraitRender.Layers(p, new CharacterFile { Id = "x", Body = "male", Pieces = ["bob"] }, "neutral").Select(l => (l.Name, l.Order)).ToList(); Assert.Contains(("bob.back", -20), order); Assert.Contains(("bob", 20), order);
        var ws = new List<string>(); PortraitRender.Render(p, new CharacterFile { Id = "y", Body = "male", Pieces = ["sword"] }, "happy", ws); Assert.Contains(ws, x => x.Contains("no portrait art"));
        Assert.Empty(PortraitChecks.Check(p, cm).Where(x => x.Contains("nothing") || x.Contains("edge")));
    }

    [Fact]
    public void ExpressionsSwapTheFaceOnlyAndSwatchesRecolourHairSkinAndClothingTogetherWithTheSprite()
    {
        using var s = Session(); var p = s.Project; var c = new CharacterFile { Id = "m", Body = "male", Pieces = ["short_hair", "tunic"] };
        var a = PortraitRender.Render(p, c, "neutral"); var b = PortraitRender.Render(p, c, "angry");
        int diff = 0, outside = 0; for (int i = 0; i < a.C.Length; i++) if (a.C[i] != b.C[i]) { diff++; int y = i / 96; if (y < 20 || y > 64) outside++; }
        Assert.InRange(diff, 10, 800); Assert.Equal(0, outside);
        // the same swatch recolours the portrait and the sprite
        var red = new CharacterFile { Id = "m", Body = "male", Pieces = ["short_hair"], Swatches = new() { ["hair"] = "red", ["skin"] = "purple" } };
        var pr = PortraitRender.Render(p, red, "neutral"); var sp = CharacterRenderer.Render(p, red, "s");
        Assert.Contains(pr.C, col => col != null && col.StartsWith("red.")); Assert.Contains(sp.C, col => col != null && col.StartsWith("red."));
        for (int i = 0; i < pr.C.Length; i++) Assert.False(pr.ShadeAt(p.Theme, i % 96, i / 96) is { Material: "hair" or "skin" }, "an unswapped hair or skin pixel is left in the portrait");
    }

    [Fact]
    public void ADefaultExpressionIsSavedWithTheCharacter()
    {
        using var s = Session(); s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "m", Body = "male", Pieces = ["short_hair"], Expression = "happy" }));
        s.Save(); Assert.Equal("happy", Project.LoadFolder(s.Folder).Characters["m"].Expression);
        // a portrait piece's own art round trips with the project
        Assert.True(Project.FilesEqual(s.Project.Serialize(), Project.LoadFolder(s.Folder).Serialize(), out var d), d);
        Assert.Contains("pieces/short_hair.portrait.doc.json", s.Project.Serialize().Keys);
        Assert.NotNull(s.Project.Pieces["short_hair"].Portrait!.Swap!["hair"]); Assert.Equal(4, s.Project.Pieces["short_hair"].Portrait!.Swap!["hair"].Count);
    }

    private static JsonObject Json(string root, string rel) => JsonNode.Parse(File.ReadAllBytes(Path.Combine(root, rel)))!.AsObject();

    [Fact]
    public void PortraitsPublishAsBodyExpressionAndItemSheetsInTheSharedKeyColours()
    {
        using var s = LayeredCharacterTests.Town(); PackPublisher.Publish(s, ["villager_m", "villager_f"]);
        string root = PackPublisher.PackRoot(s.Project.Info.GameFolder!); var assets = Json(root, "pack.json")["assets"]!.AsArray().ToDictionary(a => a!["id"]!.GetValue<string>(), a => a!.AsObject());
        foreach (var id in new[] { "portrait_body_male", "portrait_body_female", "portrait_expression_male", "portrait_expression_female", "portrait_short_hair", "portrait_tunic" }) Assert.True(assets.ContainsKey(id), id);
        Assert.DoesNotContain("portrait_trousers", assets.Keys); Assert.DoesNotContain("portrait_sword", assets.Keys); // no portrait art, so none exported
        var ex = assets["portrait_expression_male"]; Assert.Equal("portrait", ex["type"]!.GetValue<string>()); Assert.Equal([96, 96], ex["frame"]!.AsArray().Select(x => x!.GetValue<int>()).ToArray());
        Assert.Equal(["neutral", "happy", "sad", "angry", "surprised", "embarrassed"], ex["expressions"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray());
        var data = Json(root, ex["sheet"]!["data"]!.GetValue<string>()); Assert.Equal(6, data["frames"]!.AsArray().Count);
        Assert.Equal(["neutral", "happy", "sad", "angry", "surprised", "embarrassed"], data["meta"]!["frameTags"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToArray());
        var (w, h, px) = Png.ReadRgba(File.ReadAllBytes(Path.Combine(root, assets["portrait_body_male"]["sheet"]!["image"]!.GetValue<string>()))); Assert.Equal((96, 96), (w, h));
        var seen = new HashSet<int>(); for (int i = 0; i < px.Length; i += 4) if (px[i + 3] != 0) seen.Add(px[i] << 16 | px[i + 1] << 8 | px[i + 2]);
        foreach (var k in SwapRoles.Keys("skin")) Assert.Contains(Convert.ToInt32(k[1..], 16), seen);
        foreach (var skin in s.Project.Theme.File.Ramps["skin"]) { var c = s.Project.Theme.Resolve(skin); Assert.DoesNotContain(c.R << 16 | c.G << 8 | c.B, seen); }
        Assert.Contains("hair", assets["portrait_short_hair"]["swapRoles"]!.AsArray().Select(x => x!.GetValue<string>())); Assert.Equal("hair", assets["portrait_short_hair"]["slot"]!.GetValue<string>());
        Assert.Null(assets["portrait_short_hair"]["sheet"]!["back"]); // short hair has nothing behind the shoulders, so no back sheet
    }

    private static (string Out, int Code) Node(string workDir, params string[] args)
    {
        var psi = new ProcessStartInfo("node", string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))) { WorkingDirectory = workDir, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!; string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        if (!p.WaitForExit(180000)) { p.Kill(); throw new TimeoutException("node did not finish: " + o); }
        return (o, p.ExitCode);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(12)]
    public void ARandomCharacterShowsAMatchingPortraitAndSpriteInPhaserAndItsExpressionSwaps(int seed)
    {
        using var s = LayeredCharacterTests.Town(); PackPublisher.Publish(s, ["villager_m", "villager_f"]); string root = PackPublisher.PackRoot(s.Project.Info.GameFolder!);
        var (o, code) = Node(Path.Combine(TestSupport.RepoRoot, "loader"), "test/run-phaser.mjs", "--mode", "portrait", "--kind", "townsfolk", "--seed", seed.ToString(), "--pack", root);
        Assert.True(code == 0, "Phaser run failed: " + o);
        var res = JsonNode.Parse(o.Split('\n').Last(l => l.TrimStart().StartsWith("{")))!; Assert.True(res["ok"]!.GetValue<bool>(), o); var pt = res["portrait"]!;
        var spec = RandomCharacters.Generate(s.Project.CharacterRules!, "townsfolk", seed); Assert.Equal(spec.Body, pt["spec"]!["body"]!.GetValue<string>());
        Assert.Equal(6, pt["expressions"]!.AsArray().Count); Assert.True(pt["faceDiff"]!.GetValue<int>() > 20); Assert.Equal(0, pt["keyLeft"]!.GetValue<int>());
        Assert.Equal([96, 96], pt["size"]!.AsArray().Select(x => x!.GetValue<int>()).ToArray());
        // skin shows in both; hair shows in both exactly when the character has hair
        Assert.True(pt["portraitSkin"]!.GetValue<int>() > 0 && pt["spriteSkin"]!.GetValue<int>() > 0); Assert.True(pt["spriteMain"]!.GetValue<int>() > 0); // the red tunic is baked in the portrait, so only the sprite shows clothing swatch pixels
        Assert.Equal(spec.Items["hair"] != null, pt["portraitHair"]!.GetValue<int>() > 0); Assert.Equal(spec.Items["hair"] != null, pt["spriteHair"]!.GetValue<int>() > 0);
        Console.WriteLine("Phaser: " + o.Trim());
    }
}

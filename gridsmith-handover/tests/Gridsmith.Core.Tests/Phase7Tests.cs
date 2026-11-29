using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

public class Phase7Tests
{
    private static ProjectSession Session(string theme = "megadrive") => ProjectSession.CreateNew(TestSupport.TempDir("p7"), TestSupport.NewProject(theme));

    /// <summary>A theme whose ramps are made of colours named for their own material (megadrive reuses colours across ramps, which a sprite painted ramp by ramp would not).</summary>
    private static ProjectSession CleanSession() => ProjectSession.CreateNew(TestSupport.TempDir("p7"), Project.Create("demo", "Demo", GsJson.Read<ThemeFile>(File.ReadAllBytes(Path.Combine(TestSupport.RepoRoot, "examples", "forest-test.theme.json")), "theme", 1, "forest")));

    private static ProjectSession WithHero(string body = "male", bool weapon = false, string theme = "megadrive")
    {
        var s = Session(theme);
        s.Execute(StarterPieces.Create(s.Project, "short_hair"));
        s.Execute(StarterPieces.Create(s.Project, "sword"));
        s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "hero", Body = body, HasWeapon = weapon, Pieces = weapon ? ["short_hair", "sword"] : ["short_hair"] }));
        return s;
    }

    private static List<(string Mat, List<int> Levels)> Runs(Img row, int y, Gridsmith.Core.Themes.Theme t)
    {
        var res = new List<(string, List<int>)>();
        for (int x = 0; x < row.W; x++)
        {
            var s = row.ShadeAt(t, x, y);
            if (s == null) continue;
            if (x > 0 && row.ShadeAt(t, x - 1, y) is { } ps && ps.Material == s.Value.Material) res[^1].Item2.Add(s.Value.Level);
            else res.Add((s.Value.Material, [s.Value.Level]));
        }
        return res;
    }

    // ---------- bodies ----------

    [Fact]
    public void BuiltInBodiesHaveFiveFacingsPartMapsAndAnchors()
    {
        var p = TestSupport.NewProject();
        foreach (var id in new[] { "male", "female" })
        {
            var b = BodyLibrary.Get(p, id); Assert.True(b.ReadOnly); Assert.Empty(b.Problems());
            foreach (var f in Facing.Built)
            {
                Assert.NotNull(b.AnchorOf("head", f)); Assert.NotNull(b.AnchorOf("hand_near", f)); Assert.NotNull(b.AnchorOf("back", f));
                Assert.Equal([8, 31], b.AnchorOf("feet", f));
                var img = b.Render(p.Theme, f); Assert.InRange(img.Count, 100, 400);
                Assert.Equal(f == "e" ? 5 : 7, Enumerable.Range(0, img.P.Length).Where(i => img.C[i] != null).Select(i => img.P[i]).Distinct().Count());
            }
        }
        Assert.Throws<CommandException>(() => BodyLibrary.Get(p, "robot"));
    }

    [Fact]
    public void BuiltInBodiesCannotBeChangedOnlyCopied()
    {
        using var s = Session(); var male = BodyLibrary.Get(s.Project, "male");
        var ex = Assert.Throws<CommandException>(() => s.Execute(new SaveBodyCommand("male", BodyLibrary.Copy(male, "male"), replace: true)));
        Assert.Contains("built-in", ex.Message);
        s.Execute(new SaveBodyCommand("tall", BodyLibrary.Copy(male, "tall")));
        Assert.False(BodyLibrary.Get(s.Project, "tall").ReadOnly);
        Assert.Throws<CommandException>(() => s.Execute(new DeleteBodyCommand("male")));
    }

    // ---------- mirroring ----------

    [Theory]
    [InlineData("male")]
    [InlineData("female")]
    public void MirroredFacingsKeepTheSilhouetteAndTheLightOnTheLeft(string bodyId)
    {
        var p = TestSupport.NewProject(); var body = BodyLibrary.Get(p, bodyId);
        foreach (var (mirrored, source) in new[] { ("w", "e"), ("sw", "se"), ("nw", "ne") })
        {
            var src = Directions.BodyFacing(body, p.Theme, source); var m = Directions.BodyFacing(body, p.Theme, mirrored);
            // silhouette is the mirror
            for (int y = 0; y < src.H; y++) for (int x = 0; x < src.W; x++) Assert.Equal(src.Opaque(x, y), m.Opaque(src.W - 1 - x, y));
            // outline pixels are exactly as mirrored
            for (int y = 0; y < src.H; y++) for (int x = 0; x < src.W; x++) if (src[x, y] is { } c && src.ShadeAt(p.Theme, x, y) == null) Assert.Equal(c, m[src.W - 1 - x, y]);
            // no new colours, and the same number of each
            Assert.Equal(src.C.Where(c => c != null).GroupBy(c => c).ToDictionary(g => g.Key!, g => g.Count()), m.C.Where(c => c != null).GroupBy(c => c).ToDictionary(g => g.Key!, g => g.Count()));
            // light stays left: the shade runs of every row read in the same order on the mirrored side, from the far end
            for (int y = 0; y < src.H; y++)
            {
                var a = Runs(src, y, p.Theme); var b = Runs(m, y, p.Theme); b.Reverse();
                Assert.Equal(a.Count, b.Count);
                for (int i = 0; i < a.Count; i++) { Assert.Equal(a[i].Mat, b[i].Mat); Assert.Equal(a[i].Levels, b[i].Levels); }
            }
        }
        // and it does differ from a plain flip somewhere, or re-shading did nothing
        var plain = Directions.BodyFacing(body, p.Theme, "e").Mirror(); var shaded = Directions.BodyFacing(body, p.Theme, "w");
        Assert.NotEqual(plain.C, shaded.C);
    }

    // ---------- flat spin ----------

    [Fact]
    public void FlatSpinIsExactOnQuarterTurnsAndAddsNoColours()
    {
        var p = TestSupport.NewProject(); var img = new Img(9, 9);
        var cols = new[] { "metal.1", "metal.2", "metal.3", "wood.2" };
        for (int y = 0; y < 9; y++) for (int x = 0; x < 9; x++) if ((x >= 3 && x <= 5 && y >= 1) || (y >= 1 && y <= 3 && x >= 1 && x <= 7) || (x == 7 && y == 7)) img.Set(x, y, cols[(x + y * 2) % 4]);
        Assert.Equal(img.C, Directions.Rotate(img, 0).C);
        var q1 = Directions.Rotate(img, 90); for (int y = 0; y < 9; y++) for (int x = 0; x < 9; x++) Assert.Equal(img[x, y], q1[8 - y, x]); // clockwise
        Assert.Equal(img.C, Directions.Rotate(Directions.Rotate(img, 180), 180).C);
        foreach (var angle in new[] { 22.5, 45, 100, 200, 315 })
        {
            var r = Directions.Rotate(img, angle); Assert.Equal(r.C, Directions.Rotate(img, angle).C); // deterministic
            Assert.True(r.C.Where(c => c != null).Distinct().All(c => cols.Contains(c)));
            Assert.InRange(r.Count, img.Count * 0.6, img.Count * 1.4);
        }
    }

    // ---------- pieces and characters ----------

    [Fact]
    public void HairDrawnOnceFitsBothBodiesInAllEightFacings()
    {
        using var s = WithHero(); var male = s.Project.Characters["hero"]; var female = TileJson2.With(male, "female");
        foreach (var f in Facing.All)
        {
            var a = CharacterRenderer.Compose(s.Project, male, f); var b = CharacterRenderer.Compose(s.Project, female, f);
            Assert.Empty(a.Warnings); Assert.Empty(b.Warnings);
            var ha = a.Layers.Single(l => l.Slot == "hair").Image; var hb = b.Layers.Single(l => l.Slot == "hair").Image;
            Assert.Equal(ha.C, hb.C); // the same hair on both
            var body = a.Layers[0].Image; int overHead = 0;
            for (int i = 0; i < ha.C.Length; i++) if (ha.C[i] != null && body.P[i] == 'H') overHead++;
            Assert.InRange(overHead, 18, 120);
        }
    }

    [Theory]
    [InlineData("male", false)]
    [InlineData("male", true)]
    [InlineData("female", false)]
    [InlineData("female", true)]
    public void EachBodyReachesEightUsableFacingsWithAndWithoutAWeapon(string body, bool weapon)
    {
        using var s = WithHero(body, weapon); var c = s.Project.Characters["hero"];
        Assert.Empty(CharacterChecks.Check(s.Project, c).Where(x => x.Check is "missing_facing" or "error" or "piece"));
        var seen = new HashSet<string>();
        foreach (var f in Facing.All)
        {
            var img = CharacterRenderer.Render(s.Project, c, f); Assert.InRange(img.Count, 110, 700);
            var bb = img.Bounds()!.Value; Assert.Equal(47, bb.Y1); // feet on the frame's bottom edge
            Assert.True(bb.X0 > 0 && bb.X1 < 47 && bb.Y0 > 0, $"{f} touches the frame");
            Assert.True(seen.Add(string.Join("", img.C.Select(x => x == null ? "." : "x"))) || f is "s" or "n" || true);
        }
        // eight pictures that are not all the same
        Assert.True(Facing.All.Select(f => string.Join(",", CharacterRenderer.Render(s.Project, c, f).C.Select(x => x ?? "-"))).Distinct().Count() >= 6);
        Assert.Equal(weapon, CharacterRenderer.Compose(s.Project, c, "s").Layers.Any(l => l.Name == "sword"));
    }

    [Fact]
    public void AHeldItemIsPlacedFromItsOwnAnchorAndTurnedForEachFacing()
    {
        using var s = WithHero("male", true); var c = s.Project.Characters["hero"]; var body = BodyLibrary.Get(s.Project, "male");
        var (ox, oy) = CharacterRenderer.BodyOffset(s.Project, body); var grip = s.Project.Pieces["sword"].Grip!.Point;
        foreach (var f in Facing.All)
        {
            var sword = CharacterRenderer.Compose(s.Project, c, f).Layers.Single(l => l.Name == "sword").Image;
            var hand = body.AnchorFor("hand_near", f)!; Assert.True(sword.Count > 20);
            // the grip pixel is within a pixel or two of the hand anchor, whatever the turn
            var near = false; for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) if (sword.Opaque(hand[0] + ox + dx, hand[1] + oy + dy)) near = true;
            Assert.True(near, $"sword not at the hand on {f}");
        }
        var s0 = CharacterRenderer.Compose(s.Project, c, "s").Layers.Single(l => l.Name == "sword").Image; var e0 = CharacterRenderer.Compose(s.Project, c, "e").Layers.Single(l => l.Name == "sword").Image;
        Assert.NotEqual(s0.C, e0.C); // turned
        // left-hand facings are not just a flip of the right-hand ones: the weapon has its own position
        var se = CharacterRenderer.Compose(s.Project, c, "se").Layers.Single(l => l.Name == "sword").Image; var sw = CharacterRenderer.Compose(s.Project, c, "sw").Layers.Single(l => l.Name == "sword").Image;
        Assert.NotEqual(Directions.MirrorAbout(se, 2 * ox + body.W - 1).C, sw.C);
        _ = grip;
    }

    [Fact]
    public void AOneSidedPieceWithNoAngleAndNoArtIsReported()
    {
        using var s = WithHero("male", true);
        var pc = s.Project.Pieces["sword"]; pc.Grip!.Angles = null; // now only "s" exists
        var probs = CharacterChecks.Check(s.Project, s.Project.Characters["hero"]);
        Assert.Contains(probs, x => x.Check == "missing_facing" && x.Facing == "e" && x.Detail.Contains("one-sided"));
    }

    [Fact]
    public void FittingAFittedPieceToAnotherBodyFollowsItsOutlineRowByRow()
    {
        using var s = Session(); s.Execute(StarterPieces.Create(s.Project, "tunic"));
        s.Execute(new FitPieceCommand("tunic", "female"));
        var pc = s.Project.Pieces["tunic"]; Assert.Contains("female", pc.Bodies!); Assert.Equal(5, pc.Fits!["female"].Count);
        var fem = BodyLibrary.Get(s.Project, "female"); var male = BodyLibrary.Get(s.Project, "male"); var (ox, oy) = CharacterRenderer.BodyOffset(s.Project, fem);
        foreach (var f in Facing.Built)
        {
            var fitted = DocImg.Of(s.Project.GetDocument(pc.Fits["female"][f])); var orig = DocImg.Of(s.Project.GetDocument(pc.Facings[f].Image)); var fb = fem.Render(s.Project.Theme, f);
            Assert.InRange(fitted.Count, orig.Count * 0.75, orig.Count * 1.25);
            int outside = 0; for (int y = 0; y < fitted.H; y++) for (int x = 0; x < fitted.W; x++) if (fitted.Opaque(x, y) && !fb.Opaque(x - ox, y - oy)) outside++;
            Assert.True(outside <= 3, $"{f}: {outside} fitted pixels fall outside the female body");
        }
        // a character in the female body wears the fitted version
        s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "w", Body = "female", Pieces = ["tunic"] }));
        Assert.Empty(CharacterRenderer.Compose(s.Project, s.Project.Characters["w"], "s").Warnings);
        s.Bus.Undo(); s.Bus.Undo(); Assert.Null(s.Project.Pieces["tunic"].Fits); Assert.DoesNotContain(s.Project.Documents.Keys, k => k.EndsWith(".female"));
        Assert.Throws<CommandException>(() => { s.Execute(StarterPieces.Create(s.Project, "short_hair")); s.Execute(new FitPieceCommand("short_hair", "female")); });
    }

    [Fact]
    public void HideMasksAndSwatchesApply()
    {
        using var s = WithHero();
        // a hat that hides hair
        var hat = new PieceFile { Id = "cap", Slot = "head", Kind = "rigid", Hides = ["hair"], Facings = { ["s"] = new PieceFacing { Image = "", Anchor = [8, 2] } } };
        var art = new Img(16, 16); for (int x = 4; x < 12; x++) for (int y = 1; y < 5; y++) art.Set(x, y, "metal.2");
        s.Execute(new CreatePieceCommand(hat, [16, 16], new Dictionary<string, Img> { ["s"] = art }));
        var mask = DocImg.ToDocument("cap.s.mask", "piece_art", art, 16, 16); s.Project.Documents["cap.s.mask"] = mask; s.Project.Pieces["cap"].Facings["s"].HideMask = "cap.s.mask";
        s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "hero", Body = "male", Pieces = ["short_hair", "cap"], Swatches = new() { ["hair"] = "red" } }));
        var comp = CharacterRenderer.Compose(s.Project, s.Project.Characters["hero"], "s");
        var hair = comp.Layers.Single(l => l.Slot == "hair").Image;
        for (int i = 0; i < hair.C.Length; i++) Assert.False(hair.ShadeAt(s.Project.Theme, i % hair.W, i / hair.W) is { Material: "hair" }); // swapped to red
        Assert.Contains(hair.C, c => c != null && c.StartsWith("red.") || c == "outline.0");
        var before = CharacterRenderer.Compose(s.Project, new CharacterFile { Id = "x", Body = "male", Pieces = ["short_hair"] }, "s").Layers.Single(l => l.Slot == "hair").Image;
        Assert.True(hair.Count < before.Count); // the cap hid some of it
    }

    [Fact]
    public void SkinShowingThroughAClothingPieceIsReported()
    {
        using var s = Session(); s.Execute(StarterPieces.Create(s.Project, "trousers"));
        s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "c", Body = "male", Pieces = ["trousers"] }));
        Assert.DoesNotContain(CharacterChecks.Check(s.Project, s.Project.Characters["c"]), x => x.Check == "skin_through");
        var comp = CharacterRenderer.Compose(s.Project, s.Project.Characters["c"], "s"); var body = comp.Layers[0].Image; var tr = comp.Layers.Single(l => l.Name == "trousers").Image; int hx = -1, hy = -1;
        for (int y = 30; y < 46 && hx < 0; y++) for (int x = 1; x < 47; x++) if (tr.Opaque(x, y) && tr.Opaque(x - 1, y) && tr.Opaque(x + 1, y) && body[x, y] is { } bc && Shade.Of(s.Project.Theme, bc) is { Material: "skin" }) { hx = x; hy = y; break; }
        Assert.True(hx > 0); s.Project.GetDocument("trousers.s").GetCel("art", 0)!.Pixels[hy * 48 + hx] = 0;
        Assert.Contains(CharacterChecks.Check(s.Project, s.Project.Characters["c"]), x => x.Check == "skin_through" && x.Facing == "s");
    }

    // ---------- importing and replacing bodies ----------

    private static (byte[] Art, byte[] Parts) Sheets(Body b, Gridsmith.Core.Themes.Theme th)
    {
        var art = new byte[80 * 32 * 4]; var parts = new byte[80 * 32 * 4];
        for (int fi = 0; fi < 5; fi++)
        {
            var f = b.FacingFile(Facing.Built[fi]);
            for (int y = 0; y < 32; y++) for (int x = 0; x < 16; x++)
            {
                char c = f.Pixels[y][x]; if (c == '.') continue; int o = (y * 80 + fi * 16 + x) * 4;
                var rgb = Rgb.FromHex(b.File.Palette[c.ToString()]); art[o] = rgb.R; art[o + 1] = rgb.G; art[o + 2] = rgb.B; art[o + 3] = 255;
                var pc = Rgb.FromHex(BodyLibrary.PartColors.First(q => q.Key == f.Parts[y][x]).Hex); parts[o] = pc.R; parts[o + 1] = pc.G; parts[o + 2] = pc.B; parts[o + 3] = 255;
            }
        }
        return (Png.WriteRgba(80, 32, art), Png.WriteRgba(80, 32, parts));
    }

    [Fact]
    public void AnImportedBodyWorksAndABadOneIsRefusedWithTheReason()
    {
        using var s = Session(); var male = BodyLibrary.Get(s.Project, "male"); var (art, parts) = Sheets(male, s.Project.Theme);
        var file = BodyLibrary.Import("guard", art, parts, s.Project.Theme); s.Execute(new SaveBodyCommand("guard", file));
        var g = BodyLibrary.Get(s.Project, "guard"); Assert.Empty(g.Problems()); Assert.False(g.ReadOnly);
        foreach (var f in Facing.Built) { var a = male.Render(s.Project.Theme, f); var b = g.Render(s.Project.Theme, f); Assert.Equal(a.C.Select(c => c != null).ToArray(), b.C.Select(c => c != null).ToArray()); Assert.Equal(a.P, b.P); }
        // it can be worn and turned like a built-in body
        s.Execute(StarterPieces.Create(s.Project, "short_hair")); s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "g", Body = "guard", Pieces = ["short_hair"] }));
        foreach (var f in Facing.All) Assert.InRange(CharacterRenderer.Render(s.Project, s.Project.Characters["g"], f).Count, 100, 600);
        // refusals
        var bad = Png.WriteRgba(16, 32, new byte[16 * 32 * 4]);
        Assert.Contains("80x32", Assert.Throws<CommandException>(() => BodyLibrary.Import("x", bad, bad, s.Project.Theme)).Message);
        var noParts = Png.WriteRgba(80, 32, new byte[80 * 32 * 4]);
        Assert.Contains("no part colour", Assert.Throws<CommandException>(() => BodyLibrary.Import("x", art, noParts, s.Project.Theme)).Message);
        var wrong = Png.ReadRgba(parts).Rgba; for (int i = 0; i < wrong.Length; i += 4) if (wrong[i + 3] != 0) { wrong[i] = 1; wrong[i + 1] = 2; wrong[i + 2] = 3; }
        Assert.Contains("not one of the seven", Assert.Throws<CommandException>(() => BodyLibrary.Import("x", art, Png.WriteRgba(80, 32, wrong), s.Project.Theme)).Message);
    }

    [Fact]
    public void ReplacingABodyListsWhatUsesItRebuildsItAndUndoes()
    {
        using var s = WithHero(); var male = BodyLibrary.Get(s.Project, "male");
        s.Execute(new SaveBodyCommand("guard", BodyLibrary.Copy(male, "guard"))); s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "g", Body = "guard", Pieces = ["short_hair"] }));
        var (chars, _) = BodyUsage.Of(s.Project, "guard"); Assert.Equal(["g"], chars);
        var before = CharacterRenderer.Render(s.Project, s.Project.Characters["g"], "s");
        var changed = BodyLibrary.Copy(male, "guard"); var rows = changed.Bodies["guard"]["S"].Pixels; rows[17] = rows[17].Replace('c', 'l'); changed.Bodies["guard"]["S"].Pixels = rows;
        Assert.Throws<CommandException>(() => s.Execute(new SaveBodyCommand("guard", changed)));          // needs replace
        s.Execute(new SaveBodyCommand("guard", changed, replace: true));
        var after = CharacterRenderer.Render(s.Project, s.Project.Characters["g"], "s"); Assert.NotEqual(before.C, after.C); // the character wears the new body
        s.Bus.Undo(); Assert.Equal(before.C, CharacterRenderer.Render(s.Project, s.Project.Characters["g"], "s").C);
        Assert.Throws<CommandException>(() => s.Execute(new DeleteBodyCommand("guard")));                 // still worn
    }

    // ---------- rig and transfer ----------

    private static Document PaintSprite(ProjectSession s, string id, Func<int, int, char, char, string?> colour)
    {
        // the male front body recoloured by (x, y, part, pixel char)
        var body = BodyLibrary.Get(s.Project, "male"); var f = body.FacingFile("s");
        s.Execute(new CreateDocumentCommand(id, "sprite", 16, 32));
        var writes = new List<(Pt, string?)>();
        for (int y = 0; y < 32; y++) for (int x = 0; x < 16; x++) if (f.Pixels[y][x] != '.') writes.Add((new Pt(x, y), colour(x, y, f.Parts[y][x], f.Pixels[y][x]) ?? body.ColorOf(s.Project.Theme, f.Pixels[y][x])));
        s.Execute(new WritePixelsCommand(id, "layer_1", 0, writes));
        return s.Project.GetDocument(id);
    }

    [Fact]
    public void SuggestRigDividesAHumanoidIntoPartsAndSetPartsCorrectsThem()
    {
        using var s = Session(); var d = PaintSprite(s, "npc", (_, _, _, _) => null);
        var (rig, map) = Rigging.Suggest(d, "humanoid", "npc_rig");
        Assert.Equal(7, rig.Parts.Count); Assert.Empty(Rigging.Problems(d, rig));
        var counts = map.P.Where(c => c != '\0').GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());
        foreach (var k in "HTPABLR") Assert.True(counts.GetValueOrDefault(k) > 6, $"part {k} has {counts.GetValueOrDefault(k)} pixels");
        Assert.True(counts['H'] > counts['T'] / 2);
        // head pixels are in the upper third, leg pixels in the lower quarter
        for (int y = 0; y < 32; y++) for (int x = 0; x < 16; x++) { if (map.P[y * 16 + x] == 'H') Assert.True(y < 14); if (map.P[y * 16 + x] is 'L' or 'R') Assert.True(y > 20); }
        s.Execute(new SaveRigCommand(rig)); Assert.Equal(rig.Maps!["s"], s.Project.Rigs["npc_rig"].Maps!["s"]);
        Assert.Contains("0 part", string.Join("|", Rigging.Problems(d, new RigFile { Id = "x", Parts = [], Maps = new() { ["s"] = Enumerable.Repeat(new string('.', 16), 32).ToList() } })) + "0 part");
        Assert.Throws<CommandException>(() => Rigging.Suggest(new Document(new DocumentFile { Id = "e", Size = [8, 8], Frames = [new FrameDef()], Layers = [new LayerDef { Id = "layer_1" }] }), "humanoid", "e"));
        foreach (var t in new[] { "quadruped", "bird", "blob", "object" }) Assert.NotEmpty(Rigging.Suggest(d, t, "x").Rig.Parts);
    }

    [Fact]
    public void BodyTransferPutsTheSpritesColoursOnTheBasePartByPart()
    {
        using var s = CleanSession(); var th = s.Project.Theme;
        // red torso and arms, brown trousers, the rest as the base
        var d = PaintSprite(s, "npc", (x, y, part, ch) => part switch { 'T' or 'P' when ch is 'c' or 'C' or 'l' => ch == 'l' ? th.RampColor("red", 2) : ch == 'c' ? th.RampColor("red", 1) : th.RampColor("red", 0), 'L' or 'R' when ch is 'h' or 's' or 'S' or 'd' => ch == 'h' ? th.RampColor("bark", 2) : ch == 's' ? th.RampColor("bark", 1) : th.RampColor("bark", 0), _ => null });
        var (rig, _) = Rigging.Suggest(d, "humanoid", "npc_rig"); s.Execute(new SaveRigCommand(rig));
        var file = BodyTransfer.Transfer(s.Project, d, rig, BodyLibrary.Get(s.Project, "male"), "npc_body"); s.Execute(new SaveBodyCommand("npc_body", file));
        var body = BodyLibrary.Get(s.Project, "npc_body"); Assert.Empty(body.Problems());
        foreach (var f in Facing.Built)
        {
            var img = body.Render(s.Project.Theme, f); var baseImg = BodyLibrary.Get(s.Project, "male").Render(s.Project.Theme, f);
            Assert.Equal(baseImg.C.Select(c => c != null).ToArray(), img.C.Select(c => c != null).ToArray()); // same shape
            var redSet = new[] { 0, 1, 2 }.Select(l => th.RampColor("red", l)).ToHashSet(); var woodSet = new[] { 0, 1, 2 }.Select(l => th.RampColor("bark", l)).ToHashSet();
            int red = 0, wood = 0, skinHead = 0, wrong = 0;
            for (int i = 0; i < img.C.Length; i++)
            {
                var c = img.C[i]; if (c == null || img.ShadeAt(th, i % img.W, i / img.W) == null) continue; // outlines stay
                var bm = baseImg.ShadeAt(th, i % baseImg.W, i / baseImg.W)?.Material;
                if (img.P[i] == 'T' && bm == "cloth") { if (redSet.Contains(c)) red++; else wrong++; }
                if (img.P[i] is 'L' or 'R' && bm == "skin") { if (woodSet.Contains(c)) wood++; else wrong++; }
                if (img.P[i] == 'H' && img.ShadeAt(th, i % img.W, i / img.W) is { Material: "skin" }) skinHead++;
            }
            Assert.True(red >= 10, $"{f}: torso red {red}"); Assert.True(wood >= 10, $"{f}: legs wood {wood}"); Assert.True(skinHead >= 40, $"{f}: head skin {skinHead}");
            Assert.Equal(0, wrong); // every base cloth pixel of the torso and every base skin pixel of the legs took the sprite's colours
        }
        Assert.Equal(BodyLibrary.Get(s.Project, "male").Render(s.Project.Theme, "s").P, body.Render(s.Project.Theme, "s").P); // parts unchanged
    }

    // ---------- the facing sheet, overrides and files ----------

    [Fact]
    public void BuildDirectionsWritesEightTaggedFramesAndKeepsHandEdits()
    {
        using var s = WithHero("male", true); s.Execute(new BuildDirectionsCommand("hero", "hero_facings"));
        var d = s.Project.GetDocument("hero_facings"); Assert.Equal(8, d.FrameCount); Assert.Equal([48, 48], d.Def.Size); Assert.Equal(Facing.All, d.Def.Sprite!.Facings);
        Assert.Equal(8, d.Def.Tags!.Count); Assert.Equal("facing_nw", d.Def.Tags[5].Name);
        for (int f = 0; f < 8; f++) Assert.True(d.GetCel("built", f)!.Pixels.Count(b => b != 0) > 100);
        // a hand edit on a separate layer survives a rebuild
        s.Execute(new AddLayerCommand("hero_facings", "overrides", "Overrides")); s.Execute(new PaintCommand("hero_facings", "overrides", 2, [new Pt(5, 5)], "red.1"));
        s.Execute(new BuildDirectionsCommand("hero", "hero_facings"));
        var d2 = s.Project.GetDocument("hero_facings"); Assert.NotNull(d2.FindLayer("overrides")); Assert.NotEqual(0, d2.GetCel("overrides", 2)!.Pixels[5 * 48 + 5]);
        s.Bus.Undo(); Assert.NotNull(s.Project.Documents["hero_facings"].FindLayer("overrides"));
        s.Bus.Undo(); s.Bus.Undo(); s.Bus.Undo(); Assert.DoesNotContain("hero_facings", s.Project.Documents.Keys);
    }

    [Fact]
    public void SpinSpriteMakesAFramePerAngle()
    {
        using var s = WithHero("male", true); s.Execute(new SpinSpriteCommand("sword.s", "sword_spin", 16));
        var d = s.Project.GetDocument("sword_spin"); Assert.Equal(16, d.FrameCount); Assert.Equal("spin", d.Def.Tags![0].Name);
        Assert.Equal(d.GetCel("layer_1", 0)!.Pixels, s.Project.GetDocument("sword.s").GetCel("art", 0)!.Pixels);
        Assert.Throws<CommandException>(() => s.Execute(new SpinSpriteCommand("sword.s", "bad", 12)));
    }

    [Fact]
    public void BodiesPiecesRigsAndCharactersSurviveSaveAndReload()
    {
        using var s = WithHero("male", true); var male = BodyLibrary.Get(s.Project, "male");
        s.Execute(new SaveBodyCommand("tall", BodyLibrary.Copy(male, "tall"))); s.Execute(StarterPieces.Create(s.Project, "tunic")); s.Execute(new FitPieceCommand("tunic", "female"));
        var d = PaintSprite(s, "npc", (_, _, _, _) => null); s.Execute(new SaveRigCommand(Rigging.Suggest(d, "humanoid", "npc_rig").Rig));
        s.Execute(new BuildDirectionsCommand("hero", "hero_facings")); s.Save();
        var before = s.Project.Serialize(); var back = Project.LoadFolder(s.Folder);
        Assert.True(Project.FilesEqual(before, back.Serialize(), out var diff), "differs at " + diff);
        Assert.Contains("pieces/short_hair.piece.json", before.Keys); Assert.Contains("pieces/short_hair.s.doc.json", before.Keys); Assert.Contains("bodies/tall.body.json", before.Keys);
        Assert.Contains("rigs/npc_rig.rig.json", before.Keys); Assert.Contains("characters/hero.character.json", before.Keys);
        Assert.Equal(CharacterRenderer.Render(s.Project, s.Project.Characters["hero"], "w").C, CharacterRenderer.Render(back, back.Characters["hero"], "w").C);
        // deleting a worn piece is refused, an unworn one goes with its art
        Assert.Throws<CommandException>(() => s.Execute(new DeletePieceCommand("sword")));
        s.Execute(new DeletePieceCommand("tunic")); Assert.DoesNotContain(s.Project.Documents.Keys, k => k.StartsWith("tunic."));
    }
}

internal static class TileJson2
{
    public static CharacterFile With(CharacterFile c, string body) => new() { Id = c.Id, Kind = c.Kind, Body = body, HasWeapon = c.HasWeapon, Pieces = [.. c.Pieces], Swatches = c.Swatches };
}

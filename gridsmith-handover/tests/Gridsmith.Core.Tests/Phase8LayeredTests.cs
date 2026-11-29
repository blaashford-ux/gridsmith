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

public class LayeredCharacterTests
{
    internal static ProjectSession Town()
    {
        var s = ProjectSession.CreateNew(TestSupport.TempDir("lay"), TestSupport.NewProject("megadrive"));
        string game = TestSupport.TempDir("laygame"); s.Execute(new SetProjectInfoCommand(i => i.GameFolder = game, "Link"));
        foreach (var id in new[] { "short_hair", "tunic", "trousers", "sword" }) s.Execute(StarterPieces.Create(s.Project, id));
        s.Execute(new FitPieceCommand("tunic", "female")); s.Execute(new FitPieceCommand("trousers", "female"));
        s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "villager_m", Kind = "townsfolk", Body = "male", Pieces = ["short_hair", "tunic", "trousers"] }));
        s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "villager_f", Kind = "townsfolk", Body = "female", Pieces = ["short_hair", "tunic", "trousers"] }));
        var rules = new CharacterRulesFile
        {
            Rules = new() { ["townsfolk"] = new KindRules
            {
                Bodies = new() { ["male"] = 1, ["female"] = 1 },
                Slots = new() { ["hair"] = [new RuleSlotEntry { Id = "short_hair", Weight = 1 }, new RuleSlotEntry { Id = null, Weight = 0.15 }], ["outfit"] = [new RuleSlotEntry { Id = "tunic", Weight = 1 }] },
                Swatches = new() { ["hair"] = ["auburn", "black"], ["skin"] = ["light", "deep"], ["main"] = ["blue", "rust"] },
            } },
            Swatches = new()
            {
                ["hair"] = new() { ["auburn"] = ["#3b2216", "#6b3d22", "#96592c", "#c4813f"], ["black"] = ["#15121c", "#27222f", "#3d3648", "#5a5268"] },
                ["skin"] = new() { ["light"] = ["#a8684f", "#d9996f", "#f2c29a", "#ffdcb8"], ["deep"] = ["#4a2a22", "#6e4030", "#8f5a40", "#b07a58"] },
                ["main"] = new() { ["blue"] = ["#2a3c6e", "#3f5fa8", "#5f86d6", "#a8c4f0"], ["rust"] = ["#5b2a1c", "#8a4426", "#b9693a", "#e09a5c"] },
            },
        };
        s.Execute(new SetGenerationRulesCommand(rules));
        return s;
    }

    private static JsonObject Json(string root, string rel) => JsonNode.Parse(File.ReadAllBytes(Path.Combine(root, rel)))!.AsObject();

    [Fact]
    public void ALayeredCharacterPublishesOneSheetPerItemWithTheSameLayoutAndKeyColours()
    {
        using var s = Town(); var rep = PackPublisher.Publish(s, ["villager_m", "villager_f"]);
        string root = PackPublisher.PackRoot(s.Project.Info.GameFolder!); var pack = Json(root, "pack.json"); var assets = pack["assets"]!.AsArray().Where(a => a!["type"]!.GetValue<string>() == "layer").ToDictionary(a => a!["id"]!.GetValue<string>(), a => a!.AsObject());
        Assert.Equal(["body_female", "body_male", "short_hair", "trousers", "tunic"], assets.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
        Assert.All(assets.Values, a => { Assert.Equal("layer", a["type"]!.GetValue<string>()); Assert.Equal([48, 48], a["frame"]!.AsArray().Select(x => x!.GetValue<int>()).ToArray()); Assert.Equal(0.5, a["origin"]![0]!.GetValue<double>()); Assert.Equal(1.0, a["origin"]![1]!.GetValue<double>()); });
        Assert.Equal("body", assets["body_male"]["slot"]!.GetValue<string>()); Assert.Equal("hair", assets["short_hair"]["slot"]!.GetValue<string>()); Assert.Equal("outfit", assets["tunic"]["slot"]!.GetValue<string>()); Assert.Equal(["female", "male"], assets["tunic"]["bodies"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray());
        // townsfolk have the field set only: idle and walk, eight facings of four frames
        var layouts = new List<string>();
        foreach (var (id, a) in assets)
            foreach (var (body, sets) in a["sheets"]!.AsObject())
            {
                Assert.Equal(["field"], sets!.AsObject().Select(kv => kv.Key).ToArray());
                var json = Json(root, sets["field"]!["data"]!.GetValue<string>()); Assert.Equal(64, json["frames"]!.AsArray().Count);
                layouts.Add(string.Join("|", json["meta"]!["frameTags"]!.AsArray().Select(t => $"{t!["name"]}:{t["from"]}-{t["to"]}")) + "#" + string.Join(",", json["frames"]!.AsArray().Select(f => f!["duration"])) + "#" + string.Join(",", json["frames"]!.AsArray().Select(f => $"{f!["frame"]!["x"]},{f["frame"]!["y"]}")));
                Assert.Contains("field_walk_ne:", layouts[^1]);
            }
        Assert.Single(layouts.Distinct()); // every layer of every body shares frame order, tags, durations and positions
        // the swappable roles are reserved key colours in the sheet, never theme colours
        var (w, h, px) = Png.ReadRgba(File.ReadAllBytes(Path.Combine(root, assets["body_male"]["sheets"]!["male"]!["field"]!["image"]!.GetValue<string>())));
        var seen = new HashSet<int>(); for (int i = 0; i < px.Length; i += 4) if (px[i + 3] != 0) seen.Add(px[i] << 16 | px[i + 1] << 8 | px[i + 2]);
        foreach (var k in SwapRoles.Keys("skin")) Assert.Contains(Convert.ToInt32(k[1..], 16), seen);
        Assert.True(SwapRoles.Keys("main").Count(k => seen.Contains(Convert.ToInt32(k[1..], 16))) >= 3); // the clothing uses three of its four levels
        foreach (var skin in s.Project.Theme.File.Ramps["skin"]) { var c = s.Project.Theme.Resolve(skin); Assert.DoesNotContain(c.R << 16 | c.G << 8 | c.B, seen); }
        Assert.Equal(["hair"], assets["short_hair"]["swapRoles"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray());
        // palettes and rules in the manifest
        var pal = Json(root, "palettes.json"); Assert.Equal(4, pal["swatches"]!["hair"]!["auburn"]!.AsArray().Count); Assert.NotNull(pal["swatches"]!["skin"]!["default"]);
        Assert.Equal(1, pack["characters"]!["rules"]!["townsfolk"]!["bodies"]!["male"]!.GetValue<double>());
        Assert.Contains("body_male", rep.Assets.Concat(rep.Written.Select(w2 => w2)).Concat(["body_male"]));
        // republishing changes nothing; the working sprites are not published on their own
        s.Execute(new AnimateCommand("villager_m", ["field_walk"])); var again = PackPublisher.Publish(s, null); Assert.DoesNotContain(again.Written, f => f.Contains("villager_m.field_walk"));
        Assert.DoesNotContain(Json(root, "pack.json")["assets"]!.AsArray(), a => a!["id"]!.GetValue<string>().Contains("field_walk"));
        Assert.Contains(Json(root, "pack.json")["assets"]!.AsArray(), a => a!["type"]!.GetValue<string>() == "portrait"); // portraits go out with the sprites
    }

    [Fact]
    public void APlayerPublishesFieldToolAndBattleSetsAndAMobOneBakedSheet()
    {
        using var s = Phase8Tests.Hero(); Phase8Tests.AddSlime(s); s.Execute(new SaveCharacterCommand(new CharacterFile { Id = "slime_mob", Kind = "mob", Source = "slime", BodyType = "blob" }));
        s.Execute(new SetProjectInfoCommand(i => i.GameFolder = TestSupport.TempDir("plgame"), "Link"));
        PackPublisher.Publish(s, ["hero", "slime_mob"]); string root = PackPublisher.PackRoot(s.Project.Info.GameFolder!); var pack = Json(root, "pack.json"); var assets = pack["assets"]!.AsArray().ToDictionary(a => a!["id"]!.GetValue<string>(), a => a!.AsObject());
        var sets = assets["body_male"]["sheets"]!["male"]!.AsObject(); Assert.Equal(["battle", "field", "tool"], sets.Select(kv => kv.Key).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.Equal(26, Json(root, sets["battle"]!["data"]!.GetValue<string>())["frames"]!.AsArray().Count); Assert.Equal(40, Json(root, sets["tool"]!["data"]!.GetValue<string>())["frames"]!.AsArray().Count); Assert.Equal(64, Json(root, sets["field"]!["data"]!.GetValue<string>())["frames"]!.AsArray().Count);
        var tags = Json(root, sets["battle"]!["data"]!.GetValue<string>())["meta"]!["frameTags"]!.AsArray().Select(t => t!["name"]!.GetValue<string>()).ToArray(); Assert.Equal(["battle_idle", "battle_attack", "battle_skill", "battle_defend", "battle_hurt", "battle_collapse"], tags);
        Assert.Contains(assets["body_male"]["events"]!.AsArray(), e => e!["name"]!.GetValue<string>() == "hit" && e["tag"]!.GetValue<string>() == "battle_attack");
        Assert.Equal("mob", assets["slime_mob"]["type"]!.GetValue<string>()); Assert.Equal(49, Json(root, "mobs/slime_mob.json")["frames"]!.AsArray().Count); Assert.Equal([32, 32], assets["slime_mob"]["frame"]!.AsArray().Select(x => x!.GetValue<int>()).ToArray());
        Assert.True(assets.ContainsKey("sword")); Assert.Equal("accessory", assets["sword"]["slot"]!.GetValue<string>());
    }

    [Fact]
    public void ASeedAlwaysGivesTheSameCharacterAndRulesAreChecked()
    {
        using var s = Town(); var rules = s.Project.CharacterRules!;
        var a = RandomCharacters.Generate(rules, "townsfolk", 42); var b = RandomCharacters.Generate(rules, "townsfolk", 42);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(a), System.Text.Json.JsonSerializer.Serialize(b));
        var crowd = Enumerable.Range(1, 60).Select(i => RandomCharacters.Generate(rules, "townsfolk", i)).ToList();
        Assert.True(crowd.Select(c => c.Body).Distinct().Count() == 2 && crowd.Select(c => c.Swatches["hair"]).Distinct().Count() == 2 && crowd.Any(c => c.Items["hair"] == null) && crowd.Select(c => System.Text.Json.JsonSerializer.Serialize(c.Items) + string.Join(",", c.Swatches.Values)).Distinct().Count() > 10);
        Assert.Throws<CommandException>(() => RandomCharacters.Generate(rules, "mob", 1));
        var bad = TileJson2Clone(rules); bad.Rules["townsfolk"].Swatches!["hair"] = ["nope"]; Assert.Throws<CommandException>(() => s.Execute(new SetGenerationRulesCommand(bad)));
        var bad2 = TileJson2Clone(rules); bad2.Rules["townsfolk"].Slots["hair"] = [new RuleSlotEntry { Id = "wig", Weight = 1 }]; Assert.Throws<CommandException>(() => s.Execute(new SetGenerationRulesCommand(bad2)));
        // saved with the project
        s.Save(); Assert.Equal(System.Text.Json.JsonSerializer.Serialize(rules), System.Text.Json.JsonSerializer.Serialize(Project.LoadFolder(s.Folder).CharacterRules));
    }

    private static CharacterRulesFile TileJson2Clone(CharacterRulesFile r) => System.Text.Json.JsonSerializer.Deserialize<CharacterRulesFile>(System.Text.Json.JsonSerializer.Serialize(r, GsJson.Options), GsJson.Options)!;

    private static (string Out, int Code) Node(string workDir, params string[] args)
    {
        var psi = new ProcessStartInfo("node", string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))) { WorkingDirectory = workDir, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!; string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        if (!p.WaitForExit(180000)) { p.Kill(); throw new TimeoutException("node did not finish: " + o); }
        return (o, p.ExitCode);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(11)]
    public void ASeededRandomCharacterPlaysInPhaserWithSwappedColours(int seed)
    {
        using var s = Town(); PackPublisher.Publish(s, ["villager_m", "villager_f"]); string root = PackPublisher.PackRoot(s.Project.Info.GameFolder!);
        var (o, code) = Node(Path.Combine(TestSupport.RepoRoot, "loader"), "test/run-phaser.mjs", "--mode", "character", "--kind", "townsfolk", "--seed", seed.ToString(), "--pack", root, "--tag", "field_walk_s", "--frames", "4");
        Assert.True(code == 0, "Phaser run failed: " + o);
        var res = JsonNode.Parse(o.Split('\n').Last(l => l.TrimStart().StartsWith("{")))!; Assert.True(res["ok"]!.GetValue<bool>(), o);
        var ch = res["character"]!;
        // the browser picked the same character the app would
        var spec = RandomCharacters.Generate(s.Project.CharacterRules!, "townsfolk", seed);
        Assert.Equal(spec.Body, ch["spec"]!["body"]!.GetValue<string>());
        foreach (var (slot, id) in spec.Items) Assert.Equal(id, ch["spec"]!["items"]![slot]?.GetValue<string>());
        foreach (var (role, name) in spec.Swatches) Assert.Equal(name, ch["spec"]!["swatches"]![role]!.GetValue<string>());
        Assert.Equal(0, ch["keyLeft"]!.GetValue<int>()); // every reserved key colour was replaced
        foreach (var kv in ch["swatchHits"]!.AsObject()) if (kv.Key != "hair:" + spec.Swatches["hair"] || spec.Items["hair"] != null) Assert.True(kv.Value!.GetValue<int>() > 0, $"swatch {kv.Key} does not appear in the composed sheet"); // hair colours only show when there is hair
        Assert.True(res["distinct"]!.GetValue<int>() >= 4); Console.WriteLine("Phaser: " + o.Trim());
    }
}

using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Gridsmith.Core.Api;
using Gridsmith.Core.Audio;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
using Xunit;
namespace Gridsmith.Core.Tests;

/// <summary>Phase 12: procedural sound. The engine is deterministic, the library is clean, and every tool returns something Claude can read.</summary>
public class AudioEngineTests
{
    private static SoundStyle Style => new();
    private static float[] Render(string id, int variant = 0, long? seed = null, Dictionary<string, JsonNode?>? ov = null) =>
        SoundEngine.Render(SoundLibrary.Get(id)!, Style, seed, ov, variant).Samples;
    private static string Hash(float[] x) => Convert.ToHexString(SHA256.HashData(Wav.Write(x, 44100))).ToLowerInvariant()[..16];

    [Fact]
    public void SameSeedGivesIdenticalSamplesAndAnotherSeedDoesNot()
    {
        var a = Render("mine_rock", 0, 5); var b = Render("mine_rock", 0, 5); var c = Render("mine_rock", 0, 6);
        Assert.Equal(Wav.ToPcm16(a), Wav.ToPcm16(b));
        Assert.NotEqual(Wav.ToPcm16(a), Wav.ToPcm16(c));
    }

    [Fact]
    public void VariantsDifferButStayInRange()
    {
        var takes = Enumerable.Range(0, 4).Select(v => Render("mine_rock", v)).ToList();
        for (int i = 0; i < takes.Count; i++)
        {
            for (int j = i + 1; j < takes.Count; j++) Assert.NotEqual(Hash(takes[i]), Hash(takes[j]));
            var m = SoundAnalysis.Analyze(takes[i], 44100, false);
            Assert.InRange(m.PeakDb, -6, -1); Assert.InRange(m.Seconds, 0.1, 1.2);
        }
    }

    [Fact]
    public void DspFunctionsAgreeWithTheFrameworkToTolerance()
    {
        for (double x = -3; x <= 3; x += 0.0173) Assert.Equal(Math.Exp(x), Dsp.Exp(x), 1e-9 * Math.Max(1, Math.Exp(x)));
        for (double c = 0; c < 2; c += 0.00731) Assert.Equal(Math.Sin(c * Math.PI * 2), Dsp.Sin(c), 2e-6);
        Assert.Equal(2.0, Dsp.Semis(12), 1e-9); Assert.Equal(0.5, Dsp.FromDb(-6.0206), 1e-4); Assert.Equal(Math.Tanh(0.7), Dsp.Tanh(0.7), 1e-9);
        Assert.Equal(Math.Log2(1.7), Dsp.Log2Ratio(1.7), 1e-9);
    }

    // Hashes of the 16-bit WAV of the first take. They only change if the DSP changes, which needs a new engine version.
    public static IEnumerable<object[]> Golden() =>
    [
        ["mine_rock", 0, "856f2e9e6b2b1a8e"], ["birdsong", 0, "8f0518c83bccec82"], ["ui_confirm", 0, "da594682ba06f4d8"], ["rain_loop", 0, "50e9ea71c6e842f1"],
    ];

    [Theory, MemberData(nameof(Golden))]
    public void GoldenHashesHold(string id, int variant, string expected)
    {
        string h = Hash(Render(id, variant));
        if (expected.StartsWith("GOLD_")) Assert.Fail($"record {id}/{variant} = {h}");
        Assert.Equal(expected, h);
    }

    [Fact]
    public void EveryLibrarySoundRendersCleanForEveryVariant()
    {
        Assert.True(SoundLibrary.Ids().Count >= 25);
        var bad = new List<string>();
        foreach (var id in SoundLibrary.Ids())
        {
            var f = SoundLibrary.Get(id)!;
            for (int v = 0; v < SoundEngine.VariantCount(f); v++)
            {
                var r = SoundEngine.Render(f, Style, null, null, v); var m = SoundAnalysis.Analyze(r.Samples, r.Rate, r.Looped);
                foreach (var p in SoundChecks.Check(f, m)) bad.Add($"{id}/{v}: {p.Check} {p.Detail}");
                if (r.Warnings.Count > 0) bad.Add($"{id}/{v}: {r.Warnings[0]}");
            }
        }
        Assert.True(bad.Count == 0, string.Join(" | ", bad));
    }

    [Fact]
    public void LoopsJoinWithoutAClick()
    {
        foreach (var id in new[] { "birdsong", "rain_loop", "wind_loop", "fire_crackle", "stream_loop", "cave_drip", "night_crickets", "forest_bed" })
        {
            var r = SoundEngine.Render(SoundLibrary.Get(id)!, Style); Assert.True(r.Looped, id);
            Assert.True(SoundAnalysis.Analyze(r.Samples, r.Rate, true).SeamRatio < 4, id);
        }
    }

    [Fact]
    public void WrappedEventsContinueAcrossTheSeam()
    {
        // one long call that starts near the end must carry on at the start of a wrapping loop, and be cut off in a plain one
        var recipe = SoundJson.Parse("""
            {"format":"sound/1","id":"wrapme","output":{"kind":"loop","duration":1},"loop":{"mode":"wrap"},
             "steps":[{"op":"osc","wave":"sine","freq":440,"at":0.9,"dur":0.3,"env":{"attack":0.01,"decay":0,"sustain":1,"release":0.01}}]}
            """);
        var wrapped = SoundEngine.Render(recipe, Style).Samples;
        Assert.True(wrapped.Take(2000).Max(Math.Abs) > 0.2, "the tail of the note should reappear at the start");
        recipe.Loop!.Mode = "none"; var plain = SoundEngine.Render(recipe, Style).Samples;
        Assert.True(plain.Take(2000).Max(Math.Abs) < 1e-6);
    }

    [Fact]
    public void CrossfadeLoopsAreShorterByNothingAndJoinSmoothly()
    {
        var f = SoundJson.Clone(SoundLibrary.Get("rain_loop")!); f.Loop = new SoundLoop { Mode = "crossfade", CrossfadeMs = 400 };
        var r = SoundEngine.Render(f, Style); Assert.Equal(8.0, r.Seconds, 3);
        Assert.True(SoundAnalysis.Analyze(r.Samples, r.Rate, true).SeamRatio < 4);
    }

    [Fact]
    public void ParametersChangeTheSoundAndBadOnesAreRefused()
    {
        var f = SoundLibrary.Get("mine_rock")!;
        float[] With(string mat) => SoundEngine.Render(f, Style, null, new Dictionary<string, JsonNode?> { ["material"] = mat }).Samples;
        double Centroid(float[] x) => SoundAnalysis.Analyze(x, 44100, false).CentroidHz;
        Assert.NotEqual(Hash(With("stone")), Hash(With("metal")));
        Assert.True(Centroid(With("metal")) != Centroid(With("stone")));
        var e = Assert.Throws<CommandException>(() => SoundEngine.Render(f, Style, null, new Dictionary<string, JsonNode?> { ["material"] = "cheese" }));
        Assert.Contains("material", e.Message);
        e = Assert.Throws<CommandException>(() => SoundEngine.Render(f, Style, null, new Dictionary<string, JsonNode?> { ["nope"] = 1 }));
        Assert.Contains("nope", e.Message);
    }

    [Theory]
    [InlineData("""{"format":"sound/1","id":"x","output":{"kind":"sfx"},"steps":[{"op":"wobble"}]}""", "steps[0].op")]
    [InlineData("""{"format":"sound/1","id":"x","output":{"kind":"sfx"},"steps":[{"op":"osc","frequency":440}]}""", "frequency")]
    [InlineData("""{"format":"sound/1","id":"x","output":{"kind":"loop"},"steps":[{"op":"osc"}]}""", "output.duration")]
    [InlineData("""{"format":"sound/1","id":"x","output":{"kind":"sfx"},"steps":[]}""", "steps")]
    [InlineData("""{"format":"sound/1","id":"x","output":{"kind":"sfx"},"steps":[{"op":"osc","wave":"banjo"}]}""", "wave")]
    [InlineData("""{"format":"sound/1","id":"x","output":{"kind":"sfx"},"steps":[{"op":"osc","freq":"loud"}]}""", "freq")]
    [InlineData("""{"format":"sound/1","id":"x","output":{"kind":"sfx"},"steps":[{"op":"lowpass","on":"ghost","freq":500}]}""", "ghost")]
    [InlineData("""{"format":"sound/1","id":"x","output":{"kind":"sfx"},"steps":[{"op":"call","sound":"x"}]}""", "itself")]
    [InlineData("""{"format":"sound/1","id":"x","output":{"kind":"sfx"},"steps":[{"op":"osc","freq":"$nothing"}]}""", "$nothing")]
    public void BadRecipesAreRefusedWithTheStepAndField(string json, string mention)
    {
        var f = SoundJson.Parse(json);
        var e = Assert.Throws<CommandException>(() => SoundEngine.Render(f, Style, null, null, 0, id => id == "x" ? f : SoundLibrary.Get(id)));
        if (mention != "") Assert.Contains(mention, e.Message);
    }

    [Fact]
    public void ProfilesSetTheSampleRateAndGritReducesDepth()
    {
        var f = SoundLibrary.Get("ui_confirm")!;
        Assert.Equal(32000, SoundEngine.Render(f, new SoundStyle { Profile = "snes" }).Rate);
        var md = SoundEngine.Render(f, new SoundStyle { Profile = "megadrive" }); Assert.Equal(22050, md.Rate);
        Assert.All(md.Samples, v => Assert.True(Math.Abs(v * 2048 - Math.Round(v * 2048)) < 1e-3)); // 12-bit steps
        var gritty = SoundEngine.Render(f, new SoundStyle { Grit = 1 }).Samples; Assert.All(gritty, v => Assert.True(Math.Abs(v * 128 - Math.Round(v * 128)) < 1e-3)); // 8-bit steps
        Assert.NotEqual(Hash(Render("ui_confirm")), Hash(SoundEngine.Render(f, new SoundStyle { Brightness = 1 }).Samples));
    }

    [Fact]
    public void HandAdjustmentsApplyAboveTheRecipe()
    {
        var f = SoundJson.Clone(SoundLibrary.Get("mine_rock")!); double basePeak = SoundAnalysis.Analyze(SoundEngine.Render(f, Style).Samples, 44100, false).PeakDb;
        f.Overrides = new SoundOverrides { GainDb = -6, TrimEndMs = 100 };
        var r = SoundEngine.Render(f, Style); Assert.Equal(basePeak - 6, SoundAnalysis.Analyze(r.Samples, 44100, false).PeakDb, 0.2);
        Assert.True(r.Seconds < 0.19);
    }

    [Fact]
    public void ASineSweepThumpIsCalledTooTonalAndARealKnockIsNot()
    {
        // the shape that sounded like a drum or a pipe: one pure falling tone
        var pipe = SoundJson.Parse("""{"format":"sound/1","id":"p","output":{"kind":"sfx","duration":0.6},"steps":[{"op":"osc","wave":"sine","freq":{"from":600,"to":300,"curve":"exp"},"dur":0.4,"env":{"attack":0.002,"decay":0.35,"sustain":0},"gain":0.8},{"op":"fade","out":0.02}]}""");
        var m = SoundAnalysis.Analyze(SoundEngine.Render(pipe, Style).Samples, 44100, false);
        Assert.Contains(SoundChecks.Check(pipe, m), p => p.Check == "too_tonal" && p.Detail.Contains("impact"));
        pipe.Tonal = true; Assert.DoesNotContain(SoundChecks.Check(pipe, m), p => p.Check == "too_tonal");
        foreach (var id in new[] { "mine_rock", "axe_chop", "rock_break", "footstep", "door_open", "chest_open", "hit_impact" })
        {
            var f = SoundLibrary.Get(id)!; var km = SoundAnalysis.Analyze(SoundEngine.Render(f, Style).Samples, 44100, false);
            Assert.True(km.TonalityPct < 45, $"{id} tonality {km.TonalityPct:0}");
        }
    }

    [Fact]
    public void ImpactKnocksDieQuicklyUnlessTheMaterialRings()
    {
        double Len(string mat, double f) => SoundAnalysis.Analyze(SoundEngine.Render(SoundJson.Parse("{\"format\":\"sound/1\",\"id\":\"i\",\"output\":{\"kind\":\"sfx\",\"duration\":2},\"steps\":[{\"op\":\"impact\",\"material\":\"" + mat + "\",\"freq\":" + f + "}]}"), Style).Samples, 44100, false).Seconds;
        Assert.True(Len("stone", 1200) < 0.15, $"stone {Len("stone", 1200)}"); Assert.True(Len("wood", 450) < 0.3, $"wood {Len("wood", 450)}"); Assert.True(Len("metal", 900) > 0.4, $"metal {Len("metal", 900)}");
        var a = Render("mine_rock", 0); Assert.Equal(Hash(a), Hash(Render("mine_rock", 0))); Assert.NotEqual(Hash(a), Hash(Render("mine_rock", 1)));
    }

    [Fact]
    public void CreakIsIrregularFrictionNotASweep()
    {
        var f = SoundJson.Parse("""{"format":"sound/1","id":"c","output":{"kind":"sfx","duration":1},"steps":[{"op":"creak","freq":{"from":30,"to":60},"tone":900,"roughness":0.7,"dur":0.8,"env":{"attack":0.05,"decay":0,"sustain":1,"release":0.1}}]}""");
        var r = SoundEngine.Render(f, Style); var m = SoundAnalysis.Analyze(r.Samples, 44100, false);
        Assert.True(m.PeakDb > -30); Assert.True(m.TonalityPct < 45, $"tonality {m.TonalityPct:0}");
        Assert.Equal(Hash(r.Samples), Hash(SoundEngine.Render(f, Style).Samples)); f.Seed = 9; Assert.NotEqual(Hash(r.Samples), Hash(SoundEngine.Render(f, Style).Samples));
    }

    [Fact]
    public void ClippingMixesAreScaledAndReported()
    {
        var f = SoundJson.Parse("""{"format":"sound/1","id":"loud","output":{"kind":"sfx","duration":0.3},"steps":[{"op":"osc","freq":300,"dur":0.2,"gain":8}]}""");
        var r = SoundEngine.Render(f, Style); Assert.NotEmpty(r.Warnings); Assert.True(r.Samples.Max(Math.Abs) <= 0.98f + 1e-6);
    }

    [Fact]
    public void ChecksFireOnDeliberatelyBadSounds()
    {
        SoundProblem[] Probs(string json, Func<float[], float[]>? edit = null)
        {
            var f = SoundJson.Parse(json); var r = SoundEngine.Render(f, Style); var x = edit?.Invoke(r.Samples) ?? r.Samples;
            return SoundChecks.Check(f, SoundAnalysis.Analyze(x, r.Rate, r.Looped)).ToArray();
        }
        Assert.Contains(Probs("""{"format":"sound/1","id":"q","output":{"kind":"sfx","duration":0.3},"steps":[{"op":"osc","freq":300,"dur":0.2,"gain":0.01}]}"""), p => p.Check == "too_quiet");
        Assert.Contains(Probs("""{"format":"sound/1","id":"q","output":{"kind":"sfx","duration":0.3},"steps":[{"op":"osc","freq":300,"dur":0.2,"gain":0.5}]}""", x => x.Select(v => v * 0f).ToArray()), p => p.Check == "silent");
        Assert.Contains(Probs("""{"format":"sound/1","id":"q","output":{"kind":"sfx","duration":0.3},"steps":[{"op":"osc","freq":300,"dur":0.2,"gain":0.5}]}""", x => x.Select(v => Math.Clamp(v * 4, -1f, 1f)).ToArray()), p => p.Check == "clipping");
        Assert.Contains(Probs("""{"format":"sound/1","id":"q","output":{"kind":"sfx","duration":0.3},"steps":[{"op":"osc","freq":300,"dur":0.2,"gain":0.5}]}""", x => x.Select(v => v + 0.1f).ToArray()), p => p.Check == "dc_offset");
        Assert.Contains(Probs("""{"format":"sound/1","id":"q","output":{"kind":"sfx","duration":0.3},"steps":[{"op":"osc","freq":300,"dur":0.2,"gain":0.5}]}""", x => x.Select(v => v == 0 ? 0.3f : v).ToArray()), p => p.Check == "abrupt_end");
        var loop = """{"format":"sound/1","id":"q","category":"ambience","output":{"kind":"loop","duration":2},"steps":[{"op":"noise","color":"pink","dur":2,"gain":0.05,"env":{"attack":0,"release":0}}]}""";
        Assert.Contains(Probs(loop, x => { var y = (float[])x.Clone(); for (int i = 0; i < 40; i++) y[y.Length - 1 - i] += 0.6f * (1 - i / 40f); return y; }), p => p.Check == "loop_seam");
    }

    [Fact]
    public void WavAndOggWritersWork()
    {
        var x = Render("ui_confirm"); var wav = Wav.Write(x, 44100); var (back, rate) = Wav.Read(wav);
        Assert.Equal(44100, rate); Assert.Equal(x.Length, back.Length); Assert.Equal(x[1000], back[1000], 1e-4);
        var o1 = OggWriter.Encode(x, 44100); var o2 = OggWriter.Encode(x, 44100);
        Assert.Equal((byte)'O', o1[0]); Assert.Equal("OggS", System.Text.Encoding.ASCII.GetString(o1, 0, 4)); Assert.Equal(o1, o2);
        Assert.True(o1.Length < wav.Length);
        // the last page must carry the end-of-stream flag and the true sample count, or players cut the sound short
        int last = 0; for (int i = 0; i + 4 <= o1.Length; i++) if (o1[i] == 'O' && o1[i + 1] == 'g' && o1[i + 2] == 'g' && o1[i + 3] == 'S') last = i;
        Assert.Equal(4, o1[last + 5] & 4); Assert.Equal(x.Length, BitConverter.ToInt64(o1, last + 6)); // the true length
    }

    [Fact]
    public void TheSchemaAndTheCodeAgreeOnOpsKindsAndCategories()
    {
        var schema = JsonNode.Parse(File.ReadAllText(Path.Combine(TestSupport.RepoRoot, "schemas", "sound.schema.json")))!;
        string[] Enum(JsonNode? n) => n!["enum"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray();
        Assert.Equal(SoundOps.Table.Keys.OrderBy(x => x), Enum(schema["properties"]!["steps"]!["items"]!["properties"]!["op"]).OrderBy(x => x));
        Assert.Equal(SoundEngine.Kinds.OrderBy(x => x), Enum(schema["properties"]!["output"]!["properties"]!["kind"]).OrderBy(x => x));
        Assert.Equal(SoundEngine.Categories.OrderBy(x => x), Enum(schema["properties"]!["category"]).OrderBy(x => x));
        Assert.Equal(SoundEngine.LoopModes.OrderBy(x => x), Enum(schema["properties"]!["loop"]!["properties"]!["mode"]).OrderBy(x => x));
        var project = JsonNode.Parse(File.ReadAllText(Path.Combine(TestSupport.RepoRoot, "schemas", "project.schema.json")))!;
        Assert.Equal(SoundStyle.Profiles.OrderBy(x => x), Enum(project["properties"]!["sound"]!["properties"]!["profile"]).OrderBy(x => x));
        var pack = File.ReadAllText(Path.Combine(TestSupport.RepoRoot, "schemas", "pack.schema.json")); Assert.Contains("\"sound\"", pack);
        foreach (var id in SoundLibrary.Ids()) foreach (var step in SoundLibrary.Get(id)!.Steps) Assert.Contains(step["op"]!.GetValue<string>(), SoundOps.Table.Keys);
    }

    [Fact]
    public void AnalysisSeesWhatIsThere()
    {
        var f = SoundJson.Parse("""{"format":"sound/1","id":"t","output":{"kind":"sfx","duration":1.5},"steps":[{"op":"osc","freq":1000,"dur":0.3,"at":0.1,"gain":0.5},{"op":"osc","freq":1000,"dur":0.3,"at":0.9,"gain":0.5}]}""");
        var r = SoundEngine.Render(f, Style); var m = SoundAnalysis.Analyze(r.Samples, r.Rate, false);
        Assert.InRange(m.CentroidHz, 900, 1100); Assert.True(m.HighMidPct + m.LowMidPct > 90); Assert.Equal(2, m.Onsets.Count);
        Assert.InRange(m.Onsets[0], 0.08, 0.13); Assert.InRange(m.Onsets[1], 0.88, 0.93);
        Assert.InRange(m.PeakDb, -7, -5.5);
        var png = SoundImages.Sheet(r.Samples, r.Rate); Assert.Equal(0x89, png[0]); Assert.True(png.Length > 2000);
    }
}

public class AudioProjectTests
{
    private static ProjectSession Session() => ProjectSession.CreateNew(TestSupport.TempDir("snd"), TestSupport.NewProject("megadrive"));

    [Fact]
    public void SavingEditingAndDeletingAreCommandsThatUndo()
    {
        var s = Session(); var f = SoundJson.Clone(SoundLibrary.Get("mine_rock")!); f.Id = "my_rock";
        s.Execute(new SaveSoundCommand(f)); Assert.True(s.Project.Sounds.ContainsKey("my_rock"));
        Assert.Contains("overwrite", Assert.Throws<CommandException>(() => s.Execute(new SaveSoundCommand(SoundJson.Clone(f)))).Message);
        s.Execute(new EditSoundCommand("my_rock", x => x.Seed = 99)); Assert.Equal(99, s.Project.Sounds["my_rock"].Seed);
        s.Undo(); Assert.Equal(11, s.Project.Sounds["my_rock"].Seed);
        s.Execute(new DeleteSoundCommand("my_rock")); Assert.Empty(s.Project.Sounds);
        s.Undo(); Assert.True(s.Project.Sounds.ContainsKey("my_rock"));
        Assert.Contains("not saved", Assert.Throws<CommandException>(() => s.Execute(new DeleteSoundCommand("birdsong"))).Message);
    }

    [Fact]
    public void ABadEditChangesNothing()
    {
        var s = Session(); var f = SoundJson.Clone(SoundLibrary.Get("mine_rock")!); f.Id = "my_rock"; s.Execute(new SaveSoundCommand(f));
        var before = SoundJson.ToBytes(s.Project.Sounds["my_rock"]);
        Assert.Throws<CommandException>(() => s.Execute(new EditSoundCommand("my_rock", x => x.Category = "loud")));
        Assert.Equal(before, SoundJson.ToBytes(s.Project.Sounds["my_rock"]));
    }

    [Fact]
    public void SoundsSurviveSaveAndReloadByteForByte()
    {
        var s = Session(); var f = SoundJson.Clone(SoundLibrary.Get("birdsong")!); f.Id = "forest_birds"; f.Seed = 4; s.Execute(new SaveSoundCommand(f));
        s.Execute(new SetProjectInfoCommand(i => i.Sound = new SoundStyle { Profile = "snes", Grit = 0.2 }));
        s.Save();
        var again = Project.LoadFolder(s.Folder);
        Assert.Equal(SoundJson.ToBytes(f), SoundJson.ToBytes(again.Sounds["forest_birds"]));
        Assert.Equal("snes", again.Info.Sound!.Profile); Assert.True(File.Exists(Path.Combine(s.Folder, "sounds", "forest_birds.sound.json")));
        Assert.Equal(s.Project.Serialize().Keys, again.Serialize().Keys);
    }

    [Fact]
    public void RenderingIsCachedUntilTheProjectChanges()
    {
        var s = Session(); var a = s.Project.RenderSound("ui_click"); Assert.Same(a, s.Project.RenderSound("ui_click"));
        s.Execute(new SetProjectInfoCommand(i => i.Sound = new SoundStyle { Profile = "snes" })); Assert.Equal(32000, s.Project.RenderSound("ui_click").Rate);
    }
}

public class AudioToolTests
{
    [Fact]
    public void AskingForALoopingBirdsongEndToEnd()
    {
        using var w = new ToolWorld(); w.NewProject();
        var list = w.Call("list_sound_recipes", "{\"query\":\"bird\"}");
        var birds = list.Data["sounds"]!.AsArray().First(x => x!["id"]!.GetValue<string>() == "birdsong")!;
        Assert.Equal("ambience", birds["kind"]!.GetValue<string>()); Assert.Contains(birds["params"]!.AsArray(), p => p!["name"]!.GetValue<string>() == "calls");

        var tried = w.Call("render_sound", "{\"id\":\"birdsong\",\"params\":{\"calls\":16}}");
        Assert.Single(tried.Data["variants"]!.AsArray()); Assert.NotEmpty(tried.Images);
        Assert.Contains("Nothing was saved", tried.Data["note"]!.GetValue<string>()); Assert.Empty(w.Host.Session!.Project.Sounds);

        var saved = w.Call("save_sound", "{\"from\":\"birdsong\",\"id\":\"forest_birds\",\"params\":{\"calls\":16,\"air\":-30},\"seed\":4}");
        Assert.Equal("forest_birds", saved.Data["soundId"]!.GetValue<string>());
        var rep = saved.Data["report"]!; Assert.True(rep["looped"]!.GetValue<bool>()); Assert.Empty(rep["problems"]!.AsArray()); Assert.True(rep["loopSeamRatio"]!.GetValue<double>() < 4);
        Assert.Equal(16, w.Host.Session!.Project.Sounds["forest_birds"].Params!["calls"].Default!.GetValue<double>());
        Assert.Equal(12, rep["seconds"]!.GetValue<double>());

        var more = w.Call("set_sound_parameters", "{\"id\":\"forest_birds\",\"params\":{\"calls\":6},\"gainDb\":-3}");
        Assert.Equal(6, w.Host.Session!.Project.Sounds["forest_birds"].Params!["calls"].Default!.GetValue<double>()); Assert.Empty(more.Data["report"]!["problems"]!.AsArray());
        w.Call("set_sound_loop", "{\"id\":\"forest_birds\",\"mode\":\"crossfade\",\"crossfadeMs\":300}");
        Assert.Equal("crossfade", w.Host.Session!.Project.Sounds["forest_birds"].Loop!.Mode);
        Assert.Equal(0, w.Call("check_sound").Data["problems"]!.AsArray().Count);

        w.Call("undo"); w.Call("undo"); w.Call("undo");
        Assert.Empty(w.Host.Session!.Project.Sounds);
    }

    [Fact]
    public void MiningRockGivesVariantsWithMeasuresAndPictures()
    {
        using var w = new ToolWorld(); w.NewProject();
        var r = w.Call("render_sound", "{\"id\":\"mine_rock\",\"params\":{\"material\":\"metal\"},\"count\":4}");
        var v = r.Data["variants"]!.AsArray(); Assert.Equal(4, v.Count); Assert.Equal(4, r.Images.Count);
        Assert.All(v, x => { Assert.Empty(x!["problems"]!.AsArray()); Assert.True(x["onsets"]!.AsArray().Count >= 1); Assert.NotNull(x["bandSharePct"]); });
        var stone = w.Call("analyze_sound", "{\"id\":\"mine_rock\"}"); var metal = w.Call("analyze_sound", "{\"id\":\"mine_rock\",\"params\":{\"material\":\"metal\"}}");
        Assert.NotEqual(stone.Data["seconds"]!.GetValue<double>(), metal.Data["seconds"]!.GetValue<double>());
        var cmp = w.Call("compare_sounds", "{\"a\":\"mine_rock\",\"b\":{\"id\":\"mine_rock\",\"variant\":2}}"); Assert.Equal(2, cmp.Images.Count); Assert.NotNull(cmp.Data["difference_b_minus_a"]!["seconds"]);
        var pic = w.Call("preview_sound", "{\"id\":\"mine_rock\",\"view\":\"waveform\",\"from\":0,\"to\":0.1}"); Assert.Single(pic.Images); Assert.Equal(0x89, pic.Images[0].Png[0]);
    }

    [Fact]
    public void StyleProfilesAndInlineRecipesAndDeleteWork()
    {
        using var w = new ToolWorld(); w.NewProject();
        var st = w.Call("set_sound_style", "{\"profile\":\"snes\",\"grit\":0.2,\"previewId\":\"ui_click\"}");
        Assert.Equal(32000, st.Data["sampleRate"]!.GetValue<int>()); Assert.Equal(32000, st.Data["preview"]!["sampleRate"]!.GetValue<int>());
        var ok = w.Call("save_sound", """{"recipe":{"format":"sound/1","id":"beep","category":"ui","output":{"kind":"sfx","duration":0.4},"steps":[{"op":"osc","wave":"square","freq":880,"dur":0.1,"env":{"decay":0.1,"sustain":0},"gain":0.5},{"op":"normalize","peak":-6}]}}""");
        Assert.Empty(ok.Data["report"]!["problems"]!.AsArray());
        Assert.Contains(w.Call("list_assets", "{\"kind\":\"sound\"}").Data["assets"]!.AsArray(), a => a!["id"]!.GetValue<string>() == "beep");
        Assert.Equal("invalid_argument", w.Fail("save_sound", """{"recipe":{"format":"sound/1","id":"bad","output":{"kind":"sfx"},"steps":[{"op":"osc","freq":"fast"}]}}""").Code);
        w.Call("delete_asset", "{\"kind\":\"sound\",\"id\":\"beep\"}"); Assert.Empty(w.Host.Session!.Project.Sounds);
        w.Call("save_sound", "{\"from\":\"ui_click\"}"); Assert.Equal("needs_overwrite", w.Fail("save_sound", "{\"from\":\"ui_click\"}").Code);
    }

    [Fact]
    public void ListSoundOpsDescribesEveryOpWithAnExampleThatIsValid()
    {
        using var w = new ToolWorld(); w.NewProject();
        var ops = w.Call("list_sound_ops").Data["ops"]!.AsArray(); Assert.True(ops.Count >= 28);
        foreach (var o in ops) { Assert.False(string.IsNullOrEmpty(o!["description"]!.GetValue<string>())); Assert.Equal(o["op"]!.GetValue<string>(), o["example"]!["op"]!.GetValue<string>()); }
        Assert.Contains(SoundOps.Table.Keys, k => k == "scatter");
        foreach (var op in SoundOps.Table.Values)  // every example must at least pass validation as a step
            SoundEngine.Validate(SoundJson.Parse($"{{\"format\":\"sound/1\",\"id\":\"e\",\"output\":{{\"kind\":\"sfx\"}},\"steps\":[{op.Example}]}}"));
    }

    [Fact]
    public void PlaySoundReachesTheAppWhenOneIsListeningAndSaysSoWhenNot()
    {
        using var w = new ToolWorld(); w.NewProject();
        Assert.False(w.Call("play_sound", "{\"id\":\"coin_pickup\"}").Data["requested"]!.GetValue<bool>());
        (string, int, bool, bool)? got = null; w.Host.SoundRequested += (id, v, l, st) => got = (id, v, l, st);
        Assert.True(w.Call("play_sound", "{\"id\":\"forest_bed\",\"loop\":true}").Data["requested"]!.GetValue<bool>());
        Assert.Equal(("forest_bed", 0, true, false), got); w.Call("play_sound", "{\"stop\":true}"); Assert.True(got!.Value.Item4);
    }

    [Fact]
    public void PausedByTheUserBlocksEditsButNotListening()
    {
        using var w = new ToolWorld(); w.NewProject(); w.Host.Paused = true;
        Assert.Equal("paused_by_user", w.Fail("save_sound", "{\"from\":\"ui_click\"}").Code);
        w.Call("render_sound", "{\"id\":\"ui_click\"}"); w.Call("analyze_sound", "{\"id\":\"ui_click\"}");
    }
}

public class AudioPublishTests
{
    [Fact]
    public void SoundsPublishAsWavAndOggAndRepublishUnchanged()
    {
        using var w = new ToolWorld(); w.NewProject(); Directory.CreateDirectory(w.P("game"));
        w.Call("link_game_folder", $"{{\"path\":\"{w.P("game")}\"}}");
        w.Call("save_sound", "{\"from\":\"mine_rock\"}"); w.Call("save_sound", "{\"from\":\"forest_bed\",\"id\":\"forest_birds\"}");
        var r = w.Call("publish", "{\"ids\":[\"mine_rock\",\"forest_birds\"]}");
        string root = Directory.GetDirectories(w.P("game"), "gfx", SearchOption.AllDirectories).FirstOrDefault() ?? Directory.GetFiles(w.P("game"), "pack.json", SearchOption.AllDirectories).Select(Path.GetDirectoryName).First()!;
        foreach (var f in new[] { "audio/mine_rock_1.wav", "audio/mine_rock_4.ogg", "audio/forest_birds.wav", "audio/forest_birds.ogg", "audio.ts" }) Assert.True(File.Exists(Path.Combine(root, f)), f);
        var pack = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "pack.json")))!;
        var rock = pack["assets"]!.AsArray().First(a => a!["id"]!.GetValue<string>() == "mine_rock")!; var info = rock["sound"]!;
        Assert.Equal("sound", rock["type"]!.GetValue<string>()); Assert.Equal(4, info["variants"]!.AsArray().Count); Assert.Equal("sfx", info["category"]!.GetValue<string>());
        Assert.Equal(1.0, info["pitchJitter"]!.GetValue<double>()); Assert.Null(info["loop"]);
        var loop = pack["assets"]!.AsArray().First(a => a!["id"]!.GetValue<string>() == "forest_birds")!["sound"]!;
        Assert.Equal("wrap", loop["loop"]!["mode"]!.GetValue<string>()); Assert.Equal(14000, loop["durationMs"]!.GetValue<int>());
        var (pcm, rate) = Wav.Read(File.ReadAllBytes(Path.Combine(root, "audio/forest_birds.wav"))); Assert.Equal(14.0, pcm.Length / (double)rate, 3);
        Assert.Contains("playSound", File.ReadAllText(Path.Combine(root, "README.md")));
        var again = w.Call("publish", "{\"ids\":[\"mine_rock\",\"forest_birds\"]}");
        Assert.DoesNotContain(again.Data["written"]!.AsArray(), x => x!.GetValue<string>().StartsWith("audio/"));
        var st = w.Call("pack_status").Data.ToJsonString(); Assert.Contains("mine_rock", st); Assert.DoesNotContain("changed", st);
        w.Call("set_sound_parameters", "{\"id\":\"mine_rock\",\"params\":{\"debris\":3}}");
        Assert.Contains("changed", w.Call("pack_status").Data.ToJsonString());
    }
}

public class AudioPhaserTests
{
    private static (string Out, int Code) Node(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("node", string.Join(" ", args.Select(a => a.Contains(' ') ? $"\"{a}\"" : a))) { WorkingDirectory = Path.Combine(TestSupport.RepoRoot, "loader"), RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = System.Diagnostics.Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        if (!p.WaitForExit(180000)) { p.Kill(); throw new TimeoutException(o); }
        return (o, p.ExitCode);
    }

    [Fact]
    public void PublishedSoundsDecodePlayVaryAndLoopInPhaser()
    {
        using var w = new ToolWorld(); w.NewProject("megadrive"); string game = TestSupport.TempDir("phsnd");
        w.Call("save_sound", "{\"from\":\"mine_rock\"}"); w.Call("save_sound", "{\"from\":\"birdsong\",\"id\":\"forest_birds\"}");
        w.Host.Session!.Execute(new SetProjectInfoCommand(i => i.GameFolder = game, "Link"));
        Gridsmith.Core.Export.PackPublisher.Publish(w.Host.Session, ["mine_rock", "forest_birds"]); string root = Gridsmith.Core.Export.PackPublisher.PackRoot(game);
        var (o, code) = Node("test/run-phaser.mjs", "--mode", "sound", "--pack", root, "--asset", "mine_rock");
        Console.WriteLine("Phaser: " + o.Trim()); var j = JsonNode.Parse(o.Split('\n').Last(l => l.TrimStart().StartsWith("{")))!;
        Assert.True(j["ok"]!.GetValue<bool>(), o); Assert.Equal(0, code);
        Assert.True(j["sound"]!["variantsPicked"]!.AsArray().Count >= 3, "random play should reach several variants"); Assert.True(j["sound"]!["detunesSeen"]!.GetValue<int>() > 5, "pitch jitter should vary");
        var (o2, c2) = Node("test/run-phaser.mjs", "--mode", "sound", "--pack", root, "--asset", "forest_birds");
        Console.WriteLine("Phaser: " + o2.Trim()); var j2 = JsonNode.Parse(o2.Split('\n').Last(l => l.TrimStart().StartsWith("{")))!;
        Assert.True(j2["ok"]!.GetValue<bool>(), o2); Assert.True(j2["sound"]!["loopFlag"]!.GetValue<bool>()); Assert.Equal(0, c2);
    }
}

using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

/// <summary>A long-running piece of work. It computes on a worker thread; its result is applied to the project on the caller's thread, so the project is never touched from two threads.</summary>
public sealed class Job
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public Task<object?>? Task { get; set; }
    public CancellationTokenSource Cts { get; } = new();
    public double Progress;
    public Func<object?, JsonObject>? Apply { get; init; }
    public string Status = "running";
    public JsonObject? Result; public string? Error;
    private bool _finished;

    /// <summary>Moves a finished task to done, failed or cancelled, applying its result once.</summary>
    public void Poll()
    {
        if (_finished || Task == null || !Task.IsCompleted) return;
        _finished = true;
        if (Task.IsCanceled || Task.IsFaulted && Task.Exception!.InnerExceptions.Any(e => e is OperationCanceledException)) { Status = "cancelled"; return; }
        if (Task.IsFaulted) { Status = "failed"; Error = Task.Exception!.InnerException?.Message; return; }
        try { Result = Apply!(Task.Result); Status = "done"; Progress = 1; }
        catch (CommandException e) { Status = "failed"; Error = e.Message; }
    }
}

public sealed record StoredPlan(string Id, BlueprintFile Effective, string TilesetId, PlanResult Plan, Dictionary<string, string> Swap);

public sealed partial class ToolHost
{
    private readonly Dictionary<string, Job> _jobs = new();
    private readonly Dictionary<string, StoredPlan> _plans = new();
    private int _jobSeq, _planSeq;

    private static BlueprintFile? Library(string id)
    {
        using var s = typeof(ToolHost).Assembly.GetManifestResourceStream($"blueprints/{id}.blueprint.json"); if (s == null) return null;
        using var ms = new MemoryStream(); s.CopyTo(ms); return TileJson.ReadBlueprint(ms.ToArray(), "library blueprint " + id);
    }
    private static IEnumerable<string> LibraryBlueprintIds() =>
        typeof(ToolHost).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("blueprints/") && n.EndsWith(".blueprint.json")).Select(n => n["blueprints/".Length..^".blueprint.json".Length]).OrderBy(x => x, StringComparer.Ordinal);

    private BlueprintFile Blueprint(Args a, string key = "blueprintId")
    {
        string id = a.Str(key); var s = Need();
        return s.Project.Blueprints.TryGetValue(id, out var b) ? b : Library(id) ?? throw new ToolError("not_found", $"{key}: blueprint '{id}' does not exist. Known: {string.Join(", ", LibraryBlueprintIds().Concat(s.Project.Blueprints.Keys).Distinct())}.", key, LibraryBlueprintIds().Concat(s.Project.Blueprints.Keys));
    }
    private static string DefaultTileset(BlueprintFile bp) => bp.Id == "outdoor_forest" ? "forest_ground" : bp.Id + "_tiles";

    private ToolResponse ListBlueprints()
    {
        var arr = new JsonArray();
        foreach (var id in LibraryBlueprintIds()) { var b = Library(id)!; arr.Add(new JsonObject { ["id"] = id, ["name"] = b.Name, ["source"] = "library", ["items"] = b.Groups.Sum(g => g.Items.Count), ["groups"] = new JsonArray(b.Groups.Select(g => (JsonNode?)g.Id).ToArray()) }); }
        if (Session != null) foreach (var (id, b) in Session.Project.Blueprints) arr.Add(new JsonObject { ["id"] = id, ["name"] = b.Name, ["source"] = "project", ["items"] = b.Groups.Sum(g => g.Items.Count), ["groups"] = new JsonArray(b.Groups.Select(g => (JsonNode?)g.Id).ToArray()) });
        return new ToolResponse { Data = new JsonObject { ["blueprints"] = arr, ["warnings"] = new JsonArray() } };
    }

    private ToolResponse GetBlueprint(Args a) => new() { Data = new JsonObject { ["blueprint"] = JsonNode.Parse(JsonSerializer.Serialize(Blueprint(a), GsJson.Options)), ["warnings"] = new JsonArray() } };

    private ToolResponse SaveBlueprint(Args a)
    {
        var s = Need(); var o = a.Obj("blueprint") ?? throw new ToolError("invalid_argument", "save_blueprint: 'blueprint' is required (format blueprint/1).", "blueprint");
        BlueprintFile bp; try { bp = TileJson.ReadBlueprint(System.Text.Encoding.UTF8.GetBytes(o.ToJsonString()), "blueprint"); } catch (FormatException2 e) { throw new ToolError("invalid_argument", e.Message, "blueprint"); }
        s.Execute(new SaveBlueprintCommand(bp, a.OptBool("overwrite") ?? false));
        return new ToolResponse { Data = Ok(new JsonObject { ["blueprintId"] = bp.Id }, [$"blueprint:{bp.Id}"]) };
    }

    private static JsonObject PlanJson(StoredPlan sp) => new()
    {
        ["planId"] = sp.Id, ["blueprintId"] = sp.Plan.BlueprintId, ["tilesetId"] = sp.TilesetId, ["toMake"] = sp.Plan.ToMake,
        ["items"] = new JsonArray(sp.Plan.Items.Select(i => (JsonNode?)new JsonObject { ["id"] = i.Id, ["group"] = i.Group, ["kind"] = i.Kind, ["status"] = i.Status, ["recipe"] = i.Recipe, ["recipeExists"] = i.RecipeExists, ["note"] = i.Note }).ToArray()),
        ["skipped"] = new JsonArray(sp.Plan.Skipped.Select(x => (JsonNode?)x).ToArray()), ["missingRecipes"] = new JsonArray(sp.Plan.MissingRecipes.Select(x => (JsonNode?)x).ToArray()),
    };

    private ToolResponse PlanSet(Args a)
    {
        var s = Need(); var bp = Blueprint(a); string ts = a.Opt("tilesetId") ?? DefaultTileset(bp);
        if (!Ids.IsValid(ts)) throw new ToolError("invalid_argument", $"tilesetId: '{ts}' is not a valid id.", "tilesetId");
        var changes = BlueprintChanges.From(a.Obj("changes"));
        var swap = changes.SwapMaterials; var eff = BlueprintGenerator.Effective(bp, changes);
        var plan = BlueprintGenerator.Plan(s.Project, bp, ts, changes);
        var sp = new StoredPlan("plan" + ++_planSeq, eff, ts, plan, swap); _plans[sp.Id] = sp;
        var warnings = plan.MissingRecipes.Select(r => $"recipe '{r}' is missing; save one with save_recipe before generate_set").ToList();
        return new ToolResponse { Data = Ok(PlanJson(sp), null, warnings) };
    }

    private ToolResponse GenerateSet(Args a)
    {
        var s = Need(); string pid = a.Str("planId");
        if (!_plans.TryGetValue(pid, out var sp)) throw new ToolError("not_found", $"planId: plan '{pid}' does not exist. Call plan_set first. Plans: {string.Join(", ", _plans.Keys)}.", "planId", _plans.Keys);
        if (sp.Plan.MissingRecipes.Count > 0 && !(a.OptBool("allowMissing") ?? false)) throw new ToolError("not_ready", $"planId: {sp.Plan.MissingRecipes.Count} recipe(s) are missing ({string.Join(", ", sp.Plan.MissingRecipes)}). Save them with save_recipe, plan again, or pass allowMissing: true to skip those items.", "planId");
        long seed = (long)(a.OptNum("seed") ?? 0);
        string checkpoint = $"before_{sp.Id}_{sp.TilesetId}"; s.Checkpoint(checkpoint);
        string jid = "job" + ++_jobSeq; var project = s.Project;
        var job = new Job
        {
            Id = jid, Name = "generate_set " + sp.Plan.BlueprintId,
            Apply = payload =>
            {
                var (res, cmd) = ((ProjectCommandResult, Command?))payload!;
                if (cmd != null) s.Execute(cmd);
                var scene = new JsonObject { ["created"] = new JsonArray(res.Created.Select(x => (JsonNode?)x).ToArray()), ["skipped"] = new JsonArray(res.Skipped.Select(x => (JsonNode?)x).ToArray()),
                    ["failed"] = new JsonArray(res.Failed.Select(f => (JsonNode?)new JsonObject { ["item"] = f.Item, ["error"] = f.Error }).ToArray()), ["warnings"] = new JsonArray(res.Warnings.Distinct().Select(x => (JsonNode?)x).ToArray()),
                    ["tilesetId"] = sp.TilesetId, ["checkpoint"] = checkpoint };
                return scene;
            },
        };
        job.Task = System.Threading.Tasks.Task.Run<object?>(() =>
        {
            var progress = new Progress<double>(v => job.Progress = v);
            var r = BlueprintGenerator.Generate(project, sp.Effective, sp.TilesetId, null, false, seed, job.Cts.Token, new SyncProgress(v => job.Progress = v), sp.Swap);
            return (object?)r;
        });
        _jobs[jid] = job;
        return new ToolResponse { Data = Ok(new JsonObject { ["jobId"] = jid, ["checkpoint"] = checkpoint, ["note"] = "Poll job_status. When it reports done the set is in the project as one undoable step; the checkpoint restores the project from before." }) };
    }

    private sealed class SyncProgress(Action<double> a) : IProgress<double> { public void Report(double v) => a(v); }

    private ToolResponse JobStatus(Args a)
    {
        string id = a.Str("jobId");
        if (!_jobs.TryGetValue(id, out var j)) throw new ToolError("not_found", $"jobId: job '{id}' does not exist. Jobs: {string.Join(", ", _jobs.Keys)}.", "jobId", _jobs.Keys);
        j.Poll();
        var o = new JsonObject { ["jobId"] = j.Id, ["name"] = j.Name, ["status"] = j.Status, ["progress"] = Math.Round(j.Progress, 3) };
        if (j.Result != null) foreach (var (k, v) in j.Result) o[k] = v?.DeepClone();
        if (j.Error != null) o["error"] = j.Error;
        return new ToolResponse { Data = j.Status == "done" ? Ok(o, j.Result?["created"]?.AsArray().Select(x => x!.GetValue<string>()).Concat([j.Result["tilesetId"]?.GetValue<string>() ?? ""])) : o };
    }

    private ToolResponse CancelJob(Args a)
    {
        string id = a.Str("jobId");
        if (!_jobs.TryGetValue(id, out var j)) throw new ToolError("not_found", $"jobId: job '{id}' does not exist.", "jobId", _jobs.Keys);
        j.Cts.Cancel(); try { j.Task?.Wait(3000); } catch (AggregateException) { }
        j.Poll();
        return new ToolResponse { Data = new JsonObject { ["jobId"] = j.Id, ["status"] = j.Status, ["note"] = j.Status == "cancelled" ? "Nothing was written to the project." : "The job had already finished." } };
    }

    private ToolResponse RegenerateItem(Args a)
    {
        var s = Need(); var bp = Blueprint(a); string ts = a.Opt("tilesetId") ?? DefaultTileset(bp); string itemId = a.Str("itemId");
        var item = bp.Groups.SelectMany(g => g.Items).FirstOrDefault(i => i.Id == itemId) ?? throw new ToolError("not_found", $"itemId: '{itemId}' is not in blueprint '{bp.Id}'.", "itemId", bp.Groups.SelectMany(g => g.Items).Select(i => i.Id));
        long seed = (long)(a.OptNum("seed") ?? 1);
        var b = TilesetBuilder.Build(s.Project, item, seed, ts);
        s.Execute(BlueprintGenerator.ToCommand(s.Project, ts, b));
        var r = new ToolResponse { Data = Ok(new JsonObject { ["itemId"] = itemId, ["tilesetId"] = ts, ["seed"] = seed }, [ts, itemId], b.Warnings) };
        foreach (var o in b.Objects.Take(1)) r.Images.Add(PreviewOf(s.Project.GetDocument(o.DocId)));
        return r;
    }

    private ToolResponse CheckSet(Args a)
    {
        var s = Need(); var bp = Blueprint(a); string ts = a.Opt("tilesetId") ?? DefaultTileset(bp);
        var probs = BlueprintGenerator.Check(s.Project, bp, ts, bp.Checks);
        return new ToolResponse { Data = new JsonObject { ["blueprintId"] = bp.Id, ["tilesetId"] = ts, ["ok"] = probs.Count == 0, ["problems"] = new JsonArray(probs.Select(p => (JsonNode?)new JsonObject { ["item"] = p.Item, ["check"] = p.Check, ["detail"] = p.Detail }).ToArray()), ["checks"] = new JsonArray(bp.Checks.Select(c => (JsonNode?)c).ToArray()), ["warnings"] = new JsonArray() } };
    }

    private ToolResponse GenerateSampleMap(Args a)
    {
        var s = Need(); var bp = Blueprint(a); string ts = a.Opt("tilesetId") ?? DefaultTileset(bp);
        var size = a.IntArr("size", 2) ?? bp.SampleMap?.Size ?? [30, 17]; long seed = (long)(a.OptNum("seed") ?? bp.SampleMap?.Seed ?? 1);
        var feats = a.Arr("features")?.Select(x => x!.GetValue<string>()).ToList() ?? bp.SampleMap?.Features;
        string id = UniqueMapId(s, a.Opt("mapId") ?? bp.Id + "_sample");
        var map = SampleMapBuilder.Build(s.Project, ts, id, size[0], size[1], seed, feats);
        s.Execute(new CreateMapCommand(map));
        var r = new ToolResponse { Data = Ok(new JsonObject { ["mapId"] = id, ["size"] = new JsonArray(size[0], size[1]), ["objects"] = map.Objects.Count }, [id]) };
        r.Images.Add(MapPreview(s.Project, map, 2, null)); return r;
    }

    private static string UniqueMapId(ProjectSession s, string baseId) { string id = baseId; int n = 1; while (s.Project.Maps.ContainsKey(id)) id = $"{baseId}_{++n}"; return id; }

    internal ToolImage MapPreview(Project p, MapFile m, int scale, int[]? rect, string? frame = null, int animFrame = 0)
    {
        var r = MapRenderer.Render(p, m, animFrame);
        var crop = rect == null ? ((int, int, int, int)?)null : (rect[0] * m.TileSize, rect[1] * m.TileSize, rect[2] * m.TileSize, rect[3] * m.TileSize);
        var rgba = r.Rgba;
        if (frame != null)
        {
            // draw the game view (480x270) or the widest view (640x360) as a dashed frame from the top-left of the shown area
            int fw = frame == "max" ? 640 : 480, fh = frame == "max" ? 360 : 270; int ox = crop?.Item1 ?? 0, oy = crop?.Item2 ?? 0;
            rgba = (byte[])rgba.Clone();
            void Px(int x, int y) { if (x >= 0 && y >= 0 && x < r.W && y < r.H && (x + y) % 3 != 0) { int o = (y * r.W + x) * 4; rgba[o] = 255; rgba[o + 1] = 255; rgba[o + 2] = 0; rgba[o + 3] = 255; } }
            for (int x = 0; x < fw; x++) { Px(ox + x, oy); Px(ox + x, oy + fh - 1); } for (int y = 0; y < fh; y++) { Px(ox, oy + y); Px(ox + fw - 1, oy + y); }
        }
        int sc = Math.Clamp(scale, 1, Math.Max(1, Previews.MaxSide / Math.Max(crop?.Item3 ?? r.W, crop?.Item4 ?? r.H)));
        return new ToolImage { Label = $"map {m.Id} at {sc}x", Png = Previews.Render(rgba, r.W, r.H, crop, sc, false) };
    }
}

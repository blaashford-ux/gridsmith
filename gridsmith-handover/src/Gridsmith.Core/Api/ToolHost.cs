using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

public sealed class ToolImage
{
    public string Label { get; init; } = "";
    public byte[] Png { get; init; } = [];
}

public sealed class ToolResponse
{
    public JsonObject Data { get; init; } = new();
    public List<ToolImage> Images { get; init; } = [];
}

/// <summary>A tool failure Claude can act on: a code, a message that names the field, and the allowed values when there are few.</summary>
public sealed class ToolError(string code, string message, string? field = null, IEnumerable<string>? allowed = null) : Exception(message)
{
    public string Code { get; } = code;
    public string? Field { get; } = field;
    public IReadOnlyList<string>? Allowed { get; } = allowed?.ToList();
    public JsonObject ToJson()
    {
        var o = new JsonObject { ["code"] = Code, ["message"] = Message };
        if (Field != null) o["field"] = Field;
        if (Allowed != null) o["allowed"] = new JsonArray(Allowed.Select(a => (JsonNode?)a).ToArray());
        return o;
    }
}

public sealed record ActivityEntry(DateTime Utc, string Tool, string Summary, bool Ok, string? Error);

/// <summary>
/// Where the MCP tools live. Both the stdio server (headless) and the running app (over the named pipe) call Invoke,
/// so a tool behaves the same either way. Nothing here references UI or MCP types.
/// </summary>
public sealed partial class ToolHost : IDisposable
{
    public ProjectSession? Session { get; private set; }
    public ApprovedFolders Approved { get; }
    public bool Paused { get; set; }
    public IReadOnlyList<ActivityEntry> Activity => _activity;
    private readonly List<ActivityEntry> _activity = [];
    private readonly object _gate = new();

    /// <summary>Raised after a successful editing call with the ids it touched, so a live app can highlight them.</summary>
    public event Action<IReadOnlyList<string>>? Touched;
    public event Action<ActivityEntry>? ActivityAdded;
    public event Action<ProjectSession?>? SessionChanged;

    public ToolHost(ApprovedFolders? approved = null) { Approved = approved ?? ApprovedFolders.FromEnvironment(); }

    public static readonly string[] ReadOnlyTools =
    [
        "get_state", "list_themes", "list_assets", "render_preview", "preview_contact_sheet", "read_pixels", "compare", "save",
        "get_palette", "validate_profile", "pack_status", "list_sound_ops", "list_sound_recipes", "render_sound", "preview_sound", "analyze_sound", "check_sound", "compare_sounds", "play_sound", "list_recipe_ops", "list_recipes", "list_blueprints", "get_blueprint", "plan_set", "job_status", "check_set", "check_tiles", "check_map", "preview_map",
        "list_bodies", "list_pieces", "preview_piece", "check_character", "list_animations", "preview_animation", "check_animation", "preview_random_characters", "preview_portrait",
    ];

    public void AttachSession(ProjectSession? s, bool disposeOld = true)
    {
        if (disposeOld && !ReferenceEquals(Session, s)) Session?.Dispose();
        Session = s; SessionChanged?.Invoke(s);
    }

    public ToolResponse Invoke(string tool, JsonObject args)
    {
        lock (_gate)
        {
            try
            {
                try {
                if (Paused && !ReadOnlyTools.Contains(tool))
                    throw new ToolError("paused_by_user", "The user has paused Claude's edits in the app. Ask them to resume, or continue with read-only tools (render_preview, read_pixels, get_state).");
                // Re-parse so every number is JSON-backed and converts to int or double whichever way the caller built it.
                args = JsonNode.Parse(args.ToJsonString())!.AsObject();
                var a = new Args(args, tool);
                WatchSession(); _inInvoke = true;
                long versionBefore = Session?.Project.Version ?? 0;
                var r = Dispatch(tool, a);
                if (!ReadOnlyTools.Contains(tool) && r.Data["changed"] is JsonArray ch) Touched?.Invoke(ch.Select(x => x!.GetValue<string>()).ToList());
                Log(tool, Summarize(tool, args, r), true, null);
                _ = versionBefore;
                return r;
                } finally { _inInvoke = false; WatchSession(); }
            }
            catch (ToolError e) { Log(tool, "", false, e.Message); throw; }
            catch (CommandException e) { var t = Translate(e); Log(tool, "", false, t.Message); throw t; }
            catch (FormatException2 e) { var t = new ToolError("invalid_argument", e.Message); Log(tool, "", false, e.Message); throw t; }
            catch (JsonException e) { var t = new ToolError("invalid_argument", "arguments are not valid JSON: " + e.Message); Log(tool, "", false, t.Message); throw t; }
            catch (IOException e) { var t = new ToolError("locked", e.Message); Log(tool, "", false, e.Message); throw t; }
        }
    }

    private static ToolError Translate(CommandException e)
    {
        string m = e.Message;
        string field = m.Split(':', 2)[0].Trim();
        if (field.Contains(' ') || field.Length > 40) field = "";
        string code = m.StartsWith("profile violation") ? "profile_violation"
            : m.StartsWith("needs overwrite") ? "needs_overwrite"
            : m.Contains("does not exist") || m.Contains("no checkpoint") || m.Contains("is not in this project") ? "not_found"
            : m.Contains("is locked") ? "locked"
            : m.Contains("outside") || m.Contains(" must be ") && m.Contains(" to ") ? "out_of_range"
            : m.Contains("already open") ? "locked"
            : "invalid_argument";
        return new ToolError(code, m, field.Length == 0 ? null : field);
    }

    private void Log(string tool, string summary, bool ok, string? err)
    {
        var e = new ActivityEntry(DateTime.UtcNow, tool, summary, ok, err);
        _activity.Add(e); if (_activity.Count > 500) _activity.RemoveAt(0);
        ActivityAdded?.Invoke(e);
    }

    private static string Summarize(string tool, JsonObject args, ToolResponse r)
    {
        string doc = args["documentId"]?.GetValue<string>() ?? "";
        return doc.Length > 0 ? $"{tool} on {doc}" : tool;
    }

    private ProjectSession Need() => Session ?? throw new ToolError("no_project", "No project is open. Call create_project or open_project first.");

    public void Dispose() { Session?.Dispose(); Session = null; }

    public static JsonObject Ok(JsonObject? data = null, IEnumerable<string>? changed = null, IEnumerable<string>? warnings = null)
    {
        var o = data ?? new JsonObject();
        if (changed != null) o["changed"] = new JsonArray(changed.Distinct().Select(c => (JsonNode?)c).ToArray());
        o["warnings"] = new JsonArray((warnings ?? []).Select(w => (JsonNode?)w).ToArray());
        return o;
    }
}

/// <summary>Folders Claude may touch besides the open project. Set by the user (environment, config file or the app), never by Claude.</summary>
public sealed class ApprovedFolders
{
    public List<string> Roots { get; } = [];
    public static string ConfigPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gridsmith", "approved-folders.json");

    public static ApprovedFolders FromEnvironment()
    {
        var a = new ApprovedFolders();
        foreach (var p in (Environment.GetEnvironmentVariable("GRIDSMITH_APPROVED_FOLDERS") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) a.Add(p);
        try
        {
            if (File.Exists(ConfigPath))
                foreach (var p in JsonSerializer.Deserialize<List<string>>(File.ReadAllText(ConfigPath)) ?? []) a.Add(p);
        }
        catch (JsonException) { /* a damaged config approves nothing */ }
        return a;
    }

    public void Add(string path) { var full = Path.GetFullPath(path).TrimEnd('\\', '/'); if (!Roots.Contains(full, StringComparer.OrdinalIgnoreCase)) Roots.Add(full); }

    public static void Save(IEnumerable<string> roots)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(roots.ToList()));
    }

    public bool IsAllowed(string path, string? projectFolder)
    {
        var full = Path.GetFullPath(path);
        bool Under(string root) =>
            full.Equals(root, StringComparison.OrdinalIgnoreCase) || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        // Resolve links so a link inside an approved folder cannot lead out of it.
        try { var di = new FileInfo(full); var target = di.ResolveLinkTarget(true); if (target != null) full = target.FullName; } catch (IOException) { }
        return Roots.Any(Under) || (projectFolder != null && Under(Path.GetFullPath(projectFolder).TrimEnd('\\', '/')));
    }
}

/// <summary>Typed access to tool arguments. Every failure names the field and, where it helps, the valid values.</summary>
public sealed class Args(JsonObject raw, string tool)
{
    public JsonObject Raw => raw;
    public bool Has(string k) => raw.ContainsKey(k) && raw[k] != null;

    public string Str(string k)
        => Opt(k) ?? throw new ToolError("invalid_argument", $"{tool}: '{k}' is required.", k);
    public string? Opt(string k)
    {
        if (!Has(k)) return null;
        var n = raw[k]!;
        if (n.GetValueKind() != JsonValueKind.String) throw new ToolError("invalid_argument", $"{tool}: '{k}' must be a string.", k);
        return n.GetValue<string>();
    }
    public int Int(string k) => OptInt(k) ?? throw new ToolError("invalid_argument", $"{tool}: '{k}' is required (an integer).", k);
    public int? OptInt(string k)
    {
        if (!Has(k)) return null;
        var n = raw[k]!;
        if (n.GetValueKind() != JsonValueKind.Number) throw new ToolError("invalid_argument", $"{tool}: '{k}' must be a number.", k);
        double d = n.GetValue<double>();
        if (d != Math.Floor(d)) throw new ToolError("invalid_argument", $"{tool}: '{k}' must be a whole number (got {d}).", k);
        return (int)d;
    }
    public double? OptNum(string k)
    {
        if (!Has(k)) return null;
        var n = raw[k]!;
        if (n.GetValueKind() != JsonValueKind.Number) throw new ToolError("invalid_argument", $"{tool}: '{k}' must be a number.", k);
        return n.GetValue<double>();
    }
    public bool? OptBool(string k)
    {
        if (!Has(k)) return null;
        var n = raw[k]!;
        if (n.GetValueKind() is not (JsonValueKind.True or JsonValueKind.False)) throw new ToolError("invalid_argument", $"{tool}: '{k}' must be true or false.", k);
        return n.GetValue<bool>();
    }
    public JsonObject? Obj(string k) => Has(k) ? raw[k] as JsonObject ?? throw new ToolError("invalid_argument", $"{tool}: '{k}' must be an object.", k) : null;
    public JsonArray? Arr(string k) => Has(k) ? raw[k] as JsonArray ?? throw new ToolError("invalid_argument", $"{tool}: '{k}' must be an array.", k) : null;
    public JsonArray ArrReq(string k) => Arr(k) ?? throw new ToolError("invalid_argument", $"{tool}: '{k}' is required (an array).", k);
    public string OneOf(string k, params string[] allowed)
    {
        string v = Str(k);
        if (!allowed.Contains(v)) throw new ToolError("invalid_argument", $"{tool}: '{k}' is '{v}' but must be one of {string.Join(", ", allowed)}.", k, allowed);
        return v;
    }
    public string OneOfOr(string k, string def, params string[] allowed) => Has(k) ? OneOf(k, allowed) : def;
    public int[]? IntArr(string k, int count)
    {
        var a = Arr(k); if (a == null) return null;
        if (a.Count != count || a.Any(x => x == null || x.GetValueKind() != JsonValueKind.Number)) throw new ToolError("invalid_argument", $"{tool}: '{k}' must be an array of {count} numbers.", k);
        return a.Select(x => (int)Math.Round(x!.GetValue<double>())).ToArray();
    }
}

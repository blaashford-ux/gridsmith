using Gridsmith.Core.Formats;
using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Conversion;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Export;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

public sealed partial class ToolHost
{
    // ---------- palette ----------

    private ToolResponse GetPalette(Args a)
    {
        var s = Need(); var p = s.Project; var o = new JsonObject();
        string? docId = a.Opt("documentId");
        var colors = new JsonArray();
        List<(string Name, Rgb Rgb)> exportList;
        if (docId != null)
        {
            var d = Doc(a);
            var usage = new int[d.Def.Palette.Count + 1];
            foreach (var c in d.Cels.Values) foreach (var v in c.Pixels) usage[v]++;
            for (int i = 0; i < d.Def.Palette.Count; i++)
                colors.Add(new JsonObject { ["index"] = i + 1, ["id"] = d.Def.Palette[i], ["hex"] = p.Theme.Resolve(d.Def.Palette[i]).ToHex(), ["pixels"] = usage[i + 1] });
            exportList = d.Def.Palette.Select(c => (c, p.Theme.Resolve(c))).ToList();
            o["documentId"] = d.Id;
        }
        else
        {
            foreach (var c in p.Theme.File.Colors) colors.Add(new JsonObject { ["id"] = c.Id, ["hex"] = c.Hex, ["locked"] = c.Locked == true });
            var ramps = new JsonObject();
            foreach (var m in p.Theme.Materials) ramps[m] = new JsonArray(p.Theme.Ramp(m).Select(x => (JsonNode?)x).ToArray());
            o["ramps"] = ramps; o["theme"] = p.Theme.Id;
            exportList = p.Theme.File.Colors.Select(c => (c.Id, Rgb.FromHex(c.Hex))).ToList();
        }
        o["colors"] = colors;
        if (a.Obj("export") is { } ex)
        {
            var ea = new Args(ex, "get_palette.export");
            string fmt = ea.OneOf("format", PaletteIO.Formats); string path = CheckPath(ea.Str("path"), "export.path");
            if (File.Exists(path) && ea.OptBool("overwrite") != true) throw new ToolError("needs_overwrite", $"export.path: '{path}' exists. Pass overwrite: true to replace it.", "export.path");
            GsJson.WriteAtomic(path, PaletteIO.Export(exportList, fmt, p.Theme.Name)); o["exported"] = path;
        }
        return new ToolResponse { Data = Ok(o) };
    }

    private ToolResponse EditPalette(Args a)
    {
        var s = Need(); var p = s.Project; var changed = new List<string>();
        string scope = a.Opt("scope") ?? "theme";
        if (scope is not ("theme" or "document")) throw new ToolError("invalid_argument", $"scope: '{scope}' must be theme or document.", "scope", ["theme", "document"]);
        var cmds = new List<Command>();
        if (a.Arr("changes") is { } ch)
        {
            if (scope == "document") throw new ToolError("invalid_argument", "changes: hex edits change the theme, which every document shares. Use scope 'theme', or set ramp/sort for a document.", "scope");
            var map = new Dictionary<string, string>();
            for (int i = 0; i < ch.Count; i++)
                map[ch[i]?["colorId"]?.GetValue<string>() ?? throw new ToolError("invalid_argument", $"changes[{i}].colorId: required.", "changes")] = ch[i]?["hex"]?.GetValue<string>() ?? throw new ToolError("invalid_argument", $"changes[{i}].hex: required (#rrggbb).", "changes");
            cmds.Add(new EditThemeColorsCommand(map)); changed.Add("theme");
        }
        if (a.Obj("ramp") is { } rj)
        {
            var ra = new Args(rj, "edit_palette.ramp"); string material = ra.Str("material");
            if (ra.Obj("generate") is { } g)
            {
                var ga = new Args(g, "edit_palette.ramp.generate");
                var hexes = RampGenerator.HueShifted(Rgb.FromHex(ga.Str("base")), ga.OptInt("steps") ?? 5, ga.OptNum("hueShift") ?? 30);
                var ids = new List<string>(); var adds = new Dictionary<string, string>();
                for (int i = 0; i < hexes.Count; i++) { string id = $"{material}.{i}"; ids.Add(id); adds[id] = hexes[i].ToHex(); }
                cmds.Add(new EditThemeColorsCommand(adds, allowAdd: true)); cmds.Add(new SetRampCommand(material, ids));
            }
            else cmds.Add(new SetRampCommand(material, ra.ArrReq("colors").Select(x => x!.GetValue<string>()).ToList()));
            changed.Add("theme");
        }
        if (a.Opt("sort") is { } by) { var d = Doc(a); cmds.Add(new SortPaletteCommand(d.Id, by)); changed.Add(d.Id); }
        if (a.Obj("import") is { } im)
        {
            var ia = new Args(im, "edit_palette.import"); string fmt = ia.OneOf("format", PaletteIO.Formats); string path = CheckPath(ia.Str("path"), "import.path");
            if (!File.Exists(path)) throw new ToolError("not_found", $"import.path: '{path}' does not exist.", "import.path");
            var colors = PaletteIO.Import(File.ReadAllBytes(path), fmt);
            var theme = PaletteIO.CustomTheme(ia.Opt("id") ?? "imported", ia.Opt("name") ?? "Imported palette", colors);
            cmds.Add(new SetThemeCommand(theme)); changed.Add("theme");
        }
        if (cmds.Count == 0) throw new ToolError("invalid_argument", "edit_palette: give one of changes, ramp, sort or import.", "changes");
        s.Execute(cmds.Count == 1 ? cmds[0] : new BatchCommand("Edit palette", cmds));
        var r = new ToolResponse { Data = Ok(new JsonObject(), changed) };
        foreach (var d in p.Documents.Values.Take(2)) r.Images.Add(PreviewOf(d));
        return r;
    }

    private ToolResponse QuantizeTool(Args a)
    {
        var s = Need(); var d = Doc(a); int count = a.Int("count");
        s.Execute(new QuantizeDocumentCommand(d.Id, a.Opt("layer"), count, a.Opt("dither") ?? "none"));
        return WithPreview(d, new JsonObject { ["colors"] = Validator.UsedColors(d).Count() }, [d.Id]);
    }

    private ToolResponse MakeVariant(Args a)
    {
        var s = Need(); string src = a.Str("assetId"), id = a.Str("newId");
        var swaps = (a.Obj("swaps") ?? throw new ToolError("invalid_argument", "make_variant: 'swaps' is required, like {\"hair\":\"dirt\"} (material to the ramp that replaces it).", "swaps")).ToDictionary(kv => kv.Key, kv => kv.Value!.GetValue<string>());
        s.Execute(new MakeVariantCommand(src, id, swaps));
        return WithPreview(s.Project.GetDocument(id), new JsonObject { ["documentId"] = id }, [id]);
    }

    // ---------- profiles ----------

    private ToolResponse ValidateProfile(Args a)
    {
        var s = Need(); var ids = a.Arr("ids")?.Select(x => x!.GetValue<string>()).ToList();
        var breaches = Validator.Validate(s.Project, ids);
        var applied = new List<int>();
        if (a.Arr("applyFixes") is { } af)
        {
            var cmds = new List<Command>();
            foreach (var n in af)
            {
                int i = n!.GetValue<int>();
                if (i < 0 || i >= breaches.Count) throw new ToolError("out_of_range", $"applyFixes: {i} must be 0 to {breaches.Count - 1} (an index into the breaches list).", "applyFixes");
                var fix = breaches[i].Fix ?? throw new ToolError("invalid_argument", $"applyFixes: breach {i} has no one-click fix; it needs a decision.", "applyFixes");
                var c = Validator.FixCommand(s.Project, fix) ?? throw new ToolError("invalid_argument", $"applyFixes: '{fix.Action}' cannot be applied automatically ({fix.Description}).", "applyFixes");
                cmds.Add(c); applied.Add(i);
            }
            if (cmds.Count > 0) s.Execute(cmds.Count == 1 ? cmds[0] : new BatchCommand("Apply profile fixes", cmds));
            breaches = Validator.Validate(s.Project, ids);
        }
        var arr = new JsonArray();
        for (int i = 0; i < breaches.Count; i++)
        {
            var b = breaches[i];
            var o = new JsonObject { ["index"] = i, ["code"] = b.Code, ["severity"] = b.Severity, ["documentId"] = b.DocumentId, ["message"] = b.Message };
            if (b.Layer != null) o["layer"] = b.Layer; if (b.Frame != null) o["frame"] = b.Frame; if (b.X != null) o["at"] = new JsonArray(b.X, b.Y);
            if (b.Fix != null) o["fix"] = new JsonObject { ["action"] = b.Fix.Action, ["description"] = b.Fix.Description };
            arr.Add(o);
        }
        var data = new JsonObject { ["profile"] = s.Project.Info.Profile.Id, ["enforce"] = s.Project.Info.Profile.Enforce ?? "warn", ["breaches"] = arr, ["ok"] = breaches.Count == 0 };
        if (applied.Count > 0) { data["applied"] = new JsonArray(applied.Select(i => (JsonNode?)i).ToArray()); return new ToolResponse { Data = Ok(data, ids ?? s.Project.Documents.Keys.ToList()) }; }
        return new ToolResponse { Data = data };
    }

    // ---------- output ----------

    private ToolResponse ExportTool(Args a)
    {
        var s = Need(); var d = Doc(a); string fmt = a.OneOf("format", Exporters.Formats);
        string path = CheckPath(a.Str("path"), "path"); int scale = a.OptInt("scale") ?? 1;
        bool overwrite = a.OptBool("overwrite") ?? false;
        if (Exporters.IsMultiFile(fmt))
        {
            string dir = Path.GetDirectoryName(path)!; string stem = Path.GetFileNameWithoutExtension(path);
            var (list, warns) = Exporters.ExportFiles(s.Project, d, fmt, stem, a.OptInt("frame"), a.Opt("resPath"));
            var clash = list.Where(f => File.Exists(Path.Combine(dir, f.Name))).Select(f => f.Name).ToList();
            if (clash.Count > 0 && !overwrite) throw new ToolError("needs_overwrite", $"path: {string.Join(", ", clash)} already exist in '{dir}'. Pass overwrite: true to replace them.", "path");
            foreach (var (name, bytes) in list) { CheckPath(Path.Combine(dir, name), "path"); GsJson.WriteAtomic(Path.Combine(dir, name), bytes); }
            return new ToolResponse { Data = new JsonObject { ["files"] = new JsonArray(list.Select(f => (JsonNode?)Path.Combine(dir, f.Name)).ToArray()), ["warnings"] = new JsonArray(warns.Select(w => (JsonNode?)w).ToArray()) } };
        }
        string jsonPath = Path.ChangeExtension(path, ".json");
        if ((File.Exists(path) || (fmt == "sheet" && File.Exists(jsonPath))) && !overwrite)
            throw new ToolError("needs_overwrite", $"path: '{path}' (or its .json) already exists. Pass overwrite: true to replace it.", "path");
        var (main, json) = Exporters.Export(s.Project, d, fmt, scale, new SheetOptions { Columns = a.OptInt("columns") ?? 0, Padding = a.OptInt("padding") ?? 0, Extrude = a.OptInt("extrude") ?? 0, ImageName = Path.GetFileName(path) }, a.OptInt("frame"));
        GsJson.WriteAtomic(path, main);
        var files = new JsonArray(path);
        if (json != null) { GsJson.WriteAtomic(jsonPath, json); files.Add(jsonPath); }
        return new ToolResponse { Data = new JsonObject { ["files"] = files, ["warnings"] = new JsonArray() } };
    }

    private ToolResponse LinkGameFolder(Args a)
    {
        var s = Need(); string path = CheckPath(a.Str("path"), "path");
        if (!Directory.Exists(path)) throw new ToolError("not_found", $"path: '{path}' is not an existing folder.", "path");
        s.Execute(new SetProjectInfoCommand(i => i.GameFolder = path, "Link game folder"));
        return new ToolResponse { Data = Ok(new JsonObject { ["gameFolder"] = path, ["packRoot"] = PackPublisher.PackRoot(path) }, ["project"]) };
    }

    private void RequireGameFolderApproved(ProjectSession s)
    {
        if (s.Project.Info.GameFolder == null) throw new ToolError("not_ready", "gameFolder: no game folder is linked. Call link_game_folder first.", "gameFolder");
        CheckPath(s.Project.Info.GameFolder, "gameFolder");
    }

    private ToolResponse PublishTool(Args a)
    {
        var s = Need();
        var ids = a.Arr("ids")?.Select(x => x!.GetValue<string>()).ToList();
        bool all = a.OptBool("all") ?? false;
        if (ids == null && !all) throw new ToolError("invalid_argument", "publish: give ids (a list of document ids) or all: true.", "ids");
        RequireGameFolderApproved(s);
        var r = PackPublisher.Publish(s, all ? null : ids, a.OptBool("dryRun") ?? false);
        return new ToolResponse { Data = Ok(new JsonObject
        {
            ["dryRun"] = r.DryRun, ["written"] = new JsonArray(r.Written.Select(x => (JsonNode?)x).ToArray()), ["unchanged"] = new JsonArray(r.Unchanged.Select(x => (JsonNode?)x).ToArray()), ["assets"] = new JsonArray(r.Assets.Select(x => (JsonNode?)x).ToArray()),
        }, null, r.Warnings) };
    }

    private ToolResponse ExportPackTool(Args a)
    {
        var s = Need(); string path = CheckPath(a.Str("path"), "path");
        var (files, bytes) = PackPublisher.ExportPack(s.Project, s.Folder, path, a.OptBool("includeSources") ?? false, a.OptBool("overwrite") ?? false);
        return new ToolResponse { Data = Ok(new JsonObject { ["path"] = path, ["files"] = files, ["bytes"] = bytes }) };
    }

    private ToolResponse ImportPackTool(Args a)
    {
        var s = Need(); string path = CheckPath(a.Str("path"), "path");
        Dictionary<string, string>? choices = a.Obj("choices")?.ToDictionary(kv => kv.Key, kv => kv.Value!.GetValue<string>());
        var (items, applied) = PackPublisher.ImportPack(s, path, choices);
        var arr = new JsonArray(items.Select(i => (JsonNode?)new JsonObject { ["id"] = i.Id, ["state"] = i.State }).ToArray());
        var data = new JsonObject { ["items"] = arr, ["applied"] = applied };
        return new ToolResponse { Data = applied > 0 ? Ok(data, items.Where(i => choices![i.Id] == "take").Select(i => i.Id)) : Ok(data) };
    }

    private ToolResponse PackStatusTool()
    {
        var s = Need();
        var st = PackPublisher.Status(s.Project);
        return new ToolResponse { Data = Ok(new JsonObject
        {
            ["gameFolder"] = s.Project.Info.GameFolder, ["packVersion"] = s.Project.Publish.PackVersion,
            ["assets"] = new JsonArray(st.Select(e => (JsonNode?)new JsonObject { ["id"] = e.Id, ["state"] = e.State }).ToArray()),
        }) };
    }

    // ---------- history ----------

    private ToolResponse UndoTool(Args a, bool redo)
    {
        var s = Need(); int steps = a.OptInt("steps") ?? 1;
        if (steps < 1 || steps > 100) throw new ToolError("out_of_range", "steps: must be 1 to 100.", "steps");
        int done = 0;
        for (; done < steps; done++)
        {
            if (!redo)
            {
                if (s.Bus.UndoCount <= _userBase)
                    throw new ToolError("locked", $"undo: the next step back is a change you made by hand in the app, so Claude may not undo it. {done} step(s) were undone. Ask the user to undo it.", "steps");
                s.Undo(); _mcpUndone++;
            }
            else
            {
                if (_mcpUndone <= 0 || s.Bus.RedoCount == 0) { if (done == 0) throw new ToolError("invalid_argument", "redo: there is nothing Claude undid that can be redone.", "steps"); break; }
                s.Redo(); _mcpUndone--;
            }
        }
        return new ToolResponse { Data = Ok(new JsonObject { [redo ? "redone" : "undone"] = done, ["undoSteps"] = s.Bus.UndoCount, ["redoSteps"] = s.Bus.RedoCount }, s.Project.Documents.Keys.ToList()) };
    }

    private ToolResponse CheckpointTool(Args a)
    {
        var s = Need(); string name = a.Str("name");
        s.Checkpoint(name);
        return new ToolResponse { Data = Ok(new JsonObject { ["checkpoint"] = name, ["all"] = new JsonArray(s.Checkpoints().Select(c => (JsonNode?)c).ToArray()) }) };
    }

    private int _userBase;      // undo depth at the last change the user made by hand
    private int _mcpUndone;     // steps Claude has undone and may redo
    private bool _inInvoke;
    private ProjectSession? _watched;

    private void WatchSession()
    {
        if (ReferenceEquals(_watched, Session)) return;
        _watched = Session; _userBase = 0; _mcpUndone = 0;
        if (Session == null) return;
        Session.Bus.Changed += e =>
        {
            if (_inInvoke || _watched == null) return;
            // a change that did not come through Invoke is the user's own
            _userBase = _watched.Bus.UndoCount; _mcpUndone = 0;
        };
    }
}

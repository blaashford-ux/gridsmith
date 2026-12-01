using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

public sealed partial class ToolHost
{
    private ToolResponse Dispatch(string tool, Args a) => tool switch
    {
        "get_state" => GetState(),
        "list_themes" => ListThemes(),
        "create_project" => CreateProject(a),
        "open_project" => OpenProject(a),
        "set_theme" => SetTheme(a),
        "create_document" => CreateDocument(a),
        "save" => Save(),
        "list_assets" => ListAssets(a),
        "render_preview" => RenderPreview(a),
        "preview_contact_sheet" => ContactSheet(a),
        "read_pixels" => ReadPixels(a),
        "compare" => Compare(a),
        "import_image" => ImportImage(a),
        "set_grid" => SetGrid(a),
        "set_sampling" => SetSampling(a),
        "set_adjustments" => SetAdjustments(a),
        "override_cells" => OverrideCells(a),
        "convert_batch" => ConvertBatchTool(a),
        "draw" => Draw(a),
        "select_and_transform" => SelectAndTransform(a),
        "manage_layers" => ManageLayers(a),
        "manage_frames" => ManageFrames(a),
        "get_palette" => GetPalette(a),
        "edit_palette" => EditPalette(a),
        "quantize" => QuantizeTool(a),
        "make_variant" => MakeVariant(a),
        "validate_profile" => ValidateProfile(a),
        "export" => ExportTool(a),
        "link_game_folder" => LinkGameFolder(a),
        "publish" => PublishTool(a),
        "export_pack" => ExportPackTool(a),
        "import_pack" => ImportPackTool(a),
        "pack_status" => PackStatusTool(),
        "undo" => UndoTool(a, redo: false),
        "redo" => UndoTool(a, redo: true),
        "checkpoint" => CheckpointTool(a),
        "list_recipe_ops" => ListRecipeOps(a),
        "list_recipes" => ListRecipes(a),
        "save_recipe" => SaveRecipe(a),
        "run_recipe" => RunRecipe(a),
        "set_parameters" => SetParameters(a),
        "set_style" => SetStyle(a),
        "list_sound_ops" => ListSoundOps(a),
        "list_sound_recipes" => ListSoundRecipes(a),
        "save_sound" => SaveSound(a),
        "render_sound" => RenderSoundTool(a),
        "set_sound_parameters" => SetSoundParameters(a),
        "set_sound_style" => SetSoundStyle(a),
        "set_sound_loop" => SetSoundLoop(a),
        "preview_sound" => PreviewSoundTool(a),
        "analyze_sound" => AnalyzeSoundTool(a),
        "check_sound" => CheckSoundTool(a),
        "compare_sounds" => CompareSounds(a),
        "play_sound" => PlaySound(a),
        "list_blueprints" => ListBlueprints(),
        "get_blueprint" => GetBlueprint(a),
        "save_blueprint" => SaveBlueprint(a),
        "plan_set" => PlanSet(a),
        "generate_set" => GenerateSet(a),
        "job_status" => JobStatus(a),
        "cancel_job" => CancelJob(a),
        "regenerate_item" => RegenerateItem(a),
        "check_set" => CheckSet(a),
        "generate_sample_map" => GenerateSampleMap(a),
        "edit_tileset" => EditTileset(a),
        "define_terrain" => DefineTerrain(a),
        "build_autotile" => BuildAutotile(a),
        "create_object" => CreateObject(a),
        "set_footprint" => SetFootprint(a),
        "assemble_building" => AssembleBuilding(a),
        "check_tiles" => CheckTiles(a),
        "set_slices" => SetSlices(a),
        "create_map" => CreateMap(a),
        "edit_tilemap" => EditTilemap(a),
        "place_object" => PlaceObject(a),
        "set_markers" => SetMarkers(a),
        "preview_map" => PreviewMap(a),
        "check_map" => CheckMap(a),
        "create_background" => CreateBackground(a),
        "set_battle_positions" => SetBattlePositions(a),
        "delete_asset" => DeleteAsset(a),
        "suggest_rig" => SuggestRigTool(a),
        "set_parts" => SetPartsTool(a),
        "set_surface_rules" => SetSurfaceRulesTool(a),
        "set_has_weapon" => SetHasWeaponTool(a),
        "build_directions" => BuildDirectionsTool(a),
        "spin_sprite" => SpinSpriteTool(a),
        "list_bodies" => ListBodiesTool(),
        "create_body" => CreateBodyTool(a),
        "import_body" => ImportBodyTool(a),
        "list_pieces" => ListPiecesTool(a),
        "create_piece" => CreatePieceTool(a),
        "set_piece_anchor" => SetPieceAnchorTool(a),
        "fit_piece" => FitPieceTool(a),
        "set_piece" => SetPieceTool(a),
        "edit_body" => EditBodyTool(a),
        "delete_character_asset" => DeleteCharacterAssetTool(a),
        "add_piece_portrait" => AddPiecePortraitTool(a),
        "set_piece_layer" => SetPieceLayerTool(a),
        "rename_character_asset" => RenameCharacterAssetTool(a),
        "preview_piece" => PreviewPieceTool(a),
        "create_character" => CreateCharacterTool(a),
        "check_character" => CheckCharacterTool(a),
        "list_animations" => ListAnimationsTool(a),
        "animate" => AnimateTool(a),
        "set_motion" => SetMotionTool(a),
        "adjust_pose" => AdjustPoseTool(a),
        "set_timing" => SetTimingTool(a),
        "preview_animation" => PreviewAnimationTool(a),
        "check_animation" => CheckAnimationTool(a),
        "set_generation_rules" => SetGenerationRulesTool(a),
        "preview_random_characters" => PreviewRandomCharactersTool(a),
        "set_expression" => SetExpressionTool(a),
        "preview_portrait" => PreviewPortraitTool(a),
        "get_world" => GetWorld(),
        "check_world" => CheckWorld(),
        "link_maps" => LinkMapsTool(a),
        "set_world_layout" => SetWorldLayoutTool(a),
        "edit_background" => EditBackgroundTool(a),
        _ => throw new ToolError("not_found", $"tool '{tool}' does not exist in this version.", "tool", ToolNames),
    };

    public static readonly string[] ToolNames =
    [
        "get_state", "list_themes", "create_project", "open_project", "set_theme", "create_document", "save", "list_assets",
        "render_preview", "preview_contact_sheet", "read_pixels", "compare",
        "import_image", "set_grid", "set_sampling", "set_adjustments", "override_cells", "convert_batch",
        "draw", "select_and_transform", "manage_layers", "manage_frames",
        "get_palette", "edit_palette", "quantize", "make_variant", "validate_profile",
        "export", "link_game_folder", "publish", "export_pack", "import_pack", "pack_status", "undo", "redo", "checkpoint",
        "list_recipe_ops", "list_recipes", "save_recipe", "run_recipe", "set_parameters", "set_style",
        "list_blueprints", "get_blueprint", "save_blueprint", "plan_set", "generate_set", "job_status", "cancel_job", "regenerate_item", "check_set", "generate_sample_map",
        "edit_tileset", "define_terrain", "build_autotile", "create_object", "set_footprint", "assemble_building", "check_tiles", "set_slices",
        "create_map", "edit_tilemap", "place_object", "set_markers", "preview_map", "check_map", "create_background", "set_battle_positions", "delete_asset",
        "suggest_rig", "set_parts", "set_surface_rules", "set_has_weapon", "build_directions", "spin_sprite", "list_bodies", "create_body", "import_body", "list_pieces", "create_piece", "set_piece_anchor", "fit_piece", "set_piece", "edit_body", "delete_character_asset", "add_piece_portrait", "set_piece_layer", "rename_character_asset", "preview_piece", "create_character", "check_character",
        "list_animations", "animate", "set_motion", "adjust_pose", "set_timing", "preview_animation", "check_animation",
        "set_generation_rules", "preview_random_characters", "set_expression", "preview_portrait",
        "get_world", "check_world", "link_maps", "set_world_layout", "edit_background",
        "list_sound_ops", "list_sound_recipes", "save_sound", "render_sound", "set_sound_parameters", "set_sound_style", "set_sound_loop", "preview_sound", "analyze_sound", "check_sound", "compare_sounds", "play_sound",
    ];

    // ---------- helpers ----------

    internal Document Doc(Args a, string key = "documentId")
    {
        var s = Need(); string id = a.Str(key);
        if (id.StartsWith("piece:")) { var parts = id.Split(':'); if (parts.Length == 3) id = parts[1] + "." + parts[2]; }
        if (!s.Project.Documents.TryGetValue(id, out var d))
            throw new ToolError("not_found", $"{key}: document '{id}' does not exist. Documents: {(s.Project.Documents.Count == 0 ? "(none)" : string.Join(", ", s.Project.Documents.Keys))}.", key, s.Project.Documents.Keys);
        return d;
    }

    private string CheckPath(string path, string field)
    {
        string full;
        try { full = Path.GetFullPath(path); } catch (ArgumentException) { throw new ToolError("invalid_argument", $"{field}: '{path}' is not a valid path.", field); }
        if (!Approved.IsAllowed(full, Session?.Folder))
            throw new ToolError("locked", $"{field}: '{path}' is outside the open project and the folders you have approved. Ask the user to approve the folder in Gridsmith (File > Approve folder for Claude) or by setting GRIDSMITH_APPROVED_FOLDERS.", field);
        return full;
    }

    private static string Layer(Document d, string id)
    {
        d.GetLayer(id); return id;
    }

    private static JsonObject DocSummary(Document d) => new()
    {
        ["id"] = d.Id, ["kind"] = d.Def.Kind, ["size"] = new JsonArray(d.Width, d.Height), ["frames"] = d.FrameCount,
        ["layers"] = new JsonArray(d.Def.Layers.Select(l => (JsonNode?)new JsonObject { ["id"] = l.Id, ["type"] = l.Type, ["visible"] = l.IsVisible, ["locked"] = l.IsLocked, ["opacity"] = l.EffectiveOpacity }).ToArray()),
        ["palette"] = new JsonArray(d.Def.Palette.Select(c => (JsonNode?)c).ToArray()),
        ["tags"] = new JsonArray((d.Def.Tags ?? []).Select(t => (JsonNode?)new JsonObject { ["name"] = t.Name, ["from"] = t.From, ["to"] = t.To }).ToArray()),
    };

    // ---------- project ----------

    private ToolResponse GetState()
    {
        var o = new JsonObject();
        var s = Session;
        if (s == null) { o["project"] = null; o["documents"] = new JsonArray(); o["selection"] = null; o["jobs"] = new JsonArray(); o["paused"] = Paused; return new ToolResponse { Data = Ok(o) }; }
        var p = s.Project;
        o["project"] = new JsonObject
        {
            ["id"] = p.Info.Id, ["name"] = p.Info.Name, ["folder"] = s.Folder, ["unsaved"] = s.Dirty,
            ["tileSize"] = p.Info.Tile.Size, ["characterSize"] = new JsonArray(p.Info.Character.Size.Select(v => (JsonNode?)v).ToArray()),
            ["portraitSize"] = new JsonArray(p.Info.Portrait.Size.Select(v => (JsonNode?)v).ToArray()), ["screen"] = new JsonArray(p.Info.Screen.Base.Select(v => (JsonNode?)v).ToArray()),
            ["profile"] = p.Info.Profile.Id, ["undoSteps"] = s.Bus.UndoCount, ["redoSteps"] = s.Bus.RedoCount,
        };
        o["theme"] = ThemeSummary(p.Theme, false);
        o["documents"] = new JsonArray(p.Documents.Values.Select(d => (JsonNode?)DocSummary(d)).ToArray());
        o["selection"] = null; o["jobs"] = new JsonArray(); o["paused"] = Paused;
        return new ToolResponse { Data = Ok(o) };
    }

    private static JsonObject ThemeSummary(Theme t, bool full)
    {
        var o = new JsonObject { ["id"] = t.Id, ["name"] = t.Name, ["colorSpace"] = t.File.ColorSpace, ["colorCount"] = t.File.Colors.Count, ["materials"] = new JsonArray(t.Materials.Select(m => (JsonNode?)m).ToArray()) };
        if (t.File.Credit != null) o["credit"] = t.File.Credit;
        var dup = t.IndistinguishableMaterials();
        if (dup.Count > 0) o["warnings"] = new JsonArray(dup.Select(d => (JsonNode?)$"materials '{d.A}' and '{d.B}' cannot be told apart in this theme").ToArray());
        if (full)
        {
            var ramps = new JsonObject();
            foreach (var m in t.Materials) ramps[m] = new JsonArray(t.Ramp(m).Select(id => (JsonNode?)new JsonObject { ["id"] = id, ["hex"] = t.Resolve(id).ToHex() }).ToArray());
            o["ramps"] = ramps;
        }
        return o;
    }

    private ToolResponse ListThemes()
    {
        var arr = new JsonArray();
        foreach (var id in BundledThemes.Ids()) arr.Add(ThemeSummary(new Theme(BundledThemes.Load(id)), true));
        if (Session != null) { var cur = ThemeSummary(Session.Project.Theme, true); cur["current"] = true; arr.Add(cur); }
        return new ToolResponse { Data = Ok(new JsonObject { ["themes"] = arr }) };
    }

    private ToolResponse CreateProject(Args a)
    {
        string name = a.Str("name"), path = CheckPath(a.Str("path"), "path"), themeId = a.Str("themeId");
        ThemeFile theme;
        if (BundledThemes.Ids().Contains(themeId)) theme = BundledThemes.Load(themeId);
        else if (themeId.EndsWith(".json") && File.Exists(CheckPath(themeId, "themeId")))
            theme = GsJson.Read<ThemeFile>(File.ReadAllBytes(themeId), "theme", 1, themeId);
        else throw new ToolError("not_found", $"themeId: '{themeId}' is not a built-in theme. Built-in: {string.Join(", ", BundledThemes.Ids())}. A path to a theme .json file in an approved folder also works.", "themeId", BundledThemes.Ids());
        string id = new string(name.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray()).Trim('_');
        if (id.Length == 0) id = "project";
        if (Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any()) throw new ToolError("invalid_argument", $"path: '{path}' is not empty. Choose an empty or new folder.", "path");
        var project = Project.Create(id, name, theme, info =>
        {
            var prof = a.Obj("profile");
            if (prof != null) { info.Profile.Id = prof["id"]?.GetValue<string>() ?? "free"; info.Profile.Enforce = prof["enforce"]?.GetValue<string>() ?? "warn"; }
            var sizes = a.Obj("sizes");
            if (sizes != null)
            {
                if (sizes["tile"] != null) info.Tile.Size = sizes["tile"]!.GetValue<int>();
                if (sizes["character"] is JsonArray ch && ch.Count == 2) info.Character.Size = [ch[0]!.GetValue<int>(), ch[1]!.GetValue<int>()];
                if (sizes["portrait"] is JsonArray pt && pt.Count == 2) info.Portrait.Size = [pt[0]!.GetValue<int>(), pt[1]!.GetValue<int>()];
                if (sizes["frame"] is JsonArray fr && fr.Count == 2) info.Character.Frame = [fr[0]!.GetValue<int>(), fr[1]!.GetValue<int>()];
            }
            info.GameFolder = a.Opt("gameFolder");
        });
        var sErr = ValidateProjectInfo(project.Info);
        if (sErr != null) throw new ToolError("invalid_argument", sErr);
        var session = ProjectSession.CreateNew(path, project);
        AttachSession(session);
        return new ToolResponse { Data = Ok(new JsonObject { ["projectId"] = id, ["folder"] = path, ["theme"] = ThemeSummary(project.Theme, false) }, [id]) };
    }

    private static string? ValidateProjectInfo(ProjectFile i)
    {
        if (i.Tile.Size < 1) return "sizes.tile: must be at least 1.";
        if (i.Profile.Id is not ("free" or "snes" or "megadrive" or "custom")) return $"profile.id: '{i.Profile.Id}' must be free, snes, megadrive or custom.";
        if (i.Character.Size.Any(v => v < 1) || i.Portrait.Size.Any(v => v < 1)) return "sizes: character and portrait sizes must be at least 1.";
        return null;
    }

    private ToolResponse OpenProject(Args a)
    {
        string path = CheckPath(a.Str("path"), "path");
        if (!File.Exists(Path.Combine(path, "project.json"))) throw new ToolError("not_found", $"path: '{path}' has no project.json. Use create_project for a new project.", "path");
        Session?.Dispose(); Session = null;
        ProjectSession s;
        try { s = ProjectSession.Open(path); }
        catch (CommandException e) when (e.Message.Contains("already open")) { throw new ToolError("locked", e.Message, "path"); }
        AttachSession(s, disposeOld: false);
        var r = GetState();
        if (s.RecoveryAvailable) ((JsonArray)r.Data["warnings"]!).Add("Unsaved work from an earlier session was found. The user can recover it in the app; this server leaves it alone.");
        return r;
    }

    private ToolResponse Save()
    {
        var s = Need(); s.Save();
        var files = s.Project.Serialize().Keys.ToList();
        return new ToolResponse { Data = Ok(new JsonObject { ["files"] = new JsonArray(files.Select(f => (JsonNode?)f).ToArray()), ["folder"] = s.Folder }) };
    }

    private ToolResponse CreateDocument(Args a)
    {
        var s = Need(); string kind = a.OneOf("kind", DocKinds.All), id = a.Str("id");
        var size = a.IntArr("size", 2) ?? kind switch
        {
            "portrait" => s.Project.Info.Portrait.Size, "tileset" => [s.Project.Info.Tile.Size, s.Project.Info.Tile.Size], _ => s.Project.Info.Character.Size,
        };
        s.Execute(new CreateDocumentCommand(id, kind, size[0], size[1]));
        return new ToolResponse { Data = Ok(new JsonObject { ["documentId"] = id, ["size"] = new JsonArray(size[0], size[1]) }, [id]) };
    }

    private ToolResponse ListAssets(Args a)
    {
        var s = Need(); string? kind = a.Opt("kind"), query = a.Opt("query");
        var arr = new JsonArray();
        foreach (var d in s.Project.Documents.Values)
        {
            if (kind != null && kind != d.Def.Kind && kind != "document") continue;
            if (query != null && !d.Id.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            arr.Add(new JsonObject { ["id"] = d.Id, ["kind"] = d.Def.Kind, ["size"] = new JsonArray(d.Width, d.Height), ["published"] = false });
        }
        if (kind is null or "sound")
            foreach (var sd in s.Project.Sounds.Values.Where(x => query == null || x.Id.Contains(query, StringComparison.OrdinalIgnoreCase)))
                arr.Add(new JsonObject { ["id"] = sd.Id, ["kind"] = "sound", ["soundKind"] = sd.Output.Kind, ["category"] = sd.Category, ["seconds"] = sd.Output.Duration });
        if (kind is null or "source")
            foreach (var (path, bytes) in s.Project.Assets.Where(kv => kv.Key.StartsWith("sources/")))
                if (query == null || path.Contains(query, StringComparison.OrdinalIgnoreCase)) arr.Add(new JsonObject { ["id"] = path, ["kind"] = "source", ["bytes"] = bytes.Length });
        return new ToolResponse { Data = Ok(new JsonObject { ["assets"] = arr }) };
    }

    private ToolResponse SetTheme(Args a)
    {
        var s = Need(); string themeId = a.Str("themeId"); bool preview = a.OptBool("preview") ?? false;
        if (!BundledThemes.Ids().Contains(themeId)) throw new ToolError("not_found", $"themeId: '{themeId}' is not a built-in theme. Built-in: {string.Join(", ", BundledThemes.Ids())}.", "themeId", BundledThemes.Ids());
        var nt = BundledThemes.Load(themeId);
        var plan = SetThemeCommand.Plan(s.Project.Theme, new Theme(nt));
        var used = s.Project.Documents.Values.SelectMany(d => d.Def.Palette).Distinct().ToList();
        var report = new JsonArray(used.Select(c => (JsonNode?)new JsonObject { ["from"] = c, ["to"] = plan.TryGetValue(c, out var t) ? t : c }).ToArray());
        var warnings = new List<string>();
        var collisions = used.GroupBy(c => plan.GetValueOrDefault(c, c)).Where(g => g.Count() > 1).ToList();
        foreach (var g in collisions) warnings.Add($"{string.Join(" and ", g)} both become {g.Key}; they can no longer be told apart.");
        var resp = new ToolResponse { Data = Ok(new JsonObject { ["remap"] = report, ["applied"] = !preview }, preview ? null : ["theme"], warnings) };
        // before/after images for up to 4 documents
        var clone = Project.FromFiles(s.Project.Serialize());
        new SetThemeCommand(nt).Apply(clone);
        foreach (var d in s.Project.Documents.Values.Take(4))
        {
            int sc = Previews.ChooseScale(d.Width, d.Height, null);
            var before = Previews.Render(Previews.Rgba(s.Project, d, 0), d.Width, d.Height, null, sc, false);
            var after = Previews.Render(Previews.Rgba(clone, clone.GetDocument(d.Id), 0), d.Width, d.Height, null, sc, false);
            resp.Images.Add(new ToolImage { Label = $"{d.Id}: before | after", Png = Previews.SideBySide(before, after) });
        }
        if (!preview)
        {
            s.Checkpoint($"before_theme_{themeId}");
            s.Execute(new SetThemeCommand(nt));
            resp.Data["checkpoint"] = $"before_theme_{themeId}";
        }
        return resp;
    }
}

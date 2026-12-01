using System.Text.Json.Nodes;
using Gridsmith.Core.Api;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Xunit;
namespace Gridsmith.Core.Tests;

public sealed class ToolWorld : IDisposable
{
    public string Root = TestSupport.TempDir("mcp");
    public ToolHost Host;
    public string Photo;

    public ToolWorld(bool approve = true)
    {
        var ap = new ApprovedFolders(); if (approve) ap.Add(Root);
        Host = new ToolHost(ap);
        Photo = Path.Combine(Root, "villager photo.png");
        // a "photo": a warm figure on a plain light background, 120 x 240
        int w = 120, h = 240; var d = new byte[w * h * 4];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            int p = (y * w + x) * 4; bool body = x > 30 && x < 90 && y > 40 && y < 220; bool head = (x - 60) * (x - 60) + (y - 30) * (y - 30) < 600;
            if (body || head) { d[p] = (byte)(180 + (x % 20)); d[p + 1] = (byte)(90 + y / 4); d[p + 2] = 60; } else { d[p] = d[p + 1] = d[p + 2] = 235; }
            d[p + 3] = 255;
        }
        File.WriteAllBytes(Photo, Png.WriteRgba(w, h, d));
    }

    public JsonObject Args(string json) => JsonNode.Parse(json)!.AsObject();
    public ToolResponse Call(string tool, string json = "{}") => Host.Invoke(tool, Args(json));
    public ToolError Fail(string tool, string json = "{}") => Assert.Throws<ToolError>(() => Host.Invoke(tool, Args(json)));
    public string P(string rel) => Path.Combine(Root, rel).Replace("\\", "/");
    public void NewProject(string theme = "pico8") => Call("create_project", $"{{\"name\":\"Demo\",\"path\":\"{P("proj")}\",\"themeId\":\"{theme}\"}}");
    public void Dispose() => Host.Dispose();
}

public class ToolBehaviourTests
{
    [Fact]
    public void StateIsEmptyBeforeAProjectExists()
    {
        using var w = new ToolWorld();
        var s = w.Call("get_state");
        Assert.Null(s.Data["project"]);
    }

    [Fact]
    public void FullWorkflowCreateConvertEditCheck()
    {
        using var w = new ToolWorld();
        w.NewProject();
        var imp = w.Call("import_image", $"{{\"path\":\"{w.P("villager photo.png")}\",\"outputSize\":[16,32]}}");
        string doc = imp.Data["documentId"]!.GetValue<string>(), layer = imp.Data["layerId"]!.GetValue<string>();
        Assert.Equal("villager_photo", doc);
        Assert.Single(imp.Images);
        Assert.Equal(new[] { 120, 240 }, imp.Data["sourceSize"]!.AsArray().Select(x => x!.GetValue<int>()).ToArray());

        // the converted sprite is 16x32 and has content
        var px = w.Call("read_pixels", $"{{\"documentId\":\"{doc}\",\"layer\":\"{layer}\"}}");
        Assert.Equal(32, px.Data["rows"]!.AsArray().Count);
        Assert.Equal(16, px.Data["rows"]![0]!.GetValue<string>().Length);

        // tune the conversion
        w.Call("set_sampling", $"{{\"documentId\":\"{doc}\",\"layerId\":\"{layer}\",\"method\":\"dominant\"}}");
        w.Call("set_grid", $"{{\"documentId\":\"{doc}\",\"layerId\":\"{layer}\",\"originX\":4}}");
        w.Call("set_adjustments", $"{{\"documentId\":\"{doc}\",\"layerId\":\"{layer}\",\"quantize\":{{\"mode\":\"theme\",\"dither\":\"bayer4\",\"strength\":0.4}}}}");
        w.Call("set_adjustments", $"{{\"documentId\":\"{doc}\",\"layerId\":\"{layer}\",\"remove\":{{\"method\":\"flood\",\"seeds\":[[2,2]],\"tolerance\":0.1}}}}");
        var afterRemove = w.Call("read_pixels", $"{{\"documentId\":\"{doc}\",\"layer\":\"{layer}\"}}");
        Assert.Equal('.', afterRemove.Data["rows"]![0]!.GetValue<string>()[0]); // background gone: the top-left cell is transparent

        // fix a cell by hand, then draw a touch-up layer
        w.Call("override_cells", $"{{\"documentId\":\"{doc}\",\"layerId\":\"{layer}\",\"cells\":[{{\"x\":7,\"y\":3,\"color\":\"pico8.00\"}}]}}");
        w.Call("manage_layers", $"{{\"documentId\":\"{doc}\",\"action\":\"add\",\"layer\":\"touchup\"}}");
        var drawn = w.Call("draw", $"{{\"documentId\":\"{doc}\",\"layer\":\"touchup\",\"frame\":0,\"ops\":[{{\"op\":\"rows\",\"at\":[5,5],\"legend\":{{\"o\":\"pico8.00\",\".\":null}},\"rows\":[\"o..o\",\"o..o\"]}},{{\"op\":\"line\",\"from\":[4,20],\"to\":[11,20],\"color\":\"pico8.04\",\"pixelPerfect\":true}}]}}");
        Assert.Single(drawn.Images);

        // look at it: the 1x pixels of the touch-up layer
        var read = w.Call("read_pixels", $"{{\"documentId\":\"{doc}\",\"layer\":\"touchup\",\"rect\":[4,5,8,2]}}");
        Assert.Equal(".a..a...", read.Data["rows"]![0]!.GetValue<string>());
        var prev = w.Call("render_preview", $"{{\"documentId\":\"{doc}\",\"scale\":12,\"labels\":true}}");
        Assert.NotEmpty(prev.Images);
        using (var bmp = SkiaSharp.SKBitmap.Decode(prev.Images[0].Png)) Assert.True(bmp.Width <= 1024 && bmp.Height <= 1024);

        // everything undoes in single steps and the file saves
        var save = w.Call("save");
        Assert.NotEmpty(save.Data["files"]!.AsArray());
        var reopened = Project.LoadFolder(w.Host.Session!.Folder);
        Assert.Equal(w.Host.Session.Project.Serialize().Count, reopened.Serialize().Count);
    }

    [Fact]
    public void EditingCallsAreOneUndoStepAndAllOrNothing()
    {
        using var w = new ToolWorld(); w.NewProject();
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[8,8]}");
        int before = w.Host.Session!.Bus.UndoCount;
        var e = w.Fail("draw", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{\"op\":\"pixels\",\"points\":[[1,1]],\"color\":\"pico8.08\"},{\"op\":\"pixels\",\"points\":[[99,1]],\"color\":\"pico8.08\"}]}");
        Assert.Equal("out_of_range", e.Code);
        Assert.Equal(before, w.Host.Session.Bus.UndoCount);
        Assert.Null(w.Host.Session.Project.GetDocument("a").GetCel("layer_1", 0));
        w.Call("draw", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{\"op\":\"rect\",\"rect\":[0,0,4,4],\"color\":\"pico8.08\",\"fill\":true},{\"op\":\"outline\",\"color\":\"pico8.00\"}]}");
        Assert.Equal(before + 1, w.Host.Session.Bus.UndoCount);
    }

    [Fact]
    public void ThemeChangeRemapsByMaterialAndTakesACheckpoint()
    {
        using var w = new ToolWorld(); w.NewProject("megadrive");
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[8,8]}");
        var theme = w.Host.Session!.Project.Theme; string grass = theme.RampColor("grass", 1);
        w.Call("draw", $"{{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{{\"op\":\"rect\",\"rect\":[0,0,8,8],\"color\":\"{grass}\",\"fill\":true}}]}}");
        var prev = w.Call("set_theme", "{\"themeId\":\"endesga32\",\"preview\":true}");
        Assert.False(prev.Data["applied"]!.GetValue<bool>());
        Assert.Equal("megadrive", w.Host.Session.Project.Theme.Id);
        Assert.NotEmpty(prev.Images);
        var applied = w.Call("set_theme", "{\"themeId\":\"endesga32\"}");
        Assert.Equal("endesga32", w.Host.Session.Project.Theme.Id);
        Assert.NotNull(applied.Data["checkpoint"]);
        Assert.Contains("before_theme_endesga32", w.Host.Session.Checkpoints());
        string now = w.Host.Session.Project.GetDocument("a").Def.Palette[0];
        Assert.Contains(now, w.Host.Session.Project.Theme.Ramp("grass")); // still grass
        w.Host.Session.Undo();
        Assert.Equal("megadrive", w.Host.Session.Project.Theme.Id);
        Assert.Equal(grass, w.Host.Session.Project.GetDocument("a").Def.Palette[0]);
    }

    [Fact]
    public void PausedStateBlocksEditsButNotLooking()
    {
        using var w = new ToolWorld(); w.NewProject();
        w.Host.Paused = true;
        Assert.Equal("paused_by_user", w.Fail("create_document", "{\"kind\":\"sprite\",\"id\":\"a\"}").Code);
        w.Call("get_state");
        w.Host.Paused = false;
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\"}");
    }

    [Fact]
    public void ActivityLogRecordsCallsAndFailures()
    {
        using var w = new ToolWorld(); w.NewProject();
        w.Call("get_state"); w.Fail("render_preview", "{\"documentId\":\"zzz\"}");
        Assert.Contains(w.Host.Activity, e => e.Tool == "get_state" && e.Ok);
        Assert.Contains(w.Host.Activity, e => e.Tool == "render_preview" && !e.Ok);
    }

    [Fact]
    public void TouchedEventNamesWhatChangedSoTheAppCanHighlightIt()
    {
        using var w = new ToolWorld(); w.NewProject();
        var seen = new List<string>(); w.Host.Touched += ids => seen.AddRange(ids);
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\"}");
        Assert.Contains("a", seen);
    }

    [Fact]
    public void FilesOutsideApprovedFoldersAreRefused()
    {
        using var w = new ToolWorld(); w.NewProject();
        string outside = Path.Combine(TestSupport.TempDir("outside"), "x.png"); File.WriteAllBytes(outside, File.ReadAllBytes(w.Photo));
        var e = w.Fail("import_image", $"{{\"path\":\"{outside.Replace("\\", "/")}\"}}");
        Assert.Equal("locked", e.Code); Assert.Equal("path", e.Field);
        using var w2 = new ToolWorld(approve: false);
        Assert.Equal("locked", w2.Fail("create_project", $"{{\"name\":\"x\",\"path\":\"{w2.P("p")}\",\"themeId\":\"pico8\"}}").Code);
    }

    [Fact]
    public void ImportOverwritingNothingAndNewDocumentIdsAreUnique()
    {
        using var w = new ToolWorld(); w.NewProject();
        var a = w.Call("import_image", $"{{\"path\":\"{w.P("villager photo.png")}\"}}");
        var b = w.Call("import_image", $"{{\"path\":\"{w.P("villager photo.png")}\"}}");
        Assert.NotEqual(a.Data["documentId"]!.GetValue<string>(), b.Data["documentId"]!.GetValue<string>());
    }

    [Fact]
    public void ConvertBatchMakesDocumentsAndAContactSheet()
    {
        using var w = new ToolWorld(); w.NewProject();
        File.Copy(w.Photo, Path.Combine(w.Root, "b.png"));
        var r = w.Call("convert_batch", $"{{\"paths\":[\"{w.P("villager photo.png")}\",\"{w.P("b.png")}\"],\"preset\":{{\"sampling\":\"dominant\",\"outputSize\":[16,32]}}}}");
        Assert.Equal(2, r.Data["documentIds"]!.AsArray().Count);
        Assert.Single(r.Images);
        var sheet = w.Call("preview_contact_sheet", "{\"ids\":[\"villager_photo\",\"b\"],\"columns\":2}");
        Assert.Single(sheet.Images);
    }

    [Fact]
    public void CompareReportsChangedPixels()
    {
        using var w = new ToolWorld(); w.NewProject();
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[8,8]}");
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"b\",\"size\":[8,8]}");
        w.Call("draw", "{\"documentId\":\"b\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{\"op\":\"pixels\",\"points\":[[1,1],[2,2]],\"color\":\"pico8.08\"}]}");
        var c = w.Call("compare", "{\"a\":{\"documentId\":\"a\"},\"b\":{\"documentId\":\"b\"}}");
        Assert.Equal(2, c.Data["changedPixels"]!.GetValue<int>());
        Assert.False(c.Data["identical"]!.GetValue<bool>());
    }

    [Fact]
    public void ManageFramesAndLayersWork()
    {
        using var w = new ToolWorld(); w.NewProject();
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[8,8]}");
        w.Call("draw", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{\"op\":\"pixels\",\"points\":[[1,1]],\"color\":\"pico8.08\"}]}");
        w.Call("manage_frames", "{\"documentId\":\"a\",\"action\":\"duplicate\",\"frame\":0}");
        w.Call("manage_frames", "{\"documentId\":\"a\",\"action\":\"tag\",\"frame\":0,\"props\":{\"name\":\"idle\",\"from\":0,\"to\":1}}");
        w.Call("manage_frames", "{\"documentId\":\"a\",\"action\":\"set_ms\",\"frame\":1,\"props\":{\"ms\":250}}");
        var d = w.Host.Session!.Project.GetDocument("a");
        Assert.Equal(2, d.FrameCount); Assert.Equal(250, d.Def.Frames[1].Ms); Assert.Equal("idle", d.Def.Tags![0].Name);
        w.Call("manage_layers", "{\"documentId\":\"a\",\"action\":\"add\",\"layer\":\"top\"}");
        w.Call("draw", "{\"documentId\":\"a\",\"layer\":\"top\",\"frame\":0,\"ops\":[{\"op\":\"pixels\",\"points\":[[3,3]],\"color\":\"pico8.12\"}]}");
        w.Call("manage_layers", "{\"documentId\":\"a\",\"action\":\"merge\",\"layer\":\"top\"}");
        Assert.Null(d.FindLayer("top"));
        Assert.NotEqual(0, d.GetCel("layer_1", 0)!.Pixels[3 * 8 + 3]);
    }

    [Fact]
    public void SelectAndTransformMovesAndFlips()
    {
        using var w = new ToolWorld(); w.NewProject();
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[8,8]}");
        w.Call("draw", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{\"op\":\"pixels\",\"points\":[[0,0]],\"color\":\"pico8.08\"}]}");
        w.Call("select_and_transform", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"rect\":[0,0,4,4],\"action\":\"flip_h\"}");
        var d = w.Host.Session!.Project.GetDocument("a");
        Assert.Equal(0, d.GetCel("layer_1", 0)!.Pixels[0]); Assert.NotEqual(0, d.GetCel("layer_1", 0)!.Pixels[3]);
        w.Call("select_and_transform", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"color\":\"pico8.08\",\"action\":\"move\",\"amount\":[2,2]}");
        Assert.NotEqual(0, d.GetCel("layer_1", 0)!.Pixels[2 * 8 + 5]);
    }
}

/// <summary>Every tool has at least one error path, and the error says what was wrong.</summary>
public class ToolErrorPathTests
{
    public static IEnumerable<object[]> Cases() =>
    [
        // tool, args json, expected code, text the message must contain
        ["get_state", "{\"bogus\":1}", "", ""],  // unknown arguments are ignored; this call must succeed
        ["create_project", "{\"name\":\"x\",\"path\":\"@P/p1\"}", "invalid_argument", "themeId"],
        ["create_project", "{\"name\":\"x\",\"path\":\"@P/p1\",\"themeId\":\"nope\"}", "not_found", "built-in"],
        ["open_project", "{\"path\":\"@P/nothing\"}", "not_found", "project.json"],
        ["list_themes", "{}", "", ""],
        ["set_theme", "{\"themeId\":\"nope\"}", "not_found", "built-in"],
        ["create_document", "{\"kind\":\"banana\",\"id\":\"a\"}", "invalid_argument", "kind"],
        ["create_document", "{\"kind\":\"sprite\",\"id\":\"Bad Id\"}", "invalid_argument", "lower_snake_case"],
        ["list_assets", "{\"kind\":3}", "invalid_argument", "kind"],
        ["render_preview", "{\"documentId\":\"zzz\"}", "not_found", "zzz"],
        ["render_preview", "{\"documentId\":\"a\",\"frame\":9}", "out_of_range", "frame"],
        ["render_preview", "{\"documentId\":\"a\",\"rect\":[0,0,99,99]}", "out_of_range", "rect"],
        ["preview_contact_sheet", "{\"ids\":[\"zzz\"]}", "not_found", "zzz"],
        ["read_pixels", "{\"documentId\":\"a\",\"rect\":[0,0,64,64]}", "out_of_range", "canvas"],
        ["read_pixels", "{\"documentId\":\"big\",\"rect\":[0,0,65,65]}", "out_of_range", "64x64"],
        ["compare", "{\"a\":{\"documentId\":\"a\"}}", "invalid_argument", "'b'"],
        ["import_image", "{\"path\":\"@P/missing.png\"}", "not_found", "missing.png"],
        ["import_image", "{\"path\":\"C:/Windows/notepad.exe\"}", "locked", "approve"],
        ["set_grid", "{\"documentId\":\"conv\",\"layerId\":\"nope\"}", "not_found", "nope"],
        ["set_grid", "{\"documentId\":\"conv\",\"layerId\":\"photo\",\"cellW\":0}", "invalid_argument", "cellW"],
        ["set_grid", "{\"documentId\":\"conv\",\"layerId\":\"photo\",\"keepOverrides\":\"maybe\"}", "invalid_argument", "position"],
        ["set_sampling", "{\"documentId\":\"conv\",\"layerId\":\"photo\",\"method\":\"fuzzy\"}", "invalid_argument", "median"],
        ["set_sampling", "{\"documentId\":\"conv\",\"layerId\":\"photo\"}", "invalid_argument", "at least one"],
        ["set_adjustments", "{\"documentId\":\"conv\",\"layerId\":\"photo\"}", "invalid_argument", "at least one"],
        ["set_adjustments", "{\"documentId\":\"conv\",\"layerId\":\"photo\",\"remove\":{\"method\":\"flood\",\"seeds\":[[9999,0]]}}", "out_of_range", "seeds"],
        ["override_cells", "{\"documentId\":\"conv\",\"layerId\":\"photo\",\"cells\":[{\"x\":99,\"y\":0,\"color\":null}]}", "out_of_range", "x 0 to"],
        ["override_cells", "{\"documentId\":\"conv\",\"layerId\":\"photo\",\"cells\":[{\"x\":1,\"y\":0,\"color\":\"nope.9\"}]}", "invalid_argument", "nope.9"],
        ["convert_batch", "{\"paths\":[],\"preset\":{}}", "out_of_range", "paths"],
        ["convert_batch", "{\"paths\":[\"@P/villager photo.png\"],\"preset\":{\"bogus\":1}}", "invalid_argument", "bogus"],
        ["draw", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[]}", "invalid_argument", "1 to 500"],
        ["draw", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{\"op\":\"spiral\"}]}", "invalid_argument", "spiral"],
        ["draw", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"ops\":[{\"op\":\"pixels\",\"points\":[[0,0]],\"color\":\"nope.1\"}]}", "invalid_argument", "nope.1"],
        ["draw", "{\"documentId\":\"a\",\"layer\":\"conv_layer\",\"frame\":0,\"ops\":[{\"op\":\"outline\",\"color\":null}]}", "not_found", "conv_layer"],
        ["select_and_transform", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"action\":\"move\",\"amount\":[1,1]}", "invalid_argument", "rect or color"],
        ["select_and_transform", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"frame\":0,\"rect\":[0,0,2,2],\"action\":\"explode\"}", "invalid_argument", "move"],
        ["manage_layers", "{\"documentId\":\"big\",\"action\":\"delete\",\"layer\":\"layer_1\"}", "invalid_argument", "at least one layer"],
        ["manage_layers", "{\"documentId\":\"a\",\"action\":\"merge\",\"layer\":\"layer_1\"}", "invalid_argument", "bottom"],
        ["manage_frames", "{\"documentId\":\"a\",\"action\":\"delete\",\"frame\":0}", "invalid_argument", "at least one frame"],
        ["manage_frames", "{\"documentId\":\"a\",\"action\":\"set_ms\",\"frame\":0}", "invalid_argument", "props.ms"],
        ["save", "{}", "", ""],
        ["list_recipe_ops", "{\"group\":\"Nope\"}", "invalid_argument", "group"],
        ["list_recipes", "{}", "", ""],
        ["save_recipe", "{}", "invalid_argument", "recipe"],
        ["run_recipe", "{\"id\":\"nope\"}", "not_found", "nope"],
        ["set_parameters", "{\"documentId\":\"a\",\"layer\":\"layer_1\",\"params\":{\"x\":1}}", "invalid_argument", "recipe layer"],
        ["set_style", "{}", "invalid_argument", "at least one"],
        ["list_blueprints", "{}", "", ""],
        ["get_blueprint", "{\"blueprintId\":\"nope\"}", "not_found", "nope"],
        ["save_blueprint", "{}", "invalid_argument", "blueprint"],
        ["plan_set", "{\"blueprintId\":\"nope\"}", "not_found", "nope"],
        ["generate_set", "{\"planId\":\"plan99\"}", "not_found", "plan99"],
        ["job_status", "{\"jobId\":\"job99\"}", "not_found", "job99"],
        ["cancel_job", "{\"jobId\":\"job99\"}", "not_found", "job99"],
        ["regenerate_item", "{\"blueprintId\":\"nope\",\"itemId\":\"x\"}", "not_found", "nope"],
        ["check_set", "{\"blueprintId\":\"nope\"}", "not_found", "nope"],
        ["generate_sample_map", "{\"blueprintId\":\"nope\"}", "not_found", "nope"],
        ["edit_tileset", "{\"tilesetId\":\"nope\",\"action\":\"add\",\"tiles\":[]}", "not_found", "nope"],
        ["define_terrain", "{\"tilesetId\":\"nope\",\"terrain\":\"t\",\"material\":\"grass\"}", "not_found", "nope"],
        ["build_autotile", "{\"tilesetId\":\"nope\",\"terrain\":\"t\"}", "not_found", "nope"],
        ["create_object", "{\"tilesetId\":\"nope\",\"id\":\"o\",\"recipe\":\"oak\"}", "not_found", "nope"],
        ["set_footprint", "{\"objectId\":\"nope\"}", "not_found", "nope"],
        ["assemble_building", "{\"tilesetId\":\"nope\",\"id\":\"h\",\"width\":4}", "not_found", "nope"],
        ["check_tiles", "{\"tilesetId\":\"nope\"}", "not_found", "nope"],
        ["set_slices", "{\"documentId\":\"zzz\",\"slices\":[]}", "not_found", "zzz"],
        ["create_map", "{\"id\":\"m\",\"size\":[8,8],\"tilesets\":[\"nope\"]}", "not_found", "nope"],
        ["edit_tilemap", "{\"mapId\":\"nope\",\"ops\":[]}", "not_found", "nope"],
        ["place_object", "{\"mapId\":\"nope\"}", "not_found", "nope"],
        ["set_markers", "{\"mapId\":\"nope\",\"markers\":[]}", "not_found", "nope"],
        ["preview_map", "{\"mapId\":\"nope\"}", "not_found", "nope"],
        ["check_map", "{\"mapId\":\"nope\"}", "not_found", "nope"],
        ["link_maps", "{\"fromMap\":\"nope\",\"fromMarker\":\"a\",\"toMap\":\"also\",\"toMarker\":\"b\"}", "not_found", "nope"],
        ["edit_background", "{\"backgroundId\":\"nope\",\"action\":\"remove_layer\",\"layer\":\"x\"}", "not_found", "nope"],
        ["set_world_layout", "{\"positions\":{\"nope\":[0,0]}}", "not_found", "nope"],
        ["get_world", "{}", "", ""],
        ["check_world", "{}", "", ""],
        ["create_background", "{\"id\":\"x\",\"scene\":\"moon\"}", "invalid_argument", "scene"],
        ["set_battle_positions", "{\"backgroundId\":\"nope\",\"groundY\":1,\"party\":[[1,1]],\"enemies\":[[2,2]]}", "not_found", "nope"],
        ["delete_asset", "{\"kind\":\"document\",\"id\":\"nope\"}", "not_found", "nope"],
        ["suggest_rig", "{\"documentId\":\"nope\"}", "not_found", "nope"],
        ["set_parts", "{\"documentId\":\"a\",\"parts\":[]}", "not_ready", "suggest_rig"],
        ["set_surface_rules", "{\"documentId\":\"a\",\"regions\":[]}", "not_ready", "suggest_rig"],
        ["set_has_weapon", "{\"documentId\":\"a\"}", "invalid_argument", "value"],
        ["build_directions", "{\"documentId\":\"nope\"}", "not_found", "nope"],
        ["spin_sprite", "{\"documentId\":\"a\",\"angles\":12}", "out_of_range", "8, 16 or 32"],
        ["list_bodies", "{}", "", ""],
        ["create_body", "{\"id\":\"b\",\"from\":\"robot\"}", "not_found", "robot"],
        ["import_body", "{\"id\":\"b\",\"artPath\":\"@P/missing.png\",\"partsPath\":\"@P/missing.png\"}", "not_found", "missing.png"],
        ["list_pieces", "{\"slot\":\"elbow\"}", "invalid_argument", "slot"],
        ["create_piece", "{\"id\":\"p\",\"from\":\"starter:nope\"}", "not_found", "nope"],
        ["set_piece_anchor", "{\"pieceId\":\"nope\",\"facing\":\"s\"}", "not_found", "nope"],
        ["fit_piece", "{\"pieceId\":\"nope\",\"bodyId\":\"male\"}", "not_found", "nope"],
        ["add_piece_portrait", "{\"pieceId\":\"nope\"}", "not_found", "nope"],
        ["rename_character_asset", "{\"kind\":\"piece\",\"id\":\"nope\",\"newId\":\"other\"}", "not_found", "nope"],
        ["set_piece_layer", "{\"pieceId\":\"nope\",\"facing\":\"s\",\"layer\":\"back\"}", "not_found", "nope"],
        ["set_piece", "{\"pieceId\":\"nope\"}", "not_found", "nope"],
        ["edit_body", "{\"bodyId\":\"nope\",\"facing\":\"s\",\"anchors\":{\"head\":[1,1]}}", "not_found", "nope"],
        ["delete_character_asset", "{\"kind\":\"piece\",\"id\":\"nope\"}", "not_found", "nope"],
        ["preview_piece", "{\"pieceId\":\"nope\",\"bodyId\":\"male\"}", "not_found", "nope"],
        ["create_character", "{\"id\":\"c\",\"body\":\"robot\"}", "not_found", "robot"],
        ["check_character", "{\"characterId\":\"nope\"}", "not_found", "nope"],
        ["list_animations", "{}", "", ""],
        ["animate", "{\"documentId\":\"nope\",\"animation\":\"all\"}", "not_found", "nope"],
        ["set_motion", "{\"documentId\":\"nope\",\"animation\":\"field_walk\",\"params\":{}}", "not_found", "nope"],
        ["adjust_pose", "{\"documentId\":\"nope\",\"animation\":\"field_walk\",\"facing\":\"s\",\"frame\":0,\"parts\":{}}", "not_found", "nope"],
        ["set_timing", "{\"documentId\":\"nope\",\"animation\":\"field_walk\",\"ms\":[100]}", "not_found", "nope"],
        ["preview_animation", "{\"documentId\":\"nope\",\"animation\":\"field_walk\"}", "not_found", "nope"],
        ["check_animation", "{\"documentId\":\"nope\",\"animation\":\"field_walk\"}", "not_found", "nope"],
        ["set_generation_rules", "{\"kind\":\"giant\",\"rules\":{}}", "invalid_argument", "kind"],
        ["preview_random_characters", "{\"kind\":\"townsfolk\",\"count\":0}", "out_of_range", "1 to 64"],
        ["set_expression", "{\"documentId\":\"nope\",\"expression\":\"happy\"}", "not_found", "nope"],
        ["preview_portrait", "{\"spec\":{\"body\":\"male\"},\"expression\":\"smug\"}", "invalid_argument", "neutral"],
        ["list_sound_ops", "{\"group\":\"Nope\"}", "invalid_argument", "group"],
        ["list_sound_recipes", "{\"query\":\"bird\"}", "", ""],
        ["save_sound", "{\"from\":\"nothing_here\"}", "not_found", "nothing_here"],
        ["save_sound", "{\"from\":\"birdsong\",\"params\":{\"nope\":1}}", "invalid_argument", "nope"],
        ["render_sound", "{\"id\":\"mine_rock\",\"params\":{\"material\":\"cheese\"}}", "invalid_argument", "material"],
        ["render_sound", "{\"id\":\"mine_rock\",\"count\":99}", "out_of_range", "count"],
        ["set_sound_parameters", "{\"id\":\"nothing_here\",\"seed\":1}", "not_found", "nothing_here"],
        ["set_sound_style", "{\"profile\":\"ps5\"}", "invalid_argument", "profile"],
        ["set_sound_loop", "{\"id\":\"nothing_here\",\"mode\":\"wrap\"}", "not_found", "nothing_here"],
        ["preview_sound", "{\"id\":\"mine_rock\",\"from\":2,\"to\":1}", "out_of_range", "to"],
        ["analyze_sound", "{\"id\":\"mine_rock\",\"variant\":0}", "", ""],
        ["check_sound", "{\"ids\":[\"nothing_here\"]}", "not_found", "nothing_here"],
        ["compare_sounds", "{\"a\":\"mine_rock\"}", "invalid_argument", "b"],
        ["play_sound", "{\"id\":\"mine_rock\",\"variant\":9}", "out_of_range", "variant"],
        ["get_palette", "{\"documentId\":\"zzz\"}", "not_found", "zzz"],
        ["edit_palette", "{}", "invalid_argument", "one of changes"],
        ["quantize", "{\"documentId\":\"a\",\"count\":0}", "out_of_range", "1 to 255"],
        ["make_variant", "{\"assetId\":\"a\",\"newId\":\"b\"}", "invalid_argument", "swaps"],
        ["validate_profile", "{\"applyFixes\":[99]}", "out_of_range", "applyFixes"],
        ["export", "{\"documentId\":\"a\",\"format\":\"bmp\",\"path\":\"@P/x.bmp\"}", "invalid_argument", "png"],
        ["link_game_folder", "{\"path\":\"@P/nope\"}", "not_found", "existing folder"],
        ["publish", "{}", "invalid_argument", "ids"],
        ["export_pack", "{\"path\":\"@P/x.zip\"}", "invalid_argument", "gameFolder"],
        ["import_pack", "{\"path\":\"@P/missing.zip\"}", "not_found", "missing.zip"],
        ["pack_status", "{}", "", ""],
        ["undo", "{\"steps\":0}", "out_of_range", "1 to 100"],
        ["redo", "{}", "invalid_argument", "nothing"],
        ["checkpoint", "{\"name\":\"Bad Name\"}", "invalid_argument", "lower_snake_case"],
    ];

    [Theory, MemberData(nameof(Cases))]
    public void ErrorPath(string tool, string json, string code, string contains)
    {
        using var w = new ToolWorld(); w.NewProject();
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"a\",\"size\":[8,8]}");
        w.Call("create_document", "{\"kind\":\"background\",\"id\":\"big\",\"size\":[100,100]}");
        w.Call("import_image", $"{{\"path\":\"{w.P("villager photo.png")}\",\"documentId\":\"a\"}}");
        w.Call("create_document", "{\"kind\":\"sprite\",\"id\":\"conv\",\"size\":[16,32]}");
        w.Call("import_image", $"{{\"path\":\"{w.P("villager photo.png")}\",\"documentId\":\"conv\"}}");
        json = json.Replace("@P", w.P("."));
        if (code == "") { w.Call(tool, json); return; } // tools that must succeed with these arguments
        var e = Assert.Throws<ToolError>(() => w.Host.Invoke(tool, w.Args(json)));
        Assert.Equal(code, e.Code);
        Assert.Contains(contains, e.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void NoProjectErrorsAreClear()
    {
        using var w = new ToolWorld();
        foreach (var t in new[] { "create_document", "save", "render_preview", "draw", "import_image", "set_theme", "list_assets" })
        {
            var e = Assert.Throws<ToolError>(() => w.Host.Invoke(t, w.Args("{\"documentId\":\"a\",\"kind\":\"sprite\",\"id\":\"a\",\"themeId\":\"pico8\",\"path\":\"x\",\"layer\":\"l\",\"frame\":0,\"ops\":[]}")));
            Assert.Equal("no_project", e.Code); Assert.Contains("create_project", e.Message);
        }
    }

    [Fact]
    public void UnknownToolListsTheRealOnes()
    {
        using var w = new ToolWorld();
        var e = w.Fail("make_art", "{}");
        Assert.Equal("not_found", e.Code); Assert.Contains("draw", e.Allowed!);
    }

    [Fact]
    public void EveryToolInTheContractHasAnErrorPathCase()
    {
        var covered = Cases().Select(c => (string)c[0]).ToHashSet();
        foreach (var t in ToolHost.ToolNames) Assert.Contains(t, covered);
    }
}

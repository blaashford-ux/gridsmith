using System.Text.Json;
using System.Text.Json.Nodes;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Api;

// The same changes the app's body, piece and character windows make, available to Claude.
public sealed partial class ToolHost
{
    private ToolResponse SetPieceTool(Args a)
    {
        var s = Need(); string pid = a.Str("pieceId");
        var pc = s.Project.Pieces.GetValueOrDefault(pid) ?? throw new ToolError("not_found", $"pieceId: piece '{pid}' does not exist. Pieces: {string.Join(", ", s.Project.Pieces.Keys)}.", "pieceId", s.Project.Pieces.Keys);
        var bodies = a.Arr("bodies")?.Select(x => x!.GetValue<string>()).ToList(); var hides = a.Arr("hides")?.Select(x => x!.GetValue<string>()).ToList();
        Dictionary<string, double>? angles = a.Obj("gripAngles")?.ToDictionary(kv => kv.Key, kv => kv.Value!.GetValue<double>());
        Dictionary<string, PieceRole>? roles = null;
        if (a.Obj("roles") is { } ro)
        {
            roles = new();
            foreach (var (name, v) in ro)
            {
                var o = v as JsonObject ?? throw new ToolError("invalid_argument", $"set_piece: roles.{name} must be {{swatch?, levels?, colors?}}.", "roles");
                roles[name] = new PieceRole { Swatch = o["swatch"]?.GetValue<string>() ?? name, Levels = o["levels"]?.GetValue<int>() ?? 1, Colors = o["colors"]?.AsArray().Select(x => x!.GetValue<string>()).ToList() };
            }
        }
        try { s.Execute(new EditPieceCommand(pid, new PieceEdit(a.Opt("name"), bodies, a.OptBool("oneSided"), a.IntArr("gripPoint", 2), angles, hides, roles))); }
        catch (CommandException e) { throw new ToolError("invalid_argument", "set_piece: " + e.Message, "pieceId"); }
        var now = s.Project.Pieces[pid];
        return new ToolResponse { Data = Ok(new JsonObject { ["pieceId"] = pid, ["name"] = now.Name, ["bodies"] = JsonSerializer.SerializeToNode(now.Bodies), ["oneSided"] = now.IsOneSided, ["grip"] = JsonSerializer.SerializeToNode(now.Grip), ["hides"] = JsonSerializer.SerializeToNode(now.Hides), ["roles"] = JsonSerializer.SerializeToNode(now.Roles) }, [pid]) };
    }

    private ToolResponse EditBodyTool(Args a)
    {
        var s = Need(); string id = a.Str("bodyId"), facing = a.Str("facing"); Facing.Require(facing, "facing");
        if (Facing.IsMirrored(facing)) throw new ToolError("invalid_argument", $"edit_body: '{facing}' is a mirror of '{Facing.Source(facing)}'. Edit {Facing.Source(facing)} instead.", "facing", Facing.Built);
        static char One(JsonNode? n, string field) { string v = n?.GetValue<string>() ?? ""; if (v.Length != 1) throw new ToolError("invalid_argument", $"edit_body: {field} must be exactly one character.", field); return v[0]; }
        List<(int X, int Y, char Pixel, char? Part)>? pixels = null; List<(int X, int Y, char Part)>? parts = null; Dictionary<string, int[]>? anchors = null;
        if (a.Arr("pixels") is { } pa) { pixels = []; foreach (var n in pa) { var t = n!.AsArray(); pixels.Add((t[0]!.GetValue<int>(), t[1]!.GetValue<int>(), One(t[2], "pixels[2]"), t.Count > 3 && t[3] != null ? One(t[3], "pixels[3]") : null)); } }
        if (a.Arr("parts") is { } pp) { parts = []; foreach (var n in pp) { var t = n!.AsArray(); parts.Add((t[0]!.GetValue<int>(), t[1]!.GetValue<int>(), One(t[2], "parts[2]"))); } }
        if (a.Obj("anchors") is { } an) anchors = an.ToDictionary(kv => kv.Key, kv => kv.Value!.AsArray().Select(v => v!.GetValue<int>()).ToArray());
        if (pixels == null && parts == null && anchors == null) throw new ToolError("invalid_argument", "edit_body: give pixels, parts or anchors.", "pixels");
        try { s.Execute(new EditBodyCommand(id, new BodyEdit(facing, pixels, parts, anchors))); }
        catch (CommandException e) { throw new ToolError(e.Message.Contains("does not exist") ? "not_found" : "invalid_argument", "edit_body: " + e.Message, "bodyId"); }
        var b = BodyLibrary.Get(s.Project, id); var r = new ToolResponse { Data = Ok(new JsonObject { ["bodyId"] = id, ["facing"] = facing, ["problems"] = new JsonArray(b.Problems().Select(x => (JsonNode?)x).ToArray()) }, [id]) };
        r.Images.Add(SheetOf(s.Project, $"body {id}", b.DrawnFacings.Select(f => (f, b.Render(s.Project.Theme, f))).ToList(), 5, 5)); return r;
    }

    private ToolResponse DeleteCharacterAssetTool(Args a)
    {
        var s = Need(); string kind = a.OneOf("kind", "body", "piece", "character", "rig", "motion"), id = a.Str("id");
        Command cmd = kind switch
        {
            "body" => new DeleteBodyCommand(id), "piece" => new DeletePieceCommand(id), "character" => new DeleteCharacterCommand(id),
            "rig" => new DeleteRigCommand(id), _ => new DeleteMotionCommand(id),
        };
        try { s.Execute(cmd); }
        catch (CommandException e) { throw new ToolError(e.Message.Contains("does not exist") ? "not_found" : "invalid_argument", "delete_character_asset: " + e.Message, "id"); }
        return new ToolResponse { Data = Ok(new JsonObject { ["kind"] = kind, ["id"] = id, ["deleted"] = true }, [id]) };
    }

    private ToolResponse AddPiecePortraitTool(Args a)
    {
        var s = Need(); string pid = a.Str("pieceId"); bool back = a.OptBool("back") ?? false;
        try { s.Execute(new AddPiecePortraitCommand(pid, back)); }
        catch (CommandException e) { throw new ToolError(e.Message.Contains("does not exist") && e.Message.StartsWith("pieceId") ? "not_found" : "invalid_argument", "add_piece_portrait: " + e.Message, "pieceId"); }
        string doc = back ? $"piece:{pid}:portrait.back" : $"piece:{pid}:portrait";
        return new ToolResponse { Data = Ok(new JsonObject { ["pieceId"] = pid, ["paintWith"] = $"draw documentId \"{doc}\", layer \"art\", frame 0 (96x96, over the bust)" }, [pid]) };
    }

    private ToolResponse SetPieceLayerTool(Args a)
    {
        var s = Need(); string pid = a.Str("pieceId"), facing = a.Str("facing"), layer = a.Str("layer"); bool remove = a.OptBool("remove") ?? false;
        try { s.Execute(new SetPieceLayerCommand(pid, facing, layer, remove)); }
        catch (CommandException e)
        {
            string code = e.Message.StartsWith("pieceId") && e.Message.Contains("does not exist") ? "not_found" : "invalid_argument";
            throw new ToolError(code, "set_piece_layer: " + e.Message, e.Message.StartsWith("layer") ? "layer" : e.Message.StartsWith("facing") ? "facing" : "pieceId", e.Message.StartsWith("layer") ? SetPieceLayerCommand.Layers : null);
        }
        string doc = $"piece:{pid}:{facing}.{layer}";
        return new ToolResponse { Data = Ok(new JsonObject { ["pieceId"] = pid, ["facing"] = facing, ["layer"] = layer, ["removed"] = remove, ["paintWith"] = remove ? "nothing: the layer is gone" : $"draw documentId \"{doc}\", layer \"art\", frame 0" + (layer == "hide" ? " (any painted pixel is cut out of the slots the piece hides)" : " (drawn behind the body)") }, [pid]) };
    }

    private ToolResponse RenameCharacterAssetTool(Args a)
    {
        var s = Need(); string kind = a.OneOf("kind", "body", "piece", "character"), id = a.Str("id"), to = a.Str("newId");
        var k = kind switch { "body" => CharacterAssetKind.Body, "piece" => CharacterAssetKind.Piece, _ => CharacterAssetKind.Character };
        try { s.Execute(new RenameCharacterAssetCommand(k, id, to)); }
        catch (CommandException e) { throw new ToolError(e.Message.Contains("does not exist") ? "not_found" : "invalid_argument", "rename_character_asset: " + e.Message, e.Message.StartsWith("newId") ? "newId" : "id"); }
        return new ToolResponse { Data = Ok(new JsonObject { ["kind"] = kind, ["id"] = to, ["was"] = id, ["note"] = kind == "piece" ? "The piece's art documents were renamed with it (piece:<newId>:<facing>)." : kind == "character" ? "Its built animations were renamed with it." : "Characters and pieces that use the body now name it." }, [to]) };
    }
}

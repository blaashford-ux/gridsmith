using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Export;

/// <summary>Portrait export: the bust body, the expression sheet (one frame per expression, tagged by name) and each piece's portrait art, all in the swap key colours shared with the sprites.</summary>
public static class PortraitExport
{
    private static string Sha(byte[] b) => "sha256:" + Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    private static byte[] Keyed(Project p, Img img, PieceFile? piece, Dictionary<string, List<string>>? swap, HashSet<string> roles)
        => LayeredColors.ToRgba(p, img, r => { roles.Add(r); return SwapRoles.Keys(r); }, piece, swap);

    public static List<LayerAsset> Build(Project p, IReadOnlyList<CharacterFile> characters)
    {
        var res = new List<LayerAsset>(); var f = BustLibrary.File; int w = f.Size[0], h = f.Size[1];
        var busts = characters.Where(c => c.Source == null).Select(c => BustLibrary.BustFor(c.Body)).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        if (busts.Count == 0) return res;
        LayeredExport.CheckKeys(p);
        JsonObject Entry(string id, string slot, IEnumerable<string>? bodies, List<(string Path, byte[] Bytes)> files, JsonObject sheet, HashSet<string> roles, int order) => new()
        {
            ["id"] = id, ["type"] = "portrait", ["slot"] = slot, ["bodies"] = new JsonArray((bodies ?? []).Select(b => (JsonNode?)b).ToArray()), ["frame"] = new JsonArray(w, h), ["origin"] = new JsonArray(f.Anchor[0] / (double)w, (f.Anchor[1] + 1) / (double)h),
            ["files"] = new JsonArray(files.Select(x => (JsonNode?)new JsonObject { ["path"] = x.Path, ["hash"] = Sha(x.Bytes) }).ToArray()), ["sheet"] = sheet, ["order"] = order,
            ["swapRoles"] = new JsonArray(roles.OrderBy(r => r, StringComparer.Ordinal).Select(r => (JsonNode?)r).ToArray()),
        };
        foreach (var bust in busts)
        {
            var roles = new HashSet<string>(); var (png, json) = LayeredExport.Sheet([Keyed(p, PortraitRender.Body(p, bust), null, null, roles)], w, h, [100], [("body", 0, 0)], $"portrait_body_{bust}.png");
            string nm = $"portraits/body/portrait_body_{bust}"; var files = new List<(string, byte[])> { ($"{nm}.png", png), ($"{nm}.json", GsJson.NodeToBytes(json)) };
            res.Add(new LayerAsset($"portrait_body_{bust}", "portrait", files, Entry($"portrait_body_{bust}", "body", [bust], files, new JsonObject { ["image"] = $"{nm}.png", ["data"] = $"{nm}.json" }, roles, 0)));
            var eroles = new HashSet<string>(); var expr = BustLibrary.Expressions;
            var (ep, ej) = LayeredExport.Sheet(expr.Select(e => Keyed(p, PortraitRender.Expression(p, bust, e), null, null, eroles)).ToList(), w, h, expr.Select(_ => 100).ToList(), expr.Select((e, i) => (e, i, i)).ToList(), $"portrait_expression_{bust}.png");
            string en = $"portraits/expression/portrait_expression_{bust}"; var efiles = new List<(string, byte[])> { ($"{en}.png", ep), ($"{en}.json", GsJson.NodeToBytes(ej)) };
            var entry = Entry($"portrait_expression_{bust}", "expression", [bust], efiles, new JsonObject { ["image"] = $"{en}.png", ["data"] = $"{en}.json" }, eroles, 10); entry["expressions"] = new JsonArray(expr.Select(e => (JsonNode?)e).ToArray());
            res.Add(new LayerAsset($"portrait_expression_{bust}", "portrait", efiles, entry));
        }
        foreach (var pid in characters.Where(c => c.Source == null).SelectMany(c => c.Pieces).Distinct().OrderBy(x => x, StringComparer.Ordinal))
        {
            var piece = p.Pieces[pid]; var front = PortraitRender.PieceArt(p, piece, false); var back = PortraitRender.PieceArt(p, piece, true); if (front == null && back == null) continue;
            var roles = new HashSet<string>(); string slot = LayeredExport.GameSlot(piece); string dir = $"portraits/{slot}"; var files = new List<(string, byte[])>(); var sheet = new JsonObject();
            if (front != null) { var (pp, pj) = LayeredExport.Sheet([Keyed(p, front, piece, piece.Portrait?.Swap, roles)], w, h, [100], [("front", 0, 0)], $"portrait_{pid}.png"); files.Add(($"{dir}/portrait_{pid}.png", pp)); files.Add(($"{dir}/portrait_{pid}.json", GsJson.NodeToBytes(pj))); sheet["image"] = $"{dir}/portrait_{pid}.png"; sheet["data"] = $"{dir}/portrait_{pid}.json"; }
            if (back != null) { var (bp, bj) = LayeredExport.Sheet([Keyed(p, back, piece, piece.Portrait?.Swap, roles)], w, h, [100], [("back", 0, 0)], $"portrait_{pid}_back.png"); files.Add(($"{dir}/portrait_{pid}_back.png", bp)); files.Add(($"{dir}/portrait_{pid}_back.json", GsJson.NodeToBytes(bj))); sheet["back"] = new JsonObject { ["image"] = $"{dir}/portrait_{pid}_back.png", ["data"] = $"{dir}/portrait_{pid}_back.json" }; }
            var entry = Entry($"portrait_{pid}", slot, null, files, sheet, roles, PortraitRender.OrderOf(piece, false)); entry["item"] = pid;
            res.Add(new LayerAsset($"portrait_{pid}", "portrait", files, entry));
        }
        return res;
    }
}

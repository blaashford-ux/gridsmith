using Avalonia.Controls;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

/// <summary>The lists and previews the pickers show: one place so every picker looks the same.</summary>
internal static class AssetPreviews
{
    /// <summary>The open project, so pickers deep inside dialogs can show previews of its assets.</summary>
    public static Project? Current { get; set; }

    public static List<PickItem> Materials(IEnumerable<string> mats) => mats.Select(m => new PickItem(m, m, "Colour family", null, () =>
        Current is { } p && p.Theme.File.Ramps.TryGetValue(m, out var r) ? PickPreview.Swatches(r.Select(id => (id, p.Theme.Resolve(id).ToHex())), 28) : PickPreview.Text(m))).ToList();

    /// <summary>Plain choices with a sentence about each, shown as the preview.</summary>
    public static List<PickItem> Choices(params (string Id, string About)[] items) => items.Select(i => new PickItem(i.Id, i.Id, i.About, null, () => PickPreview.Text(i.About))).ToList();

    public static Control? DocPreview(Project p, string docId, int frame = 0)
    {
        if (!p.Documents.TryGetValue(docId, out var d)) return null;
        int sc = Math.Max(1, Math.Min(8, 320 / Math.Max(d.Width, d.Height)));
        return PickPreview.Png(PngExport.RenderFrame(p, d, Math.Min(frame, d.FrameCount - 1), sc));
    }

    public static string DocInfo(Core.Documents.Document d) => $"{d.Width}x{d.Height}" + (d.FrameCount > 1 ? $" · {d.FrameCount} frames" : "");

    public static List<PickItem> Documents(Project p, Func<Core.Documents.Document, bool>? where = null, string? group = null)
        => p.Documents.Values.Where(d => where?.Invoke(d) ?? true).OrderBy(d => d.Id, StringComparer.Ordinal)
            .Select(d => new PickItem(d.Id, d.Id, DocInfo(d), group ?? (AssetModel.KindOfDocument(p, d) is { } k ? AssetModel.Label(k) : d.Def.Kind), () => DocPreview(p, d.Id))).ToList();

    public static List<PickItem> Tilesets(Project p, Func<string, bool>? where = null)
        => p.Tilesets.Values.Where(t => where?.Invoke(t.Id) ?? true).OrderBy(t => t.Id, StringComparer.Ordinal)
            .Select(t => new PickItem(t.Id, t.Id, $"{t.TileSize}px · {t.Tiles.Count} tiles · {t.Terrains.Count} terrains · {t.Objects.Count} objects", null, () => DocPreview(p, t.Id))).ToList();

    public static List<PickItem> Themes() => BundledThemes.Ids().Select(id => new PickItem(id, id, null, null, () =>
    {
        var f = GsJson.Read<ThemeFile>(BundledThemes.Bytes(id), "theme", 1, id);
        var sp = new StackPanel { Spacing = 8 };
        sp.Children.Add(PickPreview.Text($"{f.Name}: {f.Colors.Count} colours" + (f.Credit != null ? "\n" + f.Credit : "")));
        sp.Children.Add(PickPreview.Swatches(f.Colors.Select(c => (c.Id, c.Hex)), 20));
        return sp;
    })).ToList();

    public static List<PickItem> Scenes(Project p) => BackgroundBuilder.Scenes.Select(s => new PickItem(s, s.Replace('_', ' '), "Battle background scene (layers: sky, distance, ground...)", null, () =>
    {
        // composited from the generated layers directly, so previewing never touches the project
        var (bg, pngs) = BackgroundBuilder.Build(p, "pick_preview", s, 1); int w = bg.Size[0], h = bg.Size[1]; var px = new byte[w * h * 4];
        foreach (var l in bg.Layers)
        {
            var (iw, ih, rgba) = Png.ReadRgba(pngs[l.Image]);
            for (int y = 0; y < Math.Min(h, ih); y++) for (int x = 0; x < Math.Min(w, iw); x++) { int o = (y * iw + x) * 4; if (rgba[o + 3] != 0) Buffer.BlockCopy(rgba, o, px, (y * w + x) * 4, 4); }
        }
        return PickPreview.Png(Core.Api.Previews.Render(px, w, h, null, 1, false), 520, 300);
    })).ToList();

    public static List<PickItem> Bodies(Project p) => BodyLibrary.All(p).Select(id =>
    {
        var b = BodyLibrary.Get(p, id); var (chars, pieces) = BodyUsage.Of(p, id);
        return new PickItem(id, id, (b.ReadOnly ? "built in, read-only" : "yours") + $" · used by {chars.Count} character(s), {pieces.Count} piece(s)", null, () => BodyPreview(p, id));
    }).ToList();

    public static Control BodyPreview(Project p, string id)
    {
        var b = BodyLibrary.Get(p, id);
        var items = b.DrawnFacings.Select(f => (f, b.Render(p.Theme, f))).ToList();
        return PickPreview.Png(SheetPng(p, items, 4, 5));
    }

    public static List<PickItem> Pieces(Project p, string? bodyId = null, Func<PieceFile, bool>? where = null) => p.Pieces.Values.Where(x => where?.Invoke(x) ?? true).OrderBy(x => x.Slot).ThenBy(x => x.Id, StringComparer.Ordinal)
        .Select(x => new PickItem(x.Id, x.Name ?? x.Id, $"{x.Kind}{(x.IsOneSided ? ", one-sided" : "")} · {x.Facings.Count} facing(s)", x.Slot, () => PiecePreview(p, x.Id, bodyId ?? x.Bodies?.FirstOrDefault() ?? "male"))).ToList();

    public static Control PiecePreview(Project p, string pieceId, string bodyId)
    {
        var ch = new CharacterFile { Id = "preview", Body = bodyId, HasWeapon = true, Pieces = [pieceId] };
        var items = Facing.All.Select(f => (f, CharacterRenderer.Compose(p, ch, f).Flatten(CharacterRenderer.FrameSize(p).W, CharacterRenderer.FrameSize(p).H))).ToList();
        return PickPreview.Png(SheetPng(p, items, 3, 4));
    }

    public static List<PickItem> Characters(Project p) => p.Characters.Values.OrderBy(c => c.Id, StringComparer.Ordinal)
        .Select(c => new PickItem(c.Id, c.Id, $"{c.Kind} · body {c.Source ?? c.Body} · {c.Pieces.Count} piece(s)", null, () => CharacterPreview(p, c.Id))).ToList();

    public static Control CharacterPreview(Project p, string id)
    {
        var c = p.Characters[id]; var items = new List<(string, Img)>();
        foreach (var f in Facing.All) { try { items.Add((f, CharacterRenderer.Render(p, c, f))); } catch (Core.Util.CommandException) { } }
        return items.Count == 0 ? PickPreview.Text("Nothing to show yet.") : PickPreview.Png(SheetPng(p, items, 3, 4));
    }

    public static List<PickItem> Rigs(Project p) => p.Rigs.Values.OrderBy(r => r.Id, StringComparer.Ordinal)
        .Select(r => new PickItem(r.Id, r.Id, $"{r.BodyType} · {r.Parts.Count} parts", null, () => DocPreview(p, r.Id))).ToList();

    /// <summary>Pictures in a row (or rows) with hard pixel edges on a green mat, as a PNG.</summary>
    public static byte[] SheetPng(Project p, IReadOnlyList<(string Label, Img Image)> items, int scale, int columns)
    {
        int w = items.Max(i => i.Image.W), h = items.Max(i => i.Image.H); int pad = 6; columns = Math.Clamp(columns, 1, Math.Max(1, items.Count)); int rows = (items.Count + columns - 1) / columns;
        int sw = columns * (w * scale + pad) + pad, sh = rows * (h * scale + pad) + pad; var rgba = new byte[sw * sh * 4];
        for (int i = 0; i < rgba.Length; i += 4) { rgba[i] = 104; rgba[i + 1] = 132; rgba[i + 2] = 108; rgba[i + 3] = 255; }
        for (int n = 0; n < items.Count; n++)
        {
            var px = items[n].Image.ToRgba(p.Theme); int gx = pad + (n % columns) * (w * scale + pad), gy = pad + (n / columns) * (h * scale + pad);
            for (int y = 0; y < items[n].Image.H; y++) for (int x = 0; x < items[n].Image.W; x++)
            {
                int o = (y * items[n].Image.W + x) * 4; if (px[o + 3] == 0) continue;
                for (int dy = 0; dy < scale; dy++) for (int dx = 0; dx < scale; dx++) { int t = ((gy + y * scale + dy) * sw + gx + x * scale + dx) * 4; rgba[t] = px[o]; rgba[t + 1] = px[o + 1]; rgba[t + 2] = px[o + 2]; rgba[t + 3] = 255; }
            }
        }
        return Core.Api.Previews.Render(rgba, sw, sh, null, 1, false);
    }

    /// <summary>A project on disk: its name, theme, how many of each thing it holds, and a picture of its first sprite.</summary>
    public static Control? ProjectPreview(string folder)
    {
        try
        {
            var p = Project.LoadFolder(folder); var sp = new StackPanel { Spacing = 8 };
            sp.Children.Add(PickPreview.Text($"{p.Info.Name} · theme {p.Theme.File.Id}\n{p.Documents.Count - p.Tilesets.Count} pictures · {p.Tilesets.Count} tilesets · {p.Maps.Count} maps · {p.Backgrounds.Count} backgrounds · {p.Characters.Count} characters · {p.Pieces.Count} pieces\n{folder}"));
            var first = p.Documents.Values.Where(d => AssetModel.KindOfDocument(p, d) == AssetKind.Sprite).OrderBy(d => d.Id, StringComparer.Ordinal).FirstOrDefault() ?? p.Documents.Values.FirstOrDefault(d => AssetModel.KindOfDocument(p, d) != null);
            if (first != null) sp.Children.Add(PickPreview.Png(PngExport.RenderFrame(p, first, 0, Math.Max(1, Math.Min(8, 240 / Math.Max(first.Width, first.Height))))));
            return sp;
        }
        catch (Exception e) when (e is IOException or Core.Util.CommandException or Core.Formats.FormatException2 or System.Text.Json.JsonException) { return PickPreview.Text("Cannot preview this project: " + e.Message); }
    }
}

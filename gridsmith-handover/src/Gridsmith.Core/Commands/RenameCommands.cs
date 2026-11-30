using System.Text.Json;
using Gridsmith.Core.Export;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Commands;

/// <summary>Who uses an asset. Deleting something that is in use is refused and the users are listed.</summary>
public static class AssetUsage
{
    public static List<string> DocumentUsers(Project p, string id) =>
        p.Tilesets.Values.SelectMany(ts => ts.Objects.Where(o => o.Document == id).Select(o => $"object '{o.Id}' in tileset '{ts.Id}'")).ToList();

    public static List<string> RecipeUsers(Project p, string id)
    {
        var l = new List<string>();
        foreach (var d in p.Documents.Values) foreach (var layer in d.Def.Layers) if (layer.Recipe?.Id == id) l.Add($"document '{d.Id}' (layer '{layer.Id}')");
        foreach (var bp in p.Blueprints.Values) foreach (var it in bp.Groups.SelectMany(g => g.Items)) if (it.Recipe == id) l.Add($"blueprint '{bp.Id}' (item '{it.Id}')");
        foreach (var r in p.Recipes.Values) if (r.Id != id && JsonSerializer.Serialize(r, GsJson.Options).Contains("\"" + id + "\"")) l.Add($"recipe '{r.Id}'");
        return l;
    }

    public static List<string> TileUsers(Project p, string tilesetId, string tile)
    {
        var l = new List<string>(); var ts = p.Tilesets[tilesetId];
        foreach (var t in ts.Terrains) if (t.Base.Contains(tile) || (t.Edges?.Contains(tile) ?? false)) l.Add($"terrain '{t.Id}'");
        foreach (var c in ts.Cliffs) if (c.Top.Contains(tile) || c.Faces.Contains(tile)) l.Add($"cliff set '{c.Id}'");
        foreach (var m in p.Maps.Values) foreach (var layer in m.Layers) if (layer.Tiles?.Any(t => t.Tile == tile) == true) l.Add($"map '{m.Id}' (layer '{layer.Id}')");
        return l;
    }

    public static List<string> ObjectUsers(Project p, string objectId) =>
        p.Maps.Values.Where(m => m.Objects.Any(o => o.Asset == objectId)).Select(m => $"map '{m.Id}'").ToList();

    public static string Join(IEnumerable<string> users) => string.Join("; ", users.Take(8)) + (users.Count() > 8 ? $"; and {users.Count() - 8} more" : "");
}

/// <summary>Removes tiles from a tileset. Refused while a terrain, cliff set or map still uses one, and the users are listed.</summary>
public sealed class RemoveTilesCommand(string tilesetId, IReadOnlyList<string> names) : Command
{
    private string? _old;
    public override string Name => names.Count == 1 ? $"Remove tile {names[0]}" : $"Remove {names.Count} tiles";
    public override string? DocumentId => tilesetId;
    public override void Validate(Project p)
    {
        var ts = p.Tilesets.TryGetValue(tilesetId, out var t) ? t : throw new CommandException($"tilesetId: tileset '{tilesetId}' does not exist.");
        foreach (var n in names)
        {
            if (!ts.Tiles.Any(x => x.Name == n)) throw new CommandException($"tiles: '{n}' is not in '{tilesetId}'.");
            var users = AssetUsage.TileUsers(p, tilesetId, n);
            if (users.Count > 0) throw new CommandException($"tile '{n}' is in use by {AssetUsage.Join(users)}. Remove or repaint those first.");
        }
    }
    public override void Apply(Project p) { var ts = p.Tilesets[tilesetId]; _old = JsonSerializer.Serialize(ts, GsJson.Options); ts.Tiles.RemoveAll(x => names.Contains(x.Name)); }
    public override void Undo(Project p) => p.Tilesets[tilesetId] = GsJson.Read<TilesetFile>(System.Text.Encoding.UTF8.GetBytes(_old!), "tileset", 1, "snapshot");
}

/// <summary>Removes an object from a tileset. Refused while a map places it.</summary>
public sealed class RemoveObjectCommand(string tilesetId, string objectId) : Command
{
    private string? _old;
    public override string Name => $"Remove object {objectId}";
    public override string? DocumentId => tilesetId;
    public override void Validate(Project p)
    {
        var ts = p.Tilesets.TryGetValue(tilesetId, out var t) ? t : throw new CommandException($"tilesetId: tileset '{tilesetId}' does not exist.");
        if (!ts.Objects.Any(o => o.Id == objectId)) throw new CommandException($"object: '{objectId}' is not in '{tilesetId}'.");
        var users = AssetUsage.ObjectUsers(p, objectId);
        if (users.Count > 0) throw new CommandException($"object '{objectId}' is placed on {AssetUsage.Join(users)}. Remove it from those maps first.");
    }
    public override void Apply(Project p) { var ts = p.Tilesets[tilesetId]; _old = JsonSerializer.Serialize(ts, GsJson.Options); ts.Objects.RemoveAll(o => o.Id == objectId); }
    public override void Undo(Project p) => p.Tilesets[tilesetId] = GsJson.Read<TilesetFile>(System.Text.Encoding.UTF8.GetBytes(_old!), "tileset", 1, "snapshot");
}

public enum RenameKind { Document, Tileset, Map, Background, Recipe, Tile, Terrain, Object, Sound }

/// <summary>
/// Renames an asset and every reference to it, as one undo step. Undo renames it back.
/// Tiles, terrains and objects are renamed inside one tileset (<paramref name="tilesetId"/>); their names are shared across the project's maps.
/// </summary>
public sealed class RenameCommand(RenameKind kind, string oldId, string newId, string? tilesetId = null) : Command
{
    public override string Name => $"Rename {kind.ToString().ToLowerInvariant()} {oldId} to {newId}";
    public override string? DocumentId => kind is RenameKind.Document or RenameKind.Tileset ? newId : null;

    public override void Validate(Project p)
    {
        Ids.Require(newId, "newId");
        if (newId == oldId) throw new CommandException("newId: that is already the name.");
        void Free(bool taken, string where) { if (taken) throw new CommandException($"newId: '{newId}' is already used by another {where}."); }
        switch (kind)
        {
            case RenameKind.Document:
                if (!p.Documents.ContainsKey(oldId)) throw new CommandException($"'{oldId}' does not exist.");
                if (p.Tilesets.ContainsKey(oldId)) throw new CommandException($"'{oldId}' is the art of a tileset; rename the tileset instead.");
                Free(p.Documents.ContainsKey(newId) || p.Tilesets.ContainsKey(newId), "picture or tileset"); break;
            case RenameKind.Tileset:
                if (!p.Tilesets.ContainsKey(oldId)) throw new CommandException($"tileset '{oldId}' does not exist.");
                Free(p.Documents.ContainsKey(newId) || p.Tilesets.ContainsKey(newId), "picture or tileset"); break;
            case RenameKind.Map: if (!p.Maps.ContainsKey(oldId)) throw new CommandException($"map '{oldId}' does not exist."); Free(p.Maps.ContainsKey(newId), "map"); break;
            case RenameKind.Background: if (!p.Backgrounds.ContainsKey(oldId)) throw new CommandException($"background '{oldId}' does not exist."); Free(p.Backgrounds.ContainsKey(newId), "background"); break;
            case RenameKind.Recipe:
            {
                if (!p.Recipes.ContainsKey(oldId)) throw new CommandException($"recipe '{oldId}' is built in or does not exist; only project recipes can be renamed.");
                Free(p.Recipes.ContainsKey(newId) || Recipes.RecipeLibrary.Get(newId) != null, "recipe (including built-in ones)");
                var users = AssetUsage.RecipeUsers(p, oldId);
                if (users.Count > 0) throw new CommandException($"recipe '{oldId}' is used by {AssetUsage.Join(users)}; rename would break those.");
                break;
            }
            case RenameKind.Sound:
            {
                if (!p.Sounds.ContainsKey(oldId)) throw new CommandException($"sound '{oldId}' is built in or does not exist; only project sounds can be renamed.");
                Free(p.Sounds.ContainsKey(newId) || Audio.SoundLibrary.Get(newId) != null, "sound (including built-in ones)");
                var users = p.Sounds.Values.Where(x => x.Id != oldId && x.Steps.Any(st => st["sound"]?.GetValue<string>() == oldId)).Select(x => $"sound '{x.Id}'").ToList();
                if (users.Count > 0) throw new CommandException($"sound '{oldId}' is called by {string.Join(", ", users)}; rename would break those.");
                break;
            }
            case RenameKind.Tile:
                if (!Ts(p).Tiles.Any(t => t.Name == oldId)) throw new CommandException($"tile '{oldId}' is not in '{tilesetId}'.");
                Free(p.Tilesets.Values.Any(t => t.Tiles.Any(x => x.Name == newId)), "tile"); break;
            case RenameKind.Terrain:
                if (!Ts(p).Terrains.Any(t => t.Id == oldId)) throw new CommandException($"terrain '{oldId}' is not in '{tilesetId}'.");
                Free(p.Tilesets.Values.Any(t => t.Terrains.Any(x => x.Id == newId) || t.Cliffs.Any(c => c.Id == newId)), "terrain");
                if (Ts(p).Tiles.Any(t => t.Name.StartsWith(newId + "_edge_"))) throw new CommandException($"newId: tiles named '{newId}_edge_*' already exist.");
                break;
            case RenameKind.Object:
                if (!Ts(p).Objects.Any(o => o.Id == oldId)) throw new CommandException($"object '{oldId}' is not in '{tilesetId}'.");
                Free(p.Tilesets.Values.Any(t => t.Objects.Any(o => o.Id == newId)), "object"); break;
        }
    }

    private TilesetFile Ts(Project p) => p.Tilesets.TryGetValue(tilesetId ?? "", out var t) ? t : throw new CommandException($"tilesetId: tileset '{tilesetId}' does not exist.");

    public override void Apply(Project p) => Do(p, oldId, newId);
    public override void Undo(Project p) => Do(p, newId, oldId);

    private static void RenameIn(List<string>? l, string a, string b) { if (l == null) return; for (int i = 0; i < l.Count; i++) if (l[i] == a) l[i] = b; }
    internal static void RenameKey<T>(OrderedDictionary<string, T> d, string a, string b)
    {
        if (!d.ContainsKey(a)) return; var items = d.ToList(); d.Clear();
        foreach (var (k, v) in items) d[k == a ? b : k] = v;
    }

    private void Do(Project p, string a, string b)
    {
        switch (kind)
        {
            case RenameKind.Document:
            {
                var d = p.Documents[a]; p.Documents.Remove(a); d.Def.Id = b; p.Documents[b] = d;
                foreach (var ts in p.Tilesets.Values) { foreach (var t in ts.Tiles) if (t.Source == a) t.Source = b; foreach (var o in ts.Objects) if (o.Document == a) o.Document = b; }
                RenameKey(p.Publish.Assets, a, b); RenameKey(p.Publish.Published, a, b);
                break;
            }
            case RenameKind.Tileset:
            {
                var ts = p.Tilesets[a]; p.Tilesets.Remove(a); ts.Id = b; p.Tilesets[b] = ts;
                if (p.Documents.TryGetValue(a, out var d)) { p.Documents.Remove(a); d.Def.Id = b; p.Documents[b] = d; }
                foreach (var m in p.Maps.Values) RenameIn(m.Tilesets, a, b);
                var slots = p.Publish.TileSlots.ToList(); p.Publish.TileSlots.Clear();
                foreach (var (k, v) in slots) p.Publish.TileSlots[k.StartsWith(a + "/") ? b + k[a.Length..] : k] = v;
                break;
            }
            case RenameKind.Map: { var m = p.Maps[a]; p.Maps.Remove(a); if (m.Name == a) m.Name = b; m.Id = b; p.Maps[b] = m; break; }
            case RenameKind.Background:
            {
                var bg = p.Backgrounds[a]; p.Backgrounds.Remove(a); bg.Id = b; p.Backgrounds[b] = bg;
                foreach (var l in bg.Layers) if (l.Image.StartsWith(a + "/")) l.Image = b + l.Image[a.Length..];
                foreach (var (k, v) in p.Assets.Where(kv => kv.Key.StartsWith($"backgrounds/{a}/")).ToList()) { p.Assets.Remove(k); p.Assets[$"backgrounds/{b}/" + k[$"backgrounds/{a}/".Length..]] = v; }
                break;
            }
            case RenameKind.Recipe: { var r = p.Recipes[a]; p.Recipes.Remove(a); r.Id = b; p.Recipes[b] = r; break; }
            case RenameKind.Sound: { var sn = p.Sounds[a]; p.Sounds.Remove(a); sn.Id = b; p.Sounds[b] = sn; RenameKey(p.Publish.Published, a, b); break; }
            case RenameKind.Tile: RenameTile(p, tilesetId!, a, b); break;
            case RenameKind.Terrain:
            {
                var ts = p.Tilesets[tilesetId!]; ts.Terrains.First(t => t.Id == a).Id = b;
                foreach (var t in ts.Terrains) RenameIn(t.Over, a, b);
                foreach (var m in p.Maps.Values) foreach (var k in m.Terrain.Legend.Keys.ToList()) if (m.Terrain.Legend[k] == a) m.Terrain.Legend[k] = b;
                foreach (var tile in ts.Tiles.Where(t => t.Name.StartsWith(a + "_edge_")).ToList()) RenameTile(p, tilesetId!, tile.Name, b + tile.Name[a.Length..]);
                break;
            }
            case RenameKind.Object:
            {
                p.Tilesets[tilesetId!].Objects.First(o => o.Id == a).Id = b;
                foreach (var m in p.Maps.Values) foreach (var o in m.Objects) if (o.Asset == a) o.Asset = b;
                break;
            }
        }
        p.Version++;
    }

    private static void RenameTile(Project p, string tsId, string a, string b)
    {
        var ts = p.Tilesets[tsId]; ts.Tiles.First(t => t.Name == a).Name = b;
        foreach (var t in ts.Terrains) { RenameIn(t.Base, a, b); RenameIn(t.Edges, a, b); RenameIn(t.Alts, a, b); RenameIn(t.Over, a, b); }
        foreach (var c in ts.Cliffs) { RenameIn(c.Top, a, b); RenameIn(c.Faces, a, b); }
        foreach (var m in p.Maps.Values) foreach (var l in m.Layers) if (l.Tiles != null) foreach (var t in l.Tiles) if (t.Tile == a) t.Tile = b;
        var slots = p.Publish.TileSlots.ToList(); p.Publish.TileSlots.Clear();
        foreach (var (k, v) in slots)
        {
            string key = $"{tsId}/{a}"; p.Publish.TileSlots[k == key ? $"{tsId}/{b}" : k.StartsWith(key + "#") ? $"{tsId}/{b}" + k[key.Length..] : k] = v;
        }
    }
}

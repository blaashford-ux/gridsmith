using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using Gridsmith.Core.Audio;
using Gridsmith.Core.Characters;
using System.Text;
using System.Text.Json.Nodes;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Export;

/// <summary>publish.json: which documents are published as what, and the hashes last written to the game folder.</summary>
public sealed class PublishFile
{
    public string Format { get; set; } = "publish/1";
    public int PackVersion { get; set; }
    public OrderedDictionary<string, PublishAsset> Assets { get; set; } = new();
    public OrderedDictionary<string, OrderedDictionary<string, string>> Published { get; set; } = new();
    public OrderedDictionary<string, string> Runtime { get; set; } = new();
    /// <summary>tilesetId/tileName[#frame] to its slot in the tileset image. Numbers are never reused or moved, so saved maps keep working.</summary>
    public OrderedDictionary<string, int> TileSlots { get; set; } = new();
    public bool IsEmpty => PackVersion == 0 && Assets.Count == 0 && Published.Count == 0 && Runtime.Count == 0 && TileSlots.Count == 0;
}
public sealed class PublishAsset
{
    public string Type { get; set; } = "image";
    public string? Dir { get; set; }
}

public sealed class SetPublishAssetCommand(string docId, string type, string? dir = null) : Commands.Command
{
    private PublishAsset? _old;
    public static readonly string[] Types = ["character", "mob", "image"];
    public static readonly string[] Dirs = ["items", "ui", "effects"];
    public override string Name => $"Publish {docId} as {type}";
    public override string? DocumentId => docId;
    public override void Validate(Project p)
    {
        p.GetDocument(docId);
        if (!Types.Contains(type)) throw new CommandException($"type: '{type}' must be one of {string.Join(", ", Types)}.");
        if (dir != null && (type != "image" || !Dirs.Contains(dir))) throw new CommandException($"dir: '{dir}' is only for type image and must be one of {string.Join(", ", Dirs)}.");
    }
    public override void Apply(Project p) { p.Publish.Assets.TryGetValue(docId, out _old); p.Publish.Assets[docId] = new PublishAsset { Type = type, Dir = dir }; }
    public override void Undo(Project p) { if (_old == null) p.Publish.Assets.Remove(docId); else p.Publish.Assets[docId] = _old; }
}

public sealed record PublishReport(List<string> Written, List<string> Unchanged, List<string> Warnings, bool DryRun, List<string> Assets);
public sealed record PackStatusEntry(string Id, string State);

/// <summary>Writes the game asset pack. Only files listed in the pack's own manifest are ever touched.</summary>
public static class PackPublisher
{
    public const string RuntimeLicense = "MIT-0";
    private static readonly string[] RuntimeFiles = ["loader.ts", "screen.ts", "ids.ts", "palettes.json", "README.md", "LICENSE.txt"];

    private static string Sha(byte[] b) => "sha256:" + Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();

    public static string PackRoot(string gameFolder) => Path.Combine(gameFolder, "assets", "gfx");

    private static byte[] Embedded(string name)
    {
        using var s = typeof(PackPublisher).Assembly.GetManifestResourceStream("runtime/" + name) ?? throw new InvalidOperationException("missing runtime resource " + name);
        using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray();
    }

    public static (string Type, string Dir) Resolve(Project p, Document d)
    {
        if (d.Def.Kind is "tileset" or "background" or "portrait" or "map_object")
            throw new CommandException($"documents: '{d.Id}' is a {d.Def.Kind}; those are published by the tile, background and portrait exporters (later phases), not as a plain sheet.");
        p.Publish.Assets.TryGetValue(d.Id, out var a);
        string type = a?.Type ?? (d.Def.Kind == "sprite" ? "character" : "image");
        string dir = type switch { "character" => "characters", "mob" => "mobs", _ => a?.Dir ?? "items" };
        return (type, dir);
    }

    private sealed class Built
    {
        public string Id = ""; public string Type = ""; public List<(string Path, byte[] Bytes)> Files = [];
        public JsonObject Entry = new();
    }

    private static Built Build(Project p, Document d)
    {
        var (type, dir) = Resolve(p, d);
        var sheet = SpriteSheet.Build(p, d, new SheetOptions { ImageName = $"{d.Id}.png" });
        var b = new Built { Id = d.Id, Type = type };
        var png = ($"{dir}/{d.Id}.png", sheet.Png); var json = ($"{dir}/{d.Id}.json", GsJson.NodeToBytes(sheet.Json));
        b.Files.Add(png); b.Files.Add(json);
        b.Entry = new JsonObject
        {
            ["id"] = d.Id, ["type"] = type,
            ["files"] = new JsonArray(b.Files.Select(f => (JsonNode?)new JsonObject { ["path"] = f.Path, ["hash"] = Sha(f.Bytes) }).ToArray()),
            ["frame"] = new JsonArray(d.Width, d.Height),
            ["origin"] = new JsonArray(0.5, type is "character" or "mob" ? 1.0 : 0.5),
        };
        return b;
    }

    // ---------- tilesets, objects, maps and backgrounds ----------

    private static Built File2(string id, string type, params (string Path, byte[] Bytes)[] files)
    {
        var b = new Built { Id = id, Type = type };
        foreach (var f in files) b.Files.Add(f);
        b.Entry = new JsonObject { ["id"] = id, ["type"] = type, ["files"] = new JsonArray(b.Files.Select(f => (JsonNode?)new JsonObject { ["path"] = f.Path, ["hash"] = Sha(f.Bytes) }).ToArray()) };
        return b;
    }

    private static List<Built> BuildTileset(Project p, string tilesetId)
    {
        var res = new List<Built>(); var ts = p.Tilesets[tilesetId];
        var (png, _, _, _) = TiledExport.TilesetImage(p, tilesetId);
        var t = File2(tilesetId, "tileset", ($"tiles/{tilesetId}.png", png)); t.Entry["frame"] = new JsonArray(ts.TileSize, ts.TileSize); res.Add(t);
        if (ts.Objects.Count > 0)
        {
            var atlas = TiledExport.BuildAtlas(p, tilesetId);
            foreach (var (def, docId) in atlas.Objects)
            {
                var doc = p.Documents[docId];
                var o = File2(def.Id, "object", ($"objects/{tilesetId}.png", atlas.Png), ($"objects/{tilesetId}.json", atlas.Json));
                o.Entry["frame"] = new JsonArray(doc.Width, doc.Height);
                o.Entry["origin"] = new JsonArray(Math.Round(def.Anchor[0] / (double)doc.Width, 4), Math.Round(def.Anchor[1] / (double)doc.Height, 4));
                o.Entry["footprint"] = new JsonArray(def.Footprint[0], def.Footprint[1]);
                if (ObjectOps.Collision(def, doc.Width, doc.Height, p.Tilesets[tilesetId].TileSize) is { } rects) o.Entry["collision"] = new JsonArray(rects.Select(c => (JsonNode?)new JsonArray(c[0], c[1], c[2], c[3])).ToArray());
                if (def.SortY != null) o.Entry["sortY"] = def.SortY;
                if (def.Markers is { Count: > 0 }) o.Entry["markers"] = new JsonArray(def.Markers.Select(m => (JsonNode?)new JsonObject { ["name"] = m.Name, ["at"] = new JsonArray(m.At[0], m.At[1]) }).ToArray());
                res.Add(o);
            }
        }
        return res;
    }

    private static Built BuildMap(Project p, MapFile m)
    {
        var r = TiledExport.Build(p, m);
        var b = File2(m.Id, "map", ($"maps/{m.Id}.json", r.MapJson)); return b;
    }

    /// <summary>A sound becomes a WAV (always, exact for loops) and an OGG Vorbis (small) per variant, plus a manifest entry the loader's playSound reads.</summary>
    private static Built BuildSound(Project p, SoundFile sd)
    {
        int n = SoundEngine.VariantCount(sd); var files = new List<(string Path, byte[] Bytes)>(); var variants = new JsonArray(); SoundRender? first = null; double longest = 0;
        for (int v = 0; v < n; v++)
        {
            SoundRender r;
            try { r = p.RenderSound(sd.Id, v); } catch (CommandException e) { throw new CommandException($"sound '{sd.Id}': {e.Message}"); }
            first ??= r; string stem = n == 1 ? sd.Id : $"{sd.Id}_{v + 1}";
            var wav = ($"audio/{stem}.wav", Wav.Write(r.Samples, r.Rate)); var ogg = ($"audio/{stem}.ogg", OggWriter.Encode(r.Samples, r.Rate));
            files.Add(wav); files.Add(ogg); variants.Add(new JsonObject { ["wav"] = wav.Item1, ["ogg"] = ogg.Item1, ["durationMs"] = (int)Math.Round(r.Seconds * 1000) }); longest = Math.Max(longest, r.Seconds);
        }
        var b = File2(sd.Id, "sound", files.ToArray());
        var info = new JsonObject { ["variants"] = variants, ["category"] = sd.Category, ["durationMs"] = (int)Math.Round(longest * 1000), ["sampleRate"] = first.Rate };
        if (first.Looped) info["loop"] = new JsonObject { ["mode"] = (sd.Loop?.Mode ?? "wrap"), ["startMs"] = 0, ["endMs"] = (int)Math.Round(first.Seconds * 1000) };
        if (sd.Volume is { } vol) info["volume"] = vol;
        if (sd.PitchJitter is { } pj) info["pitchJitter"] = pj;
        b.Entry["sound"] = info;
        return b;
    }

    private static Built BuildBackground(Project p, BackgroundFile bg)
    {
        var files = bg.Layers.Select(l => ($"backgrounds/{l.Image}", p.Assets.TryGetValue("backgrounds/" + l.Image, out var bytes) ? bytes : throw new CommandException($"background '{bg.Id}': the picture for layer '{l.Id}' is missing."))).ToArray();
        var b = File2(bg.Id, "background", files);
        b.Entry["background"] = new JsonObject
        {
            ["positions"] = JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(bg.Positions, GsJson.Options)),
            ["layers"] = new JsonArray(bg.Layers.Select(l => (JsonNode?)new JsonObject { ["id"] = l.Id, ["image"] = $"backgrounds/{l.Image}", ["scroll"] = new JsonArray((l.Scroll ?? [0, 0]).Select(v => (JsonNode?)v).ToArray()) }).ToArray()),
        };
        b.Entry["frame"] = new JsonArray(bg.Size[0], bg.Size[1]);
        return b;
    }

    // ---------- runtime files ----------

    private static byte[] IdsTs(Project p, IEnumerable<JsonObject> entries, Dictionary<string, List<string>> tags)
    {
        var sb = new StringBuilder("// Generated by Gridsmith. Do not edit; publish again to refresh.\n");
        var ids = entries.Select(e => e["id"]!.GetValue<string>()).OrderBy(i => i, StringComparer.Ordinal).ToList();
        sb.Append("export const AssetIds = [").Append(string.Join(", ", ids.Select(i => $"'{i}'"))).Append("] as const;\n");
        sb.Append("export type AssetId = typeof AssetIds[number];\n");
        sb.Append("export const Tags = {\n");
        foreach (var id in ids) sb.Append($"  '{id}': [{string.Join(", ", (tags.GetValueOrDefault(id) ?? []).Select(t => $"'{t}'"))}],\n");
        sb.Append("} as const;\n");
        sb.Append("export type TagOf<A extends AssetId> = typeof Tags[A][number];\n");
        return new UTF8Encoding(false).GetBytes(sb.ToString());
    }

    private static JsonObject RulesJson(Project p)
    {
        var o = new JsonObject();
        foreach (var (kind, r) in p.CharacterRules?.Rules ?? new())
        {
            var k = new JsonObject { ["bodies"] = new JsonObject(r.Bodies.Select(b => KeyValuePair.Create(b.Key, (JsonNode?)b.Value))) };
            var slots = new JsonObject(); foreach (var (slot, list) in r.Slots) slots[slot] = new JsonArray(list.Select(e => (JsonNode?)new JsonObject { ["id"] = e.Id, ["weight"] = e.Weight }).ToArray());
            k["slots"] = slots;
            if (r.Swatches is { Count: > 0 }) { var sw = new JsonObject(); foreach (var (role, names) in r.Swatches) sw[role] = new JsonArray(names.Select(n => (JsonNode?)n).ToArray()); k["swatches"] = sw; }
            o[kind] = k;
        }
        return o;
    }

    private static byte[] Palettes(Project p)
    {
        // Reserved key colours: the art uses these for swappable roles; the loader replaces them with a chosen swatch.
        var keys = new JsonObject(); var sw = new JsonObject();
        foreach (var role in SwapRoles.All)
        {
            keys[role] = new JsonArray(SwapRoles.Keys(role).Select(h => (JsonNode?)h).ToArray());
            var swatches = new JsonObject { ["default"] = new JsonArray(RandomCharacters.DefaultSwatch(p.Theme, role).Select(h => (JsonNode?)h).ToArray()) };
            if (p.CharacterRules?.Swatches != null && p.CharacterRules.Swatches.TryGetValue(role, out var named)) foreach (var (n, cols) in named) swatches[n] = new JsonArray(cols.Select(h => (JsonNode?)h).ToArray());
            sw[role] = swatches;
        }
        return GsJson.NodeToBytes(new JsonObject { ["format"] = "palettes/1", ["keys"] = keys, ["swatches"] = sw });
    }

    private static byte[] Readme(Project p, IEnumerable<JsonObject> entries, Dictionary<string, List<string>> tags)
    {
        var sb = new StringBuilder();
        sb.Append($"# Art pack for {p.Info.Name}\n\nGenerated by Gridsmith. Written for Claude Code (or anyone) wiring these assets into the game. Do not edit by hand: publish again from Gridsmith.\n\n");
        sb.Append("## Phaser setup\n\n- Phaser 4 (4.2). Set `render: { pixelArt: true }` in the game config. Everything is nearest-neighbour; facings are already baked, never flip or relight.\n");
        sb.Append($"- Base resolution {p.Info.Screen.Base[0]}x{p.Info.Screen.Base[1]}, view up to {p.Info.Screen.Max[0]}x{p.Info.Screen.Max[1]}. Call `installScreen(game)` from `screen.ts` for whole-number scaling.\n");
        sb.Append($"- Tile size {p.Info.Tile.Size}.\n\n## Loading\n\n");
        sb.Append("```ts\nimport { loadPack, spriteFor, playTag } from './assets/gfx/loader';\n\n// inside a scene's create():\nconst loaded = await loadPack(this, '/assets/gfx/');\nconst hero = spriteFor(this, loaded, 'hero', 240, 200); // origin comes from pack.json\nplayTag(hero, 'field_walk_s');\n```\n\n");
        sb.Append("`loadPack` fetches `pack.json` and queues each sheet with `?v=<hash>` so a browser never shows stale art. Animations are created per sprite, because Phaser ignores a second global animation with the same key.\n\n## Assets\n\n| id | type | frame | origin | files | tags |\n| --- | --- | --- | --- | --- | --- |\n");
        foreach (var e in entries.OrderBy(e => e["id"]!.GetValue<string>(), StringComparer.Ordinal))
        {
            string id = e["id"]!.GetValue<string>();
            var files = string.Join("<br>", e["files"]!.AsArray().Select(f => f!["path"]!.GetValue<string>()));
            sb.Append($"| {id} | {e["type"]} | {(e["frame"] is JsonArray fr ? $"{fr[0]}x{fr[1]}" : "")} | {(e["origin"] is JsonArray orr ? $"{orr[0]}, {orr[1]}" : "")} | {files} | {string.Join(", ", tags.GetValueOrDefault(id) ?? [])} |\n");
        }
        if (entries.Any(e => e["type"]?.GetValue<string>() == "sound"))
            sb.Append("\n## Sound\n\n```ts\nimport { loadPack, playSound, loopSound, stopSound } from './assets/gfx/loader';\n\nconst loaded = await loadPack(this, '/assets/gfx/');\nplaySound(this, loaded, 'mine_rock');                  // a random variant, pitch within the sound's pitchJitter\nconst birds = loopSound(this, loaded, 'forest_birds'); // seamless loop; stopSound(birds) ends it\n```\n\nEach sound has a WAV and an OGG per variant. Loops load the WAV first (exactly the right length, so the loop has no gap); one-shots load the OGG first (smaller). Browsers only play sound after a click or key press, so start music and ambience from an input handler.\n");
        sb.Append("\n## Files\n\n- `pack.json` lists every asset with hashes. Gridsmith only ever rewrites files listed there.\n- `palettes.json` holds the swappable colour keys and swatches.\n- `world.json` lists the maps and the links between them (exits and doors). It is made from the markers each time you publish: do not edit it. `loadWorld(loaded)` reads it; what happens when the player takes a link is up to your game.\n- `ids.ts` has typed asset ids and tag names.\n- `loader.ts`, `world.ts` (maps, objects, backgrounds), `autotile.ts` and `screen.ts` are MIT-0 licensed: use them freely, no credit needed.\n");
        return new UTF8Encoding(false).GetBytes(sb.ToString());
    }

    private static byte[] LicenseText() => new UTF8Encoding(false).GetBytes("MIT No Attribution (MIT-0)\n\nPermission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the \"Software\"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so.\n\nTHE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.\n");

    // ---------- publish ----------

    /// <summary>Characters are published as layers or baked mob sheets, so their working sprites (hero.field_walk, hero_facings) are not published on their own.</summary>
    private static bool IsCharacterWork(Project p, string id) => p.Characters.Keys.Any(k => id.StartsWith(k + ".") || id == k + "_facings");

    public static List<string> EligibleIds(Project p) =>
        p.Documents.Values.Where(d => (d.Def.Kind is "sprite" or "canvas" || p.Publish.Assets.ContainsKey(d.Id)) && !IsCharacterWork(p, d.Id)).Select(d => d.Id).ToList();

    public static PublishReport Publish(ProjectSession s, IReadOnlyList<string>? ids, bool dryRun = false)
    {
        var p = s.Project;
        string game = p.Info.GameFolder ?? throw new CommandException("gameFolder: no game folder is linked. Call link_game_folder first.");
        string root = PackRoot(game);
        // what was asked for: a map, background, tileset or document by id; "all" means everything publishable
        var targets = ids ?? EligibleIds(p).Concat(p.Maps.Keys).Concat(p.Backgrounds.Keys).Concat(p.Tilesets.Keys).Concat(p.Characters.Keys).Concat(p.Sounds.Keys).Distinct().ToList();
        foreach (var id in targets) if (!p.Maps.ContainsKey(id) && !p.Backgrounds.ContainsKey(id) && !p.Tilesets.ContainsKey(id) && !p.Characters.ContainsKey(id) && !p.Sounds.ContainsKey(id)) p.GetDocument(id);
        var report = new PublishReport([], [], [], dryRun, targets.ToList());

        // what is already there and ours
        string packPath = Path.Combine(root, "pack.json");
        var existingEntries = new OrderedDictionary<string, JsonObject>();
        int oldVersion = 0;
        var owned = new HashSet<string>(StringComparer.Ordinal) { "pack.json" };
        if (File.Exists(packPath))
        {
            var old = JsonNode.Parse(File.ReadAllBytes(packPath))!.AsObject();
            oldVersion = old["version"]?.GetValue<int>() ?? 0;
            foreach (var e in old["assets"]!.AsArray()) { var eo = e!.AsObject(); existingEntries[eo["id"]!.GetValue<string>()] = eo; foreach (var f in eo["files"]!.AsArray()) owned.Add(f!["path"]!.GetValue<string>()); }
        }
        foreach (var f in p.Publish.Runtime.Keys) owned.Add(f);

        var built = new List<Built>(); var tilesetsDone = new HashSet<string>(); var charIds = new List<string>();
        foreach (var id in targets)
        {
            if (p.Characters.ContainsKey(id) && !p.Documents.ContainsKey(id)) { charIds.Add(id); continue; }
            if (p.Maps.TryGetValue(id, out var map))
            {
                var tid = TiledExport.Build(p, map).TilesetId;
                if (tilesetsDone.Add(tid)) built.AddRange(BuildTileset(p, tid));
                built.Add(BuildMap(p, map));
            }
            else if (p.Backgrounds.TryGetValue(id, out var bg)) built.Add(BuildBackground(p, bg));
            else if (p.Tilesets.ContainsKey(id)) { if (tilesetsDone.Add(id)) built.AddRange(BuildTileset(p, id)); }
            else if (p.Sounds.TryGetValue(id, out var snd)) built.Add(BuildSound(p, snd));
            else built.Add(Build(p, p.GetDocument(id)));
        }
        if (charIds.Count > 0)
        {
            var chars = charIds.Select(i => p.Characters[i]).ToList();
            foreach (var la in LayeredExport.Build(p, chars).Concat(PortraitExport.Build(p, chars)))
                built.Add(new Built { Id = la.Id, Type = la.Type, Files = la.Files, Entry = la.Entry });
        }
        var dup = built.GroupBy(b => b.Id).FirstOrDefault(g => g.Count() > 1 && g.Select(x => x.Type).Distinct().Count() > 1);
        if (dup != null) throw new CommandException($"id: '{dup.Key}' would be published as both {string.Join(" and ", dup.Select(x => x.Type).Distinct())}. Rename one so asset ids stay unique.");
        built = built.GroupBy(b => b.Id + "|" + b.Type).Select(g => g.First()).ToList();
        var newEntries = new OrderedDictionary<string, JsonObject>(existingEntries);
        bool manifestChanged = !File.Exists(packPath);

        // never touch a file we do not own
        foreach (var b in built) foreach (var (path, _) in b.Files)
            if (File.Exists(Path.Combine(root, path)) && !owned.Contains(path))
                throw new CommandException($"needs overwrite: '{path}' already exists in the game folder but is not listed in pack.json, so Gridsmith will not touch it. Rename the asset or remove that file yourself.");

        var wroteThisRun = new HashSet<string>();
        foreach (var b in built)
        {
            bool changed = false;
            foreach (var (path, bytes) in b.Files)
            {
                string full = Path.Combine(root, path);
                if (wroteThisRun.Contains(path)) { changed = true; continue; }
                if (File.Exists(full) && File.ReadAllBytes(full).AsSpan().SequenceEqual(bytes)) { report.Unchanged.Add(path); continue; }
                changed = true; report.Written.Add(path); wroteThisRun.Add(path);
                if (!dryRun) GsJson.WriteAtomic(full, bytes);
            }
            bool entryDiffers = !existingEntries.TryGetValue(b.Id, out var oldEntry) || oldEntry.ToJsonString() != b.Entry.ToJsonString();
            if (changed || entryDiffers) { newEntries[b.Id] = b.Entry; manifestChanged = true; }
        }
        foreach (var id in existingEntries.Keys.Where(k => !p.Documents.ContainsKey(k) && !p.Sounds.ContainsKey(k))) report.Warnings.Add($"'{id}' is in pack.json but no longer exists in the project. It was left alone; remove it in the game if it is unused.");
        foreach (var d in p.Documents.Values.Where(d => ids == null && !EligibleIds(p).Contains(d.Id) && d.Def.Kind != "tileset" && d.Def.Kind != "map_object" && d.Def.Kind != "background")) report.Warnings.Add($"'{d.Id}' ({d.Def.Kind}) is not published as a sheet.");

        // runtime files and manifest
        var entries = newEntries.Values.OrderBy(e => e["id"]!.GetValue<string>(), StringComparer.Ordinal).ToList();
        var tags = new Dictionary<string, List<string>>();
        foreach (var e in entries) { string id = e["id"]!.GetValue<string>(); if (p.Documents.TryGetValue(id, out var dd)) tags[id] = (dd.Def.Tags ?? []).Select(t => t.Name).ToList(); }
        var runtime = new Dictionary<string, byte[]>
        {
            ["loader.ts"] = Embedded("loader.ts"), ["audio.ts"] = Embedded("audio.ts"), ["characters.ts"] = Embedded("characters.ts"), ["portraits.ts"] = Embedded("portraits.ts"), ["screen.ts"] = Embedded("screen.ts"), ["world.ts"] = Embedded("world.ts"), ["autotile.ts"] = Embedded("autotile.ts"), ["LICENSE.txt"] = LicenseText(),
            ["ids.ts"] = IdsTs(p, entries, tags), ["palettes.json"] = Palettes(p), ["README.md"] = Readme(p, entries, tags), [Maps.WorldExport.File] = Maps.WorldExport.Json(p),
        };
        // world.json is derived from the markers, so its hash decides whether the manifest (which names it and its hash) has to be rewritten
        string worldHash = Sha(runtime[Maps.WorldExport.File]);
        if (!p.Publish.Runtime.TryGetValue(Maps.WorldExport.File, out var oldWorld) || oldWorld != worldHash) manifestChanged = true;
        foreach (var (name, bytes) in runtime)
        {
            string full = Path.Combine(root, name);
            if (File.Exists(full))
            {
                if (File.ReadAllBytes(full).AsSpan().SequenceEqual(bytes)) { report.Unchanged.Add(name); continue; }
                if (!owned.Contains(name)) throw new CommandException($"needs overwrite: '{name}' exists in the game folder and was not written by Gridsmith.");
            }
            report.Written.Add(name);
            if (!dryRun) GsJson.WriteAtomic(full, bytes);
        }
        if (manifestChanged)
        {
            var pack = new JsonObject
            {
                ["format"] = "pack/1", ["project"] = p.Info.Id, ["version"] = oldVersion + 1, ["tileSize"] = p.Info.Tile.Size,
                ["screen"] = new JsonObject { ["base"] = new JsonArray(p.Info.Screen.Base.Select(v => (JsonNode?)v).ToArray()), ["max"] = new JsonArray(p.Info.Screen.Max.Select(v => (JsonNode?)v).ToArray()) },
                ["palettes"] = "palettes.json",
                ["world"] = new JsonObject { ["path"] = Maps.WorldExport.File, ["hash"] = worldHash },
                ["assets"] = new JsonArray(entries.Select(e => (JsonNode?)e.DeepClone()).ToArray()),
                ["characters"] = new JsonObject
                {
                    ["drawOrder"] = new JsonObject
                    {
                        ["s"] = new JsonArray("hair.back", "body", "outfit", "accessory", "hair"), ["n"] = new JsonArray("body", "outfit", "hair.back", "hair", "accessory"),
                    },
                    ["rules"] = RulesJson(p),
                },
            };
            report.Written.Add("pack.json");
            if (!dryRun) GsJson.WriteAtomic(packPath, GsJson.NodeToBytes(pack));
            if (!dryRun) p.Publish.PackVersion = oldVersion + 1;
        }
        else report.Unchanged.Add("pack.json");

        if (!dryRun)
        {
            foreach (var b in built) p.Publish.Published[b.Id] = new OrderedDictionary<string, string>(b.Files.ToDictionary(f => f.Path, f => Sha(f.Bytes)));
            foreach (var (name, bytes) in runtime) p.Publish.Runtime[name] = Sha(bytes);
            GsJson.WriteAtomic(Path.Combine(s.Folder, "publish.json"), GsJson.ToBytes(p.Publish));
        }
        return report;
    }

    /// <summary>For each document: new (never published), changed (art differs from what was published), current, or missing (a published file is gone).</summary>
    public static List<PackStatusEntry> Status(Project p)
    {
        var res = new List<PackStatusEntry>();
        string? game = p.Info.GameFolder; string? root = game == null ? null : PackRoot(game);
        foreach (var id in EligibleIds(p))
        {
            if (!p.Publish.Published.TryGetValue(id, out var last)) { res.Add(new(id, "new")); continue; }
            Built b;
            try { b = Build(p, p.GetDocument(id)); } catch (CommandException) { res.Add(new(id, "not_publishable")); continue; }
            bool missing = root != null && b.Files.Any(f => !File.Exists(Path.Combine(root, f.Path)));
            bool changed = b.Files.Any(f => !last.TryGetValue(f.Path, out var h) || h != Sha(f.Bytes));
            res.Add(new(id, missing ? "missing" : changed ? "changed" : "current"));
        }
        foreach (var sd in p.Sounds.Values)
        {
            if (!p.Publish.Published.TryGetValue(sd.Id, out var last)) { res.Add(new(sd.Id, "new")); continue; }
            Built b; try { b = BuildSound(p, sd); } catch (CommandException) { res.Add(new(sd.Id, "not_publishable")); continue; }
            bool missing = root != null && b.Files.Any(f => !File.Exists(Path.Combine(root, f.Path)));
            bool changed = b.Files.Any(f => !last.TryGetValue(f.Path, out var h) || h != Sha(f.Bytes));
            res.Add(new(sd.Id, missing ? "missing" : changed ? "changed" : "current"));
        }
        foreach (var id in p.Publish.Published.Keys.Where(k => !p.Documents.ContainsKey(k) && !p.Sounds.ContainsKey(k))) res.Add(new(id, "orphaned"));
        return res;
    }

    // ---------- export / import pack ----------

    /// <summary>Zips the game files (everything the app owns in the game folder) and, if asked, the editable project.</summary>
    public static (int Files, int Bytes) ExportPack(Project p, string projectFolder, string zipPath, bool includeSources, bool overwrite)
    {
        string game = p.Info.GameFolder ?? throw new CommandException("gameFolder: no game folder is linked. Publish first.");
        string root = PackRoot(game);
        if (!File.Exists(Path.Combine(root, "pack.json"))) throw new CommandException("pack: nothing is published yet. Call publish first.");
        if (File.Exists(zipPath) && !overwrite) throw new CommandException($"needs overwrite: '{zipPath}' exists. Pass overwrite: true to replace it.");
        var pack = JsonNode.Parse(File.ReadAllBytes(Path.Combine(root, "pack.json")))!.AsObject();
        var rel = new SortedSet<string>(StringComparer.Ordinal) { "pack.json" };
        foreach (var e in pack["assets"]!.AsArray()) foreach (var f in e!["files"]!.AsArray()) rel.Add(f!["path"]!.GetValue<string>());
        foreach (var f in p.Publish.Runtime.Keys) rel.Add(f);
        string tmp = zipPath + ".tmp"; int n = 0;
        long total = 0;
        using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            foreach (var r in rel)
            {
                string full = Path.Combine(root, r); if (!File.Exists(full)) continue;
                var entry = zip.CreateEntry("assets/gfx/" + r, CompressionLevel.Optimal); entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var es = entry.Open(); var bytes = File.ReadAllBytes(full); es.Write(bytes); n++; total += bytes.Length;
            }
            if (includeSources)
                foreach (var (path, bytes) in p.Serialize().Append(new("publish.json", GsJson.ToBytes(p.Publish))))
                {
                    var entry = zip.CreateEntry("project/" + path, CompressionLevel.Optimal); entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
                    using var es = entry.Open(); es.Write(bytes); n++; total += bytes.Length;
                }
        }
        File.Move(tmp, zipPath, overwrite: true);
        return (n, (int)total);
    }

    public sealed record ImportItem(string Id, string State); // new | changed | conflict | same

    /// <summary>Compares a pack zip that carries editable sources with the open project. choices: id -> take | keep. Without choices it only reports.</summary>
    public static (List<ImportItem> Items, int Applied) ImportPack(ProjectSession s, string zipPath, IReadOnlyDictionary<string, string>? choices)
    {
        var p = s.Project;
        if (!File.Exists(zipPath)) throw new CommandException($"path: '{zipPath}' does not exist.");
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using (var zip = ZipFile.OpenRead(zipPath))
            foreach (var e in zip.Entries)
            {
                if (!e.FullName.StartsWith("project/") || e.FullName.EndsWith('/')) continue;
                string name = e.FullName["project/".Length..];
                if (name.Contains("..")) throw new CommandException($"pack: entry '{e.FullName}' tries to leave the project folder.");
                using var es = e.Open(); using var ms = new MemoryStream(); es.CopyTo(ms); files[name] = ms.ToArray();
            }
        if (!files.ContainsKey("project.json")) throw new CommandException("pack: this zip has no editable sources (export it with includeSources) so layers, rigs and recipes cannot be restored.");
        var other = Project.FromFiles(files);
        var items = new List<ImportItem>(); int applied = 0;
        foreach (var (id, nd) in other.Documents)
        {
            if (!p.Documents.TryGetValue(id, out var cur)) { items.Add(new(id, "new")); continue; }
            var a = Project.FromFiles(OnlyDoc(p, id)).Serialize(); var b = Project.FromFiles(OnlyDoc(other, id)).Serialize();
            if (Project.FilesEqual(DocFiles(a, id), DocFiles(b, id), out _)) { items.Add(new(id, "same")); continue; }
            bool localEdited = p.Publish.Published.TryGetValue(id, out var last) && Status(p).First(x => x.Id == id).State == "changed";
            items.Add(new(id, localEdited ? "conflict" : "changed"));
            _ = cur; _ = last;
        }
        if (choices == null) return (items, 0);
        foreach (var it in items.Where(i => i.State != "same"))
        {
            if (!choices.TryGetValue(it.Id, out var c)) throw new CommandException($"choices: '{it.Id}' is {it.State}; choose take or keep for it.");
            if (c is not ("take" or "keep")) throw new CommandException($"choices.{it.Id}: '{c}' must be take or keep.");
        }
        foreach (var it in items.Where(i => i.State != "same" && choices[i.Id] == "take"))
        {
            var nd = other.Documents[it.Id];
            s.Execute(new ReplaceDocumentCommand(it.Id, nd, other.Assets));
            applied++;
        }
        return (items, applied);
    }

    private static Dictionary<string, byte[]> OnlyDoc(Project p, string id)
    {
        var all = p.Serialize(); var d = new Dictionary<string, byte[]>();
        foreach (var k in new[] { "project.json", p.Info.Theme }) d[k] = all[k];
        foreach (var (k, v) in all) if (Project.IsDocumentFile(k, id) || k.StartsWith("sources/") || k.StartsWith("masks/")) d[k] = v;
        return d;
    }
    private static SortedDictionary<string, byte[]> DocFiles(SortedDictionary<string, byte[]> all, string id) =>
        new(all.Where(kv => Project.IsDocumentFile(kv.Key, id)).ToDictionary(kv => kv.Key, kv => kv.Value), StringComparer.Ordinal);
}

/// <summary>Replaces (or adds) a whole document, with any source images it needs. Used by import_pack.</summary>
public sealed class ReplaceDocumentCommand(string id, Document replacement, IReadOnlyDictionary<string, byte[]> assets) : Commands.Command
{
    private Document? _old; private List<string> _addedAssets = [];
    public override string Name => $"Import {id}";
    public override string? DocumentId => id;
    public override void Validate(Project p) { Ids.Require(id, "id"); foreach (var c in replacement.Def.Palette) if (!p.Theme.Has(c)) throw new CommandException($"palette: '{c}' from the pack is not in this project's theme '{p.Theme.Id}'. Change theme first or choose keep."); }
    public override void Apply(Project p)
    {
        p.Documents.TryGetValue(id, out _old); p.Documents[id] = replacement; _addedAssets = [];
        foreach (var (k, v) in assets) if (!p.Assets.ContainsKey(k)) { p.Assets[k] = v; _addedAssets.Add(k); }
    }
    public override void Undo(Project p)
    {
        if (_old == null) p.Documents.Remove(id); else p.Documents[id] = _old;
        foreach (var k in _addedAssets) p.Assets.Remove(k);
    }
}

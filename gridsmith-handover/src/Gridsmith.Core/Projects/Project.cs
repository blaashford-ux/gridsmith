using Gridsmith.Core.Audio;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Conversion;
using Gridsmith.Core.Documents;
using Gridsmith.Core.Export;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Projects;

/// <summary>
/// A project in memory. Every file the project owns can be produced as a (relative path -> bytes) map,
/// which is what save, autosave, checkpoints and the round-trip tests all use.
/// </summary>
public sealed class Project
{
    public ProjectFile Info { get; set; }
    public Theme Theme { get; set; }
    public SortedDictionary<string, Document> Documents { get; } = new(StringComparer.Ordinal);
    /// <summary>Files under sources/ (imported originals, write-once) and masks/ (removal masks). Path relative to the project folder.</summary>
    public SortedDictionary<string, byte[]> Assets { get; } = new(StringComparer.Ordinal);
    public PublishFile Publish { get; set; } = new();
    /// <summary>Recipes saved in this project (recipes/&lt;id&gt;.recipe.json). The starter library is separate and read-only.</summary>
    public SortedDictionary<string, RecipeFile> Recipes { get; } = new(StringComparer.Ordinal);
    /// <summary>Sounds saved in this project (sounds/&lt;id&gt;.sound.json). The starter library is separate and read-only.</summary>
    public SortedDictionary<string, SoundFile> Sounds { get; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, TilesetFile> Tilesets { get; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, MapFile> Maps { get; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, BackgroundFile> Backgrounds { get; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, BlueprintFile> Blueprints { get; } = new(StringComparer.Ordinal);
    /// <summary>User bodies (bodies/&lt;id&gt;.body.json, one body per file). The built-in male and female ship with the app, read-only.</summary>
    public SortedDictionary<string, BodyFile> Bodies { get; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, PieceFile> Pieces { get; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, RigFile> Rigs { get; } = new(StringComparer.Ordinal);
    public SortedDictionary<string, CharacterFile> Characters { get; } = new(StringComparer.Ordinal);
    /// <summary>Adjusted motions, one per character animation (motion/&lt;character&gt;.&lt;animation&gt;.motion.json). Without one the shipped template is used.</summary>
    public SortedDictionary<string, MotionFile> Motions { get; } = new(StringComparer.Ordinal);
    /// <summary>characters.json: how random characters are made and the swatches the game can swap in.</summary>
    public CharacterRulesFile? CharacterRules { get; set; }
    public StyleSheet Style => StyleSheet.From(Info.Style);
    public SoundStyle SoundStyle => SoundStyle.From(Info.Sound);

    /// <summary>A project sound, else a starter-library sound.</summary>
    public SoundFile? FindSound(string id) => Sounds.TryGetValue(id, out var s) ? s : SoundLibrary.Get(id);

    private readonly Dictionary<(string, int), (long Version, SoundRender Render)> _soundRenders = new();
    /// <summary>Renders a project or library sound, cached until the project changes. Variant is 0-based.</summary>
    public SoundRender RenderSound(string id, int variant = 0)
    {
        if (_soundRenders.TryGetValue((id, variant), out var e) && e.Version == Version) return e.Render;
        var s = FindSound(id) ?? throw new CommandException($"id: sound '{id}' does not exist. Call list_sound_recipes.");
        var r = SoundEngine.Render(s, SoundStyle, null, null, variant, FindSound);
        _soundRenders[(id, variant)] = (Version, r);
        return r;
    }

    /// <summary>A project recipe, else a starter-library recipe.</summary>
    public RecipeFile? FindRecipe(string id) => Recipes.TryGetValue(id, out var r) ? r : RecipeLibrary.Get(id);
    /// <summary>Bumped by the command bus on every change; derived data is cached against it.</summary>
    public long Version { get; set; }

    public Project(ProjectFile info, Theme theme) { Info = info; Theme = theme; }

    public Document GetDocument(string id) =>
        Documents.TryGetValue(id, out var d) ? d
        : throw new CommandException($"document: '{id}' does not exist. Documents: {(Documents.Count == 0 ? "(none)" : string.Join(", ", Documents.Keys))}");

    // ---------- create ----------

    public static Project Create(string id, string name, ThemeFile theme, Action<ProjectFile>? configure = null)
    {
        Ids.Require(id, "project id");
        var info = new ProjectFile { Id = id, Name = name, Theme = "theme.json" };
        configure?.Invoke(info);
        return new Project(info, new Theme(theme));
    }

    public static Project CreateWithBundledTheme(string id, string name, string themeId, Action<ProjectFile>? configure = null)
        => Create(id, name, BundledThemes.Load(themeId), configure);

    // ---------- serialize ----------

    public SortedDictionary<string, byte[]> Serialize()
    {
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["project.json"] = GsJson.ToBytes(Info),
            [NormalizePath(Info.Theme)] = GsJson.ToBytes(Theme.File),
        };
        foreach (var (path, bytes) in Assets) files[path] = bytes;
        foreach (var (rid, r) in Recipes) files[$"recipes/{rid}.recipe.json"] = RecipeJson.ToBytes(r);
        foreach (var (sid, sn) in Sounds) files[$"sounds/{sid}.sound.json"] = SoundJson.ToBytes(sn);
        foreach (var (tid, t) in Tilesets) files[$"tilesets/{tid}.tileset.json"] = GsJson.ToBytes(t);
        foreach (var (mid, m) in Maps) files[$"maps/{mid}.map.json"] = GsJson.ToBytes(m);
        foreach (var (bid, b) in Backgrounds) files[$"backgrounds/{bid}.background.json"] = GsJson.ToBytes(b);
        foreach (var (bpid, bp) in Blueprints) files[$"blueprints/{bpid}.blueprint.json"] = GsJson.ToBytes(bp);
        foreach (var (bid, b) in Bodies) files[$"bodies/{bid}.body.json"] = GsJson.ToBytes(b);
        foreach (var (pid, pc) in Pieces) files[$"pieces/{pid}.piece.json"] = GsJson.ToBytes(pc);
        foreach (var (rid, rg) in Rigs) files[$"rigs/{rid}.rig.json"] = GsJson.ToBytes(rg);
        foreach (var (cid, ch) in Characters) files[$"characters/{cid}.character.json"] = GsJson.ToBytes(ch);
        foreach (var (mid, mo) in Motions) files[$"motion/{mid}.motion.json"] = GsJson.ToBytes(mo);
        if (CharacterRules != null) files["characters.json"] = GsJson.ToBytes(CharacterRules);
        if (!Publish.IsEmpty) files["publish.json"] = GsJson.ToBytes(Publish);
        foreach (var doc in Documents.Values)
        {
            var def = doc.Def;
            var cels = new List<CelDef>();
            foreach (var layerDef in def.Layers)
                for (int f = 0; f < def.Frames.Count; f++)
                {
                    var cel = doc.GetCel(layerDef.Id, f);
                    if (cel == null) continue;
                    string rel = $"{def.Id}/{layerDef.Id}_{f}.png"; string dir = FolderOf(def);
                    var colors = def.Palette.Select(c => Theme.Has(c) ? Theme.Resolve(c) : new Rgb(255, 0, 255)).ToList();
                    files[dir + "/" + rel] = Png.WriteIndexed(def.Size[0], def.Size[1], cel.Pixels, colors);
                    cels.Add(new CelDef { Layer = layerDef.Id, Frame = f, Image = rel });
                }
            var copy = new DocumentFile
            {
                Format = def.Format, Id = def.Id, Kind = def.Kind, Size = def.Size, Palette = def.Palette,
                Layers = def.Layers, Frames = def.Frames, Cels = cels.Count == 0 ? null : cels,
                Tags = def.Tags is { Count: > 0 } ? def.Tags : null,
                Slices = def.Slices is { Count: > 0 } ? def.Slices : null,
                Sprite = def.Sprite,
            };
            files[$"{FolderOf(def)}/{def.Id}.doc.json"] = GsJson.ToBytes(copy);
        }
        return files;
    }

    public static string NormalizePath(string p) => p.Replace('\\', '/');

    /// <summary>Folders that hold document files (a .doc.json plus a folder of cel PNGs). "documents" is the old single folder, still read and migrated on save.</summary>
    public static readonly string[] DocFolders = ["sprites", "tiles", "portraits", "canvases", "objects", "tilesets", "pieces", "documents"];
    /// <summary>Other folders the project owns: files here are written and removed with the project, never touched by anything else.</summary>
    public static readonly string[] OwnedFolders = ["masks", "recipes", "sounds", "maps", "backgrounds", "blueprints", "bodies", "rigs", "characters", "motion"];

    /// <summary>The folder a document is stored in: by what it is. The art sheet of a tileset sits beside the tileset's own file.</summary>
    public string FolderOf(DocumentFile d) => Tilesets.ContainsKey(d.Id) ? "tilesets" : d.Kind switch
    {
        "sprite" => "sprites", "tileset" => "tiles", "portrait" => "portraits", "canvas" => "canvases", "map_object" => "objects", "piece_art" => "pieces", _ => "documents",
    };

    /// <summary>True if a project file belongs to the document with this id (its .doc.json or one of its cel PNGs), wherever it is stored.</summary>
    public static bool IsDocumentFile(string path, string id)
    {
        int i = path.IndexOf('/'); if (i < 0 || !DocFolders.Contains(path[..i])) return false;
        string rest = path[(i + 1)..];
        return rest == id + ".doc.json" || rest.StartsWith(id + "/");
    }

    // ---------- load ----------

    public static Project FromFiles(IReadOnlyDictionary<string, byte[]> files)
    {
        if (!files.TryGetValue("project.json", out var pj)) throw new FormatException2("project.json is missing.");
        var info = GsJson.Read<ProjectFile>(pj, "project", 1, "project.json");
        string themePath = NormalizePath(info.Theme);
        if (!files.TryGetValue(themePath, out var tj)) throw new FormatException2($"project.json: theme file '{info.Theme}' is missing.");
        var themeFile = GsJson.Read<ThemeFile>(tj, "theme", 1, themePath);
        var proj = new Project(info, new Theme(themeFile));
        foreach (var (path, bytes) in files)
            if (path.StartsWith("recipes/") && path.EndsWith(".recipe.json")) { var rf = RecipeJson.Read(bytes, path); proj.Recipes[rf.Id] = rf; }
            else if (path.StartsWith("sounds/") && path.EndsWith(".sound.json")) { var sf = SoundJson.Read(bytes, path); proj.Sounds[sf.Id] = sf; }
            else if (path.StartsWith("tilesets/") && path.EndsWith(".tileset.json")) { var t = TileJson.ReadTileset(bytes, path); proj.Tilesets[t.Id] = t; }
            else if (path.StartsWith("maps/") && path.EndsWith(".map.json")) { var m = TileJson.ReadMap(bytes, path); proj.Maps[m.Id] = m; }
            else if (path.StartsWith("backgrounds/") && path.EndsWith(".background.json")) { var b = TileJson.ReadBackground(bytes, path); proj.Backgrounds[b.Id] = b; }
            else if (path.StartsWith("backgrounds/") && path.EndsWith(".png")) proj.Assets[path] = bytes;
            else if (path.StartsWith("blueprints/") && path.EndsWith(".blueprint.json")) { var bp = TileJson.ReadBlueprint(bytes, path); proj.Blueprints[bp.Id] = bp; }
            else if (path.StartsWith("bodies/") && path.EndsWith(".body.json")) { var bf = GsJson.Read<BodyFile>(bytes, "base-body", 1, path); string bid = Path.GetFileName(path)[..^".body.json".Length]; if (!bf.Bodies.ContainsKey(bid)) throw new FormatException2($"{path}: holds no body named '{bid}'."); proj.Bodies[bid] = bf; }
            else if (path.StartsWith("pieces/") && path.EndsWith(".piece.json")) { var pf = GsJson.Read<PieceFile>(bytes, "piece", 1, path); proj.Pieces[pf.Id] = pf; }
            else if (path.StartsWith("rigs/") && path.EndsWith(".rig.json")) { var rf2 = GsJson.Read<RigFile>(bytes, "rig", 1, path); proj.Rigs[rf2.Id] = rf2; }
            else if (path.StartsWith("motion/") && path.EndsWith(".motion.json")) { var mo = GsJson.Read<MotionFile>(bytes, "motion", 1, path); proj.Motions[mo.Id] = mo; }
            else if (path.StartsWith("characters/") && path.EndsWith(".character.json")) { var cf = GsJson.Read<CharacterFile>(bytes, "character", 1, path); proj.Characters[cf.Id] = cf; }
        if (files.TryGetValue("characters.json", out var crBytes)) proj.CharacterRules = GsJson.Read<CharacterRulesFile>(crBytes, "characters", 1, "characters.json");
        if (files.TryGetValue("publish.json", out var pubBytes)) proj.Publish = GsJson.Read<PublishFile>(pubBytes, "publish", 1, "publish.json");
        foreach (var (path, bytes) in files)
            if (path.StartsWith("sources/") || path.StartsWith("masks/")) proj.Assets[path] = bytes;

        foreach (var (path, bytes) in files)
        {
            int slash = path.IndexOf('/');
            if (!path.EndsWith(".doc.json") || slash < 0 || path.IndexOf('/', slash + 1) >= 0 || !DocFolders.Contains(path[..slash])) continue;
            string docDir = path[..slash];
            var def = GsJson.Read<DocumentFile>(bytes, "document", 1, path);
            ValidateDocument(def, proj.Theme, path);
            var doc = new Document(def);
            foreach (var cd in def.Cels ?? [])
            {
                if (doc.FindLayer(cd.Layer) == null) throw new FormatException2($"{path}: cel refers to unknown layer '{cd.Layer}'.");
                if (cd.Link != null) continue; // resolved below
                if (cd.Image == null) throw new FormatException2($"{path}: cel {cd.Layer}/{cd.Frame} has neither image nor link.");
                string imgPath = docDir + "/" + NormalizePath(cd.Image);
                if (!files.TryGetValue(imgPath, out var pngBytes)) throw new FormatException2($"{path}: image '{cd.Image}' is missing.");
                var (iw, ih, idx) = Png.ReadIndexed(pngBytes);
                var cel = new Cel(def.Size[0], def.Size[1]);
                int ox = cd.X ?? 0, oy = cd.Y ?? 0;
                for (int y = 0; y < ih; y++)
                    for (int x = 0; x < iw; x++)
                    {
                        int dx = x + ox, dy = y + oy;
                        if (dx >= 0 && dy >= 0 && dx < def.Size[0] && dy < def.Size[1]) cel.Pixels[dy * def.Size[0] + dx] = idx[y * iw + x];
                    }
                doc.Cels[(cd.Layer, cd.Frame)] = cel;
            }
            foreach (var cd in def.Cels ?? [])
                if (cd.Link != null)
                {
                    if (!doc.Cels.TryGetValue((cd.Layer, cd.Link.Frame), out var src)) throw new FormatException2($"{path}: linked cel {cd.Layer}/{cd.Frame} points at missing frame {cd.Link.Frame}.");
                    doc.Cels[(cd.Layer, cd.Frame)] = src.Clone(); // linked cels are stored unlinked for now
                }
            foreach (var l in def.Layers.Where(l => l.Type == "conversion"))
            {
                if (l.Conversion == null) throw new FormatException2($"{path}: conversion layer '{l.Id}' has no conversion settings.");
                if (!proj.Assets.ContainsKey(NormalizePath(l.Conversion.Source))) throw new FormatException2($"{path}: layer '{l.Id}' source image '{l.Conversion.Source}' is missing from the project.");
                if (l.Conversion.RemovalMask != null && !proj.Assets.ContainsKey(NormalizePath(l.Conversion.RemovalMask))) throw new FormatException2($"{path}: layer '{l.Id}' removal mask '{l.Conversion.RemovalMask}' is missing from the project.");
            }
            def.Cels = null; // authoritative copy is doc.Cels; rebuilt on save
            proj.Documents[def.Id] = doc;
        }
        return proj;
    }

    private static void ValidateDocument(DocumentFile d, Theme theme, string path)
    {
        if (!Ids.IsValid(d.Id)) throw new FormatException2($"{path}: id '{d.Id}' is not valid.");
        if (d.Size.Length != 2 || d.Size[0] < 1 || d.Size[1] < 1) throw new FormatException2($"{path}: size must be two positive integers.");
        if (d.Frames.Count == 0) throw new FormatException2($"{path}: needs at least one frame.");
        if (d.Palette.Count > 255) throw new FormatException2($"{path}: palette holds {d.Palette.Count} colours; the limit is 255.");
        foreach (var c in d.Palette)
            if (!theme.Has(c)) throw new FormatException2($"{path}: palette colour '{c}' is not in theme '{theme.Id}'.");
        var ids = new HashSet<string>();
        foreach (var l in d.Layers) if (!ids.Add(l.Id)) throw new FormatException2($"{path}: duplicate layer id '{l.Id}'.");
    }

    public static Project LoadFolder(string dir)
    {
        if (!File.Exists(Path.Combine(dir, "project.json"))) throw new FormatException2($"'{dir}' is not a Gridsmith project (no project.json).");
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        files["project.json"] = File.ReadAllBytes(Path.Combine(dir, "project.json"));
        var info = GsJson.Read<ProjectFile>(files["project.json"], "project", 1, "project.json");
        string themeRel = NormalizePath(info.Theme);
        string themeFull = Path.GetFullPath(Path.Combine(dir, themeRel));
        if (!themeFull.StartsWith(Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase)) throw new FormatException2("project.json: theme path leaves the project folder.");
        if (File.Exists(themeFull)) files[themeRel] = File.ReadAllBytes(themeFull);
        if (File.Exists(Path.Combine(dir, "publish.json"))) files["publish.json"] = File.ReadAllBytes(Path.Combine(dir, "publish.json"));
        if (File.Exists(Path.Combine(dir, "characters.json"))) files["characters.json"] = File.ReadAllBytes(Path.Combine(dir, "characters.json"));
        foreach (var sub in DocFolders.Concat(["sources"]).Concat(OwnedFolders).Distinct())
        {
            string root = Path.Combine(dir, sub);
            if (Directory.Exists(root))
                foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                    files[NormalizePath(Path.GetRelativePath(dir, f))] = File.ReadAllBytes(f);
        }
        return FromFiles(files);
    }

    // ---------- save ----------

    /// <summary>Writes the project into dir atomically per file, removing document files that no longer exist.</summary>
    public void SaveTo(string dir)
    {
        var files = Serialize();
        foreach (var (rel, bytes) in files)
        {
            string full = Path.Combine(dir, rel);
            if (rel.StartsWith("sources/") && File.Exists(full)) continue; // imported originals are never rewritten
            GsJson.WriteAtomic(full, bytes);
        }
        foreach (var owned in DocFolders.Concat(OwnedFolders).Distinct())
        {
            string od = Path.Combine(dir, owned);
            if (Directory.Exists(od))
                foreach (var f in Directory.EnumerateFiles(od, "*", SearchOption.AllDirectories).ToList())
                    if (!files.ContainsKey(NormalizePath(Path.GetRelativePath(dir, f)))) File.Delete(f);
        }
        foreach (var owned in DocFolders.Concat(OwnedFolders).Distinct())
        {
            string od = Path.Combine(dir, owned);
            if (!Directory.Exists(od)) continue;
            foreach (var d in Directory.EnumerateDirectories(od, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length).ToList())
                if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d);
            if (!Directory.EnumerateFileSystemEntries(od).Any()) Directory.Delete(od);
        }
    }

    // ---------- recipe layers (derived, never stored) ----------

    private readonly Dictionary<(string, string), (long Version, ConversionOutput Out)> _recipeLayers = new();
    public ConversionOutput GetRecipeLayer(Document doc, LayerDef layer, int frame)
    {
        if (_recipeLayers.TryGetValue((doc.Id, layer.Id + "#" + frame), out var e) && e.Version == Version) return e.Out;
        var rr = layer.Recipe ?? throw new CommandException($"layer: '{layer.Id}' has no recipe settings.");
        var recipe = FindRecipe(rr.Id) ?? throw new CommandException($"layer: recipe '{rr.Id}' does not exist.");
        var ov = rr.Params?.ToDictionary(kv => kv.Key, kv => (System.Text.Json.Nodes.JsonNode?)System.Text.Json.Nodes.JsonNode.Parse(kv.Value.GetRawText()));
        var res = RecipeEngine.Run(recipe, Theme, Info.Style, rr.Seed, ov, recipe.Output.Kind == "frames" ? doc.FrameCount : null, FindRecipe);
        var v = res.Variants[Math.Min(frame, res.Variants.Count - 1)];
        var o = new ConversionOutput(v.W, v.H, v.Colors);
        _recipeLayers[(doc.Id, layer.Id + "#" + frame)] = (Version, o);
        return o;
    }

    // ---------- conversion (derived, never stored) ----------

    private readonly Dictionary<(string, string), (long Version, ConversionOutput Out)> _derived = new();
    private (string Key, byte[]? Mask, SourceImage Img)? _prepared;

    /// <summary>The live result of a conversion layer, recomputed only when the project version changed.</summary>
    public ConversionOutput GetConversion(Document doc, LayerDef layer)
    {
        if (_derived.TryGetValue((doc.Id, layer.Id), out var e) && e.Version == Version) return e.Out;
        var o = RenderConversion(layer.Conversion ?? throw new CommandException($"layer: '{layer.Id}' has no conversion settings."));
        _derived[(doc.Id, layer.Id)] = (Version, o);
        return o;
    }

    /// <summary>Renders conversion settings without touching the project. Used for live previews while a grid is dragged.</summary>
    public ConversionOutput RenderConversion(ConversionDef def)
    {
        var prepared = PrepareSource(def);
        return ConversionService.Render(prepared, def, Theme);
    }

    public SourceImage PrepareSource(ConversionDef def)
    {
        string srcPath = NormalizePath(def.Source);
        if (!Assets.TryGetValue(srcPath, out var srcBytes)) throw new CommandException($"source: '{def.Source}' is not in this project's sources.");
        byte[]? maskBytes = def.RemovalMask != null && Assets.TryGetValue(NormalizePath(def.RemovalMask), out var mb) ? mb : null;
        string key = srcPath + "|" + (def.Adjust == null ? "" : System.Text.Json.JsonSerializer.Serialize(def.Adjust, GsJson.Options));
        if (_prepared is { } p && p.Key == key && ReferenceEquals(p.Mask, maskBytes)) return p.Img;
        var original = Sources.Get(srcPath, srcBytes);
        (byte[], int, int)? mask = null;
        if (maskBytes != null) { var (mw, mh, mr) = Png.ReadRgba(maskBytes); mask = (mr, mw, mh); }
        var img = ConversionService.Prepare(original, def.Adjust, mask);
        _prepared = (key, maskBytes, img);
        return img;
    }

    public static bool FilesEqual(IReadOnlyDictionary<string, byte[]> a, IReadOnlyDictionary<string, byte[]> b, out string? firstDifference)
    {
        foreach (var (k, v) in a)
            if (!b.TryGetValue(k, out var w) || !v.AsSpan().SequenceEqual(w)) { firstDifference = k; return false; }
        foreach (var k in b.Keys) if (!a.ContainsKey(k)) { firstDifference = k; return false; }
        firstDifference = null; return true;
    }
}

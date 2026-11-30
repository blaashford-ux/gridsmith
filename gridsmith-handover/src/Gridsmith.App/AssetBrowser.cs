using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Audio;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

/// <summary>
/// The project as a tree of folders and files, the same layout as the project folder on disk. Click a file to open it in the editor;
/// details sit underneath, with the tileset it belongs to and a button to add it to one.
/// </summary>
public sealed class AssetBrowser : UserControl
{
    private readonly ProjectSession _s;
    private readonly TreeView _tree = new();
    private readonly TextBox _filter = new() { PlaceholderText = "Filter by name", Margin = new Thickness(6) };
    private readonly TextBlock _name = new() { FontWeight = FontWeight.Bold, FontSize = 14, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _details = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _msg = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };
    private readonly PickerButton _tilesetPick = new() { MinWidth = 140, Heading = "Add to which tileset?" };
    private readonly Button _addToSet = new() { Content = "Add to Tileset" };
    private readonly StackPanel _addRow = new() { Orientation = Orientation.Horizontal, Spacing = 6, IsVisible = false };
    private readonly Button _delete = new() { Content = "Delete" };
    private readonly Button _rename = new() { Content = "Rename..." };
    private readonly List<AssetRef> _multi = [];
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Dictionary<AssetRef, TreeViewItem> _items = new();
    private readonly HashSet<string> _expanded = ["Sprites", "Tiles", "Tilesets", "Maps"];
    private AssetRef? _selected;
    private bool _building;

    /// <summary>A file was clicked: show it in the editor.</summary>
    public event Action<AssetRef>? Opened;
    /// <summary>The New entry of a folder's right-click menu: make a blank asset of that kind and open it.</summary>
    public event Action<AssetKind>? CreateRequested;
    /// <summary>An asset was deleted from here.</summary>
    public event Action<AssetRef>? Deleted;
    /// <summary>An asset was renamed: (old, new).</summary>
    public event Action<AssetRef, AssetRef>? Renamed;

    public AssetBrowser(ProjectSession session)
    {
        _s = session;
        _filter.TextChanged += (_, _) => Rebuild();
        _tree.SelectionMode = SelectionMode.Multiple;
        _tree.SelectionChanged += (_, _) => OnSelect();
        _tree.KeyDown += async (_, e) => { if (e.Key == Key.F2) { await RenameSelected(); e.Handled = true; } else if (e.Key == Key.Delete) { await DeleteSelected(); e.Handled = true; } };
        _rename.Click += async (_, _) => await RenameSelected();
        _tree.DoubleTapped += (_, _) => { if (_selected != null) Opened?.Invoke(_selected); };
        _addToSet.Click += (_, _) => AddToTileset();
        _delete.Click += async (_, _) => await DeleteSelected();
        _addRow.Children.Add(_tilesetPick); _addRow.Children.Add(_addToSet);
        ToolTip.SetTip(_rename, "Rename (F2). Everything that refers to it is updated.");
        ToolTip.SetTip(_addToSet, "Copies this asset into the chosen tileset: a tile if it is tile-sized, an object if it is an Object.");

        var panel = new StackPanel { Margin = new Thickness(10), Spacing = 6 };
        panel.Children.Add(_name); panel.Children.Add(_details); panel.Children.Add(_addRow); panel.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _rename, _delete } }); panel.Children.Add(_msg);

        var dock = new DockPanel();
        DockPanel.SetDock(_filter, Dock.Top); dock.Children.Add(_filter);
        var details = new Border { Child = new ScrollViewer { Content = panel, MaxHeight = 280 }, BorderBrush = new SolidColorBrush(Color.FromRgb(60, 60, 70)), BorderThickness = new Thickness(0, 1, 0, 0) };
        DockPanel.SetDock(details, Dock.Bottom); dock.Children.Add(details);
        dock.Children.Add(_tree);
        Content = dock;

        _refresh.Tick += (_, _) => { _refresh.Stop(); Rebuild(); };
        void OnChanged(CommandEvent _) => Dispatcher.UIThread.Post(() => { _refresh.Stop(); _refresh.Start(); });
        _s.Bus.Changed += OnChanged;
        DetachedFromVisualTree += (_, _) => { _s.Bus.Changed -= OnChanged; _refresh.Stop(); };
        Rebuild();
    }

    // ---------- tree ----------

    private static Control Row(string name, string? extra)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        sp.Children.Add(new TextBlock { Text = name });
        if (!string.IsNullOrEmpty(extra)) sp.Children.Add(new TextBlock { Text = extra, Opacity = 0.55 });
        return sp;
    }

    private TreeViewItem Folder(string title, string? tag = null)
    {
        var f = new TreeViewItem { Header = new TextBlock { Text = title, FontWeight = FontWeight.SemiBold }, Tag = tag ?? title, IsExpanded = _expanded.Contains(tag ?? title) };
        string key = tag ?? title;
        f.PropertyChanged += (_, e) => { if (e.Property == TreeViewItem.IsExpandedProperty && !_building) { if (f.IsExpanded) _expanded.Add(key); else _expanded.Remove(key); } };
        return f;
    }

    private void Rebuild()
    {
        var keep = _selected; var keepMulti = _multi.ToList(); _building = true;
        _tree.Items.Clear(); _items.Clear();
        var p = _s.Project; string q = _filter.Text?.Trim() ?? ""; bool filtering = q.Length > 0;
        bool Match(string id) => !filtering || id.Contains(q, StringComparison.OrdinalIgnoreCase);

        TreeViewItem Leaf(AssetRef r, string? extra)
        {
            var it = new TreeViewItem { Header = Row(r.Id, extra), Tag = r }; _items[r] = it;
            var cm = new ContextMenu(); var ren = new MenuItem { Header = "Rename..." }; ren.Click += async (_, _) => { Select(r); await RenameSelected(); };
            var del = new MenuItem { Header = "Delete" }; del.Click += async (_, _) => { if (!_multi.Contains(r)) Select(r); await DeleteSelected(); };
            cm.Items.Add(ren); cm.Items.Add(del); it.ContextMenu = cm; return it;
        }

        foreach (var kind in AssetModel.Order)
        {
            var entries = new List<(AssetRef R, string? Extra)>();
            switch (kind)
            {
                case AssetKind.Tileset: foreach (var t in p.Tilesets.Values) entries.Add((new(kind, t.Id), $"{t.Tiles.Count} tiles")); break;
                case AssetKind.Map: foreach (var m in p.Maps.Values) entries.Add((new(kind, m.Id), $"{m.Size[0]}x{m.Size[1]}")); break;
                case AssetKind.Background: foreach (var b in p.Backgrounds.Values) entries.Add((new(kind, b.Id), $"{b.Size[0]}x{b.Size[1]}")); break;
                case AssetKind.Recipe: foreach (var r in p.Recipes.Values) entries.Add((new(kind, r.Id), r.Output.Kind)); break;
                case AssetKind.Sound: foreach (var sd in p.Sounds.Values) entries.Add((new(kind, sd.Id), $"{sd.Output.Kind} · {sd.Category}")); break;
                case AssetKind.Source: foreach (var k in p.Assets.Keys.Where(k => k.StartsWith("sources/"))) entries.Add((new(kind, k), null)); break;
                case AssetKind.Rig: foreach (var r in p.Rigs.Values) entries.Add((new(kind, r.Id), $"{r.BodyType} · {r.Parts.Count} parts")); break;
                case AssetKind.Body: foreach (var b in p.Bodies.Keys) entries.Add((new(kind, b), "yours")); break;
                case AssetKind.Piece: foreach (var x in p.Pieces.Values) entries.Add((new(kind, x.Id), $"{x.Slot} · {x.Kind}")); break;
                case AssetKind.Character: foreach (var c in p.Characters.Values) entries.Add((new(kind, c.Id), $"{c.Kind} · {c.Pieces.Count} piece(s)")); break;
                case AssetKind.Animation:
                    foreach (var c in p.Characters.Values) entries.Add((new(kind, c.Id), $"{BuiltAnimations(p, c)}/{Animations.For(c.Kind).Count} built"));
                    foreach (var d in p.Documents.Values) if (!p.Characters.ContainsKey(d.Id) && AssetModel.IsClipPicture(p, d)) entries.Add((new(kind, d.Id), ClipSummary(d)));
                    break;
                case AssetKind.Face: foreach (var c in p.Characters.Values) entries.Add((new(kind, c.Id), c.Expression ?? "neutral")); break;
                default:
                    foreach (var d in p.Documents.Values)
                        if (AssetModel.KindOfDocument(p, d) == kind) entries.Add((new(kind, d.Id), $"{d.Width}x{d.Height}" + (d.FrameCount > 1 ? $" · {d.FrameCount}f" : "")));
                    break;
            }
            entries = entries.Where(e => Match(e.R.Id)).OrderBy(e => e.R.Id, StringComparer.Ordinal).ToList();
            var builtIn = kind == AssetKind.Recipe ? RecipeLibrary.Ids().Where(Match).OrderBy(x => x, StringComparer.Ordinal).ToList()
                : kind == AssetKind.Sound ? SoundLibrary.Ids().Where(Match).OrderBy(x => x, StringComparer.Ordinal).ToList()
                : kind == AssetKind.Body ? BodyLibrary.BuiltInIds.Where(Match).OrderBy(x => x, StringComparer.Ordinal).ToList() : [];
            string folderName = AssetModel.Plural(kind);
            var folder = Folder($"{folderName}  ({entries.Count + builtIn.Count})", folderName);
            folder.IsExpanded = filtering ? entries.Count + builtIn.Count > 0 : _expanded.Contains(folderName);
            foreach (var e in entries) folder.Items.Add(Leaf(e.R, e.Extra));
            if (builtIn.Count > 0)
            {
                var lib = Folder($"built-in  ({builtIn.Count})", folderName + "/built-in"); lib.IsExpanded = filtering || _expanded.Contains(folderName + "/built-in");
                foreach (var id in builtIn) lib.Items.Add(Leaf(new(kind, id), null));
                folder.Items.Add(lib);
            }
            var menu = new ContextMenu(); var mi = new MenuItem { Header = $"New {AssetModel.Label(kind).ToLowerInvariant()}" }; AssetKind k2 = kind; mi.Click += (_, _) => CreateRequested?.Invoke(k2); menu.Items.Add(mi);
            folder.ContextMenu = menu;
            _tree.Items.Add(folder);
        }
        _building = false;
        if (keepMulti.Count > 1)
        {
            _building = true; _tree.SelectedItems.Clear();
            foreach (var r in keepMulti) if (_items.TryGetValue(r, out var it)) _tree.SelectedItems.Add(it);
            _building = false; _multi.Clear(); _multi.AddRange(keepMulti.Where(_items.ContainsKey)); _selected = null; ShowDetails();
        }
        else if (keep != null && _items.TryGetValue(keep, out var again)) { _building = true; _tree.SelectedItem = again; _building = false; _selected = keep; _multi.Clear(); _multi.Add(keep); ShowDetails(); }
        else { _selected = null; _multi.Clear(); ShowDetails(); }
    }

    private void OnSelect()
    {
        if (_building) return;
        _msg.Text = "";
        _multi.Clear(); _multi.AddRange(_tree.SelectedItems.OfType<TreeViewItem>().Select(i => i.Tag).OfType<AssetRef>());
        if (_multi.Count == 1) { _selected = _multi[0]; ShowDetails(); Opened?.Invoke(_selected); }
        else { _selected = null; ShowDetails(); }
    }

    /// <summary>Highlights an asset in the tree without opening it (the editor is already showing it).</summary>
    public void Select(AssetRef r)
    {
        if (!_items.ContainsKey(r)) Rebuild();
        if (!_items.TryGetValue(r, out var it)) return;
        _building = true; _tree.SelectedItems.Clear();
        for (var parent = it.Parent as TreeViewItem; parent != null; parent = parent.Parent as TreeViewItem) parent.IsExpanded = true;
        _tree.SelectedItem = it; _building = false; _selected = r; _multi.Clear(); _multi.Add(r); ShowDetails();
    }

    /// <summary>Selects and opens every file in the tree, so build checks catch errors in every editor.</summary>
    public int Exercise(Func<AssetKind, bool>? only = null)
    {
        Rebuild(); int n = 0; bool builtIn = false;
        foreach (var r in _items.Keys.ToList())
        {
            if (only != null && !only(r.Kind)) continue;
            if (r.Kind == AssetKind.Recipe && !_s.Project.Recipes.ContainsKey(r.Id) || r.Kind == AssetKind.Sound && !_s.Project.Sounds.ContainsKey(r.Id)) { if (builtIn) continue; builtIn = true; } // one built-in recipe or sound is enough
            Select(r); Opened?.Invoke(r); n++;
        }
        return n;
    }

    private static string ClipSummary(Core.Documents.Document d) => d.Def.Tags is { Count: > 0 } t ? $"{t.Count} clip(s) · {d.FrameCount}f" : $"{d.FrameCount}f";

    private static int BuiltAnimations(Project p, CharacterFile c) => Animations.For(c.Kind).Count(a => p.Documents.ContainsKey($"{c.Id}.{a}"));

    // ---------- details ----------

    private void ShowDetails()
    {
        _addRow.IsVisible = false; _delete.IsVisible = false; _rename.IsVisible = false;
        var p = _s.Project;
        if (_multi.Count > 1)
        {
            _name.Text = $"{_multi.Count} assets selected";
            _details.Text = string.Join(", ", _multi.GroupBy(r => r.Kind).Select(g => $"{g.Count()} {AssetModel.Label(g.Key).ToLowerInvariant()}{(g.Count() > 1 ? "s" : "")}")) + ".";
            _delete.IsVisible = true; _delete.IsEnabled = _multi.All(CanDelete);
            if (_multi.Any(r => r.Kind is AssetKind.Tile or AssetKind.Object or AssetKind.Sprite))
            {
                var sets = p.Tilesets.Keys.ToList(); var was = _tilesetPick.SelectedItem as string;
                _tilesetPick.Items = AssetPreviews.Tilesets(p); _tilesetPick.SelectedItem = was != null && sets.Contains(was) ? was : sets.FirstOrDefault(); _addToSet.IsEnabled = sets.Count > 0; _addRow.IsVisible = true;
            }
            return;
        }
        if (_selected is not { } r || !AssetModel.Exists(p, r)) { _name.Text = "Project"; _details.Text = $"{p.Documents.Count - p.Tilesets.Count} pictures, {p.Tilesets.Count} tilesets, {p.Maps.Count} maps, {p.Backgrounds.Count} backgrounds. Click a file to edit it; right-click a folder or use the New menu to make a blank one."; return; }
        _name.Text = r.Kind == AssetKind.Source ? Path.GetFileName(r.Id) : r.Id;
        var lines = new List<string> { $"Type: {AssetModel.Label(r.Kind)}", $"File: {AssetModel.FilePath(p, r)}" };
        switch (r.Kind)
        {
            case AssetKind.Tileset:
            {
                var t = p.Tilesets[r.Id];
                lines.Add($"{t.TileSize}x{t.TileSize} tiles: {t.Tiles.Count} · terrains: {t.Terrains.Count + t.Cliffs.Count} · objects: {t.Objects.Count}");
                var maps = p.Maps.Values.Where(m => m.Tilesets.Contains(r.Id)).Select(m => m.Id).ToList();
                lines.Add("Used by maps: " + (maps.Count == 0 ? "none" : string.Join(", ", maps)));
                break;
            }
            case AssetKind.Map:
            {
                var m = p.Maps[r.Id]; lines.Add($"{m.Size[0]}x{m.Size[1]} cells of {m.TileSize}px · {m.Objects.Count} objects · {m.Markers.Count} markers");
                lines.Add("Tilesets: " + string.Join(", ", m.Tilesets)); break;
            }
            case AssetKind.Background:
            {
                var b = p.Backgrounds[r.Id]; lines.Add($"{b.Size[0]}x{b.Size[1]} · layers: {string.Join(", ", b.Layers.Select(l => l.Id))}"); break;
            }
            case AssetKind.Recipe:
            {
                var rf = p.FindRecipe(r.Id)!; lines.Add($"{rf.Output.Kind}, {rf.Size[0]}x{rf.Size[1]}, seed {rf.Seed}" + (p.Recipes.ContainsKey(r.Id) ? "" : " · built-in, read-only")); break;
            }
            case AssetKind.Sound:
            {
                var sf = p.FindSound(r.Id)!; var kit = p.SoundStyle;
                lines.Add($"{sf.Output.Kind}{(sf.Output.Duration is { } du ? $", {du:0.#} s" : "")}, category {sf.Category}, seed {sf.Seed}" + (p.Sounds.ContainsKey(r.Id) ? "" : " · built-in, read-only"));
                lines.Add($"Rendered at {kit.Rate} Hz ({kit.Profile} profile). Press Play in the editor to listen."); break;
            }
            case AssetKind.Source:
            {
                var users = p.Documents.Values.Where(d => d.Def.Layers.Any(l => l.Conversion?.Source == r.Id)).Select(d => d.Id).ToList();
                lines.Add($"{p.Assets[r.Id].Length / 1024} KB · imported originals are never changed");
                lines.Add("Converted into: " + (users.Count == 0 ? "nothing yet" : string.Join(", ", users))); break;
            }
            case AssetKind.Rig:
            {
                var rg = p.Rigs[r.Id]; lines.Add($"{rg.BodyType} · {rg.Parts.Count} parts: {string.Join(", ", rg.Parts.Select(x => x.Name))}");
                var chars = p.Characters.Values.Where(c => c.Body == r.Id + "_body").Select(c => c.Id).ToList(); lines.Add("Made characters: " + (chars.Count == 0 ? "none yet" : string.Join(", ", chars))); break;
            }
            case AssetKind.Body:
            {
                var b = BodyLibrary.Get(p, r.Id); var (chars, pcs) = BodyUsage.Of(p, r.Id);
                lines.Add($"{b.W}x{b.H} · drawn: {string.Join(", ", b.DrawnFacings.Select(f => f.ToUpperInvariant()))}" + (b.ReadOnly ? " · built in, read-only (copy it to change it)" : ""));
                lines.Add("Worn by: " + (chars.Count == 0 ? "no characters" : string.Join(", ", chars))); lines.Add("Pieces made for it: " + (pcs.Count == 0 ? "none" : string.Join(", ", pcs))); break;
            }
            case AssetKind.Piece:
            {
                var x = p.Pieces[r.Id]; lines.Add($"{x.Slot} · {x.Kind}{(x.IsOneSided ? " · one-sided" : "")} · facings: {string.Join(", ", x.Facings.Keys)}");
                var worn = p.Characters.Values.Where(c => c.Pieces.Contains(r.Id)).Select(c => c.Id).ToList(); lines.Add("Worn by: " + (worn.Count == 0 ? "nobody" : string.Join(", ", worn))); break;
            }
            case AssetKind.Animation when AssetModel.IsPictureAnimation(p, r):
            {
                var d = p.Documents[r.Id]; lines.Add($"{d.Width}x{d.Height} · {d.FrameCount} frame(s)");
                lines.Add("Clips: " + (d.Def.Tags is { Count: > 0 } t ? string.Join(", ", t.Select(x => $"{x.Name} ({x.To - x.From + 1}f)")) : "none (only 'All frames' plays)"));
                lines.Add("Edit it under " + AssetModel.Plural(AssetModel.KindOfDocument(p, d) ?? AssetKind.Sprite) + ": this entry is the animation viewer."); break;
            }
            case AssetKind.Character or AssetKind.Animation or AssetKind.Face:
            {
                var c = p.Characters[r.Id]; lines.Add($"{c.Kind} · body {c.Source ?? c.Body}{(c.HasWeapon ? " · weapon" : "")} · pieces: {(c.Pieces.Count == 0 ? "none" : string.Join(", ", c.Pieces))}");
                if (r.Kind == AssetKind.Animation) lines.Add($"{BuiltAnimations(p, c)} of {Animations.For(c.Kind).Count} animations built ({Animations.TotalFrames(c.Kind)} frames when all are).");
                if (r.Kind == AssetKind.Face) lines.Add("Expression: " + (c.Expression ?? "neutral")); break;
            }
            default:
            {
                var d = p.Documents[r.Id];
                lines.Add($"{d.Width}x{d.Height} · {d.FrameCount} frame(s) · {d.Def.Layers.Count} layer(s) · {d.Def.Palette.Count} colours");
                var held = AssetModel.TilesetsHolding(p, d.Id);
                lines.Add("Tileset: " + (held.Count == 0 ? "not in a tileset" : string.Join(", ", held)));
                if (p.Publish.Published.ContainsKey(d.Id)) lines.Add("Published to the game folder.");
                if (r.Kind is AssetKind.Tile or AssetKind.Object or AssetKind.Sprite)
                {
                    var sets = p.Tilesets.Keys.ToList(); var was = _tilesetPick.SelectedItem as string;
                    _tilesetPick.Items = AssetPreviews.Tilesets(p); _tilesetPick.SelectedItem = was != null && sets.Contains(was) ? was : sets.FirstOrDefault();
                    _addToSet.IsEnabled = sets.Count > 0; _addRow.IsVisible = true;
                    if (sets.Count == 0) lines.Add("No tilesets yet: make one with New > Tileset.");
                }
                break;
            }
        }
        _details.Text = string.Join("\n", lines);
        _delete.IsVisible = true; _delete.IsEnabled = CanDelete(r); _rename.IsVisible = true; _rename.IsEnabled = CanRename(r);
        ToolTip.SetTip(_delete, r.Kind == AssetKind.Source ? "Imported originals are never deleted by Gridsmith." : "Delete this asset. Undo with Ctrl+Z.");
    }

    private void Try(Action a)
    {
        try { a(); _msg.Text = ""; }
        catch (CommandException e) { _msg.Text = e.Message; }
    }

    /// <summary>Characters, pieces and the project's own bodies can be renamed (the animation and portrait windows belong to the character, so they rename it). Rigs and built-in bodies cannot.</summary>
    private bool CanRename(AssetRef r) => r.Kind switch
    {
        AssetKind.Animation when AssetModel.IsPictureAnimation(_s.Project, r) => false,
        AssetKind.Body => _s.Project.Bodies.ContainsKey(r.Id), AssetKind.Piece or AssetKind.Character or AssetKind.Animation or AssetKind.Face => true,
        AssetKind.Rig => false, _ => CanDelete(r),
    };

    private bool CanDelete(AssetRef r) => !AssetModel.IsPictureAnimation(_s.Project, r) && r.Kind != AssetKind.Source && r.Kind != AssetKind.Face && !(r.Kind == AssetKind.Recipe && !_s.Project.Recipes.ContainsKey(r.Id)) && !(r.Kind == AssetKind.Sound && !_s.Project.Sounds.ContainsKey(r.Id)) && !(r.Kind == AssetKind.Body && !_s.Project.Bodies.ContainsKey(r.Id));

    private void AddToTileset()
    {
        if (_tilesetPick.SelectedItem is not string tsId) return;
        var picks = _multi.Where(r => r.IsDocument && r.Kind is AssetKind.Tile or AssetKind.Object or AssetKind.Sprite).ToList();
        if (picks.Count == 0) return;
        Try(() =>
        {
            var p = _s.Project; var ts = p.Tilesets[tsId]; var cmds = new List<Command>();
            foreach (var r in picks)
            {
                var d = p.Documents[r.Id];
                if (r.Kind == AssetKind.Object)
                {
                    var def = TilesetOps.ObjectFromDocument(d, r.Id, ts.TileSize);
                    cmds.Add(new EditTilesetMetaCommand(tsId, "Add object " + r.Id, (t, _) => { t.Objects.RemoveAll(o => o.Id == r.Id); t.Objects.Add(def); }));
                }
                else
                {
                    if (d.Width != ts.TileSize || d.Height != ts.TileSize) throw new CommandException($"'{r.Id}' is {d.Width}x{d.Height} but {tsId} uses {ts.TileSize}x{ts.TileSize} tiles. Resize it, or make it an Object to place it on maps.");
                    if (ts.Tiles.Any(t => t.Name == r.Id && t.Source != null && t.Source != r.Id)) throw new CommandException($"{tsId} already has a different tile named '{r.Id}'.");
                    cmds.Add(new UpsertTilesCommand(tsId, ts.TileSize, [TilesetOps.FromDocument(d, r.Id, 0, d.FrameCount)]));
                }
            }
            _s.Execute(cmds.Count == 1 ? cmds[0] : new BatchCommand($"Add {cmds.Count} assets to {tsId}", cmds));
            _msg.Text = picks.Count == 1 ? $"Added '{picks[0].Id}' to {tsId}." : $"Added {picks.Count} assets to {tsId}.";
        });
        ShowDetailsKeepMessage();
    }

    private void ShowDetailsKeepMessage() { var m = _msg.Text; ShowDetails(); _msg.Text = m; }

    private async Task DeleteSelected()
    {
        var refs = _multi.ToList(); if (refs.Count == 0 || !refs.All(CanDelete) || TopLevel.GetTopLevel(this) is not Window w) return;
        string what = refs.Count == 1 ? refs[0].Id : $"{refs.Count} assets";
        if (!await new ConfirmDialog("Delete " + what + "?", "This removes " + (refs.Count == 1 ? "it" : "them") + " from the project. Anything that is still in use is refused and listed. You can undo with Ctrl+Z.", "Delete", "Keep").ShowDialog<bool>(w)) return;
        Try(() =>
        {
            var cmds = refs.Select(r => (Command)(r.Kind switch
            {
                AssetKind.Tileset => new DeleteTilesetCommand(r.Id), AssetKind.Map => new Core.Maps.DeleteMapCommand(r.Id),
                AssetKind.Background => new DeleteBackgroundCommand(r.Id), AssetKind.Recipe => new DeleteRecipeCommand(r.Id), AssetKind.Sound => new DeleteSoundCommand(r.Id),
                AssetKind.Rig => new DeleteRigCommand(r.Id), AssetKind.Body => new DeleteBodyCommand(r.Id), AssetKind.Piece => new DeletePieceCommand(r.Id),
                AssetKind.Character => new DeleteCharacterCommand(r.Id),
                AssetKind.Animation => DeleteAnimations(r.Id),
                _ => new DeleteDocumentCommand(r.Id),
            })).ToList();
            _s.Execute(cmds.Count == 1 ? cmds[0] : new BatchCommand($"Delete {cmds.Count} assets", cmds));
            _selected = null; _multi.Clear(); foreach (var r in refs) Deleted?.Invoke(r);
        });
        Rebuild();
    }

    /// <summary>Removes the built animations of a character (and any hand adjustments to its motions). The character stays; Animate builds them again.</summary>
    private Command DeleteAnimations(string characterId)
    {
        var p = _s.Project; var cmds = new List<Command>();
        foreach (var a in Animations.All) { if (p.Documents.ContainsKey($"{characterId}.{a.Name}")) cmds.Add(new DeleteDocumentCommand($"{characterId}.{a.Name}")); if (p.Motions.ContainsKey($"{characterId}.{a.Name}")) cmds.Add(new DeleteMotionCommand($"{characterId}.{a.Name}")); }
        if (cmds.Count == 0) throw new CommandException($"'{characterId}' has no built animations to delete.");
        return new BatchCommand($"Delete animations of {characterId}", cmds);
    }

    private async Task RenameSelected()
    {
        if (_multi.Count != 1 || !CanRename(_multi[0]) || TopLevel.GetTopLevel(this) is not Window w) return;
        var r = _multi[0]; var p = _s.Project;
        bool published = r.IsDocument && (p.Publish.Assets.ContainsKey(r.Id) || p.Publish.Published.ContainsKey(r.Id));
        string? warn = published ? "This asset is already published to the game folder. Your game code that refers to the old name must be updated, and the files already in the game folder keep the old name until you publish again." : null;
        string? name = await new PromptDialog("Rename " + r.Id, "New name", r.Id, "Rename", warn).ShowDialog<string?>(w);
        if (name == null || name == r.Id) return;
        Try(() =>
        {
            if (AssetModel.IsStudio(r.Kind)) _s.Execute(new RenameCharacterAssetCommand(r.Kind switch { AssetKind.Body => CharacterAssetKind.Body, AssetKind.Piece => CharacterAssetKind.Piece, _ => CharacterAssetKind.Character }, r.Id, name));
            else
            {
                var rk = r.Kind switch { AssetKind.Tileset => RenameKind.Tileset, AssetKind.Map => RenameKind.Map, AssetKind.Background => RenameKind.Background, AssetKind.Recipe => RenameKind.Recipe, AssetKind.Sound => RenameKind.Sound, _ => RenameKind.Document };
                _s.Execute(new RenameCommand(rk, r.Id, name));
            }
            _msg.Text = $"Renamed to '{name}'.";
            var now = new AssetRef(r.Kind, name); Renamed?.Invoke(r, now); Rebuild(); Select(now);
        });
        ShowDetailsKeepMessage();
    }
}

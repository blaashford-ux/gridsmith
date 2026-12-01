using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Gridsmith.Core.Api;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Ipc;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Settings;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

public sealed class MainWindow : Window
{
    private readonly CanvasView _canvas = new();
    private readonly WrapPanel _swatches = new() { Orientation = Orientation.Horizontal };
    private readonly StackPanel _layerList = new() { Spacing = 2 };
    private readonly TextBlock _status = new() { Margin = new Thickness(8, 2) };
    private readonly TextBlock _frameLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0) };
    private readonly TextBlock _colorLabel = new() { Margin = new Thickness(0, 4) };
    private ProjectSession? _session;
    private DispatcherTimer? _autosave;
    private int _frame;
    private string? _layerId;
    private readonly ContentControl _assetsHost = new() { Content = new TextBlock { Text = "Create or open a project to see its assets here.", Margin = new Thickness(12), TextWrapping = TextWrapping.Wrap } };
    private readonly ContentControl _editorHost = new();
    private readonly TextBlock _editorTitle = new();
    private readonly TextBlock _emptyState = new() { Text = "Pick an asset on the left to edit it, or make a new one from the New menu.", Margin = new Thickness(24), TextWrapping = TextWrapping.Wrap, Opacity = 0.7 };
    private readonly Grid _body = new() { ColumnDefinitions = new ColumnDefinitions("320,5,*") };
    private Control? _pixelEditor;
    private AssetBrowser? _browser;
    private AssetRef? _current;
    private readonly ToolHost _host = new();
    private readonly AppSettings _settings = AppSettings.Load();
    private PipeServer? _pipe;
    private ActivityWindow? _activity;
    private DispatcherTimer? _flash;
    private Shortcuts _shortcuts = Shortcuts.Load();
    private readonly Dictionary<string, Action> _commands = new();
    private readonly Dictionary<Tool, RadioButton> _toolButtons = new();

    public MainWindow()
    {
        Title = "Gridsmith";
        Width = 1280; Height = 820;
        Content = Build();
        _canvas.ColorPicked += id => { if (id != null) { _canvas.ColorId = id; UpdateColorLabel(); } };
        _canvas.Error += m => _status.Text = m;
        _canvas.Hover += (x, y) => _status.Text = $"({x}, {y})";
        Closing += OnWindowClosing;
        _host.SessionChanged += s =>
        {
            // Claude created or opened a project over the pipe: show it here.
            if (s != null && !ReferenceEquals(s, _session)) Dispatcher.UIThread.Post(() => { if (!ReferenceEquals(s, _session)) Attach(s, fromHost: true); });
        };
        _host.Touched += ids => Dispatcher.UIThread.Post(() => Highlight(ids));
        _host.SoundRequested += (id, variant, loop, stop) => Dispatcher.UIThread.Post(() => PlayRequested(id, variant, loop, stop));
        _pipe = new PipeServer(_host, f => Dispatcher.UIThread.InvokeAsync(f).GetTask());
        _pipe.Start();
        KeyDown += OnKey;
        Opened += (_, _) => SetStatus("Create or open a project to begin (File menu).");
        Opened += (_, _) =>
        {
            // Build automation: GRIDSMITH_MAKE_MCPB=<file> writes the connector and exits without showing anything.
            if (Environment.GetEnvironmentVariable("GRIDSMITH_MAKE_MCPB") is { Length: > 0 } outFile)
            {
                try { var r = Core.Export.McpBundle.Build(Path.Combine(AppContext.BaseDirectory, "mcp-server"), outFile, typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "1.0.0", _settings.ProjectsFolder ?? AppSettings.SuggestedFolder); File.WriteAllText(outFile + ".log", $"ok {r.Files} files {r.Bytes} bytes"); }
                catch (Exception e) { File.WriteAllText(outFile + ".log", "FAILED " + e); }
                Close();
            }
        };
        CrashLog.Notify = ex => Dispatcher.UIThread.Post(() => SetStatus("Something went wrong: " + ex.Message + "  (details: " + CrashLog.Path + ")"));
        Opened += async (_, _) => { if (Environment.GetEnvironmentVariable("GRIDSMITH_SELFTEST") == null && Environment.GetEnvironmentVariable("GRIDSMITH_MAKE_MCPB") == null) { if (await EnsureProjectsFolder() && _session == null && _settings.LastProject is { } last && File.Exists(Path.Combine(last, "project.json"))) OpenFolder(last); } };
        Opened += async (_, _) => { if (Environment.GetEnvironmentVariable("GRIDSMITH_SELFTEST") is { Length: > 0 } outFile) await SelfTest(outFile); };
    }

    private Control Build()
    {
        var menu = new Menu();
        var file = new MenuItem { Header = "_File" };
        file.Items.Add(Cmd("project.new", "_New project...", NewProject));
        file.Items.Add(Cmd("project.open", "_Open project...", OpenProject));
        file.Items.Add(Item("Set _projects folder...", SetProjectsFolder));
        file.Items.Add(Cmd("project.save", "_Save", () => Do(() => { _session!.Save(); SetStatus("Saved."); })));
        file.Items.Add(Cmd("project.export_png", "_Export PNG...", ExportPng));
        file.Items.Add(Item("_Publish to the game...", () => { if (_session != null) new PublishWindow(_session, _host.Approved).Show(this); }));
        var edit = new MenuItem { Header = "_Edit" };
        edit.Items.Add(Cmd("edit.undo", "_Undo", () => Do(() => _session!.Undo())));
        edit.Items.Add(Cmd("edit.redo", "_Redo", () => Do(() => _session!.Redo())));
        var create = new MenuItem { Header = "_New" };
        foreach (var k in AssetModel.Order)
        {
            AssetKind kk = k;
            create.Items.Add(Item(k == AssetKind.Source ? "Source image (import a picture)..." : AssetModel.Label(k), () => CreateNew(kk)));
            if (k is AssetKind.Object or AssetKind.Map) create.Items.Add(new Separator());
        }
        var image = new MenuItem { Header = "_Image" };
        image.Items.Add(Item("Import image into the open asset...", ImportImage));
        image.Items.Add(Item("Open convert workspace", OpenConvert));
        var view = new MenuItem { Header = "_View" };
        view.Items.Add(Cmd("view.assets", "Show or hide the _asset browser", OpenAssets));
        view.Items.Add(Item("_World map: how the maps link", ShowWorld));
        view.Items.Add(Cmd("view.fit", "Fit to window", () => _canvas.FitToView()));
        view.Items.Add(Cmd("view.grid", "Toggle grid", () => { _canvas.ShowGrid = !_canvas.ShowGrid; _canvas.Refresh(); }));
        var claude = new MenuItem { Header = "_Claude" };
        var pause = new MenuItem { Header = "Pause Claude's edits", ToggleType = MenuItemToggleType.CheckBox };
        pause.Click += (_, _) => { _host.Paused = pause.IsChecked; SetStatus(_host.Paused ? "Claude is paused: edits are refused until you resume." : "Claude can edit again."); };
        claude.Items.Add(pause);
        claude.Items.Add(Item("Activity log...", () => { _activity ??= new ActivityWindow(_host); _activity.Closed += (_, _) => _activity = null; _activity.Show(this); }));
        claude.Items.Add(Item("Approve a folder for Claude...", ApproveFolder));
        claude.Items.Add(Item("Save Claude connector (.mcpb)...", SaveConnector));
        claude.Items.Add(Item("Save agent skills (.zip)...", SaveSkills));
        var help = new MenuItem { Header = "_Help" };
        help.Items.Add(Cmd("help.open", "_Help for what I am editing", () => OpenHelp(CurrentHelp())));
        help.Items.Add(Item("Help _contents and search", () => OpenHelp("getting-started")));
        help.Items.Add(Item("_Connect Claude", () => OpenHelp("connect-claude")));
        help.Items.Add(Item("Agent _skills for Claude and GPT", () => OpenHelp("skills")));
        help.Items.Add(Item("_Keyboard shortcuts...", EditShortcuts));
        help.Items.Add(new Separator());
        help.Items.Add(Item("_About Gridsmith and notices", () => new AboutWindow().ShowDialog(this)));
        menu.Items.Add(file); menu.Items.Add(create); menu.Items.Add(edit); menu.Items.Add(image); menu.Items.Add(view); menu.Items.Add(claude); menu.Items.Add(help);

        // tools
        var tools = new StackPanel { Margin = new Thickness(6), Spacing = 4, Width = 90 };
        var group = "tool";
        foreach (var (t, label, cmdId) in new[] { (Tool.Pencil, "Pencil", "tool.pencil"), (Tool.Eraser, "Eraser", "tool.eraser"), (Tool.Fill, "Fill", "tool.fill"), (Tool.Eyedropper, "Pick", "tool.eyedropper") })
        {
            var rb = new RadioButton { Content = $"{label} ({_shortcuts.Gesture(cmdId) ?? "no key"})", GroupName = group, IsChecked = t == Tool.Pencil };
            rb.IsCheckedChanged += (_, _) => { if (rb.IsChecked == true) _canvas.Tool = t; };
            _toolButtons[t] = rb; _commands[cmdId] = () => rb.IsChecked = true;
            tools.Children.Add(rb);
        }
        var pp = new CheckBox { Content = "Pixel perfect", IsChecked = true };
        pp.IsCheckedChanged += (_, _) => _canvas.PixelPerfect = pp.IsChecked == true;
        tools.Children.Add(pp);

        // right panel
        var addLayer = new Button { Content = "+ layer" };
        addLayer.Click += (_, _) => Do(() =>
        {
            var d = CurrentDoc(); if (d == null) return;
            int n = d.Def.Layers.Count + 1; string id = $"layer_{n}"; while (d.FindLayer(id) != null) id = $"layer_{++n}";
            _session!.Execute(new AddLayerCommand(d.Id, id, $"Layer {n}"));
            _layerId = id;
        });
        var prev = new Button { Content = "<" }; prev.Click += (_, _) => { _frame = Math.Max(0, _frame - 1); SyncCanvas(); };
        var next = new Button { Content = ">" }; next.Click += (_, _) => { var d = CurrentDoc(); if (d != null) _frame = Math.Min(d.FrameCount - 1, _frame + 1); SyncCanvas(); };
        var addFrame = new Button { Content = "+ frame" };
        addFrame.Click += (_, _) => Do(() => { var d = CurrentDoc(); if (d == null) return; _session!.Execute(new AddFrameCommand(d.Id, copyPrevious: true)); _frame = d.FrameCount - 1; });
        var frames = new StackPanel { Orientation = Orientation.Horizontal, Children = { prev, _frameLabel, next, addFrame } };

        var right = new StackPanel { Margin = new Thickness(8), Spacing = 6, Width = 260 };
        right.Children.Add(new TextBlock { Text = "Colour", FontWeight = FontWeight.Bold });
        right.Children.Add(_colorLabel);
        right.Children.Add(new ScrollViewer { Content = _swatches, MaxHeight = 260, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        right.Children.Add(new TextBlock { Text = "Layers", FontWeight = FontWeight.Bold });
        right.Children.Add(_layerList);
        right.Children.Add(addLayer);
        right.Children.Add(new TextBlock { Text = "Frames", FontWeight = FontWeight.Bold });
        right.Children.Add(frames);

        var pixel = new DockPanel();
        DockPanel.SetDock(tools, Dock.Left); pixel.Children.Add(tools);
        pixel.Children.Add(new ScrollViewer { Content = right, Width = 276 }.WithDock(Dock.Right));
        pixel.Children.Add(_canvas);
        _pixelEditor = pixel; _editorHost.Content = _emptyState;

        _editorTitle.Margin = new Thickness(10, 4); _editorTitle.FontWeight = FontWeight.Bold;
        var center = new DockPanel();
        var helpBtn = new Button { Content = "? Help for this editor", Margin = new Thickness(6, 2), Padding = new Thickness(10, 2) };
        ToolTip.SetTip(helpBtn, "Open the help page for what you are editing (F1)");
        helpBtn.Click += (_, _) => OpenHelp(CurrentHelp());
        var header = new DockPanel { LastChildFill = true }; DockPanel.SetDock(helpBtn, Dock.Right); header.Children.Add(helpBtn); header.Children.Add(_editorTitle);
        DockPanel.SetDock(header, Dock.Top); center.Children.Add(header);
        center.Children.Add(_editorHost);

        _body.Children.Add(_assetsHost); Grid.SetColumn(_assetsHost, 0);
        var split = new GridSplitter { Width = 5, Background = new SolidColorBrush(Color.FromRgb(50, 50, 58)) }; _body.Children.Add(split); Grid.SetColumn(split, 1);
        _body.Children.Add(center); Grid.SetColumn(center, 2);

        var dock = new DockPanel();
        DockPanel.SetDock(menu, Dock.Top); dock.Children.Add(menu);
        DockPanel.SetDock(_status, Dock.Bottom); dock.Children.Add(_status);
        dock.Children.Add(_body);
        return dock;
    }

    private static MenuItem Item(string header, Action a, string? gesture = null)
    {
        var m = new MenuItem { Header = header };
        if (gesture != null) m.InputGesture = KeyGesture.Parse(gesture);
        m.Click += (_, _) => a();
        return m;
    }

    /// <summary>A menu item whose key comes from the shortcut settings and which the key handler can run.</summary>
    private MenuItem Cmd(string id, string header, Action a)
    {
        _commands[id] = a; var m = new MenuItem { Header = header };
        if (_shortcuts.Gesture(id) is { } g) { try { m.InputGesture = KeyGesture.Parse(g); } catch (FormatException) { /* an odd key just shows no hint */ } }
        m.Click += (_, _) => a();
        return m;
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var g = ShortcutsWindow.GestureOf(e); if (g == null) return;
        bool bare = !e.KeyModifiers.HasFlag(KeyModifiers.Control) && !e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        if (bare && e.Source is TextBox) return; // typing in a box is not a shortcut
        foreach (var c in Shortcuts.Commands)
            if (_shortcuts.Gesture(c.Id) == g && _commands.TryGetValue(c.Id, out var act)) { act(); e.Handled = true; return; }
    }

    /// <summary>Shows the world map (every map, and the exits and doors between them) in the editor area.</summary>
    internal void ShowWorld()
    {
        if (_session == null) return;
        SaveIfDirty(); _current = null;
        _editorHost.Content = new WorldView(_session, id => ShowAsset(new AssetRef(AssetKind.Map, id)));
        _editorTitle.Text = "World map: " + _session.Project.Maps.Count + " map(s)";
    }

    private string CurrentHelp() => _editorHost.Content is WorldView ? "world" : HelpFor(_current);

    private void OpenHelp(string? topic = null) => HelpWindow.Open(this, topic);

    /// <summary>The help page for an asset's editor: what you are editing decides which page opens.</summary>
    internal static string HelpFor(AssetRef? r) => r?.Kind switch
    {
        AssetKind.Sprite or AssetKind.Canvas or AssetKind.Portrait => "sprites",
        AssetKind.Tile or AssetKind.Object or AssetKind.Tileset => "tilesets",
        AssetKind.Map => "maps",
        AssetKind.Background => "backgrounds",
        AssetKind.Recipe => "recipes",
        AssetKind.Source => "convert",
        AssetKind.Sound => "sounds",
        AssetKind.Body or AssetKind.Piece => "bodies-and-pieces",
        AssetKind.Rig => "rigs",
        AssetKind.Character => "characters",
        AssetKind.Animation => "animation",
        AssetKind.Face => "portraits",
        _ => "getting-started",
    };

    private async void EditShortcuts()
    {
        var w = new ShortcutsWindow(Shortcuts.Load()); await w.ShowDialog(this);
        if (w.Saved) SetStatus("Shortcuts saved. They apply the next time Gridsmith starts.");
    }

    // ---------- project handling ----------

    private async void NewProject()
    {
        if (!await EnsureProjectsFolder()) return;
        var dlg = new NewProjectDialog(_settings.ProjectsFolder!);
        var result = await dlg.ShowDialog<NewProjectResult?>(this);
        if (result == null) return;
        Do(() =>
        {
            var proj = Project.CreateWithBundledTheme(result.Id, result.Name, result.ThemeId);
            Attach(ProjectSession.CreateNew(result.Folder, proj));
            _session!.Execute(new CreateDocumentCommand("hero", "sprite", proj.Info.Character.Size[0], proj.Info.Character.Size[1], 1, 200));
            _session.Save();
            _settings.LastProject = result.Folder; _settings.Save();
            ShowAsset(new(AssetKind.Sprite, "hero"));
            _canvas.FitToView();
        });
    }

    /// <summary>The projects folder is asked for once, then remembered. Claude is allowed to work inside it.</summary>
    private async Task<bool> EnsureProjectsFolder()
    {
        if (_settings.ProjectsFolder != null && Directory.Exists(_settings.ProjectsFolder)) { ApproveProjectsFolder(); return true; }
        var chosen = await new ProjectsFolderDialog(_settings.ProjectsFolder ?? AppSettings.SuggestedFolder).ShowDialog<string?>(this);
        if (chosen == null) return false;
        _settings.ProjectsFolder = chosen; _settings.Save(); ApproveProjectsFolder();
        SetStatus("Projects folder: " + chosen);
        return true;
    }

    private void ApproveProjectsFolder()
    {
        if (_settings.ProjectsFolder == null) return;
        _host.Approved.Add(_settings.ProjectsFolder);
        try { ApprovedFolders.Save(_host.Approved.Roots); } catch (IOException) { /* approval still holds for this session */ }
    }

    private async void SetProjectsFolder()
    {
        var chosen = await new ProjectsFolderDialog(_settings.ProjectsFolder ?? AppSettings.SuggestedFolder).ShowDialog<string?>(this);
        if (chosen == null) return;
        _settings.ProjectsFolder = chosen; _settings.Save(); ApproveProjectsFolder(); SetStatus("Projects folder: " + chosen);
    }

    private async void OpenProject()
    {
        if (!await EnsureProjectsFolder()) return;
        var items = _settings.ListProjects().Select(e => new PickItem(e.Folder, e.Name, $"changed {e.Modified:yyyy-MM-dd HH:mm}", null, () => AssetPreviews.ProjectPreview(e.Folder))).ToList();
        items.Add(new PickItem("\0browse", "Browse for a project folder elsewhere...", "A project stored outside your projects folder", "Other", () => PickPreview.Text("Opens a folder chooser. Pick the folder that contains project.json.")));
        var pick = await PickerDialog.One(this, "Open project", items, hint: _settings.ProjectsFolder == null ? "No projects folder set." : "Projects in " + _settings.ProjectsFolder);
        if (pick == null) return;
        string? folder = pick;
        if (pick == "\0browse") { var f = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Open project folder" }); if (f.Count == 0) return; folder = f[0].Path.LocalPath; }
        OpenFolder(folder);
    }

    private void OpenFolder(string folder) => Do(() =>
    {
        var s = ProjectSession.Open(folder);
        Attach(s);
        _settings.LastProject = folder; _settings.Save();
        if (s.RecoveryAvailable) _ = AskRecover(s); // recovery is offered, never applied silently
    });

    private async Task AskRecover(ProjectSession s)
    {
        var dlg = new ConfirmDialog("Recover unsaved work?", "Gridsmith found autosaved changes from a session that did not close cleanly. Recover them?", "Recover", "Discard");
        bool yes = await dlg.ShowDialog<bool>(this);
        Do(() => { if (yes) s.Recover(); else s.DiscardRecovery(); Rebuild(); });
    }

    private bool _closeConfirmed;

    /// <summary>Saves the project if it has unsaved changes. Called whenever the editor switches to something else, so work is not lost.</summary>
    private void SaveIfDirty()
    {
        if (_session is not { Dirty: true } s) return;
        try { s.Save(); SetStatus("Saved."); } catch (Exception ex) { SetStatus("Could not save: " + ex.Message); }
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_closeConfirmed && Environment.GetEnvironmentVariable("GRIDSMITH_SELFTEST") == null && _session is { Dirty: true } s)
        {
            e.Cancel = true;
            bool? choice = await new SaveChangesDialog(s.Project.Info.Name).ShowDialog<bool?>(this);
            if (choice == null) return;
            if (choice == true) { try { s.Save(); } catch (Exception ex) { SetStatus("Could not save: " + ex.Message); return; } }
            _closeConfirmed = true; Close(); return;
        }
        _pipe?.Dispose(); _session?.Dispose();
    }

    private void Attach(ProjectSession s, bool fromHost = false)
    {
        if (!ReferenceEquals(_session, s)) { SaveIfDirty(); _session?.Dispose(); }
        if (!fromHost) _host.AttachSession(s, disposeOld: false);
        _session = s; AssetPreviews.Current = s.Project;
        _canvas.Session = s;
        s.Bus.Changed += _ => Dispatcher.UIThread.Post(Rebuild);
        _autosave?.Stop();
        _autosave = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _autosave.Tick += (_, _) => { try { s.Autosave(); } catch { /* next tick tries again */ } };
        _autosave.Start();
        Title = $"Gridsmith - {s.Project.Info.Name}";
        _canvas.ColorId = s.Project.Theme.File.Colors.Count > 1 ? s.Project.Theme.File.Colors[1].Id : s.Project.Theme.File.Colors[0].Id;
        BuildSwatches();
        _browser = new AssetBrowser(s);
        _browser.Opened += ShowAsset; _browser.CreateRequested += CreateNew;
        _browser.Deleted += r => { if (r == _current) ShowEmpty(); };
        _browser.Renamed += (old, now) => { if (old == _current) { _current = null; ShowAsset(now); } };
        _assetsHost.Content = _browser;
        _frame = 0; _layerId = null; ShowEmpty();
        Rebuild();
        foreach (var d in s.Project.Documents.Values)
            if (AssetModel.KindOfDocument(s.Project, d) is { } k) { ShowAsset(new(k, d.Id)); break; }
    }

    /// <summary>The picture being edited in the pixel editor, or null when the editor area shows something else.</summary>
    private Core.Documents.Document? CurrentDoc() =>
        _session != null && _current is { IsDocument: true } r && _session.Project.Documents.TryGetValue(r.Id, out var d) ? d : null;

    private void ShowEmpty()
    {
        _current = null; _editorHost.Content = _emptyState; _editorTitle.Text = "";
    }

    private void ShowEditorTitle()
    {
        if (_current is not { } r || _session == null) { _editorTitle.Text = ""; return; }
        var d = CurrentDoc();
        _editorTitle.Text = d != null ? $"Editing {AssetModel.Label(r.Kind).ToLowerInvariant()}: {d.Id}  ({d.Width}x{d.Height})"
            : r.Kind == AssetKind.Source ? "Source image: " + Path.GetFileName(r.Id)
            : r.Kind == AssetKind.Animation ? (AssetModel.IsPictureAnimation(_session.Project, r) ? "Animation viewer: " : "Animation studio: ") + r.Id
            : r.Kind == AssetKind.Face ? "Portrait studio: " + r.Id
            : $"Editing {AssetModel.Label(r.Kind).ToLowerInvariant()}: {r.Id}";
    }

    /// <summary>Swaps the main editor to the one for this kind of asset.</summary>
    private void ShowAsset(AssetRef r)
    {
        if (_session == null) return;
        if (!AssetModel.Exists(_session.Project, r)) { SetStatus($"{AssetModel.Label(r.Kind)} '{r.Id}' does not exist."); return; }
        if (r == _current && _editorHost.Content != _emptyState) { _browser?.Select(r); return; }
        SaveIfDirty();      // leaving what was being edited: save it first
        _current = r;
        switch (r.Kind)
        {
            case AssetKind.Tileset: _editorHost.Content = new TilesetEditorView(_session, r.Id); break;
            case AssetKind.Map: { var mv = new MapEditorView(_session, r.Id); mv.WorldRequested += ShowWorld; _editorHost.Content = mv; break; }
            case AssetKind.Background: _editorHost.Content = new BackgroundEditorView(_session, r.Id); break;
            case AssetKind.Recipe: _editorHost.Content = new RecipeEditorView(_session, r.Id); break;
            case AssetKind.Sound: _editorHost.Content = new SoundEditorView(_session, r.Id); break;
            case AssetKind.Source: _editorHost.Content = new SourceEditorView(_session, r.Id, ConvertSource); break;
            case AssetKind.Body: _editorHost.Content = Studio(new BodyEditorView(_session, r.Id)); break;
            case AssetKind.Rig: _editorHost.Content = Studio(new RigEditorView(_session, r.Id)); break;
            case AssetKind.Piece: _editorHost.Content = Studio(new PieceEditorView(_session, r.Id)); break;
            case AssetKind.Character: _editorHost.Content = Studio(new CharacterEditorView(_session, r.Id)); break;
            case AssetKind.Animation: _editorHost.Content = AssetModel.IsPictureAnimation(_session.Project, r) ? Studio(new ClipViewerView(_session, r.Id)) : Studio(new AnimationStudioView(_session, r.Id)); break;
            case AssetKind.Face: _editorHost.Content = Studio(new FaceStudioView(_session, r.Id)); break;
            default:
                _editorHost.Content = _pixelEditor; _canvas.DocumentId = r.Id; _frame = 0;
                _layerId = CurrentDoc()?.Def.Layers.LastOrDefault(l => l.Type == "pixel")?.Id;
                Rebuild(); break;
        }
        ShowEditorTitle(); _browser?.Select(r);
    }

    /// <summary>Claude asked for a sound to be played (play_sound): render it and play it through the speakers, so the user can judge by ear.</summary>
    private async void PlayRequested(string id, int variant, bool loop, bool stop)
    {
        if (stop) { SoundPlayback.Stop(); return; }
        if (_session == null) return;
        var project = _session.Project;
        try
        {
            var r = await Task.Run(() => project.RenderSound(id, variant));
            SoundPlayback.Play(r.Samples, r.Rate, loop && r.Looped); SetStatus($"Playing {id}" + (loop && r.Looped ? " (loop)" : "") + " for Claude.");
        }
        catch (CommandException e) { SetStatus(e.Message); }
    }

    /// <summary>The character-family windows can open another asset (a character's animations, a piece in its list...).</summary>
    private StudioView Studio(StudioView v) { v.OpenAsset = ShowAsset; return v; }

    /// <summary>New menu: makes a blank asset of the kind and opens its editor.</summary>
    private async void CreateNew(AssetKind kind)
    {
        if (_session == null) { SetStatus("Open or create a project first."); return; }
        SaveIfDirty();
        if (kind == AssetKind.Source) { await ImportSource(); return; }
        if (AssetModel.IsStudio(kind)) { await CreateStudioAsset(kind); return; }
        Do(() =>
        {
            var p = _session.Project; string id = AssetModel.NewId(p, kind);
            switch (kind)
            {
                case AssetKind.Tileset: _session.Execute(new Core.Tiles.UpsertTilesCommand(id, 16, [])); break;
                case AssetKind.Map: CreateBlankMap(id); break;
                case AssetKind.Background:
                {
                    var (bg, pngs) = Core.Maps.BackgroundBuilder.Build(p, id, "forest_day", 1); _session.Execute(new Core.Maps.CreateBackgroundCommand(bg, pngs)); break;
                }
                case AssetKind.Sound:
                {
                    string json = "{\"format\":\"sound/1\",\"id\":\"" + id + "\",\"name\":\"New sound\",\"seed\":1,\"category\":\"sfx\",\"output\":{\"kind\":\"sfx\",\"duration\":1},\"steps\":[{\"op\":\"osc\",\"wave\":\"sine\",\"freq\":440,\"dur\":0.3,\"env\":{\"attack\":0.005,\"decay\":0.25,\"sustain\":0},\"gain\":0.5},{\"op\":\"normalize\",\"peak\":-6}]}";
                    _session.Execute(new Core.Audio.SaveSoundCommand(Core.Audio.SoundJson.Parse(json))); break;
                }
                case AssetKind.Recipe:
                {
                    string material = p.Theme.Materials.FirstOrDefault() ?? "grass";
                    string json = "{\"format\":\"recipe/1\",\"id\":\"" + id + "\",\"name\":\"New recipe\",\"size\":[16,16],\"seed\":1,\"output\":{\"kind\":\"image\"},\"steps\":[{\"op\":\"ellipse\",\"rect\":[2,2,12,12],\"material\":\"" + material + "\",\"level\":1}]}";
                    _session.Execute(new Core.Recipes.SaveRecipeCommand(Core.Recipes.RecipeJson.Parse(json))); break;
                }
                default:
                {
                    var (w, h) = AssetModel.DefaultSize(p, kind);
                    _session.Execute(new CreateDocumentCommand(id, AssetModel.DocumentKind(kind), w, h)); break;
                }
            }
            ShowAsset(new(kind, id));
            if (_current?.IsDocument == true) _canvas.FitToView();
        });
    }

    /// <summary>New body / rig / piece / character, and opening the animation or portrait studio of a character. Every choice is made in a picker with search and preview.</summary>
    private async Task CreateStudioAsset(AssetKind kind)
    {
        var p = _session!.Project; string id = AssetModel.NewId(p, kind);
        switch (kind)
        {
            case AssetKind.Body:
            {
                var from = await PickerDialog.One(this, "Make a body from which one?", AssetPreviews.Bodies(p), "male", hint: "You get your own editable copy to paint."); if (from == null) return;
                var name = await new PromptDialog("New body", "Name of the new body", id, "Create").ShowDialog<string?>(this); if (name == null) return;
                Do(() => { _session.Execute(new SaveBodyCommand(name, BodyLibrary.Copy(BodyLibrary.Get(p, from), name))); ShowAsset(new(AssetKind.Body, name)); }); break;
            }
            case AssetKind.Rig:
            {
                var sprites = AssetPreviews.Documents(p, d => d.Def.Kind == "sprite" && !p.Rigs.ContainsKey(d.Id) && AssetModel.KindOfDocument(p, d) == AssetKind.Sprite);
                if (sprites.Count == 0) { SetStatus("Every sprite is already rigged, or there are no sprites yet: draw one with New > Sprite first."); return; }
                var spr = await PickerDialog.One(this, "Rig which sprite?", sprites, hint: "A rig says which body part each pixel is, so the sprite can be turned and animated."); if (spr == null) return;
                var type = await PickerDialog.One(this, "What kind of body is it?", AssetPreviews.Choices(Rigging.BodyTypes.Select(t => (t, t switch { "humanoid" => "Head, torso, two arms, hips and two legs.", "quadruped" => "Four-legged creature.", "bird" => "Head, body, wings, tail and legs.", "blob" => "A single soft body.", _ => "An object or prop that moves as one piece." })).ToArray()), "humanoid"); if (type == null) return;
                Do(() =>
                {
                    var d = p.GetDocument(spr); var (rig, _) = Rigging.Suggest(d, type, d.Id);
                    _session.Execute(new BatchCommand($"Suggest rig for {d.Id}", [new SaveRigCommand(rig), new SetSpriteInfoCommand(d.Id, x => x.Rig = rig.Id, "Set rig")]));
                    ShowAsset(new(AssetKind.Rig, rig.Id)); SetStatus("Parts suggested from the sprite's shape. Fix any that are wrong by painting them.");
                }); break;
            }
            case AssetKind.Piece:
            {
                var items = new List<PickItem>();
                foreach (var sid in StarterPieces.Ids) items.Add(new PickItem("starter:" + sid, sid.Replace('_', ' '), "Starter piece, ready to wear and change", "Starter pieces", () => StarterPreview(p, sid)));
                foreach (var slot in Slots.All) items.Add(new PickItem("blank:" + slot, $"Blank {slot} piece", slot is "torso" or "legs" or "feet" ? "Fitted: drawn over the whole body" : "Rigid: drawn small, hangs from an anchor", "Start from nothing", () => PickPreview.Text($"A new {slot} piece with a blank drawing to paint over the ghost body.")));
                var pick = await PickerDialog.One(this, "New piece", items, hint: "Start from a starter piece, or from a blank one for a slot."); if (pick == null) return;
                string suggested = pick.StartsWith("starter:") && !p.Pieces.ContainsKey(pick[8..]) && !p.Documents.Keys.Any(k => k.StartsWith(pick[8..] + ".")) ? pick[8..] : id;
                var name = await new PromptDialog("New piece", "Name of the piece", suggested, "Create").ShowDialog<string?>(this); if (name == null) return;
                Do(() =>
                {
                    if (pick.StartsWith("starter:")) _session.Execute(StarterPieces.Create(p, pick[8..], name));
                    else _session.Execute(BlankPiece(p, name, pick[6..]));
                    ShowAsset(new(AssetKind.Piece, name));
                }); break;
            }
            case AssetKind.Character:
            {
                var made = await new NewCharacterDialog(p).ShowDialog<CharacterFile?>(this); if (made == null) return;
                Do(() => { _session.Execute(new SaveCharacterCommand(made, replace: false)); ShowAsset(new(AssetKind.Character, made.Id)); }); break;
            }
            default:
            {
                var chars = AssetPreviews.Characters(p);
                if (chars.Count == 0) { SetStatus("Make a character first (New > Character)."); return; }
                var pick = await PickerDialog.One(this, kind == AssetKind.Animation ? "Animate which character?" : "Portrait of which character?", chars); if (pick == null) return;
                ShowAsset(new(kind, pick)); break;
            }
        }
    }

    /// <summary>A starter piece shown on the standard male body, made in a throw-away project that has this project's colours.</summary>
    private static Control? StarterPreview(Core.Projects.Project p, string starter)
    {
        try
        {
            var tmp = Core.Projects.Project.Create("preview", "preview", p.Theme.File, i => { i.Character = p.Info.Character; i.Style = p.Info.Style; });
            new CommandBus(tmp).Execute(StarterPieces.Create(tmp, starter, starter));
            return AssetPreviews.PiecePreview(tmp, starter, "male");
        }
        catch (Exception e) when (e is CommandException or InvalidOperationException) { return PickPreview.Text("No preview: " + e.Message); }
    }

    /// <summary>A new, empty piece for a slot: fitted pieces are drawn over the whole body frame, the others small with an anchor taken from the body.</summary>
    private static Command BlankPiece(Core.Projects.Project p, string id, string slot)
    {
        string kind = slot is "torso" or "legs" or "feet" ? "fitted" : "rigid"; var (fw, fh) = CharacterRenderer.FrameSize(p);
        var pc = new PieceFile { Id = id, Slot = slot, Kind = kind, Bodies = ["male", "female"], OneSided = slot is "hand_near" or "hand_far" };
        foreach (var f in slot is "hand_near" or "hand_far" ? new[] { "s" } : new[] { "s" }) pc.Facings[f] = new PieceFacing { Image = "", Anchor = kind == "rigid" ? BodyLibrary.Get(p, "male").AnchorOf(Slots.AnchorName(slot), Facing.Source(f)) : null };
        return new CreatePieceCommand(pc, kind == "fitted" ? [fw, fh] : [24, 24], null, null);
    }

    /// <summary>An empty map on the first tileset (a blank tileset is made too if the project has none yet).</summary>
    private void CreateBlankMap(string id)
    {
        var p = _session!.Project;
        string tsId = p.Tilesets.Keys.FirstOrDefault() ?? "";
        if (tsId.Length == 0)
        {
            tsId = AssetModel.NewId(p, AssetKind.Tileset); _session.Execute(new Core.Tiles.UpsertTilesCommand(tsId, 16, []));
            SetStatus($"Made an empty tileset '{tsId}' for this map. Add tiles and a terrain to it, then paint.");
        }
        var ts = p.Tilesets[tsId];
        var map = new Core.Tiles.MapFile { Id = id, Name = id, Size = [40, 24], TileSize = ts.TileSize, Tilesets = [tsId] };
        var terr = ts.Terrains.OrderBy(t => t.Priority).FirstOrDefault();
        char c = terr != null ? Core.Maps.MapOps.LegendChar(map, terr.Id) : '.';
        for (int y = 0; y < map.Size[1]; y++) map.Terrain.Rows.Add(new string(c, map.Size[0]));
        foreach (var k in new[] { "ground", "ground_detail", "overhead", "collision" }) map.Layers.Add(new Core.Tiles.MapLayer { Id = k, Kind = k });
        _session.Execute(new Core.Maps.CreateMapCommand(map));
    }

    private async Task ImportSource()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import a source image", AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"] }],
        });
        if (files.Count == 0) return;
        Do(() =>
        {
            string path = files[0].Path.LocalPath;
            _session!.Execute(new AddSourceCommand(Path.GetFileName(path), File.ReadAllBytes(path)));
            ShowAsset(new(AssetKind.Source, AddSourceCommand.PathFor(Path.GetFileName(path))));
        });
    }

    /// <summary>Source editor: a blank asset of the chosen kind with the image attached as a conversion layer, then the Convert window.</summary>
    private void ConvertSource(AssetKind kind, string sourcePath) => Do(() =>
    {
        var p = _session!.Project; string id = AssetModel.NewId(p, kind); var (w, h) = AssetModel.DefaultSize(p, kind);
        _session.Execute(new CreateDocumentCommand(id, AssetModel.DocumentKind(kind), w, h));
        _session.Execute(new ImportImageCommand(id, "photo", Path.GetFileName(sourcePath), p.Assets[sourcePath]));
        ShowAsset(new(kind, id)); OpenConvert();
    });

    private void BuildSwatches()
    {
        _swatches.Children.Clear();
        if (_session == null) return;
        foreach (var c in _session.Project.Theme.File.Colors)
        {
            var rgb = Rgb.FromHex(c.Hex);
            var b = new Button
            {
                Width = 22, Height = 22, Margin = new Thickness(1), Padding = new Thickness(0),
                Background = new SolidColorBrush(Color.FromRgb(rgb.R, rgb.G, rgb.B)),
            };
            ToolTip.SetTip(b, $"{c.Id} {c.Hex}");
            string id = c.Id;
            b.Click += (_, _) => { _canvas.ColorId = id; UpdateColorLabel(); };
            _swatches.Children.Add(b);
        }
        UpdateColorLabel();
    }

    private void UpdateColorLabel()
    {
        _colorLabel.Text = _canvas.ColorId == null ? "(none)" : $"{_canvas.ColorId}  {_session?.Project.Theme.Resolve(_canvas.ColorId).ToHex()}";
    }

    private void Rebuild()
    {
        if (_session == null) return;
        if (_current != null && !AssetModel.Exists(_session.Project, _current)) ShowEmpty();
        _layerList.Children.Clear();
        var d = CurrentDoc();
        if (d != null)
        {
            if (_layerId == null || d.FindLayer(_layerId) == null) _layerId = d.Def.Layers.LastOrDefault(l => l.Type == "pixel")?.Id;
            _frame = Math.Clamp(_frame, 0, d.FrameCount - 1);
            for (int i = d.Def.Layers.Count - 1; i >= 0; i--)
            {
                var l = d.Def.Layers[i];
                var vis = new CheckBox { IsChecked = l.IsVisible, Content = "", MinWidth = 24 };
                string lid = l.Id;
                vis.IsCheckedChanged += (_, _) => Do(() => _session!.Execute(new SetLayerPropertiesCommand(d.Id, lid, visible: vis.IsChecked == true)));
                var name = new Button { Content = (l.Name ?? l.Id) + (l.IsLocked ? " (locked)" : ""), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left };
                if (l.Id == _layerId) name.Background = new SolidColorBrush(Color.FromRgb(50, 90, 140));
                name.Click += (_, _) => { _layerId = lid; Rebuild(); };
                var row = new DockPanel(); DockPanel.SetDock(vis, Dock.Left); row.Children.Add(vis); row.Children.Add(name);
                _layerList.Children.Add(row);
            }
            _frameLabel.Text = $"Frame {_frame + 1}/{d.FrameCount}";
        }
        SyncCanvas();
    }

    private void SyncCanvas()
    {
        _canvas.LayerId = _layerId; _canvas.Frame = _frame;
        var d = CurrentDoc();
        if (d != null) _frameLabel.Text = $"Frame {_frame + 1}/{d.FrameCount}";
        _canvas.Refresh();
    }

    private async void ImportImage()
    {
        var d = CurrentDoc(); if (d == null || _session == null) { SetStatus("Open a document first."); return; }
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import image", AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"] }],
        });
        if (files.Count == 0) return;
        Do(() =>
        {
            string path = files[0].Path.LocalPath;
            int n = 1; string id = "photo"; while (d.FindLayer(id) != null) id = $"photo_{++n}";
            _session.Execute(new ImportImageCommand(d.Id, id, Path.GetFileName(path), File.ReadAllBytes(path)));
            _layerId = id;
            OpenConvert();
        });
    }

    private void OpenAssets()
    {
        if (_session == null) { SetStatus("Open or create a project first."); return; }
        bool show = !_assetsHost.IsVisible; _assetsHost.IsVisible = show;
        _body.ColumnDefinitions[0].Width = show ? new GridLength(320) : new GridLength(0);
    }

    private void OpenConvert()
    {
        var d = CurrentDoc(); if (d == null || _session == null) return;
        var layer = d.Def.Layers.LastOrDefault(l => l.Type == "conversion");
        if (layer == null) { SetStatus("This document has no conversion layer. Import an image first."); return; }
        new ConvertWindow(_session, d.Id, layer.Id).Show(this);
    }

    /// <summary>Builds a project with every kind of asset, opens each one in its editor, and reports whether anything threw. Used by build checks.</summary>
    private async Task SelfTest(string resultFile)
    {
        try
        {
            string dir = Path.Combine(Path.GetTempPath(), "gridsmith-selftest-" + Guid.NewGuid().ToString("N")[..8]);
            var proj = Project.CreateWithBundledTheme("selftest", "Selftest", "endesga32");
            Attach(ProjectSession.CreateNew(dir, proj));
            int w = 640, h = 480; var px = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++) { px[i * 4] = (byte)(i % w / 3); px[i * 4 + 1] = (byte)(i / w / 2); px[i * 4 + 2] = 90; px[i * 4 + 3] = 255; }
            _session!.Execute(new CreateDocumentCommand("hero", "sprite", 16, 32, 1, 200));
            _session.Execute(new ImportImageCommand("hero", "photo", "wide photo.png", Core.Formats.Png.WriteRgba(w, h, px)));
            ShowAsset(new(AssetKind.Sprite, "hero"));
            _session.Execute(new Core.Recipes.RunRecipeCommand(Core.Recipes.RecipeLibrary.Get("oak")!, "oak", null, null, 2));
            _session.Execute(new Core.Recipes.RunRecipeCommand(Core.Recipes.RecipeLibrary.Get("dirt_path_edge")!, "path"));
            var bp = Core.Tiles.TileJson.ReadBlueprint(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "selftest.blueprint.json")));
            _session.Execute(new Core.Maps.SaveBlueprintCommand(bp, true));
            var (gres, gcmd) = Core.Maps.BlueprintGenerator.Generate(_session.Project, bp, "forest_ground", null, false, 0, CancellationToken.None, null);
            if (gcmd != null) _session.Execute(gcmd);
            _session.Execute(new Core.Maps.CreateMapCommand(Core.Maps.SampleMapBuilder.Build(_session.Project, "forest_ground", "sample", 30, 17, 4)));
            var (bgf, bgp) = Core.Maps.BackgroundBuilder.Build(_session.Project, "forest_day", "forest_day", 1); _session.Execute(new Core.Maps.CreateBackgroundCommand(bgf, bgp));
            _session.Execute(new AddSourceCommand("scene.png", Core.Formats.Png.WriteRgba(w, h, px)));
            OpenConvert();
            // the help, about and shortcut windows build, and every default shortcut is bound to something
            _ = new AboutWindow(); _ = new ShortcutsWindow(new Shortcuts());
            { // the help builds every page, searches, follows a link, and every kind of asset has a page
                var help = new HelpWindow(); foreach (var ht in Core.Settings.HelpTopics.All) help.Go(ht.Id, null);
                help.Go(null, "sprites"); help.Go("getting-started", "mcp tool");
                foreach (var k in Enum.GetValues<AssetKind>()) { string id = HelpFor(new AssetRef(k, "x")); if (Core.Settings.HelpTopics.All.All(ht => ht.Id != id)) throw new Exception($"no help page '{id}' for {k}"); }
                help.Width = 1080; help.Height = 760; help.Show(this); help.Go("tilesets", null); await Task.Delay(800); Shot("help_tilesets", help);
                help.Go("getting-started", "export"); await Task.Delay(800); Shot("help_search_export", help); help.Close();
            }
            foreach (var sc in Shortcuts.Commands) if (_shortcuts.Gesture(sc.Id) != null && !_commands.ContainsKey(sc.Id)) throw new Exception($"shortcut {sc.Id} is not bound to a command");

            // New menu: every kind makes a blank asset and opens its editor
            foreach (var kind in AssetModel.Order.Where(k => k != AssetKind.Source && !AssetModel.IsStudio(k)))
            {
                CreateNew(kind);
                if (_current?.Kind != kind) throw new Exception($"New {kind} did not open its editor (status: {_status.Text})");
                await Task.Delay(50);
            }
            // a sound opens with its sliders and picture, renders in the background, and play_sound reaches the player
            ShowAsset(new(AssetKind.Sound, "mine_rock")); await Task.Delay(2500);
            if (_editorHost.Content is not SoundEditorView) throw new Exception("the sound editor did not open");
            Shot("sound_editor");
            // the add-to-tileset path used by the browser, then the tileset it made
            var t = _session.Project.Documents["tile_1"]; var set = _session.Project.Tilesets["forest_ground"];
            _session.Execute(new Core.Tiles.UpsertTilesCommand("forest_ground", set.TileSize, [Core.Tiles.TilesetOps.FromDocument(t, "tile_1", 0, 1)]));
            if (AssetModel.TilesetsHolding(_session.Project, "tile_1").Count != 1) throw new Exception("a tile added to a tileset was not reported as belonging to it");

            // select and open every file in the browser, which swaps the editor each time
            int opened = _browser!.Exercise();
            if (opened < 15) throw new Exception($"the browser only listed {opened} assets");
            ShowAsset(new(AssetKind.Map, "sample")); await Task.Delay(300);
            var mv = _editorHost.Content as MapEditorView ?? throw new Exception("map editor did not open");
            mv.Exercise();
            await Task.Delay(1500);
            mv.ExerciseMarkers(); await Task.Delay(300); Shot("map_markers");
            await WorldSelfTest();
            await CharacterSelfTest();
            File.WriteAllText(resultFile, "ok");
        }
        catch (Exception e) { File.WriteAllText(resultFile, "FAILED: " + e); }
        Close();
    }

    /// <summary>With GRIDSMITH_SHOTS=<folder>, writes a picture of the window (and of any dialog) there, for looking at the layout.</summary>
    private void Shot(string name, Window? w = null)
    {
        if (Environment.GetEnvironmentVariable("GRIDSMITH_SHOTS") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir); w ??= this; var size = new PixelSize(Math.Max(1, (int)w.Bounds.Width), Math.Max(1, (int)w.Bounds.Height));
        var rtb = new RenderTargetBitmap(size, new Vector(96, 96)); rtb.Render(w); rtb.Save(Path.Combine(dir, name + ".png"));
    }

    /// <summary>Opens every character-family window on real content (a rigged sprite, a body, pieces, a character with animations and a portrait) and a picker, and throws if anything fails.</summary>
    /// <summary>The world map, the publish window, and the background editor with a layer added and a spot moved: each builds, shows what it should, and is a command.</summary>
    private async Task WorldSelfTest()
    {
        var p = _session!.Project;
        _session.Execute(new Core.Maps.CreateMapCommand(Core.Maps.SampleMapBuilder.Build(p, "forest_ground", "meadow", 30, 17, 5)));
        var plan = Core.Maps.WorldOps.LinkMaps(p, new Core.Maps.LinkEnd("sample", "gate_east", Edge: 'e', Offset: 5, Length: 2), new Core.Maps.LinkEnd("meadow", "gate_west"));
        _session.Execute(plan.Command);
        if (Core.Maps.WorldGraph.Links(p).Count < 2) throw new Exception("link_maps did not make both ends");
        _session.Execute(new Core.Maps.SetWorldLayoutCommand(Core.Maps.WorldLayout.Auto(p)));
        ShowWorld(); await Task.Delay(1000);
        if (_editorHost.Content is not WorldView) throw new Exception("the world map did not open");
        Shot("world");
        var dlg = new LinkMapsDialog(p, "sample", "meadow"); dlg.Show(this); await Task.Delay(500); Shot("link_maps_dialog", dlg); dlg.Close();
        var pw = new PublishWindow(_session, _host.Approved); pw.Show(this); await Task.Delay(800); Shot("publish_window", pw); pw.Close();
        var ld = new BackgroundLayerDialog(p, "mist"); ld.Show(this); await Task.Delay(400); Shot("background_layer_dialog", ld); ld.Close();
        ShowAsset(new AssetRef(AssetKind.Background, "forest_day")); await Task.Delay(500);
        var bg = p.Backgrounds["forest_day"]; int layers = bg.Layers.Count;
        var png = Core.Maps.BackgroundLayerOps.Render(p, "bg_sky_dusk", null, null, bg.Size[0], bg.Size[1], 1);
        _session.Execute(Core.Maps.BackgroundLayerOps.Add("forest_day", "mist", png, [0.3, 0], null, null, 1));
        _session.Execute(new Core.Maps.SetBattlePositionsCommand("forest_day", bg.Positions.GroundY - 10, bg.Positions.Party, bg.Positions.Enemies));
        if (p.Backgrounds["forest_day"].Layers.Count != layers + 1) throw new Exception("a background layer was not added");
        await Task.Delay(700); Shot("background_editor");
        _session.Undo(); _session.Undo(); if (p.Backgrounds["forest_day"].Layers.Count != layers) throw new Exception("adding a layer was not one undo step");
    }

    private async Task CharacterSelfTest()
    {
        var p = _session!.Project;
        // a small humanoid sprite to rig
        _session.Execute(new CreateDocumentCommand("figure", "sprite", 16, 32));
        var fd = p.Documents["figure"]; string layer = fd.Def.Layers[0].Id; string col = p.Theme.File.Colors[3].Id;
        var pts = new List<Core.Documents.Pt>();
        void Box(int x0, int y0, int w, int h) { for (int y = y0; y < y0 + h; y++) for (int x = x0; x < x0 + w; x++) pts.Add(new Core.Documents.Pt(x, y)); }
        Box(5, 2, 6, 6); Box(4, 8, 8, 9); Box(2, 8, 2, 8); Box(12, 8, 2, 8); Box(4, 17, 3, 11); Box(9, 17, 3, 11);
        _session.Execute(new PaintCommand("figure", layer, 0, pts, col, "Pencil"));
        var (rig, _) = Rigging.Suggest(p.Documents["figure"], "humanoid", "figure");
        _session.Execute(new BatchCommand("rig", [new SaveRigCommand(rig), new SetSpriteInfoCommand("figure", x => x.Rig = rig.Id, "Set rig")]));
        _session.Execute(new SaveBodyCommand("guard", BodyLibrary.Copy(BodyLibrary.Get(p, "male"), "guard")));
        foreach (var sp in new[] { "short_hair", "tunic", "trousers", "sword" }) _session.Execute(StarterPieces.Create(p, sp, sp));
        _session.Execute(new SaveCharacterCommand(new CharacterFile { Id = "tester", Kind = "player", Body = "male", HasWeapon = true, Pieces = ["short_hair", "tunic", "trousers", "sword"] }));
        _session.Execute(new AnimateCommand("tester", ["field_idle", "field_walk", "battle_attack"]));
        _session.Execute(new SetGenerationRulesCommand(GenerationRulesDialog.Starter(p)));
        // body edits through the same command as the window
        var gb = new Body("guard", p.Bodies["guard"], false); _session.Execute(new EditBodyCommand("guard", new BodyEdit("s", Pixels: [(4, 10, gb.File.Palette.Keys.First()[0], null)], Anchors: new() { ["head"] = [8, 5] })));
        int n = 0;
        foreach (var r in new AssetRef[] { new(AssetKind.Body, "male"), new(AssetKind.Body, "guard"), new(AssetKind.Rig, "figure"), new(AssetKind.Piece, "short_hair"), new(AssetKind.Piece, "tunic"), new(AssetKind.Piece, "sword"), new(AssetKind.Character, "tester"), new(AssetKind.Animation, "tester"), new(AssetKind.Face, "tester") })
        {
            ShowAsset(r); if (_current != r) throw new Exception($"{r.Kind} {r.Id} did not open (status: {_status.Text})");
            await Task.Delay(700); Shot("studio_" + r.Kind.ToString().ToLowerInvariant() + "_" + r.Id); n++;
        }
        // a back layer and a hide mask on the hair, painted through the same commands and shown on their own tabs
        _session.Execute(new SetPieceLayerCommand("short_hair", "s", "back")); _session.Execute(new SetPieceLayerCommand("short_hair", "s", "hide"));
        _session.Execute(new EditPieceCommand("short_hair", new PieceEdit(Hides: ["head"])));
        var hairDoc = p.Documents["short_hair.s.back"]; _session.Execute(new PaintCommand("short_hair.s.back", hairDoc.Def.Layers[0].Id, 0, [new Core.Documents.Pt(2, 6), new Core.Documents.Pt(3, 6), new Core.Documents.Pt(2, 7), new Core.Documents.Pt(3, 7)], p.Theme.File.Colors[5].Id, "Pencil"));
        ShowAsset(new AssetRef(AssetKind.Piece, "short_hair")); if (_editorHost.Content is PieceEditorView pv) { foreach (var tab in new[] { "s.back", "s.hide" }) { pv.SelectTab(tab); await Task.Delay(500); Shot("studio_piece_hair_" + tab.Replace('.', '_')); } } else throw new Exception("the piece window did not open");
        // every New entry of the studio kinds is listed, and the browser opens each of them
        if (_browser!.Exercise(k => AssetModel.IsStudio(k)) < 8) throw new Exception("the browser did not list the character assets");
        // renaming a character asset keeps everything that names it working, and its window opens under the new name
        _session.Execute(new RenameCharacterAssetCommand(CharacterAssetKind.Piece, "short_hair", "crop")); _session.Execute(new RenameCharacterAssetCommand(CharacterAssetKind.Body, "guard", "knight"));
        ShowAsset(new AssetRef(AssetKind.Piece, "crop")); if (_current != new AssetRef(AssetKind.Piece, "crop")) throw new Exception("the renamed piece did not open");
        ShowAsset(new AssetRef(AssetKind.Body, "knight")); if (_current != new AssetRef(AssetKind.Body, "knight")) throw new Exception("the renamed body did not open");
        await Task.Delay(500); Shot("studio_renamed_body_knight"); ShowAsset(new AssetRef(AssetKind.Face, "tester"));
        // the picker window, with search and a preview
        var dlg = new PickerDialog("Pick a piece", AssetPreviews.Pieces(p), ["tunic"]); dlg.Show(this); await Task.Delay(1500); Shot("picker_pieces", dlg);
        var themes = new PickerDialog("Colour theme", AssetPreviews.Themes(), ["endesga32"]); themes.Show(this); await Task.Delay(800); Shot("picker_themes", themes); themes.Close();
        // the animation studio plays and the face studio composes without throwing
        if (!(_editorHost.Content is FaceStudioView)) throw new Exception("the portrait studio did not open last");
        _ = n;
    }

    /// <summary>Saves the .mcpb bundle: drop it into Claude Desktop (Settings > Extensions) or double-click it to install.</summary>
    private async void SaveConnector()
    {
        string server = Path.Combine(AppContext.BaseDirectory, "mcp-server");
        if (!File.Exists(Path.Combine(server, Core.Export.McpBundle.ServerExe)))
        {
            SetStatus("The server files are missing next to the app (" + server + "). Rebuild the app with 'dotnet build src/Gridsmith.App' to create them.");
            return;
        }
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save Claude connector", SuggestedFileName = "Gridsmith.mcpb", DefaultExtension = "mcpb", ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType("Claude extension (MCPB)") { Patterns = ["*.mcpb"] }],
        });
        if (file == null) return;
        string path = file.Path.LocalPath, version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        string projects = _settings.ProjectsFolder ?? AppSettings.SuggestedFolder;
        SetStatus("Building the Claude connector...");
        try
        {
            var (files, bytes) = await Task.Run(() => Core.Export.McpBundle.Build(server, path, version, projects));
            SetStatus($"Saved {path} ({bytes / 1048576.0:F0} MB, {files} files). Drop it into Claude Desktop (Settings > Extensions) or double-click it.");
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); } catch (Exception) { /* showing the file is a courtesy */ }
        }
        catch (Exception e) when (e is CommandException or IOException or UnauthorizedAccessException) { SetStatus("Could not save the connector: " + e.Message); }
    }

    /// <summary>Saves the skills zip: guides for Claude and GPT on driving Gridsmith well. It is built by tools/package.ps1 and sits beside the app.</summary>
    private async void SaveSkills()
    {
        string source = Path.Combine(AppContext.BaseDirectory, "skills", "Gridsmith-skills.zip");
        if (!File.Exists(source)) { SetStatus("The skills zip is not next to the app (" + source + "). It is made by tools/package.ps1; the released portable app has it."); return; }
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save agent skills", SuggestedFileName = "Gridsmith-skills.zip", DefaultExtension = "zip", ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType("Zip file") { Patterns = ["*.zip"] }],
        });
        if (file == null) return;
        string path = file.Path.LocalPath;
        try
        {
            await Task.Run(() => File.Copy(source, path, true));
            SetStatus($"Saved {path}. Open README.md inside it for how to add the skills to Claude or a GPT.");
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); } catch (Exception) { /* showing the file is a courtesy */ }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus("Could not save the skills: " + e.Message); }
    }

    private async void ApproveFolder()
    {
        var f = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Folder Claude may read images from and create projects in" });
        if (f.Count == 0) return;
        _host.Approved.Add(f[0].Path.LocalPath);
        try { ApprovedFolders.Save(_host.Approved.Roots); SetStatus("Approved for Claude: " + f[0].Path.LocalPath); }
        catch (IOException e) { SetStatus("Could not save the approval: " + e.Message); }
    }

    private void Highlight(IReadOnlyList<string> ids)
    {
        SetStatus("Claude changed: " + string.Join(", ", ids));
        _canvas.FlashUntil = DateTime.UtcNow.AddSeconds(1.5); _canvas.Refresh();
        _flash ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1600) };
        _flash.Stop(); _flash.Tick -= EndFlash; _flash.Tick += EndFlash; _flash.Start();
        Rebuild();
    }
    private void EndFlash(object? s, EventArgs e) { _flash?.Stop(); _canvas.Refresh(); }

    private async void ExportPng()
    {
        var d = CurrentDoc(); if (d == null || _session == null) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export PNG", SuggestedFileName = d.Id + ".png",
            FileTypeChoices = [new FilePickerFileType("PNG") { Patterns = ["*.png"] }],
        });
        if (file == null) return;
        Do(() =>
        {
            var bytes = PngExport.RenderFrame(_session.Project, d, _frame, 1);
            File.WriteAllBytes(file.Path.LocalPath, bytes);
            SetStatus($"Exported {file.Path.LocalPath}");
        });
    }

    private void Do(Action a)
    {
        try { a(); Rebuild(); }
        catch (CommandException e) { SetStatus(e.Message); }
        catch (Core.Formats.FormatException2 e) { SetStatus(e.Message); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus("File error: " + e.Message); }
    }

    private void SetStatus(string s) => _status.Text = s;
}

internal static class ControlExt
{
    public static T WithDock<T>(this T c, Dock d) where T : Control { DockPanel.SetDock(c, d); return c; }
}

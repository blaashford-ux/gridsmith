using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Gridsmith.Core.Api;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Export;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

/// <summary>
/// Everything that gets the project's art into the game: link the game folder, see what is new or changed, preview and publish, and move a whole set as a pack zip.
/// These are the same actions as the link_game_folder, pack_status, publish, export_pack and import_pack tools. Gridsmith only ever writes files listed in its own pack.json.
/// </summary>
internal sealed class PublishWindow : Window
{
    private readonly ProjectSession _s; private readonly ApprovedFolders _approved;
    private readonly TextBlock _folder = new() { TextWrapping = TextWrapping.Wrap }; private readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap, Opacity = 0.75 };
    private readonly TextBox _report = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, FontFamily = new FontFamily("Consolas, monospace"), MinHeight = 200 };
    private readonly TextBlock _msg = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };
    private readonly StackPanel _status = new() { Spacing = 1 };
    private readonly CheckBox _sources = new() { Content = "Include the editable project (sources, rigs, recipes)" };
    private readonly StackPanel _import = new() { Spacing = 4 };
    private string? _importPath; private readonly Dictionary<string, PickerButton> _choices = [];
    private Project P => _s.Project;

    public PublishWindow(ProjectSession s, ApprovedFolders approved)
    {
        _s = s; _approved = approved; Title = "Publish to the game"; Width = 820; Height = 780; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Button Btn(string text, Action a, string? tip = null) { var b = new Button { Content = text, Margin = new Thickness(0, 0, 6, 6) }; b.Click += (_, _) => a(); if (tip != null) ToolTip.SetTip(b, tip); return b; }
        var page = new StackPanel { Margin = new Thickness(16), Spacing = 8 };
        void H(string t) => page.Children.Add(new TextBlock { Text = t, FontWeight = FontWeight.Bold, FontSize = 15, Margin = new Thickness(0, 10, 0, 0) });

        page.Children.Add(new TextBlock { Text = "Publish to the game", FontWeight = FontWeight.Bold, FontSize = 20 });
        page.Children.Add(new TextBlock { Text = "Publishing writes sheets, maps, sounds and the loader into your game's folder (assets/gfx). Only changed files are rewritten, and Gridsmith only ever touches files listed in its own pack.json: the rest of your game is safe.", TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        page.Children.Add(Btn("? Help for this window", () => HelpWindow.Open(this, "export")));

        H("1. The game folder");
        page.Children.Add(_folder);
        page.Children.Add(new WrapPanel { Children = { Btn("Choose the game folder...", ChooseFolder, "The root of your game's repository. Choosing it also lets Claude publish there."), Btn("Open the pack folder", OpenPackFolder) } });

        H("2. What is new or changed");
        page.Children.Add(_hint); page.Children.Add(new Border { Child = _status, Padding = new Thickness(6), Background = new SolidColorBrush(Color.FromArgb(25, 255, 255, 255)) });

        H("3. Publish");
        page.Children.Add(new WrapPanel
        {
            Children =
            {
                Btn("Check what would change", () => Publish(null, dry: true), "A dry run: lists the files that would be written. Nothing is changed."),
                Btn("Publish everything", () => Publish(null, dry: false)),
                Btn("Publish chosen assets...", ChooseAndPublish, "Pick maps, tilesets, characters, pictures, sounds or backgrounds to publish."),
            },
        });
        page.Children.Add(_msg); page.Children.Add(_report);

        H("4. Move a whole set (pack zip)");
        page.Children.Add(new TextBlock { Text = "A pack zip holds the published game files and, if you tick the box, the editable project. Use it to move a set to another machine.", TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        page.Children.Add(_sources);
        page.Children.Add(new WrapPanel { Children = { Btn("Export pack (.zip)...", ExportPack), Btn("Import pack (.zip)...", ImportPack, "Shows what is new, changed or in conflict. You choose per asset what to take.") } });
        page.Children.Add(_import);

        Content = new ScrollViewer { Content = page };
        Opened += (_, _) => Fill();
        _s.Bus.Changed += OnChanged; Closed += (_, _) => _s.Bus.Changed -= OnChanged;
    }

    private void OnChanged(CommandEvent _) => Avalonia.Threading.Dispatcher.UIThread.Post(Fill);

    private void Fill()
    {
        string? g = P.Info.GameFolder;
        _folder.Text = g == null ? "No game folder is linked yet. Choose one to publish." : $"{g}\nPack folder: {PackPublisher.PackRoot(g)}";
        _status.Children.Clear();
        var status = PackPublisher.Status(P);
        var all = Targets(); var states = status.ToDictionary(x => x.Id, x => x.State);
        int fresh = 0, changed = 0;
        foreach (var id in all)
        {
            string state = states.TryGetValue(id, out var st) ? st : P.Publish.Published.ContainsKey(id) ? "published" : "new";
            if (state is "new") fresh++; if (state is "changed" or "missing") changed++;
            var row = new DockPanel(); row.Children.Add(new TextBlock { Text = state, Width = 110, Foreground = state is "new" ? Brushes.LightGreen : state is "changed" or "missing" ? Brushes.Orange : Brushes.Gray }.WithDock(Dock.Right));
            row.Children.Add(new TextBlock { Text = id, TextTrimming = TextTrimming.CharacterEllipsis }); _status.Children.Add(row);
        }
        if (all.Count == 0) _status.Children.Add(new TextBlock { Text = "Nothing to publish yet." });
        _hint.Text = $"{all.Count} asset(s): {fresh} new, {changed} changed or missing. Maps, tilesets, backgrounds and characters show \"published\" once published; Check what would change tells exactly which files differ.";
    }

    private List<string> Targets() => PackPublisher.EligibleIds(P).Concat(P.Maps.Keys).Concat(P.Backgrounds.Keys).Concat(P.Tilesets.Keys).Concat(P.Characters.Keys).Concat(P.Sounds.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();

    private async void ChooseFolder()
    {
        var f = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Your game's folder (the repository root)" }); if (f.Count == 0) return;
        string path = f[0].Path.LocalPath;
        try
        {
            _s.Execute(new SetProjectInfoCommand(i => i.GameFolder = path, "Link game folder"));
            _approved.Add(path); ApprovedFolders.Save(_approved.Roots); _msg.Text = "";
        }
        catch (Exception e) when (e is CommandException or IOException or UnauthorizedAccessException) { _msg.Text = e.Message; }
        Fill();
    }

    private void OpenPackFolder()
    {
        if (P.Info.GameFolder is not { } g || !Directory.Exists(PackPublisher.PackRoot(g))) { _msg.Text = "Nothing has been published yet."; return; }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{PackPublisher.PackRoot(g)}\"") { UseShellExecute = true }); } catch (Exception) { /* showing the folder is a courtesy */ }
    }

    private async void ChooseAndPublish()
    {
        var states = PackPublisher.Status(P).ToDictionary(x => x.Id, x => x.State);
        var items = Targets().Select(id => new PickItem(id, id, states.TryGetValue(id, out var st) ? st : P.Publish.Published.ContainsKey(id) ? "published" : "new", Kind(id))).ToList();
        var picked = await PickerDialog.Many(this, "Which assets to publish?", items, null); if (picked == null || picked.Count == 0) return;
        Publish(picked, dry: false);
    }

    private string Kind(string id) => P.Maps.ContainsKey(id) ? "Maps" : P.Tilesets.ContainsKey(id) ? "Tilesets" : P.Backgrounds.ContainsKey(id) ? "Backgrounds" : P.Characters.ContainsKey(id) ? "Characters" : P.Sounds.ContainsKey(id) ? "Sounds" : "Pictures";

    private void Publish(IReadOnlyList<string>? ids, bool dry)
    {
        _msg.Text = "";
        try
        {
            var r = PackPublisher.Publish(_s, ids, dry);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(dry ? "Dry run: nothing was written." : "Published.");
            sb.AppendLine($"{r.Written.Count} file(s) {(dry ? "would be " : "")}written, {r.Unchanged.Count} unchanged.");
            foreach (var f in r.Written) sb.AppendLine("  + " + f);
            foreach (var w in r.Warnings) sb.AppendLine("  ! " + w);
            _report.Text = sb.ToString();
            if (!dry) _msg.Text = r.Written.Count == 0 ? "Everything was already up to date." : $"Wrote {r.Written.Count} file(s) to {PackPublisher.PackRoot(P.Info.GameFolder!)}.";
        }
        catch (CommandException e) { _msg.Text = e.Message; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _msg.Text = "Could not write: " + e.Message; }
        Fill();
    }

    private async void ExportPack()
    {
        if (P.Info.GameFolder == null) { _msg.Text = "Link a game folder and publish first: a pack zip holds what was published."; return; }
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Save pack", SuggestedFileName = P.Info.Id + "-pack.zip", DefaultExtension = "zip", ShowOverwritePrompt = true, FileTypeChoices = [new FilePickerFileType("Pack zip") { Patterns = ["*.zip"] }] });
        if (file == null) return;
        try { var (files, bytes) = PackPublisher.ExportPack(P, _s.Folder, file.Path.LocalPath, _sources.IsChecked == true, true); _msg.Text = $"Saved {file.Path.LocalPath}: {files} file(s), {bytes / 1024} KB."; }
        catch (Exception e) when (e is CommandException or IOException or UnauthorizedAccessException) { _msg.Text = e.Message; }
    }

    private async void ImportPack()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Pack zip to import", FileTypeFilter = [new FilePickerFileType("Pack zip") { Patterns = ["*.zip"] }] });
        if (files.Count == 0) return;
        _importPath = files[0].Path.LocalPath; _import.Children.Clear(); _choices.Clear(); _msg.Text = "";
        try
        {
            var (items, _) = PackPublisher.ImportPack(_s, _importPath, null);
            _import.Children.Add(new TextBlock { Text = "In the pack: choose what to take. New things are added; changed ones can replace yours (take) or leave yours (keep); a conflict means you changed it too.", TextWrapping = TextWrapping.Wrap });
            foreach (var it in items)
            {
                var pick = new PickerButton { Heading = $"What to do with '{it.Id}'?", MinWidth = 120, Items = AssetPreviews.Choices(("take", "Use the version from the pack."), ("keep", "Keep what is in this project.")), SelectedItem = it.State is "new" ? "take" : "keep" };
                _choices[it.Id] = pick;
                var row = new DockPanel(); if (it.State != "same") row.Children.Add(pick.WithDock(Dock.Right));
                row.Children.Add(new TextBlock { Text = $"{it.Id}   ({it.State})", VerticalAlignment = VerticalAlignment.Center, Foreground = it.State == "conflict" ? Brushes.Orange : Brushes.White }); _import.Children.Add(row);
            }
            var apply = new Button { Content = "Apply my choices" }; apply.Click += (_, _) => ApplyImport(); _import.Children.Add(apply);
        }
        catch (Exception e) when (e is CommandException or IOException or InvalidDataException) { _msg.Text = e.Message; }
    }

    private void ApplyImport()
    {
        if (_importPath == null) return;
        try
        {
            var choices = _choices.Where(kv => kv.Value.SelectedItem is string).ToDictionary(kv => kv.Key, kv => (string)kv.Value.SelectedItem!);
            var (_, applied) = PackPublisher.ImportPack(_s, _importPath, choices); _msg.Text = $"Applied {applied} asset(s). Undo (Ctrl+Z) steps back.";
            _import.Children.Clear(); _importPath = null;
        }
        catch (Exception e) when (e is CommandException or IOException or InvalidDataException) { _msg.Text = e.Message; }
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Gridsmith.Core.Themes;

namespace Gridsmith.App;

public sealed record NewProjectResult(string Id, string Name, string ThemeId, string Folder);

public sealed class NewProjectDialog : Window
{
    private readonly TextBox _name = new() { Text = "My Game" };
    private readonly PickerButton _theme = new() { Items = AssetPreviews.Themes(), SelectedItem = "megadrive", MinWidth = 220, Heading = "Colour theme" };
    private readonly TextBlock _where = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _error = new() { Foreground = Avalonia.Media.Brushes.OrangeRed };

    public NewProjectDialog(string projectsFolder)
    {
        Title = "New project"; Width = 520; Height = 320; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        static string IdOf(string name) { string id = new string(name.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray()).Trim('_'); return id.Length == 0 ? "project" : id; }
        void Refresh() => _where.Text = "Will be created at: " + Path.Combine(projectsFolder, (_name.Text ?? "").Trim().Length == 0 ? "..." : IdOf(_name.Text!));
        _name.TextChanged += (_, _) => Refresh(); Refresh();
        var ok = new Button { Content = "Create" };
        ok.Click += (_, _) =>
        {
            string name = _name.Text?.Trim() ?? "";
            if (name.Length == 0) { _error.Text = "Enter a project name."; return; }
            string id = IdOf(name), folder = Path.Combine(projectsFolder, id);
            if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any()) { _error.Text = $"A project folder named '{id}' already exists. Choose another name."; return; }
            Close(new NewProjectResult(id, name, (string)_theme.SelectedItem!, folder));
        };
        var cancel = new Button { Content = "Cancel" }; cancel.Click += (_, _) => Close(null);
        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Name" }, _name,
                new TextBlock { Text = "Colour theme (nothing is preset for your game; you can change it later)" }, _theme,
                _where, _error,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { ok, cancel } },
            },
        };
    }
}

public sealed class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message, string yes, string no)
    {
        Title = title; Width = 460; Height = 190; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var y = new Button { Content = yes }; y.Click += (_, _) => Close(true);
        var n = new Button { Content = no }; n.Click += (_, _) => Close(false);
        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 12,
            Children = { new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap }, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { y, n } } },
        };
    }
}

/// <summary>Asks what to do with unsaved changes when the app closes: Close(true) saves, Close(false) discards, Close(null) stays open.</summary>
public sealed class SaveChangesDialog : Window
{
    public SaveChangesDialog(string projectName)
    {
        Title = "Unsaved changes"; Width = 460; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var save = new Button { Content = "Save and close" }; save.Click += (_, _) => Close((bool?)true);
        var discard = new Button { Content = "Close without saving" }; discard.Click += (_, _) => Close((bool?)false);
        var cancel = new Button { Content = "Cancel" }; cancel.Click += (_, _) => Close((bool?)null);
        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 12,
            Children = { new TextBlock { Text = $"'{projectName}' has changes that are not saved. Save them before closing?", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { save, discard, cancel } } },
        };
    }
}

/// <summary>Asks for one line of text, with an optional warning underneath.</summary>
public sealed class PromptDialog : Window
{
    public PromptDialog(string title, string label, string initial, string okText, string? warning = null)
    {
        Title = title; Width = 440; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var box = new TextBox { Text = initial }; var err = DialogKit.Err();
        var ok = new Button { Content = okText }; var cancel = new Button { Content = "Cancel" };
        void Accept() { string v = (box.Text ?? "").Trim(); if (!DialogKit.ValidId(v)) { err.Text = "Use letters, digits and underscores, starting with a letter."; return; } Close(v); }
        ok.Click += (_, _) => Accept(); cancel.Click += (_, _) => Close(null);
        box.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Accept(); };
        var page = DialogKit.Page(new TextBlock { Text = label }, box);
        if (warning != null) page.Children.Add(new TextBlock { Text = warning, Foreground = Avalonia.Media.Brushes.Orange, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        page.Children.Add(err); page.Children.Add(DialogKit.Buttons(ok, cancel)); Content = page;
        Opened += (_, _) => { box.Focus(); box.SelectAll(); };
    }
}

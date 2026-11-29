using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;

namespace Gridsmith.App;

/// <summary>Per-user settings in %APPDATA%\Gridsmith\settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>The folder that holds all projects. New projects are created inside it and the project list reads from it.</summary>
    public string? ProjectsFolder { get; set; }
    public string? LastProject { get; set; }

    public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gridsmith", "settings.json");
    public static string SuggestedFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Gridsmith Projects");

    public static AppSettings Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is JsonException or IOException) { /* a damaged file just means asking again */ }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Project folders (those with a project.json) directly inside the projects folder, most recently changed first.</summary>
    public IReadOnlyList<ProjectEntry> ListProjects()
    {
        if (ProjectsFolder == null || !Directory.Exists(ProjectsFolder)) return [];
        return Directory.EnumerateDirectories(ProjectsFolder)
            .Where(d => File.Exists(Path.Combine(d, "project.json")))
            .Select(d => new ProjectEntry(Path.GetFileName(d), d, File.GetLastWriteTime(Path.Combine(d, "project.json"))))
            .OrderByDescending(p => Directory.EnumerateFiles(p.Folder, "*", SearchOption.AllDirectories).Where(f => !f.Contains(".gridsmith")).Select(File.GetLastWriteTime).DefaultIfEmpty(p.Modified).Max())
            .ToList();
    }
}

public sealed record ProjectEntry(string Name, string Folder, DateTime Modified);

/// <summary>First-run (or "Set projects folder") dialog.</summary>
public sealed class ProjectsFolderDialog : Window
{
    private readonly TextBox _path;
    public ProjectsFolderDialog(string current)
    {
        Title = "Projects folder"; Width = 620; Height = 270; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _path = new TextBox { Text = current, MinWidth = 440 };
        var browse = new Button { Content = "Browse..." };
        browse.Click += async (_, _) =>
        {
            var f = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose the folder that holds all your Gridsmith projects" });
            if (f.Count > 0) _path.Text = f[0].Path.LocalPath;
        };
        var ok = new Button { Content = "Use this folder" };
        var error = new TextBlock { Foreground = Avalonia.Media.Brushes.OrangeRed };
        ok.Click += (_, _) =>
        {
            string p = (_path.Text ?? "").Trim();
            if (p.Length == 0) { error.Text = "Choose a folder."; return; }
            try { Directory.CreateDirectory(p); Close(Path.GetFullPath(p)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { error.Text = "Cannot use that folder: " + e.Message; }
        };
        var cancel = new Button { Content = "Not now" }; cancel.Click += (_, _) => Close(null);
        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Where should Gridsmith keep your projects?", FontWeight = Avalonia.Media.FontWeight.Bold },
                new TextBlock { Text = "Each project gets its own folder inside this one. New projects are created here and the Open list shows what is here. Claude is allowed to work inside it.", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _path, browse } },
                error,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { ok, cancel } },
            },
        };
    }
}

/// <summary>Lists the projects in the projects folder. Double-click or Open to open one; Browse for one stored elsewhere.</summary>
public sealed class ProjectPickerDialog : Window
{
    public ProjectPickerDialog(AppSettings settings)
    {
        Title = "Open project"; Width = 560; Height = 460; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var projects = settings.ListProjects();
        var list = new ListBox { ItemsSource = projects.Select(p => $"{p.Name}    {p.Modified:yyyy-MM-dd HH:mm}").ToList(), Height = 300 };
        var open = new Button { Content = "Open" };
        void OpenSelected() { if (list.SelectedIndex >= 0) Close(projects[list.SelectedIndex].Folder); }
        open.Click += (_, _) => OpenSelected();
        list.DoubleTapped += (_, _) => OpenSelected();
        var browse = new Button { Content = "Browse elsewhere..." };
        browse.Click += async (_, _) =>
        {
            var f = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Open project folder" });
            if (f.Count > 0) Close(f[0].Path.LocalPath);
        };
        var cancel = new Button { Content = "Cancel" }; cancel.Click += (_, _) => Close(null);
        Content = new StackPanel
        {
            Margin = new Thickness(16), Spacing = 8,
            Children =
            {
                new TextBlock { Text = settings.ProjectsFolder == null ? "No projects folder set." : "Projects in " + settings.ProjectsFolder, FontWeight = Avalonia.Media.FontWeight.Bold },
                projects.Count == 0 ? new TextBlock { Text = "No projects here yet. Use File > New project." } : list,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { open, browse, cancel } },
            },
        };
    }
}

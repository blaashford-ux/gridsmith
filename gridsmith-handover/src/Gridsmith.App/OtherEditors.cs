using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Gridsmith.Core.Api;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

internal static class EditorKit
{
    public static Bitmap ToBitmap(byte[] png) => new(new MemoryStream(png));
    public static TextBlock Heading(string t) => new() { Text = t, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 8, 0, 0) };
    public static TextBlock Wrap(string t = "") => new() { Text = t, TextWrapping = TextWrapping.Wrap };
    public static Border Stage(Image img) => new() { Background = new SolidColorBrush(Color.FromRgb(36, 36, 42)), Padding = new Thickness(12), Child = img };
}

/// <summary>A battle background: a layered scene made from the starter recipes. Pick a scene and a seed and regenerate; the safe frame shows where characters stand.</summary>
public sealed class BackgroundEditorView : UserControl
{
    private readonly ProjectSession _s; private readonly string _id;
    private readonly Image _img = new() { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private readonly CheckBox _overlay = new() { Content = "Show safe frame and ground line", IsChecked = true };
    private readonly PickerButton _scene = new() { SelectedIndex = 0, MinWidth = 160, Heading = "Scene" };
    private readonly NumericUpDown _seed = new() { Value = 1, Minimum = 0, Maximum = 99999, Increment = 1, FormatString = "0" };
    private readonly TextBlock _info = EditorKit.Wrap(); private readonly TextBlock _msg = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromMilliseconds(200) };

    public BackgroundEditorView(ProjectSession s, string id)
    {
        _s = s; _id = id; _scene.Items = AssetPreviews.Scenes(s.Project); _scene.SelectedIndex = 0;
        var regen = new Button { Content = "Regenerate this scene" }; regen.Click += (_, _) => Regenerate();
        _overlay.IsCheckedChanged += (_, _) => Draw();
        var side = new StackPanel { Margin = new Thickness(12), Spacing = 6, Width = 280 };
        side.Children.Add(_info); side.Children.Add(_overlay); side.Children.Add(EditorKit.Heading("Scene")); side.Children.Add(_scene);
        side.Children.Add(EditorKit.Heading("Seed")); side.Children.Add(_seed); side.Children.Add(regen); side.Children.Add(_msg);
        var dock = new DockPanel(); dock.Children.Add(new ScrollViewer { Content = side, Width = 300 }.WithDock(Dock.Right));
        dock.Children.Add(new ScrollViewer { Content = EditorKit.Stage(_img), HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        Content = dock;
        _refresh.Tick += (_, _) => { _refresh.Stop(); Draw(); };
        void OnChanged(CommandEvent _) => Dispatcher.UIThread.Post(() => { _refresh.Stop(); _refresh.Start(); });
        _s.Bus.Changed += OnChanged; DetachedFromVisualTree += (_, _) => { _s.Bus.Changed -= OnChanged; _refresh.Stop(); };
        Draw();
    }

    private void Draw()
    {
        if (!_s.Project.Backgrounds.TryGetValue(_id, out var b)) return;
        try { _img.Source = EditorKit.ToBitmap(Previews.Render(BackgroundBuilder.Render(_s.Project, b, _overlay.IsChecked == true), b.Size[0], b.Size[1], null, 1, false)); } catch (CommandException e) { _msg.Text = e.Message; }
        _info.Text = $"{b.Size[0]}x{b.Size[1]}. Layers: {string.Join(", ", b.Layers.Select(l => l.Id))}. Safe frame {string.Join(",", b.Safe)}, ground line {b.Positions.GroundY}.";
    }

    private void Regenerate()
    {
        try
        {
            var b = _s.Project.Backgrounds[_id];
            var (bg, pngs) = BackgroundBuilder.Build(_s.Project, _id, _scene.SelectedItem as string ?? "forest_day", (long)(_seed.Value ?? 1), b.Size[0], b.Size[1]);
            _s.Execute(new CreateBackgroundCommand(bg, pngs, overwrite: true)); _msg.Text = "";
        }
        catch (CommandException e) { _msg.Text = e.Message; }
    }
}

/// <summary>A recipe: a declarative drawing description (JSON). Edit it, preview the variants it makes with the project's theme colours, save it, or run it to make documents.</summary>
public sealed class RecipeEditorView : UserControl
{
    private readonly ProjectSession _s; private readonly string _id; private readonly bool _builtIn;
    private readonly TextBox _json = new() { AcceptsReturn = true, FontFamily = new FontFamily("Consolas, monospace"), MinHeight = 300, TextWrapping = TextWrapping.NoWrap };
    private readonly Image _img = new() { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _msg = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };

    public RecipeEditorView(ProjectSession s, string id)
    {
        _s = s; _id = id; _builtIn = !s.Project.Recipes.ContainsKey(id);
        var r = s.Project.FindRecipe(id)!;
        _json.Text = System.Text.Encoding.UTF8.GetString(RecipeJson.ToBytes(r)); _json.IsReadOnly = _builtIn;
        var preview = new Button { Content = "Preview" }; preview.Click += (_, _) => Preview();
        var save = new Button { Content = "Save recipe", IsEnabled = !_builtIn }; save.Click += (_, _) => Save();
        var copy = new Button { Content = "Copy into project", IsVisible = _builtIn }; copy.Click += (_, _) => CopyIntoProject();
        var make = new Button { Content = "Make documents from this recipe" }; make.Click += (_, _) => Make();
        var bar = new WrapPanel { Margin = new Thickness(8) };
        foreach (var b in new[] { preview, save, copy, make }) { b.Margin = new Thickness(0, 0, 6, 6); bar.Children.Add(b); }
        var left = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); left.Children.Add(bar);
        left.Children.Add(new ScrollViewer { Content = _json });
        var right = new StackPanel { Margin = new Thickness(12), Spacing = 8 };
        right.Children.Add(EditorKit.Heading(_builtIn ? "Built-in recipe (read-only; copy it into the project to change it)" : "Project recipe"));
        right.Children.Add(EditorKit.Stage(_img)); right.Children.Add(_msg);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,5,*") };
        grid.Children.Add(left); Grid.SetColumn(left, 0);
        var split = new GridSplitter { Width = 5 }; grid.Children.Add(split); Grid.SetColumn(split, 1);
        var sv = new ScrollViewer { Content = right }; grid.Children.Add(sv); Grid.SetColumn(sv, 2);
        Content = grid;
        Preview();
    }

    private RecipeFile? Parse()
    {
        try { return RecipeJson.Parse(_json.Text ?? ""); }
        catch (Exception e) when (e is CommandException or Core.Formats.FormatException2 or System.Text.Json.JsonException) { _msg.Text = e.Message; return null; }
    }

    private void Preview()
    {
        var r = Parse(); if (r == null) return;
        try
        {
            var p = _s.Project; RecipeEngine.Validate(r);
            var res = RecipeEngine.Run(r, p.Theme, p.Info.Style, null, null, r.Output.Kind == "terrain16" ? null : Math.Min(r.Output.Count ?? 1, 3), p.FindRecipe);
            var shown = res.Variants.Where(v => v.Colors.Any(c => c != null)).Take(4).ToList();
            if (shown.Count == 0) { _msg.Text = "The recipe draws nothing yet."; _img.Source = null; return; }
            int w = shown[0].W, h = shown[0].H, sw = w * shown.Count + (shown.Count - 1) * 2; var sheet = new byte[sw * h * 4];
            for (int k = 0; k < shown.Count; k++)
            {
                var v = shown[k];
                for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
                    if (v.Colors[y * w + x] is { } cid) { var c = p.Theme.Resolve(cid); int o = (y * sw + k * (w + 2) + x) * 4; sheet[o] = c.R; sheet[o + 1] = c.G; sheet[o + 2] = c.B; sheet[o + 3] = 255; }
            }
            int scale = Math.Max(1, Math.Min(480 / sw, 360 / h));
            _img.Source = EditorKit.ToBitmap(Previews.Render(sheet, sw, h, null, scale, false)); _msg.Text = string.Join("\n", res.Warnings.Take(3));
        }
        catch (CommandException e) { _msg.Text = e.Message; }
    }

    private void Save()
    {
        var r = Parse(); if (r == null) return;
        if (r.Id != _id) { _msg.Text = $"Keep the id '{_id}' (it is the recipe's name). To make another recipe use New > Recipe."; return; }
        try { _s.Execute(new SaveRecipeCommand(r, overwrite: true)); _msg.Text = "Saved."; Preview(); } catch (CommandException e) { _msg.Text = e.Message; }
    }

    private void CopyIntoProject()
    {
        var r = Parse(); if (r == null) return;
        int n = 1; string id = _id + "_copy"; while (_s.Project.Recipes.ContainsKey(id)) id = $"{_id}_copy{++n}";
        r.Id = id; try { _s.Execute(new SaveRecipeCommand(r)); _msg.Text = $"Copied as '{id}': find it under Recipes in the browser."; } catch (CommandException e) { _msg.Text = e.Message; }
    }

    private void Make()
    {
        var r = Parse(); if (r == null) return;
        try
        {
            var p = _s.Project; string into = _id; int n = 1; while (p.Documents.ContainsKey(into) || p.Documents.ContainsKey(into + "_1")) into = $"{_id}_{++n}";
            _s.Execute(new RunRecipeCommand(r, into)); _msg.Text = $"Made documents named '{into}'.";
        }
        catch (CommandException e) { _msg.Text = e.Message; }
    }
}

/// <summary>An imported image kept as it came. It is never changed; turn it into a sprite, tile, portrait or canvas to work from it.</summary>
public sealed class SourceEditorView : UserControl
{
    public SourceEditorView(ProjectSession s, string path, Action<AssetKind, string> convert)
    {
        var img = new Image { Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Left };
        try { img.Source = Bitmap.DecodeToWidth(new MemoryStream(s.Project.Assets[path]), 640); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException) { }
        var side = new StackPanel { Margin = new Thickness(12), Spacing = 6, Width = 280 };
        side.Children.Add(EditorKit.Wrap($"{path}\n{s.Project.Assets[path].Length / 1024} KB. Imported originals are never changed."));
        side.Children.Add(EditorKit.Heading("Convert this image into"));
        foreach (var k in new[] { AssetKind.Sprite, AssetKind.Tile, AssetKind.Portrait, AssetKind.Canvas })
        {
            var b = new Button { Content = "New " + AssetModel.Label(k).ToLowerInvariant() + "...", HorizontalAlignment = HorizontalAlignment.Stretch }; AssetKind kk = k;
            b.Click += (_, _) => convert(kk, path); side.Children.Add(b);
        }
        side.Children.Add(EditorKit.Wrap("This makes a blank asset with the image attached as a conversion layer and opens the Convert window."));
        var dock = new DockPanel(); dock.Children.Add(new ScrollViewer { Content = side, Width = 300 }.WithDock(Dock.Right));
        dock.Children.Add(new ScrollViewer { Content = EditorKit.Stage(img) });
        Content = dock;
    }
}

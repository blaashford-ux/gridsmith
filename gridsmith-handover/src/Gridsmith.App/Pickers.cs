using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Gridsmith.App;

/// <summary>One choice in a picker. Preview builds the picture or text shown on the right when the row is selected (built only when needed).</summary>
public sealed record PickItem(string Id, string Title, string? Detail = null, string? Group = null, Func<Control?>? Preview = null);

/// <summary>
/// The one way to choose something in Gridsmith: a modal window with a search box, the list of choices and a preview of the highlighted one.
/// Close returns the chosen id (single) or the list of chosen ids (multi); null when cancelled.
/// </summary>
public sealed class PickerDialog : Window
{
    private readonly IReadOnlyList<PickItem> _items;
    private readonly TextBox _filter = new() { PlaceholderText = "Search...", Margin = new Thickness(0, 0, 0, 6) };
    private readonly ListBox _list = new();
    private readonly ContentControl _preview = new();
    private readonly TextBlock _title = new() { FontWeight = FontWeight.Bold, FontSize = 15, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _detail = new() { TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
    private readonly TextBlock _count = new() { Opacity = 0.6, Margin = new Thickness(0, 6, 0, 0) };
    private readonly Button _ok = new() { Content = "Choose", IsEnabled = false };
    private readonly bool _multi; private readonly bool _allowNone;
    private List<PickItem> _shown = [];
    private readonly HashSet<string> _chosen = [];
    private bool _filling;

    public PickerDialog(string title, IReadOnlyList<PickItem> items, IEnumerable<string>? selected = null, bool multi = false, bool allowNone = false, string? hint = null)
    {
        _items = items; _multi = multi; _allowNone = allowNone;
        Title = title; Width = 820; Height = 560; MinWidth = 560; MinHeight = 380; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        foreach (var s in selected ?? []) _chosen.Add(s);
        _list.SelectionMode = multi ? SelectionMode.Multiple | SelectionMode.Toggle : SelectionMode.Single;
        _list.SelectionChanged += (_, _) => OnSelection();
        _list.DoubleTapped += (_, _) => { if (!_multi && _list.SelectedIndex >= 0) Accept(); };
        _filter.TextChanged += (_, _) => Fill();
        _filter.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Down && _list.ItemCount > 0) { _list.Focus(); if (_list.SelectedIndex < 0) _list.SelectedIndex = 0; e.Handled = true; }
            else if (e.Key == Key.Enter) { Accept(); e.Handled = true; }
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(null); e.Handled = true; } else if (e.Key == Key.Enter && e.Source is not TextBox) { Accept(); e.Handled = true; } };
        _ok.Click += (_, _) => Accept();
        var cancel = new Button { Content = "Cancel" }; cancel.Click += (_, _) => Close(null);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        if (allowNone) { var none = new Button { Content = "None" }; none.Click += (_, _) => Close(multi ? new List<string>() : (object)""); buttons.Children.Add(none); }
        if (multi) { var all = new Button { Content = "Select all shown" }; all.Click += (_, _) => { _filling = true; _list.SelectAll(); _filling = false; OnSelection(); }; buttons.Children.Add(all); }
        buttons.Children.Add(_ok); buttons.Children.Add(cancel);

        var left = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(_filter, Dock.Top); left.Children.Add(_filter);
        if (hint != null) { var h = new TextBlock { Text = hint, TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(0, 0, 0, 6) }; DockPanel.SetDock(h, Dock.Top); left.Children.Add(h); }
        DockPanel.SetDock(_count, Dock.Bottom); left.Children.Add(_count);
        left.Children.Add(_list);

        var right = new DockPanel { Margin = new Thickness(12) };
        var head = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 0, 8), Children = { _title, _detail } }; DockPanel.SetDock(head, Dock.Top); right.Children.Add(head);
        right.Children.Add(new ScrollViewer { Content = _preview, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("300,5,*") };
        grid.Children.Add(left); Grid.SetColumn(left, 0);
        var split = new GridSplitter { Width = 5, Background = new SolidColorBrush(Color.FromRgb(50, 50, 58)) }; grid.Children.Add(split); Grid.SetColumn(split, 1);
        grid.Children.Add(right); Grid.SetColumn(right, 2);
        var root = new DockPanel { Margin = new Thickness(0, 0, 12, 12) };
        DockPanel.SetDock(buttons, Dock.Bottom); root.Children.Add(buttons); root.Children.Add(grid);
        Content = root;
        Opened += (_, _) => { Fill(); _filter.Focus(); };
    }

    private void Fill()
    {
        string q = (_filter.Text ?? "").Trim();
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        _shown = _items.Where(i => words.All(w => i.Title.Contains(w, StringComparison.OrdinalIgnoreCase) || i.Id.Contains(w, StringComparison.OrdinalIgnoreCase) || (i.Detail?.Contains(w, StringComparison.OrdinalIgnoreCase) ?? false) || (i.Group?.Contains(w, StringComparison.OrdinalIgnoreCase) ?? false))).ToList();
        _filling = true;
        _list.ItemsSource = _shown.Select(Row).ToList();
        _list.SelectedItems?.Clear();
        for (int i = 0; i < _shown.Count; i++) if (_chosen.Contains(_shown[i].Id)) { if (_multi) _list.SelectedItems!.Add(_list.Items[i]); else _list.SelectedIndex = i; }
        _filling = false;
        _count.Text = _shown.Count == _items.Count ? $"{_items.Count} choice(s)" : $"{_shown.Count} of {_items.Count} match";
        OnSelection();
    }

    private static Control Row(PickItem i)
    {
        var sp = new StackPanel { Spacing = 1, Margin = new Thickness(2, 3) };
        sp.Children.Add(new TextBlock { Text = i.Title });
        string sub = string.Join("  ·  ", new[] { i.Group, i.Detail }.Where(x => !string.IsNullOrEmpty(x)));
        if (sub.Length > 0) sp.Children.Add(new TextBlock { Text = sub, Opacity = 0.55, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
        return sp;
    }

    private void OnSelection()
    {
        if (_filling) return;
        var picked = _list.SelectedItems?.Cast<object>().Select(o => _list.Items.IndexOf(o)).Where(i => i >= 0 && i < _shown.Count).Select(i => _shown[i]).ToList() ?? [];
        if (_multi) { foreach (var s in _shown) _chosen.Remove(s.Id); foreach (var p in picked) _chosen.Add(p.Id); }
        else { _chosen.Clear(); if (picked.Count > 0) _chosen.Add(picked[0].Id); }
        _ok.IsEnabled = _chosen.Count > 0;
        if (_multi) _ok.Content = _chosen.Count == 0 ? "Choose" : $"Choose {_chosen.Count}";
        var show = picked.Count > 0 ? picked[^1] : null;
        _title.Text = show?.Title ?? ""; _detail.Text = show == null ? "" : string.Join("\n", new[] { show.Group, show.Detail }.Where(x => !string.IsNullOrEmpty(x)));
        Control? pv = null;
        if (show?.Preview != null) { try { pv = show.Preview(); } catch (Exception e) when (e is not OutOfMemoryException) { pv = new TextBlock { Text = "No preview: " + e.Message, Opacity = 0.6, TextWrapping = TextWrapping.Wrap }; } }
        _preview.Content = pv ?? (show == null ? new TextBlock { Text = "Select something to see it here.", Opacity = 0.5 } : null);
    }

    private void Accept()
    {
        if (_chosen.Count == 0) return;
        var ordered = _items.Where(i => _chosen.Contains(i.Id)).Select(i => i.Id).ToList();
        Close(_multi ? ordered : (object)ordered[0]);
    }

    /// <summary>Chooses one item. Null when cancelled; "" when None was pressed (allowNone).</summary>
    public static async Task<string?> One(Control from, string title, IReadOnlyList<PickItem> items, string? current = null, bool allowNone = false, string? hint = null)
    {
        if (TopLevel.GetTopLevel(from) is not Window w) return null;
        return await new PickerDialog(title, items, current == null ? null : [current], false, allowNone, hint).ShowDialog<object?>(w) as string;
    }

    /// <summary>Chooses any number of items. Null when cancelled.</summary>
    public static async Task<List<string>?> Many(Control from, string title, IReadOnlyList<PickItem> items, IEnumerable<string>? current = null, string? hint = null)
    {
        if (TopLevel.GetTopLevel(from) is not Window w) return null;
        return await new PickerDialog(title, items, current, true, true, hint).ShowDialog<object?>(w) as List<string>;
    }
}

/// <summary>
/// A button that shows the current choice and opens the picker window when clicked. It stands in for a drop-down everywhere in the app, so every choice
/// has search and a preview. Set Items (with previews) or ItemsSource (plain names); read and set SelectedItem / SelectedIndex.
/// </summary>
public sealed class PickerButton : Button
{
    private IReadOnlyList<PickItem> _items = [];
    private string? _selected;
    private readonly TextBlock _text = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    public string Heading { get; set; } = "Choose";
    public string? Hint { get; set; }
    public string Placeholder { get; set; } = "(none)";
    /// <summary>Lets the person pick "none" (SelectedItem becomes null).</summary>
    public bool AllowNone { get; set; }
    /// <summary>Builds the preview for a plain-name item (when ItemsSource is used).</summary>
    public Func<string, Control?>? PreviewFor { get; set; }
    public Func<string, string?>? DetailFor { get; set; }
    public event EventHandler? SelectionChanged;

    public PickerButton()
    {
        HorizontalContentAlignment = HorizontalAlignment.Left;
        Content = new DockPanel { Children = { new TextBlock { Text = "▾", Opacity = 0.6, Margin = new Thickness(8, 0, 0, 0) }.WithDock(Dock.Right), _text } };
        Click += async (_, _) => await Open();
        Refresh();
    }

    public IReadOnlyList<PickItem> Items
    {
        get => _items;
        set { _items = value; if (_selected != null && !_items.Any(i => i.Id == _selected)) _selected = null; Refresh(); }
    }

    public IEnumerable<string> ItemsSource
    {
        set => Items = value.Select(v => new PickItem(v, v, DetailFor?.Invoke(v), null, PreviewFor == null ? null : () => PreviewFor(v))).ToList();
    }

    public object? SelectedItem
    {
        get => _selected;
        set { string? v = value as string; if (v != null && !_items.Any(i => i.Id == v)) v = null; Set(v); }
    }

    public string? SelectedId => _selected;

    public int SelectedIndex
    {
        get => _selected == null ? -1 : _items.ToList().FindIndex(i => i.Id == _selected);
        set => Set(value >= 0 && value < _items.Count ? _items[value].Id : null);
    }

    private void Set(string? id)
    {
        if (id == _selected) { Refresh(); return; }
        _selected = id; Refresh(); SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Refresh()
    {
        var it = _items.FirstOrDefault(i => i.Id == _selected);
        _text.Text = it?.Title ?? Placeholder; _text.Opacity = it == null ? 0.55 : 1;
        IsEnabled = _items.Count > 0 || AllowNone;
    }

    private async Task Open()
    {
        if (_items.Count == 0) return;
        var r = await PickerDialog.One(this, Heading, _items, _selected, AllowNone, Hint);
        if (r == null) return;
        Set(r.Length == 0 ? null : r);
    }
}

/// <summary>Ready-made previews.</summary>
internal static class PickPreview
{
    public static Control Text(string t) => new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 };

    /// <summary>A PNG shown whole, enlarged with hard pixel edges so it fits about 460x360 (never blurred).</summary>
    public static Control Png(byte[] png, int maxW = 460, int maxH = 360)
    {
        var bmp = new Bitmap(new MemoryStream(png));
        double sc = Math.Max(1, Math.Floor(Math.Min(maxW / (double)bmp.PixelSize.Width, maxH / (double)bmp.PixelSize.Height)));
        if (bmp.PixelSize.Width > maxW || bmp.PixelSize.Height > maxH) sc = Math.Min(maxW / (double)bmp.PixelSize.Width, maxH / (double)bmp.PixelSize.Height);
        var img = new Image { Source = bmp, Width = bmp.PixelSize.Width * sc, Height = bmp.PixelSize.Height * sc, Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Left };
        RenderOptions.SetBitmapInterpolationMode(img, BitmapInterpolationMode.None);
        return new Border { Background = new SolidColorBrush(Color.FromRgb(36, 36, 42)), Padding = new Thickness(10), Child = img, HorizontalAlignment = HorizontalAlignment.Left };
    }

    public static Control Stack(params Control?[] parts)
    {
        var sp = new StackPanel { Spacing = 8 }; foreach (var p in parts) if (p != null) sp.Children.Add(p); return sp;
    }

    public static Control Swatches(IEnumerable<(string Id, string Hex)> colors, int size = 22)
    {
        var wp = new WrapPanel { Orientation = Orientation.Horizontal, MaxWidth = 460 };
        foreach (var (id, hex) in colors)
        {
            var c = Gridsmith.Core.Util.Rgb.FromHex(hex); var b = new Border { Width = size, Height = size, Margin = new Thickness(1), Background = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)) };
            ToolTip.SetTip(b, $"{id} {hex}"); wp.Children.Add(b);
        }
        return wp;
    }
}

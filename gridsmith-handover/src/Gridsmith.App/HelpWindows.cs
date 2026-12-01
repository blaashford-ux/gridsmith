using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Gridsmith.Core.Settings;

namespace Gridsmith.App;

/// <summary>Version, what is yours, and the third-party notices.</summary>
public sealed class AboutWindow : Window
{
    public AboutWindow()
    {
        Title = "About Gridsmith"; Width = 720; Height = 600; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        string version = typeof(AboutWindow).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
        var text = new TextBox { Text = HelpTopics.Notices, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas, monospace"), AcceptsReturn = true };
        var head = new StackPanel { Margin = new Thickness(16, 12), Spacing = 4 };
        head.Children.Add(new TextBlock { Text = "Gridsmith " + version, FontSize = 22, FontWeight = FontWeight.Bold });
        head.Children.Add(new TextBlock { Text = "A studio for 16-bit sprites, tilesets, maps, characters and portraits, driven by mouse and by Claude. Works fully offline.", TextWrapping = TextWrapping.Wrap });
        head.Children.Add(new TextBlock { Text = "What you make with Gridsmith is yours to use, including commercially.", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        var dock = new DockPanel();
        DockPanel.SetDock(head, Dock.Top); dock.Children.Add(head); dock.Children.Add(text);
        Content = dock;
    }
}

/// <summary>Change any keyboard shortcut. Click a box and press the keys; a key another command uses is refused unless you take it over.</summary>
public sealed class ShortcutsWindow : Window
{
    private readonly Shortcuts _shortcuts;
    private readonly StackPanel _rows = new() { Spacing = 4, Margin = new Thickness(12) };
    private readonly TextBlock _message = new() { Margin = new Thickness(12, 4), TextWrapping = TextWrapping.Wrap };
    private (string Id, string Gesture)? _pending;
    public bool Saved { get; private set; }

    public ShortcutsWindow(Shortcuts shortcuts)
    {
        _shortcuts = shortcuts; Title = "Keyboard shortcuts"; Width = 560; Height = 600; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var save = new Button { Content = "Save" }; save.Click += (_, _) => { try { _shortcuts.Save(); Saved = true; Close(); } catch (Exception e) { _message.Text = "Could not save: " + e.Message; } };
        var resetAll = new Button { Content = "Reset all" }; resetAll.Click += (_, _) => { _shortcuts.ResetAll(); Fill(); _message.Text = "Every shortcut is back to its default."; };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(12), Children = { save, resetAll } };
        var dock = new DockPanel();
        DockPanel.SetDock(buttons, Dock.Bottom); DockPanel.SetDock(_message, Dock.Bottom); dock.Children.Add(buttons); dock.Children.Add(_message);
        dock.Children.Add(new ScrollViewer { Content = _rows });
        Content = dock; Fill();
    }

    public static string? GestureOf(KeyEventArgs e)
    {
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.None) return null;
        string key = e.Key switch { >= Key.D0 and <= Key.D9 => ((int)e.Key - (int)Key.D0).ToString(), _ => e.Key.ToString() };
        var parts = new List<string>(); if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl"); if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt"); if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        parts.Add(key);
        try { return Shortcuts.Normalize(string.Join("+", parts)); } catch (FormatException) { return null; }
    }

    private void Fill()
    {
        _rows.Children.Clear();
        foreach (var c in Shortcuts.Commands)
        {
            var box = new TextBox { Text = _shortcuts.Gesture(c.Id) ?? "(none)", IsReadOnly = true, Width = 170 };
            var cmd = c;
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { _message.Text = "Cancelled."; e.Handled = true; return; }
                if (e.Key is Key.Back or Key.Delete && e.KeyModifiers == KeyModifiers.None) { _shortcuts.Set(cmd.Id, null); box.Text = "(none)"; _message.Text = $"{cmd.Label} has no shortcut."; e.Handled = true; return; }
                var g = GestureOf(e); if (g == null) return; e.Handled = true;
                try
                {
                    bool take = _pending == (cmd.Id, g); _shortcuts.Set(cmd.Id, g, take); _pending = null; box.Text = g; _message.Text = take ? $"{cmd.Label}: {g} (taken over)." : $"{cmd.Label}: {g}";
                    if (take) Fill();
                }
                catch (InvalidOperationException ex) { _pending = (cmd.Id, g); _message.Text = ex.Message + " Press the same keys again to take it over, or choose another."; }
            };
            var reset = new Button { Content = "Default" }; reset.Click += (_, _) => { _shortcuts.Reset(cmd.Id); box.Text = _shortcuts.Gesture(cmd.Id) ?? "(none)"; _message.Text = $"{cmd.Label} is back to {box.Text}."; };
            _rows.Children.Add(new DockPanel { LastChildFill = false, Children = { new TextBlock { Text = c.Label, Width = 240, VerticalAlignment = VerticalAlignment.Center }, box, reset } });
        }
    }
}

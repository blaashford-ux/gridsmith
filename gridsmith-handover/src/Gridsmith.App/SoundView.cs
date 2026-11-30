using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Gridsmith.Core.Audio;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

/// <summary>Plays rendered sounds through the system's own player (System.Media.SoundPlayer: play, stop, loop). One sound at a time.</summary>
internal static class SoundPlayback
{
    private static System.Media.SoundPlayer? _player;
    public static event Action? Stopped;

    public static void Play(float[] samples, int rate, bool loop)
    {
        Stop();
        try
        {
            var ms = new MemoryStream(Wav.Write(samples, rate)); _player = new System.Media.SoundPlayer(ms);
            if (loop) _player.PlayLooping(); else _player.Play();
        }
        catch (Exception e) when (e is PlatformNotSupportedException or InvalidOperationException or IOException or TypeInitializationException) { _player = null; }
    }

    public static void Stop()
    {
        try { _player?.Stop(); _player?.Dispose(); } catch (Exception e) when (e is InvalidOperationException or ObjectDisposedException) { }
        _player = null; Stopped?.Invoke();
    }
}

/// <summary>
/// A sound: its parameters as sliders, a picture of the result (waveform and spectrogram), numbers about it, and Play. Changes render in the background.
/// Built-in sounds are read-only: tweak them and listen, then Copy into project to keep the result.
/// </summary>
public sealed class SoundEditorView : UserControl
{
    private readonly ProjectSession _s; private readonly string _id; private readonly bool _builtIn;
    private SoundFile _work;
    private int _variant; private long _gen; private SoundRender? _render;
    private readonly Image _img = new() { Stretch = Avalonia.Media.Stretch.None, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _info = EditorKit.Wrap(); private readonly TextBlock _problems = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };
    private readonly TextBlock _msg = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };
    private readonly StackPanel _params = new() { Spacing = 6 };
    private readonly TextBox _json = new() { AcceptsReturn = true, FontFamily = new FontFamily("Consolas, monospace"), MinHeight = 240, TextWrapping = TextWrapping.NoWrap };
    private readonly NumericUpDown _variantBox = new() { Value = 1, Minimum = 1, Maximum = 1, Increment = 1, FormatString = "0", Width = 90 };
    private readonly NumericUpDown _seed = new() { Minimum = 0, Maximum = 999999, Increment = 1, FormatString = "0", Width = 120 };
    private readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Button _save = new() { Content = "Save" };
    private bool _loading;

    public SoundEditorView(ProjectSession s, string id)
    {
        _s = s; _id = id; _builtIn = !s.Project.Sounds.ContainsKey(id);
        _work = SoundJson.Clone(s.Project.FindSound(id)!);
        _debounce.Tick += (_, _) => { _debounce.Stop(); RenderNow(); };

        var play = new Button { Content = "▶ Play" }; play.Click += (_, _) => PlayNow(false);
        var loop = new Button { Content = "⟲ Play loop", IsVisible = _work.Output.Kind is "loop" or "ambience" }; loop.Click += (_, _) => PlayNow(true);
        var stop = new Button { Content = "■ Stop" }; stop.Click += (_, _) => SoundPlayback.Stop();
        var dice = new Button { Content = "🎲 New roll" }; dice.Click += (_, _) => { _seed.Value = Random.Shared.Next(1, 999999); };
        _save.IsEnabled = !_builtIn; _save.Click += (_, _) => Save();
        var copy = new Button { Content = "Copy into project", IsVisible = _builtIn }; copy.Click += (_, _) => CopyIntoProject();
        var bar = new WrapPanel { Margin = new Thickness(8) };
        foreach (var b in new Control[] { play, loop, stop, dice, _save, copy }) { b.Margin = new Thickness(0, 0, 6, 6); bar.Children.Add(b); }

        _seed.Value = _work.Seed; _seed.ValueChanged += (_, _) => { if (_loading) return; _work.Seed = (long)(_seed.Value ?? 0); Changed(); };
        _variantBox.Maximum = SoundEngine.VariantCount(_work); _variantBox.ValueChanged += (_, _) => { if (_loading) return; _variant = (int)((_variantBox.Value ?? 1) - 1); Changed(); };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(8, 0, 8, 8) };
        row.Children.Add(new TextBlock { Text = "Seed", VerticalAlignment = VerticalAlignment.Center }); row.Children.Add(_seed);
        row.Children.Add(new TextBlock { Text = "Take", VerticalAlignment = VerticalAlignment.Center, IsVisible = SoundEngine.VariantCount(_work) > 1 }); _variantBox.IsVisible = SoundEngine.VariantCount(_work) > 1; row.Children.Add(_variantBox);

        var apply = new Button { Content = "Apply JSON" }; apply.Click += (_, _) => ApplyJson();
        var left = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); DockPanel.SetDock(row, Dock.Top); left.Children.Add(bar); left.Children.Add(row);
        var leftBody = new StackPanel { Margin = new Thickness(8), Spacing = 6 };
        leftBody.Children.Add(EditorKit.Heading(_builtIn ? "Built-in sound (read-only; copy it into the project to keep changes)" : "Project sound"));
        leftBody.Children.Add(EditorKit.Wrap(_work.Name ?? _id)); leftBody.Children.Add(_params);
        leftBody.Children.Add(EditorKit.Heading("Recipe (advanced)")); leftBody.Children.Add(_json); leftBody.Children.Add(apply); leftBody.Children.Add(_msg);
        left.Children.Add(new ScrollViewer { Content = leftBody });

        var right = new StackPanel { Margin = new Thickness(12), Spacing = 8 };
        right.Children.Add(EditorKit.Heading("What it looks like (the user is the judge of how it sounds)"));
        right.Children.Add(EditorKit.Stage(_img)); right.Children.Add(_info); right.Children.Add(_problems);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,5,*") };
        grid.Children.Add(left); Grid.SetColumn(left, 0);
        var split = new GridSplitter { Width = 5 }; grid.Children.Add(split); Grid.SetColumn(split, 1);
        var sv = new ScrollViewer { Content = right }; grid.Children.Add(sv); Grid.SetColumn(sv, 2);
        Content = grid;
        DetachedFromVisualTree += (_, _) => SoundPlayback.Stop();
        Rebuild();
    }

    /// <summary>Rebuilds the sliders and the JSON from the working copy, then renders.</summary>
    private void Rebuild()
    {
        _loading = true;
        _params.Children.Clear();
        foreach (var (name, def) in _work.Params ?? [])
        {
            string label = def.Label ?? name; var key = name;
            switch (def.Type)
            {
                case "number" or "int":
                {
                    bool isInt = def.Type == "int"; double cur = def.Default?.GetValue<double>() ?? 0, min = def.Min ?? Math.Min(0, cur * 2), max = def.Max ?? Math.Max(1, cur * 2);
                    var val = new TextBlock { Text = Fmt(cur, isInt), Width = 70, TextAlignment = TextAlignment.Right };
                    var sl = new Slider { Minimum = min, Maximum = max, Value = cur, MinWidth = 160, HorizontalAlignment = HorizontalAlignment.Stretch };
                    sl.PropertyChanged += (_, e) =>
                    {
                        if (e.Property != Avalonia.Controls.Primitives.RangeBase.ValueProperty || _loading) return;
                        double v = isInt ? Math.Round(sl.Value) : Math.Round(sl.Value, 3); val.Text = Fmt(v, isInt);
                        _work.Params![key].Default = JsonValue.Create(v); Changed();
                    };
                    var line = new DockPanel(); DockPanel.SetDock(val, Dock.Right); line.Children.Add(val); line.Children.Add(sl);
                    _params.Children.Add(new TextBlock { Text = label, Opacity = 0.8 }); _params.Children.Add(line); break;
                }
                case "enum":
                {
                    var pick = new PickerButton { Heading = label, MinWidth = 160, HorizontalAlignment = HorizontalAlignment.Left }; pick.ItemsSource = def.Values ?? []; pick.SelectedItem = def.Default?.GetValue<string>();
                    pick.SelectionChanged += (_, _) => { if (_loading || pick.SelectedId == null) return; _work.Params![key].Default = JsonValue.Create(pick.SelectedId); Changed(); };
                    _params.Children.Add(new TextBlock { Text = label, Opacity = 0.8 }); _params.Children.Add(pick); break;
                }
                case "bool":
                {
                    var cb = new CheckBox { Content = label, IsChecked = def.Default?.GetValue<bool>() ?? false };
                    cb.IsCheckedChanged += (_, _) => { if (_loading) return; _work.Params![key].Default = JsonValue.Create(cb.IsChecked == true); Changed(); };
                    _params.Children.Add(cb); break;
                }
            }
        }
        _json.Text = System.Text.Encoding.UTF8.GetString(SoundJson.ToBytes(_work));
        _seed.Value = _work.Seed; _variantBox.Maximum = SoundEngine.VariantCount(_work); _loading = false;
        RenderNow();
    }

    private static string Fmt(double v, bool isInt) => isInt ? ((int)v).ToString() : v.ToString("0.###");

    private void Changed() { _debounce.Stop(); _debounce.Start(); _json.Text = System.Text.Encoding.UTF8.GetString(SoundJson.ToBytes(_work)); }

    private void RenderNow()
    {
        long gen = ++_gen; var work = SoundJson.Clone(_work); int variant = Math.Min(_variant, SoundEngine.VariantCount(work) - 1); var style = _s.Project.SoundStyle; var find = _s.Project.FindSound;
        _info.Text = "Rendering..."; _msg.Text = "";
        Task.Run(() =>
        {
            try
            {
                var r = SoundEngine.Render(work, style, null, null, variant, find); var m = SoundAnalysis.Analyze(r.Samples, r.Rate, r.Looped);
                return (R: r, M: m, P: SoundChecks.Check(work, m), Png: SoundImages.Sheet(r.Samples, r.Rate), Err: (string?)null);
            }
            catch (CommandException e) { return (R: (SoundRender?)null, M: (SoundMeasures?)null, P: new List<SoundProblem>(), Png: (byte[]?)null, Err: e.Message); }
        }).ContinueWith(t => Dispatcher.UIThread.Post(() =>
        {
            if (gen != _gen) return;
            var (r, m, p, png, err) = t.Result;
            if (err != null || r == null) { _msg.Text = err ?? "Could not render."; _info.Text = ""; return; }
            _render = r; _img.Source = EditorKit.ToBitmap(png!);
            _info.Text = $"{m!.Seconds:0.00} s · peak {m.PeakDb:0.0} dB · RMS {m.RmsDb:0.0} dB · brightness {m.CentroidHz:0} Hz · {m.Onsets.Count} onsets · {r.Rate} Hz" + (m.Looped ? $" · loop seam {m.SeamRatio:0.0}" : "");
            _problems.Text = p.Count == 0 ? "" : string.Join("\n", p.Select(x => "• " + x.Detail));
        }));
    }

    private void PlayNow(bool loop)
    {
        if (_render == null) { _msg.Text = "Nothing rendered yet."; return; }
        SoundPlayback.Play(_render.Samples, _render.Rate, loop);
    }

    private void ApplyJson()
    {
        try { var f = SoundJson.Parse(_json.Text ?? ""); SoundEngine.Validate(f); if (f.Id != _id) { _msg.Text = $"Keep the id '{_id}' (it is the sound's name)."; return; } _work = f; Rebuild(); }
        catch (Exception e) when (e is CommandException or Core.Formats.FormatException2 or System.Text.Json.JsonException) { _msg.Text = e.Message; }
    }

    private void Save()
    {
        try { _s.Execute(new SaveSoundCommand(SoundJson.Clone(_work), overwrite: true)); _msg.Text = ""; _info.Text += " · saved"; }
        catch (CommandException e) { _msg.Text = e.Message; }
    }

    private void CopyIntoProject()
    {
        int n = 1; string id = _id + "_copy"; while (_s.Project.Sounds.ContainsKey(id)) id = $"{_id}_copy{++n}";
        var copy = SoundJson.Clone(_work); copy.Id = id;
        try { _s.Execute(new SaveSoundCommand(copy)); _msg.Text = $"Copied as '{id}': find it under Sounds in the browser."; } catch (CommandException e) { _msg.Text = e.Message; }
    }
}

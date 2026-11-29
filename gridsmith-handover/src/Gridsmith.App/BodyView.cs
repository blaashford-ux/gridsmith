using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

/// <summary>
/// A base body: its five drawn facings with the part each pixel belongs to, and the anchors (head, hand, back) that pieces hang from.
/// Your own bodies can be painted pixel by pixel, part by part, and have their anchors moved; the built-in ones are copied first.
/// </summary>
internal sealed class BodyEditorView : StudioView
{
    private static readonly string[] PartTints = ["#ff4040", "#40e060", "#4060ff", "#ffe040", "#ff40ff", "#40e0e0", "#ff9030", "#a070ff", "#c0c0c0", "#70a050"];
    private readonly string _id; private string _facing = "s"; private string _mode = "pixel"; private char _pixelChar = '.'; private char _partChar = '.'; private string _anchor = "head";
    private readonly PixelBoard _board = new() { MinHeight = 420, MinWidth = 300 };
    private readonly StackPanel _facingRow = new() { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(8, 6) };
    private readonly StackPanel _info = new() { Spacing = 4 };
    private readonly WrapPanel _palette = new();
    private readonly StackPanel _partList = new() { Spacing = 2 };
    private readonly ContentControl _eight = new();
    private readonly CheckBox _showParts = new() { Content = "Show the part map over the pixels", IsChecked = false };
    private readonly PickerButton _anchorPick = new() { Heading = "Which anchor?", MinWidth = 200 };
    private readonly TextBlock _hover = new() { Opacity = 0.7, Margin = new Thickness(8, 2) };
    private readonly Dictionary<(int X, int Y), (char Pixel, char? Part)> _pendingPx = new(); private readonly Dictionary<(int X, int Y), char> _pendingPart = new();
    private Body? _body; private Img? _img;

    public BodyEditorView(ProjectSession s, string id) : base(s)
    {
        _id = id;
        foreach (var f in Facing.Built)
        {
            string ff = f; var rb = new RadioButton { Content = f.ToUpperInvariant(), GroupName = "bodyfacing" + GetHashCode(), IsChecked = f == _facing };
            rb.IsCheckedChanged += (_, _) => { if (rb.IsChecked == true) { _facing = ff; Redraw(); } };
            _facingRow.Children.Add(rb);
        }
        _anchorPick.Items = AssetPreviews.Choices(("head", "Where hair, hats and faces hang from."), ("hand_near", "The hand nearest the camera: held items sit here."), ("back", "Where capes and backpacks hang from."), ("feet", "The ground contact point (also the body anchor)."));
        _anchorPick.SelectedItem = _anchor; _anchorPick.SelectionChanged += (_, _) => { _anchor = _anchorPick.SelectedItem as string ?? "head"; _board.InvalidateVisual(); };
        _showParts.IsCheckedChanged += (_, _) => _board.InvalidateVisual();
        _board.Cell = (x, y) =>
        {
            if (_pendingPx.TryGetValue((x, y), out var pp)) return pp.Pixel == '.' ? null : ColorOf(pp.Pixel);
            var c = _img?[x, y]; return c == null ? null : ImgView.Of(P, c);
        };
        _board.Overlay = (x, y) =>
        {
            if (_showParts.IsChecked != true && _mode != "part") return null;
            char part = _pendingPart.TryGetValue((x, y), out var pc) ? pc : _img?.PartAt(x, y) ?? '\0'; if (part == '\0' || part == '.') return null;
            if (_pendingPx.TryGetValue((x, y), out var pp) && pp.Pixel == '.') return null;
            if (_img?[x, y] == null && !_pendingPx.ContainsKey((x, y))) return null;
            int i = _body == null ? 0 : _body.File.Parts.Keys.ToList().IndexOf(part.ToString()); var c = Rgb.FromHex(PartTints[Math.Max(0, i) % PartTints.Length]); return Color.FromArgb(120, c.R, c.G, c.B);
        };
        _board.Marks = () => Anchors();
        _board.Hover += (x, y) => _hover.Text = $"({x}, {y})  part: {(_body?.PartName(_img?.PartAt(x, y) is { } k and not '\0' ? k : '.') ?? "")}";
        _board.Down += OnDown; _board.Drag += OnDrag; _board.Up += OnUp;

        var right = Panel(); right.Children.Add(_info);
        right.Children.Add(H("What a click does"));
        foreach (var (m, label, tip) in new[] { ("pixel", "Paint pixels", "Left click paints with the chosen colour; right click erases. A new pixel joins the nearest part."), ("part", "Paint parts", "Left click gives the pixel under it to the chosen part; right click picks the part under the cursor."), ("anchor", "Move anchors", "Click where the chosen anchor should be on this facing.") })
        {
            string mm = m; var rb = new RadioButton { Content = label, GroupName = "bodymode" + GetHashCode(), IsChecked = m == _mode }; ToolTip.SetTip(rb, tip);
            rb.IsCheckedChanged += (_, _) => { if (rb.IsChecked == true) { _mode = mm; _board.InvalidateVisual(); } }; right.Children.Add(rb);
        }
        right.Children.Add(H("Colours (this body's palette)")); right.Children.Add(_palette);
        right.Children.Add(H("Parts")); right.Children.Add(_partList);
        right.Children.Add(H("Anchor")); right.Children.Add(_anchorPick); right.Children.Add(_showParts);
        right.Children.Add(H("Body"));
        var acts = new WrapPanel();
        acts.Children.Add(Btn("Copy to a new body...", CopyBody, "Makes your own editable copy of this body."));
        acts.Children.Add(Btn("Replace from PNGs...", ReplaceFromPngs, "An 80x32 art PNG and a matching part-map PNG: five 16x32 cells, S SE E NE N."));
        acts.Children.Add(Btn("Delete", DeleteBody));
        right.Children.Add(acts); right.Children.Add(Msg);
        right.Children.Add(H("All eight facings, bare and with a weapon")); right.Children.Add(_eight);

        var left = new DockPanel(); DockPanel.SetDock(_facingRow, Dock.Top); DockPanel.SetDock(_hover, Dock.Bottom); left.Children.Add(_facingRow); left.Children.Add(_hover); left.Children.Add(_board);
        var dock = new DockPanel(); dock.Children.Add(Side(right).WithDock(Dock.Right)); dock.Children.Add(left); Content = dock;
        Refresh();
    }

    private Color ColorOf(char c) { try { return ImgView.Of(P, _body!.ColorOf(P.Theme, c)); } catch (CommandException) { return Colors.Magenta; } }

    private IEnumerable<(int X, int Y, Color Color, string? Label)> Anchors()
    {
        if (_body == null) yield break;
        foreach (var n in new[] { "head", "hand_near", "back", "feet" })
        {
            int[]? a = null; try { a = _body.AnchorOf(n, _facing); } catch (CommandException) { }
            if (a != null) yield return (a[0], a[1], n == _anchor ? Colors.Yellow : Colors.Cyan, n);
        }
    }

    protected override void Refresh()
    {
        _body = BodyLibrary.Find(P, _id); if (_body == null) return;
        _board.W = _body.W; _board.H = _body.H; Redraw(); _board.Fit();
        var probs = _body.Problems();
        _info.Children.Clear();
        _info.Children.Add(new TextBlock { Text = $"{_id}: {_body.W}x{_body.H}, drawn facings {string.Join(" ", _body.DrawnFacings.Select(f => f.ToUpperInvariant()))}. The other three (SW, W, NW) are mirrors of SE, E and NE.", TextWrapping = TextWrapping.Wrap });
        if (_body.ReadOnly) _info.Children.Add(new TextBlock { Text = "Built in: read-only. Use \"Copy to a new body\" to change one.", Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap });
        _info.Children.Add(new TextBlock { Text = probs.Count == 0 ? "No problems found." : $"{probs.Count} problem(s): {string.Join(" ", probs.Take(3))}", Foreground = probs.Count == 0 ? Brushes.LightGreen : Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap });
        var (chars, pieces) = BodyUsage.Of(P, _id); _info.Children.Add(new TextBlock { Text = $"Worn by {(chars.Count == 0 ? "no characters" : string.Join(", ", chars))}. Pieces made for it: {(pieces.Count == 0 ? "none" : string.Join(", ", pieces))}.", TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        _palette.Children.Clear();
        var erase = new Button { Content = "erase", Margin = new Thickness(0, 0, 4, 4), Background = _pixelChar == '.' ? new SolidColorBrush(Color.FromRgb(50, 90, 140)) : null }; erase.Click += (_, _) => { _pixelChar = '.'; Refresh(); }; _palette.Children.Add(erase);
        foreach (var (k, hex) in _body.File.Palette)
        {
            char ch = k[0]; var b = new Button { Width = 30, Height = 26, Margin = new Thickness(0, 0, 4, 4), Padding = new Thickness(0), Background = new SolidColorBrush(ColorOf(ch)), BorderBrush = ch == _pixelChar ? Brushes.White : Brushes.Transparent, BorderThickness = new Thickness(2) };
            ToolTip.SetTip(b, $"'{ch}' {(_body.File.Roles != null && _body.File.Roles.TryGetValue(k, out var role) ? role : hex)}"); b.Click += (_, _) => { _pixelChar = ch; _mode = "pixel"; Refresh(); }; _palette.Children.Add(b);
        }
        if (_pixelChar != '.' && !_body.File.Palette.ContainsKey(_pixelChar.ToString())) _pixelChar = _body.File.Palette.Keys.FirstOrDefault()?[0] ?? '.';
        _partList.Children.Clear(); int pi = 0;
        foreach (var (k, name) in _body.File.Parts)
        {
            char ch = k[0]; var c = Rgb.FromHex(PartTints[pi++ % PartTints.Length]);
            var b = new Button { Content = Lbl($"{name}  ({k})"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, BorderBrush = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)), BorderThickness = new Thickness(ch == _partChar ? 4 : 1, 0, 0, 0) };
            b.Click += (_, _) => { _partChar = ch; _mode = "part"; Refresh(); }; _partList.Children.Add(b);
        }
        var ch2 = new CharacterFile { Id = "body_preview", Body = _id, HasWeapon = true, Pieces = [] }; var items = new List<(string, Img)>();
        foreach (var f in Facing.All) { try { items.Add((f, CharacterRenderer.Render(P, ch2, f))); } catch (CommandException) { } }
        _eight.Content = items.Count == 0 ? null : ImgView.Of(P, items, 3, 4);
    }

    private void Redraw()
    {
        if (_body == null) return;
        try { _img = _body.Render(P.Theme, _facing); } catch (CommandException e) { Msg.Text = e.Message; _img = null; }
        _board.InvalidateVisual();
    }

    private bool Editable() { if (_body is { ReadOnly: false }) return true; Msg.Text = "This is a built-in body. Copy it to a new body first, then paint the copy."; return false; }

    private void OnDown(int x, int y, int button)
    {
        if (_body == null) return; _pendingPx.Clear(); _pendingPart.Clear();
        if (_mode == "part" && button == 1) { var k = _img?.PartAt(x, y) ?? '\0'; if (k != '\0') { _partChar = k; Refresh(); } return; }
        if (!Editable()) return;
        if (_mode == "anchor") { Run(new EditBodyCommand(_id, new BodyEdit(_facing, Anchors: new() { [_anchor] = [x, y] })), $"{_anchor} anchor set to ({x}, {y}) on {_facing.ToUpperInvariant()}."); return; }
        Stamp(x, y, button);
    }
    private void OnDrag(int x, int y) { if (_mode != "anchor" && (_pendingPx.Count > 0 || _pendingPart.Count > 0)) Stamp(x, y, _lastButton); }
    private int _lastButton;
    private void Stamp(int x, int y, int button)
    {
        _lastButton = button;
        if (_mode == "pixel") _pendingPx[(x, y)] = (button == 1 ? '.' : _pixelChar, null);
        else if (_mode == "part" && _img?[x, y] != null && _partChar != '.') _pendingPart[(x, y)] = _partChar;
        _board.InvalidateVisual();
    }
    private void OnUp()
    {
        if (_mode == "anchor") return;
        if (_pendingPx.Count > 0) { var px = _pendingPx.Select(kv => (kv.Key.X, kv.Key.Y, kv.Value.Pixel, kv.Value.Part)).ToList(); _pendingPx.Clear(); Run(new EditBodyCommand(_id, new BodyEdit(_facing, Pixels: px))); }
        else if (_pendingPart.Count > 0) { var pt = _pendingPart.Select(kv => (kv.Key.X, kv.Key.Y, kv.Value)).ToList(); _pendingPart.Clear(); Run(new EditBodyCommand(_id, new BodyEdit(_facing, Parts: pt))); }
    }

    private async void CopyBody()
    {
        if (Owner == null) return; string id = AssetModel.NewId(P, AssetKind.Body);
        var name = await new PromptDialog("Copy " + _id, "Name of the new body", id, "Make copy").ShowDialog<string?>(Owner); if (name == null) return;
        if (Run(new SaveBodyCommand(name, BodyLibrary.Copy(BodyLibrary.Get(P, _id), name)), $"Made '{name}'.")) OpenAsset?.Invoke(new(AssetKind.Body, name));
    }

    private async void ReplaceFromPngs()
    {
        if (Owner == null || !Editable()) return;
        var types = new[] { new FilePickerFileType("PNG") { Patterns = ["*.png"] } };
        var art = await Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Body art: 80x32 PNG (S SE E NE N)", FileTypeFilter = types }); if (art.Count == 0) return;
        var parts = await Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Part map: 80x32 PNG, one colour per part", FileTypeFilter = types }); if (parts.Count == 0) return;
        try
        {
            var file = BodyLibrary.Import(_id, File.ReadAllBytes(art[0].Path.LocalPath), File.ReadAllBytes(parts[0].Path.LocalPath), P.Theme);
            var (chars, pieces) = BodyUsage.Of(P, _id);
            string uses = chars.Count + pieces.Count == 0 ? "Nothing uses this body yet." : $"Characters rebuilt on it: {string.Join(", ", chars)}. Pieces that may need refitting if the head moved: {string.Join(", ", pieces)}.";
            if (!await new ConfirmDialog("Replace " + _id + "?", uses + " You can undo with Ctrl+Z.", "Replace", "Cancel").ShowDialog<bool>(Owner)) return;
            Run(new SaveBodyCommand(_id, file, replace: true), "Body replaced.");
        }
        catch (Exception e) when (e is CommandException or IOException or Core.Formats.FormatException2) { Msg.Text = e.Message; }
    }

    private async void DeleteBody()
    {
        if (Owner == null || !Editable()) return;
        if (!await new ConfirmDialog("Delete " + _id + "?", "This removes the body. Characters that still wear it stop this. You can undo with Ctrl+Z.", "Delete", "Keep").ShowDialog<bool>(Owner)) return;
        Run(new DeleteBodyCommand(_id));
    }
}

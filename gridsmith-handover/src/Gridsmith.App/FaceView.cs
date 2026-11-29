using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Export;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

/// <summary>
/// A character's portrait: stacked layers on a 96x96 canvas (back hair, body, outfit, face, hair, accessories) with a switch to try each expression.
/// Pick a piece to paint its portrait art over the bust; the portrait and the sprite share the piece's id, so a random character matches in both.
/// </summary>
internal sealed class FaceStudioView : StudioView
{
    private readonly string _id; private string _expression = "neutral"; private string _paintPiece = ""; private bool _back;
    private readonly ContentControl _big = new(); private readonly ContentControl _strip = new(); private readonly StackPanel _layers = new() { Spacing = 2 }; private readonly StackPanel _checks = new() { Spacing = 2 };
    private readonly StackPanel _expressions = new() { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(8, 6) };
    private readonly CanvasView _canvas = new() { MinHeight = 320, MinWidth = 320 }; private readonly Border _paintHost = new() { IsVisible = false };
    private readonly PickerButton _piece = new() { Heading = "Paint the portrait of which piece?", MinWidth = 200, Placeholder = "(choose a piece)" };
    private readonly HashSet<string> _hidden = [];
    private bool _fill;

    public FaceStudioView(ProjectSession s, string id) : base(s)
    {
        _id = id; _canvas.Session = s; _canvas.LayerId = "art"; _canvas.Frame = 0; _canvas.Underlay = Ghost; _canvas.Error += m => Msg.Text = m;
        foreach (var e in BustLibrary.Expressions)
        {
            string ee = e; var rb = new RadioButton { Content = e, GroupName = "face" + GetHashCode(), IsChecked = e == _expression };
            rb.IsCheckedChanged += (_, _) => { if (rb.IsChecked == true && !_fill) { _expression = ee; Redraw(); _canvas.Refresh(); } }; _expressions.Children.Add(rb);
        }
        _piece.SelectionChanged += (_, _) => { if (_fill) return; _paintPiece = _piece.SelectedItem as string ?? ""; _back = false; ShowPaint(); };
        var paint = new PaintPanel(s, _canvas);
        _paintHost.Child = new DockPanel { Children = { paint.WithDock(Dock.Left), _canvas } };

        var right = Panel(320); right.Children.Add(Msg);
        right.Children.Add(H("Layers (look only)")); right.Children.Add(_layers);
        right.Children.Add(H("Draw")); right.Children.Add(new TextBlock { Text = "Choose a piece to paint its portrait art over the bust. Skin, hair and cloth colours take the swatch in the exported portrait.", TextWrapping = TextWrapping.Wrap, Opacity = 0.8 }); right.Children.Add(_piece);
        var acts = new WrapPanel(); acts.Children.Add(Btn("Add portrait art to a piece...", AddArt, "Gives a piece a blank 96x96 portrait to paint.")); acts.Children.Add(Btn("Add a back layer", AddBack, "A second layer behind the shoulders, for long hair.")); acts.Children.Add(Btn("Back layer / front layer", () => { _back = !_back; ShowPaint(); }, "Switch which of the piece's two portrait layers you paint."));
        right.Children.Add(acts);
        right.Children.Add(H("Checks")); right.Children.Add(_checks);
        right.Children.Add(H("Export")); right.Children.Add(Btn("Export portraits...", Export, "Writes the expression sheet and the layer art for the game to a folder."));
        right.Children.Add(Btn("Make this the default expression", () => { var c = P.Characters[_id]; var n = TileJson.Clone(c); n.Expression = _expression; Run(new SaveCharacterCommand(n), $"Default expression: {_expression}."); }));

        var upper = new WrapPanel { Margin = new Thickness(8) }; _big.Margin = new Thickness(0, 0, 12, 12); upper.Children.Add(_big); upper.Children.Add(_strip);
        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        left.Children.Add(_expressions); Grid.SetRow(_expressions, 0);
        var sv = new ScrollViewer { Content = upper }; left.Children.Add(sv); Grid.SetRow(sv, 1);
        _paintHost.Height = 340; left.Children.Add(_paintHost); Grid.SetRow(_paintHost, 2);
        var dock = new DockPanel(); dock.Children.Add(Side(right, 320).WithDock(Dock.Right)); dock.Children.Add(left); Content = dock;
        Refresh(); _canvas.SizeChanged += (_, _) => { if (!_fitted && _canvas.Bounds.Width > 40) { _fitted = true; _canvas.FitToView(); } };
    }
    private bool _fitted;

    private CharacterFile? Ch => P.Characters.GetValueOrDefault(_id);
    private PieceFile? Piece => P.Pieces.GetValueOrDefault(_paintPiece);

    private (byte[] Rgba, int W, int H, int Ox, int Oy)? Ghost()
    {
        var c = Ch; if (c == null) return null;
        try { string bust = BustLibrary.BustFor(c.Body); var img = PortraitRender.Body(P, bust); img.Blit(PortraitRender.Expression(P, bust, _expression), 0, 0); return (img.ToRgba(P.Theme), img.W, img.H, 0, 0); }
        catch (CommandException) { return null; }
    }

    protected override void Refresh()
    {
        var c = Ch; if (c == null) return; _fill = true;
        var worn = c.Pieces.Where(P.Pieces.ContainsKey).Select(p => P.Pieces[p]).ToList();
        _piece.Items = worn.Select(x => new PickItem(x.Id, x.Id, x.Portrait?.Image != null ? "has portrait art" : "no portrait art yet", x.Slot, () => PortraitPreview(x))).ToList();
        if (_paintPiece.Length > 0 && !worn.Any(x => x.Id == _paintPiece)) _paintPiece = ""; _piece.SelectedItem = _paintPiece.Length == 0 ? null : _paintPiece;
        _fill = false; Redraw(); ShowPaint();
    }

    private Control? PortraitPreview(PieceFile x)
    {
        var img = PortraitRender.PieceArt(P, x, false); if (img == null) return PickPreview.Text("No portrait art yet: use \"Add portrait art to a piece\".");
        return PickPreview.Png(AssetPreviews.SheetPng(P, [("", img)], 3, 1));
    }

    private Img Compose(CharacterFile c, string expression, List<string>? warn = null)
    {
        var f = BustLibrary.File; var o = new Img(f.Size[0], f.Size[1]);
        foreach (var l in PortraitRender.Layers(P, c, expression, warn).Select((l, i) => (l, i)).OrderBy(t => t.l.Order).ThenBy(t => t.i)) if (!_hidden.Contains(l.l.Name)) o.Blit(l.l.Image, 0, 0);
        if (c.Swatches is { Count: > 0 }) for (int k = 0; k < o.C.Length; k++) if (o.C[k] != null) { var sh = o.ShadeAt(P.Theme, k % o.W, k / o.W); o.C[k] = Shade.Swap(P.Theme, o.C[k]!, c.Swatches, sh); }
        return o;
    }

    private void Redraw()
    {
        var c = Ch; if (c == null) return;
        try
        {
            var warn = new List<string>(); var main = Compose(c, _expression, warn);
            _big.Content = new Border { Padding = new Thickness(6), Background = new SolidColorBrush(Color.FromRgb(36, 36, 42)), Child = ImgView.Of(P, [("", main)], 4, 1) };
            _strip.Content = ImgView.Of(P, BustLibrary.Expressions.Select(e => (e, Compose(c, e))).ToList(), 1, 3);
            _layers.Children.Clear();
            foreach (var l in PortraitRender.Layers(P, c, _expression))
            {
                string n = l.Name; var cb = new CheckBox { Content = Lbl($"{l.Name}  ({l.Slot})"), IsChecked = !_hidden.Contains(n) };
                cb.IsCheckedChanged += (_, _) => { if (cb.IsChecked == true) _hidden.Remove(n); else _hidden.Add(n); Redraw(); }; _layers.Children.Add(cb);
            }
            _checks.Children.Clear(); var probs = PortraitChecks.Check(P, c);
            _checks.Children.Add(new TextBlock { Text = probs.Count == 0 && warn.Count == 0 ? "No problems found." : "Look at these:", Foreground = probs.Count == 0 && warn.Count == 0 ? Brushes.LightGreen : Brushes.Orange });
            foreach (var w in probs.Concat(warn).Distinct().Take(8)) _checks.Children.Add(new TextBlock { Text = w, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 });
        }
        catch (CommandException e) { Msg.Text = e.Message; }
    }

    private void ShowPaint()
    {
        var pc = Piece; string? doc = pc == null ? null : (_back ? pc.Portrait?.BackImage : pc.Portrait?.Image);
        if (pc != null && doc == null && _back) { Msg.Text = "This piece has no back layer yet."; _back = false; doc = pc.Portrait?.Image; }
        _paintHost.IsVisible = doc != null; _canvas.DocumentId = doc;
        if (pc != null && doc == null) Msg.Text = $"'{pc.Id}' has no portrait art yet. Use \"Add portrait art to a piece\".";
        _canvas.Refresh(); if (doc != null) _canvas.FitToView();
    }

    private async void AddArt()
    {
        var c = Ch; if (c == null) return;
        var items = AssetPreviews.Pieces(P, c.Body, x => x.Portrait?.Image == null);
        if (items.Count == 0) { Msg.Text = "Every piece already has portrait art, or there are no pieces yet."; return; }
        var pick = await PickerDialog.One(this, "Add portrait art to which piece?", items); if (pick == null) return;
        if (Run(new AddPiecePortraitCommand(pick), $"'{pick}' now has a blank portrait to paint.")) { _paintPiece = pick; _back = false; Refresh(); }
    }

    private void AddBack()
    {
        if (Piece == null) { Msg.Text = "Choose a piece first."; return; }
        if (Run(new AddPiecePortraitCommand(_paintPiece, true), "Added a back layer (behind the shoulders).")) { _back = true; ShowPaint(); }
    }

    private async void Export()
    {
        var c = Ch; if (c == null || Owner == null) return;
        var folder = await Owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Folder for the portrait sheets" }); if (folder.Count == 0) return;
        try
        {
            var assets = PortraitExport.Build(P, [c]); int n = 0; string root = folder[0].Path.LocalPath;
            foreach (var a in assets) foreach (var (path, bytes) in a.Files) { string full = Path.GetFullPath(Path.Combine(root, path)); if (!full.StartsWith(Path.GetFullPath(root))) continue; Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllBytes(full, bytes); n++; }
            Msg.Text = $"Wrote {n} files for {assets.Count} portrait asset(s) to {root}.";
        }
        catch (Exception e) when (e is CommandException or IOException or UnauthorizedAccessException) { Msg.Text = "Could not export: " + e.Message; }
    }
}

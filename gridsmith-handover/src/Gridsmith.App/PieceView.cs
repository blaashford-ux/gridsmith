using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

/// <summary>
/// An attachment piece (hair, tunic, sword...): draw each facing over a ghost of the body, place its anchor and grip, set its draw order, what it hides and its colour roles,
/// refit it to another body, and watch it on all eight facings as you work. Edits are saved as you make them.
/// </summary>
internal sealed class PieceEditorView : StudioView
{
    private readonly string _id; private string _key = "s";
    private readonly CanvasView _canvas = new() { MinHeight = 380, MinWidth = 320 };
    private readonly WrapPanel _tabs = new() { Margin = new Thickness(8, 6) };
    private readonly StackPanel _info = new() { Spacing = 4 }; private readonly StackPanel _facing = new() { Spacing = 4 }; private readonly StackPanel _grip = new() { Spacing = 4 };
    private readonly StackPanel _roles = new() { Spacing = 4 }; private readonly StackPanel _fits = new() { Spacing = 2 };
    private readonly ContentControl _strip = new(); private readonly TextBlock _warnings = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };
    private readonly PickerButton _ghost = new() { Heading = "Draw over which body?", MinWidth = 160 };
    private readonly TextBox _name = new() { Width = 200 };
    private readonly CheckBox _oneSided = new() { Content = "One-sided (draw or angle all eight facings; not just mirrored)" };
    private readonly TextBlock _hover = new() { Opacity = 0.7, Margin = new Thickness(8, 2) };
    private bool _fill;

    public PieceEditorView(ProjectSession s, string id) : base(s)
    {
        _id = id;
        _canvas.Session = s; _canvas.LayerId = "art"; _canvas.Frame = 0;
        _canvas.Underlay = Ghost; _canvas.Marks = Marks; _canvas.Hover += (x, y) => _hover.Text = $"({x}, {y})";
        _canvas.Error += m => Msg.Text = m; _canvas.ShowGrid = true;
        var paint = new PaintPanel(s, _canvas);
        _ghost.SelectionChanged += (_, _) => { if (!_fill) { _canvas.Refresh(); RefreshStrip(); } };
        _name.LostFocus += (_, _) => { if (!_fill && P.Pieces.TryGetValue(_id, out var pc) && (_name.Text ?? "") != (pc.Name ?? "")) Run(new EditPieceCommand(_id, new PieceEdit(Name: (_name.Text ?? "").Trim()))); };
        _oneSided.IsCheckedChanged += (_, _) => { if (!_fill) Run(new EditPieceCommand(_id, new PieceEdit(OneSided: _oneSided.IsChecked == true))); };
        _canvas.PointPicked += (x, y) =>
        {
            _canvas.PickPointMode = false;
            if (_pickWhat == "grip") Run(new EditPieceCommand(_id, new PieceEdit(GripPoint: [x, y])), $"Grip set to ({x}, {y}).");
            else Run(new SetPieceFacingCommand(_id, _key, [x, y], null), $"Anchor for {_key} set to ({x}, {y}).");
        };

        var right = Panel(340); right.Children.Add(_info);
        var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = "Name", VerticalAlignment = VerticalAlignment.Center }, _name } };
        right.Children.Add(nameRow); right.Children.Add(_oneSided);
        right.Children.Add(H("Made for these bodies")); right.Children.Add(Btn("Choose bodies...", ChooseBodies, "The bodies this art fits. Hair, hats and held items fit both built-in bodies."));
        right.Children.Add(H("This facing")); right.Children.Add(_facing);
        right.Children.Add(_grip);
        right.Children.Add(H("Hides")); right.Children.Add(Btn("Choose what it hides...", ChooseHides, "Slots whose art is hidden where this piece covers them (a hat flattening hair)."));
        right.Children.Add(H("Colour roles")); right.Children.Add(_roles);
        right.Children.Add(H("Fit to another body")); right.Children.Add(_fits);
        var acts = new WrapPanel(); acts.Children.Add(Btn("Delete piece", Delete)); right.Children.Add(acts);
        right.Children.Add(Msg);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(8, 0, 8, 4), Children = { new TextBlock { Text = "Ghost body (the body you draw over):", VerticalAlignment = VerticalAlignment.Center }, _ghost } };
        var top = new StackPanel { Children = { _tabs, row } };
        var strip = new Border { Child = _strip, BorderBrush = new SolidColorBrush(Color.FromRgb(60, 60, 70)), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(8), MinHeight = 120 };
        var left = new DockPanel();
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(strip, Dock.Bottom); DockPanel.SetDock(_hover, Dock.Bottom);
        var stripWrap = new StackPanel { Children = { _warnings, strip } }; DockPanel.SetDock(stripWrap, Dock.Bottom);
        left.Children.Add(top); left.Children.Add(stripWrap); left.Children.Add(_hover); left.Children.Add(_canvas);
        var dock = new DockPanel(); dock.Children.Add(Side(right, 340).WithDock(Dock.Right)); dock.Children.Add(paint.WithDock(Dock.Left)); dock.Children.Add(left); Content = dock;
        Refresh(); _canvas.SizeChanged += (_, _) => { if (!_fitted && _canvas.Bounds.Width > 40) { _fitted = true; _canvas.FitToView(); } };
    }
    private bool _fitted;

    /// <summary>Opens the tab of a facing or of one of its layers (for example "s.hide"), for the self-test.</summary>
    internal void SelectTab(string key) { _key = key; Refresh(); _canvas.FitToView(); }

    private string _pickWhat = "anchor";
    private PieceFile? Piece => P.Pieces.GetValueOrDefault(_id);
    private string BodyId => _ghost.SelectedItem as string ?? Piece?.Bodies?.FirstOrDefault() ?? "male";

    /// <summary>The document being painted for the chosen tab.</summary>
    private string? DocOf(PieceFile pc) => _key switch
    {
        "portrait" => pc.Portrait?.Image, "portrait.back" => pc.Portrait?.BackImage,
        _ => pc.Facings.TryGetValue(BaseKey, out var pf) ? (LayerOf == "back" ? pf.BackImage : LayerOf == "hide" ? pf.HideMask : pf.Image) : null,
    };
    /// <summary>The facing a tab belongs to ("s" for "s", "s.back" and "s.hide").</summary>
    private string BaseKey => _key.StartsWith("portrait") ? _key : _key.Split('.')[0];
    /// <summary>"back" or "hide" on a layer tab of a facing; null on the facing's own art and on the portrait tabs.</summary>
    private string? LayerOf => !_key.StartsWith("portrait") && _key.Contains('.') ? _key[(_key.IndexOf('.') + 1)..] : null;

    private (byte[] Rgba, int W, int H, int Ox, int Oy)? Ghost()
    {
        var pc = Piece; if (pc == null) return null;
        try
        {
            if (_key.StartsWith("portrait"))
            {
                var bust = BustLibrary.BustFor(BodyId); var img = PortraitRender.Body(P, bust); img.Blit(PortraitRender.Expression(P, bust, "neutral"), 0, 0);
                return (img.ToRgba(P.Theme), img.W, img.H, 0, 0);
            }
            var body = BodyLibrary.Get(P, BodyId); var bi = Directions.BodyFacing(body, P.Theme, BaseKey); var rgba = bi.ToRgba(P.Theme);
            if (pc.Kind == "fitted") { var (ox, oy) = CharacterRenderer.BodyOffset(P, body); return (rgba, bi.W, bi.H, ox, oy); }
            var pf = pc.Facings.GetValueOrDefault(BaseKey); var target = body.AnchorFor(Slots.AnchorName(pc.Slot), BaseKey);
            var pivot = LayerOf == "hide" ? pc.Grip?.Point ?? [0, 0] : pf?.Anchor ?? pc.Grip?.Point ?? [0, 0]; // a hide mask is placed by the grip (or the corner), not by the anchor if (target == null) return (rgba, bi.W, bi.H, 0, 0);
            return (rgba, bi.W, bi.H, pivot[0] - target[0], pivot[1] - target[1]);
        }
        catch (CommandException) { return null; }
    }

    private IEnumerable<(int X, int Y, Color Color)> Marks()
    {
        var pc = Piece; if (pc == null || _key.StartsWith("portrait")) yield break;
        if (LayerOf != "hide" && pc.Facings.TryGetValue(BaseKey, out var pf) && pf.Anchor != null) yield return (pf.Anchor[0], pf.Anchor[1], Colors.Yellow);
        if (pc.Grip != null && pc.Slot is "hand_near" or "hand_far") yield return (pc.Grip.Point[0], pc.Grip.Point[1], Colors.Cyan);
    }

    protected override void Refresh()
    {
        var pc = Piece; if (pc == null) return;
        _fill = true;
        // tabs
        var keys = Facing.All.Where(pc.Facings.ContainsKey).ToList(); if (pc.Portrait?.Image != null) keys.Add("portrait"); if (pc.Portrait?.BackImage != null) keys.Add("portrait.back");
        if (!keys.Contains(BaseKey) && !keys.Contains(_key)) _key = keys.FirstOrDefault() ?? "s";
        _tabs.Children.Clear();
        var shown = new List<string>();
        foreach (var k in keys) { shown.Add(k); if (!k.StartsWith("portrait") && pc.Facings.TryGetValue(k, out var lf)) { if (lf.BackImage != null) shown.Add(k + ".back"); if (lf.HideMask != null) shown.Add(k + ".hide"); } }
        if (!shown.Contains(_key)) _key = shown.FirstOrDefault() ?? "s";
        foreach (var k in shown) { string kk = k; var rb = new RadioButton { Content = k.StartsWith("portrait") ? k.Replace("portrait", "portrait ").Trim() : k.ToUpperInvariant().Replace(".BACK", " back").Replace(".HIDE", " hide"), GroupName = "piecetab" + GetHashCode(), IsChecked = k == _key }; rb.IsCheckedChanged += (_, _) => { if (rb.IsChecked == true && !_fill) { _key = kk; _canvas.DocumentId = DocOf(pc); Refresh(); _canvas.FitToView(); } }; _tabs.Children.Add(rb); }
        if (Facing.All.Any(f => !pc.Facings.ContainsKey(f))) _tabs.Children.Add(Btn("+ facing", AddFacing, "Draw another facing, blank or started from a copy of one you have."));
        _canvas.DocumentId = DocOf(pc);
        // bodies for the ghost
        var bodies = AssetPreviews.Bodies(P).Where(b => pc.Bodies == null || pc.Bodies.Contains(b.Id) || true).ToList(); var was = _ghost.SelectedItem as string;
        _ghost.Items = bodies; _ghost.SelectedItem = was != null && bodies.Any(b => b.Id == was) ? was : (pc.Bodies?.FirstOrDefault(b => bodies.Any(x => x.Id == b)) ?? "male");
        _info.Children.Clear();
        _info.Children.Add(new TextBlock { Text = $"{pc.Id}: {pc.Slot} piece, {pc.Kind}. " + (pc.Kind == "fitted" ? "Drawn on the whole body frame; each pixel moves with the body part under it." : "Drawn small; it hangs from one anchor point and follows it."), TextWrapping = TextWrapping.Wrap });
        var worn = P.Characters.Values.Where(c => c.Pieces.Contains(_id)).Select(c => c.Id).ToList(); _info.Children.Add(new TextBlock { Text = "Worn by: " + (worn.Count == 0 ? "nobody yet" : string.Join(", ", worn)), Opacity = 0.8 });
        _name.Text = pc.Name ?? ""; _oneSided.IsChecked = pc.IsOneSided;
        // this facing
        _facing.Children.Clear();
        if (_key.StartsWith("portrait")) _facing.Children.Add(new TextBlock { Text = "Portrait art is painted over the bust at 96x96. Pixels painted in skin, hair or cloth colours take the chosen swatch in the exported portrait.", TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        else if (LayerOf != null && pc.Facings.ContainsKey(BaseKey))
        {
            _facing.Children.Add(new TextBlock { Text = LayerOf == "back" ? $"Back layer of {BaseKey.ToUpperInvariant()}: drawn behind the body, placed like the facing's own art (for example hair that falls behind the shoulders)." : $"Hide mask of {BaseKey.ToUpperInvariant()}: every pixel painted here (any colour) is cut out of the slots this piece hides ({(pc.Hides is { Count: > 0 } ? string.Join(", ", pc.Hides) : "none chosen yet: use Choose what it hides")}). The mask is only used, never shown." + (pc.Kind == "rigid" ? " On a hanging piece the mask's top-left corner sits on the body's anchor (the ghost shows where it lands)." : ""), TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
            string layer = LayerOf, bk = BaseKey;
            _facing.Children.Add(Btn("Remove this layer", async () => { if (Owner == null || !await new ConfirmDialog($"Remove the {layer} layer of {bk.ToUpperInvariant()}?", "Its drawing is deleted. You can undo with Ctrl+Z.", "Remove", "Keep").ShowDialog<bool>(Owner)) return; _key = bk; Run(new SetPieceLayerCommand(_id, bk, layer, true), $"Removed the {layer} layer."); }));
        }
        else if (pc.Facings.TryGetValue(_key, out var pf))
        {
            foreach (var layer in SetPieceLayerCommand.Layers)
                if ((layer == "back" ? pf.BackImage : pf.HideMask) == null)
                {
                    string ly = layer, fk = _key;
                    _facing.Children.Add(Btn(layer == "back" ? "Add a back layer" : "Add a hide mask", () => { if (Run(new SetPieceLayerCommand(_id, fk, ly), $"Added a {ly} layer to {fk.ToUpperInvariant()}.")) { _key = fk + "." + ly; Refresh(); _canvas.FitToView(); } },
                        layer == "back" ? "A second drawing behind the body, for parts that fall behind it (hair behind the shoulders)." : "A mask: what you paint is cut out of the slots this piece hides (a hat flattening the hair under it)."));
                }
            if (pc.Kind == "rigid")
            {
                var ax = new NumericUpDown { Width = 140, Minimum = -64, Maximum = 256, FormatString = "0", Value = pf.Anchor?[0] ?? 0 }; var ay = new NumericUpDown { Width = 140, Minimum = -64, Maximum = 256, FormatString = "0", Value = pf.Anchor?[1] ?? 0 };
                void Set() { if (!_fill) Run(new SetPieceFacingCommand(_id, _key, [(int)(ax.Value ?? 0), (int)(ay.Value ?? 0)], null)); } ax.ValueChanged += (_, _) => Set(); ay.ValueChanged += (_, _) => Set();
                _facing.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = "Anchor x,y", VerticalAlignment = VerticalAlignment.Center }, ax, ay } });
                _facing.Children.Add(Btn("Place the anchor by clicking", () => { _pickWhat = "anchor"; _canvas.PickPointMode = true; Msg.Text = "Click the point of the art that sits on the body's anchor."; }, "The point of the art that sits on the body's head, hand or back anchor."));
            }
            var order = new NumericUpDown { Width = 140, Minimum = -50, Maximum = 50, FormatString = "0", Value = pf.Order ?? Slots.DefaultOrder(pc.Slot) };
            order.ValueChanged += (_, _) => { if (!_fill) Run(new SetPieceFacingCommand(_id, _key, null, (int)(order.Value ?? 0))); };
            _facing.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = "Draw order (below 0 is behind the body)", VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Width = 200 }, order } });
        }
        FillGrip(pc); FillRoles(pc); FillFits(pc);
        _fill = false; _canvas.Refresh(); RefreshStrip();
    }

    private void FillGrip(PieceFile pc)
    {
        _grip.Children.Clear(); if (pc.Slot is not ("hand_near" or "hand_far")) return;
        _grip.Children.Add(H("Grip (held item)"));
        var gx = new NumericUpDown { Width = 140, Minimum = -64, Maximum = 256, FormatString = "0", Value = pc.Grip?.Point[0] ?? 0 }; var gy = new NumericUpDown { Width = 140, Minimum = -64, Maximum = 256, FormatString = "0", Value = pc.Grip?.Point[1] ?? 0 };
        void Set() { if (!_fill) Run(new EditPieceCommand(_id, new PieceEdit(GripPoint: [(int)(gx.Value ?? 0), (int)(gy.Value ?? 0)]))); } gx.ValueChanged += (_, _) => Set(); gy.ValueChanged += (_, _) => Set();
        _grip.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = "Grip x,y", VerticalAlignment = VerticalAlignment.Center }, gx, gy } });
        _grip.Children.Add(Btn("Place the grip by clicking", () => { _pickWhat = "grip"; _canvas.PickPointMode = true; Msg.Text = "Click the point of the item the hand holds."; }));
        _grip.Children.Add(new TextBlock { Text = "Angle the item is turned to on each facing (degrees). Draw it once, then set these.", TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        var wp = new WrapPanel();
        foreach (var f in Facing.All)
        {
            string ff = f; var nud = new NumericUpDown { Width = 100, Minimum = -360, Maximum = 360, FormatString = "0", Value = (decimal)(pc.Grip?.Angles?.GetValueOrDefault(f) ?? 0), Margin = new Thickness(0, 0, 4, 4) };
            ToolTip.SetTip(nud, "Angle on " + f.ToUpperInvariant());
            nud.ValueChanged += (_, _) =>
            {
                if (_fill) return; var cur = Piece?.Grip?.Angles != null ? new Dictionary<string, double>(Piece.Grip.Angles) : new(); cur[ff] = (double)(nud.Value ?? 0);
                Run(new EditPieceCommand(_id, new PieceEdit(GripAngles: cur)));
            };
            wp.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Children = { new TextBlock { Text = f.ToUpperInvariant(), Width = 22, VerticalAlignment = VerticalAlignment.Center }, nud } });
        }
        _grip.Children.Add(wp);
    }

    private void FillRoles(PieceFile pc)
    {
        _roles.Children.Clear();
        foreach (var (name, role) in pc.Roles)
        {
            string rn = name;
            var swatch = new TextBox { Text = role.Swatch, Width = 90 }; var levels = new NumericUpDown { Value = role.Levels, Minimum = 1, Maximum = 8, Width = 130, FormatString = "0" };
            var cols = Btn(role.Colors == null || role.Colors.Count == 0 ? "colours..." : string.Join(" ", role.Colors.Take(3)) + (role.Colors.Count > 3 ? "..." : ""), () => ChooseRoleColours(rn), "The theme colours this role is painted in, dark to light.");
            var del = Btn("x", () => { var r = new Dictionary<string, PieceRole>(Piece!.Roles); r.Remove(rn); Run(new EditPieceCommand(_id, new PieceEdit(Roles: r))); });
            void Apply() { if (_fill) return; var r = new Dictionary<string, PieceRole>(Piece!.Roles); r[rn] = new PieceRole { Swatch = (swatch.Text ?? rn).Trim(), Levels = (int)(levels.Value ?? 1), Colors = role.Colors }; Run(new EditPieceCommand(_id, new PieceEdit(Roles: r))); }
            swatch.LostFocus += (_, _) => Apply(); levels.ValueChanged += (_, _) => Apply();
            _roles.Children.Add(new WrapPanel { Children = { new TextBlock { Text = name, Width = 56, VerticalAlignment = VerticalAlignment.Center }, swatch, levels, cols, del } });
        }
        _roles.Children.Add(Btn("+ role", AddRole, "A named group of colours (main, trim, metal) that can be swapped for another swatch."));
    }

    private void FillFits(PieceFile pc)
    {
        _fits.Children.Clear();
        if (pc.Kind != "fitted") { _fits.Children.Add(new TextBlock { Text = "Rigid pieces hang from an anchor and fit any body.", Opacity = 0.7, TextWrapping = TextWrapping.Wrap }); return; }
        foreach (var (b, docs) in pc.Fits ?? new()) _fits.Children.Add(new TextBlock { Text = $"Fitted to {b}: {string.Join(", ", docs.Keys)} (touch up in the documents {string.Join(", ", docs.Values)})", TextWrapping = TextWrapping.Wrap, Opacity = 0.8 });
        _fits.Children.Add(Btn("Fit to a body...", FitToBody, "Refits the art row by row to another body's outline."));
    }

    private void RefreshStrip()
    {
        var pc = Piece; if (pc == null) return;
        try
        {
            var ch = new CharacterFile { Id = "preview", Body = BodyId, HasWeapon = true, Pieces = [_id] }; var (fw, fh) = CharacterRenderer.FrameSize(P); var items = new List<(string, Img)>(); var warns = new List<string>();
            foreach (var f in Facing.All) { var comp = CharacterRenderer.Compose(P, ch, f); items.Add((f, comp.Flatten(fw, fh))); warns.AddRange(comp.Warnings); }
            _strip.Content = ImgView.Fit(P, items, 3, 4); _warnings.Text = string.Join("\n", warns.Distinct().Take(4));
        }
        catch (CommandException e) { _strip.Content = null; _warnings.Text = e.Message; }
    }

    // ----- dialogs -----

    private async void ChooseBodies()
    {
        var pc = Piece; if (pc == null) return;
        var picked = await PickerDialog.Many(this, "Bodies this piece is made for", AssetPreviews.Bodies(P), pc.Bodies ?? []); if (picked == null) return;
        if (picked.Count == 0) { Msg.Text = "A piece must be made for at least one body."; return; }
        Run(new EditPieceCommand(_id, new PieceEdit(Bodies: picked)));
    }

    private async void ChooseHides()
    {
        var pc = Piece; if (pc == null) return;
        var items = Slots.All.Where(sl => sl != pc.Slot).Select(sl => new PickItem(sl, sl, "Hides this slot's art wherever this piece covers it.", null, () => PickPreview.Text(sl + ": anything worn in this slot is cut away under this piece's art (draw the cut-out in the piece's hide mask)."))).ToList();
        var picked = await PickerDialog.Many(this, "What this piece hides", items, pc.Hides ?? []); if (picked == null) return;
        Run(new EditPieceCommand(_id, new PieceEdit(Hides: picked)));
    }

    private async void AddRole()
    {
        if (Owner == null) return;
        var name = await new PromptDialog("New colour role", "Role name (main, trim, metal...)", "trim", "Add").ShowDialog<string?>(Owner); if (name == null) return;
        var r = new Dictionary<string, PieceRole>(Piece!.Roles); r[name] = new PieceRole { Swatch = name, Levels = 1 }; Run(new EditPieceCommand(_id, new PieceEdit(Roles: r)));
    }

    private async void ChooseRoleColours(string role)
    {
        var pc = Piece; if (pc == null || !pc.Roles.TryGetValue(role, out var r)) return;
        var items = P.Theme.File.Colors.Select(c => new PickItem(c.Id, c.Id, c.Hex, null, () => PickPreview.Swatches([(c.Id, c.Hex)], 64))).ToList();
        var picked = await PickerDialog.Many(this, $"Colours of the '{role}' role", items, r.Colors ?? [], "Choose the colours this role is painted in. They are kept in the order of the theme, dark to light is up to you: re-pick them in order."); if (picked == null) return;
        var all = new Dictionary<string, PieceRole>(pc.Roles); all[role] = new PieceRole { Swatch = r.Swatch, Levels = r.Levels, Colors = picked }; Run(new EditPieceCommand(_id, new PieceEdit(Roles: all)));
    }

    private async void AddFacing()
    {
        var pc = Piece; if (pc == null) return;
        var missing = Facing.All.Where(f => !pc.Facings.ContainsKey(f)).Select(f => new PickItem(f, f.ToUpperInvariant(), Facing.IsMirrored(f) ? "Normally the mirror of " + Facing.Source(f).ToUpperInvariant() + "; draw it only for a one-sided piece." : "A facing you draw.", null, () => PickPreview.Text("A new, separate drawing of the piece on this facing."))).ToList();
        var f = await PickerDialog.One(this, "Add which facing?", missing); if (f == null) return;
        var copies = pc.Facings.Keys.Select(k => new PickItem(k, "Copy of " + k.ToUpperInvariant(), "Starts as a copy you then adjust.", null, () => P.Documents.ContainsKey(pc.Facings[k].Image) ? AssetPreviews.DocPreview(P, pc.Facings[k].Image) : null)).ToList();
        var from = await PickerDialog.One(this, "Start " + f.ToUpperInvariant() + " from", copies, pc.Facings.Keys.FirstOrDefault(), allowNone: true, hint: "Choose None for a blank drawing."); if (from == null) return;
        if (Run(new SetPieceFacingCommand(_id, f, null, null, from.Length == 0 ? null : from), $"Added {f.ToUpperInvariant()}.")) { _key = f; Refresh(); _canvas.FitToView(); }
    }

    private async void FitToBody()
    {
        var pick = await PickerDialog.One(this, "Refit to which body?", AssetPreviews.Bodies(P), null, hint: "The art is stretched or squeezed row by row so it spans the new body's outline the way it spanned the old one's."); if (pick == null) return;
        Run(new FitPieceCommand(_id, pick), $"Fitted to {pick}. Touch up any facing in its document.");
    }

    private async void Delete()
    {
        if (Owner == null) return;
        if (!await new ConfirmDialog("Delete " + _id + "?", "This removes the piece and its art. A piece that a character wears is refused. You can undo with Ctrl+Z.", "Delete", "Keep").ShowDialog<bool>(Owner)) return;
        Run(new DeletePieceCommand(_id));
    }
}

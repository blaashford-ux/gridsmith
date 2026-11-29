using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Export;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Tiles;
using Gridsmith.Core.Util;

namespace Gridsmith.App;

/// <summary>
/// A character: its body, the pieces it wears, swatches that swap its colours, and which animations it gets. Edits are saved as you make them.
/// You can also roll a random character from the project's generation rules, check it for problems, and export its layered sheets.
/// </summary>
internal sealed class CharacterEditorView : StudioView
{
    private readonly string _id;
    private readonly ContentControl _sheet = new(); private readonly StackPanel _info = new() { Spacing = 4 }; private readonly StackPanel _worn = new() { Spacing = 2 }; private readonly StackPanel _swatches = new() { Spacing = 4 };
    private readonly StackPanel _checks = new() { Spacing = 2, Margin = new Thickness(8) };
    private readonly PickerButton _kind = new() { Heading = "What kind of character?", MinWidth = 200 }; private readonly PickerButton _body = new() { Heading = "Which body?", MinWidth = 200 };
    private readonly PickerButton _expression = new() { Heading = "Default portrait expression", MinWidth = 200 };
    private readonly PickerButton _source = new() { Heading = "Creature art (a sprite document)", MinWidth = 200, AllowNone = true, Placeholder = "(none: use a body)" };
    private readonly PickerButton _bodyType = new() { Heading = "Creature body type", MinWidth = 200 };
    private readonly CheckBox _weapon = new() { Content = "Has weapon" };
    private readonly NumericUpDown _seed = new() { Value = 1, Minimum = 0, Maximum = 99999999, FormatString = "0", Width = 150 };
    private bool _fill;

    public CharacterEditorView(ProjectSession s, string id) : base(s)
    {
        _id = id;
        _kind.Items = AssetPreviews.Choices(("player", $"The hero. Field and battle animations ({Animations.TotalFrames("player")} frames)."), ("woman", $"A woman: field animations ({Animations.TotalFrames("woman")} frames)."), ("townsfolk", $"A townsperson: field animations ({Animations.TotalFrames("townsfolk")} frames)."), ("mob", $"A creature: move and battle animations ({Animations.TotalFrames("mob")} frames), drawn from its own sprite."));
        _kind.SelectionChanged += (_, _) => { if (!_fill && _kind.SelectedItem is string k) Edit(c => c.Kind = k); };
        _body.SelectionChanged += (_, _) => { if (!_fill && _body.SelectedItem is string b) Edit(c => c.Body = b); };
        _expression.Items = AssetPreviews.Choices(BustLibrary.Expressions.Select(e => (e, "The face the portrait shows by default.")).ToArray());
        _expression.SelectionChanged += (_, _) => { if (!_fill && _expression.SelectedItem is string e) Edit(c => c.Expression = e); };
        _source.SelectionChanged += (_, _) => { if (!_fill) Edit(c => c.Source = _source.SelectedItem as string); };
        _bodyType.Items = AssetPreviews.Choices(Rigging.BodyTypes.Select(t => (t, "Picks the parts and the motion templates for a creature.")).ToArray());
        _bodyType.SelectionChanged += (_, _) => { if (!_fill && _bodyType.SelectedItem is string t) Edit(c => c.BodyType = t); };
        _weapon.IsCheckedChanged += (_, _) => { if (!_fill) Edit(c => c.HasWeapon = _weapon.IsChecked == true); };

        var right = Panel(340); right.Children.Add(_info);
        right.Children.Add(H("Kind")); right.Children.Add(_kind);
        right.Children.Add(H("Body")); right.Children.Add(_body); right.Children.Add(_weapon);
        right.Children.Add(H("Creature (for mobs)")); right.Children.Add(_source); right.Children.Add(_bodyType);
        right.Children.Add(H("Wearing")); right.Children.Add(_worn);
        right.Children.Add(H("Swatches (swap a colour family)")); right.Children.Add(_swatches);
        right.Children.Add(H("Portrait expression")); right.Children.Add(_expression);
        right.Children.Add(H("Random"));
        var rnd = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = "Seed", VerticalAlignment = VerticalAlignment.Center }, _seed, Btn("Roll", Roll, "Replaces the body, pieces and swatches with what the generation rules make from this seed. The same seed always gives the same character."), Btn("Next seed", () => { _seed.Value = (_seed.Value ?? 0) + 1; Roll(); }) } };
        right.Children.Add(rnd); right.Children.Add(Btn("Generation rules...", EditRules, "Which bodies, pieces and swatches random characters pick from, and how often."));
        right.Children.Add(H("Go to"));
        var go = new WrapPanel(); go.Children.Add(Btn("Animations", () => OpenAsset?.Invoke(new(AssetKind.Animation, _id)))); go.Children.Add(Btn("Portrait", () => OpenAsset?.Invoke(new(AssetKind.Face, _id)))); go.Children.Add(Btn("Export layers...", ExportLayers, "Writes the layer sheets and data for the game to a folder you choose.")); go.Children.Add(Btn("Delete", Delete));
        right.Children.Add(go); right.Children.Add(Msg);

        var left = new DockPanel(); DockPanel.SetDock(_checks, Dock.Bottom); left.Children.Add(_checks); left.Children.Add(new ScrollViewer { Content = _sheet, Background = new SolidColorBrush(Color.FromRgb(36, 36, 42)) });
        var dock = new DockPanel(); dock.Children.Add(Side(right, 340).WithDock(Dock.Right)); dock.Children.Add(left); Content = dock;
        Refresh();
    }

    private CharacterFile? Ch => P.Characters.GetValueOrDefault(_id);

    private void Edit(Action<CharacterFile> change)
    {
        var c = Ch; if (c == null) return; var n = TileJson.Clone(c); change(n); Run(new SaveCharacterCommand(n));
    }

    protected override void Refresh()
    {
        var c = Ch; if (c == null) return; _fill = true;
        _kind.SelectedItem = c.Kind; _expression.SelectedItem = c.Expression ?? "neutral"; _weapon.IsChecked = c.HasWeapon; _bodyType.SelectedItem = c.BodyType;
        _body.Items = AssetPreviews.Bodies(P); _body.SelectedItem = c.Body; _body.IsEnabled = c.Source == null;
        _source.Items = AssetPreviews.Documents(P, d => d.Def.Kind == "sprite" && d.Id != _id && !d.Id.Contains('.')); _source.SelectedItem = c.Source; _source.IsVisible = _bodyType.IsVisible = c.Kind == "mob";
        _info.Children.Clear(); _info.Children.Add(new TextBlock { Text = $"{c.Id}: {c.Kind}, body {c.Source ?? c.Body}. Its eight facings are shown on the left.", TextWrapping = TextWrapping.Wrap });
        _worn.Children.Clear();
        foreach (var pid in c.Pieces)
        {
            string pp = pid; var pc = P.Pieces.GetValueOrDefault(pid);
            var row = new DockPanel(); var rm = Btn("x", () => Edit(x => x.Pieces.Remove(pp)), "Take it off"); DockPanel.SetDock(rm, Dock.Right); row.Children.Add(rm);
            var open = new Button { Content = Lbl($"{pid}  ({pc?.Slot ?? "missing"})"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left }; open.Click += (_, _) => OpenAsset?.Invoke(new(AssetKind.Piece, pp)); row.Children.Add(open);
            _worn.Children.Add(row);
        }
        _worn.Children.Add(Btn("+ Put on a piece...", AddPiece));
        _swatches.Children.Clear();
        foreach (var mat in new[] { "skin", "hair", "cloth" }.Where(m => P.Theme.File.Ramps.ContainsKey(m)))
        {
            string mm = mat; var pick = new PickerButton { Heading = $"Colours for {mat}", AllowNone = true, Placeholder = "(as drawn)", MinWidth = 180, Items = Ramps() };
            pick.SelectedItem = c.Swatches != null && c.Swatches.TryGetValue(mat, out var to) ? to : null;
            pick.SelectionChanged += (_, _) => { if (_fill) return; Edit(x => { var d = x.Swatches == null ? new Dictionary<string, string>() : new(x.Swatches); if (pick.SelectedItem is string r) d[mm] = r; else d.Remove(mm); x.Swatches = d.Count == 0 ? null : d; }); };
            _swatches.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = mat, Width = 50, VerticalAlignment = VerticalAlignment.Center }, pick } });
        }
        _seed.IsEnabled = c.Source == null;
        Redraw(c); _fill = false;
    }

    private List<PickItem> Ramps() => P.Theme.File.Ramps.Select(kv => new PickItem(kv.Key, kv.Key, kv.Value.Length + " colours", null, () => PickPreview.Swatches(kv.Value.Select(id => (id, P.Theme.Resolve(id).ToHex())), 36))).ToList();

    private void Redraw(CharacterFile c)
    {
        var items = new List<(string, Img)>(); var errors = new List<string>();
        foreach (var f in Facing.All) { try { items.Add((f, CharacterRenderer.Render(P, c, f))); } catch (CommandException e) { errors.Add(f.ToUpperInvariant() + ": " + e.Message); } }
        _sheet.Content = items.Count == 0 ? new TextBlock { Text = "Nothing to draw yet.", Margin = new Thickness(12) } : (Control)new Border { Padding = new Thickness(8), Child = ImgView.Fit(P, items, 3, 4) };
        _checks.Children.Clear();
        List<CharacterProblem> probs; try { probs = CharacterChecks.Check(P, c); } catch (CommandException e) { probs = [new("error", "", e.Message)]; }
        _checks.Children.Add(new TextBlock { Text = probs.Count == 0 && errors.Count == 0 ? "Checks: no problems found." : $"Checks: {probs.Count + errors.Count} thing(s) to look at", Foreground = probs.Count == 0 && errors.Count == 0 ? Brushes.LightGreen : Brushes.Orange, FontWeight = FontWeight.SemiBold });
        foreach (var e in errors.Take(3)) _checks.Children.Add(new TextBlock { Text = e, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.OrangeRed });
        foreach (var g in probs.GroupBy(p => (p.Check, p.Detail)).Take(8)) _checks.Children.Add(new TextBlock { Text = $"{g.Key.Check} ({string.Join(" ", g.Select(x => x.Facing.ToUpperInvariant()))}): {g.Key.Detail}", TextWrapping = TextWrapping.Wrap, Opacity = 0.85 });
    }

    private async void AddPiece()
    {
        var c = Ch; if (c == null) return;
        var items = AssetPreviews.Pieces(P, c.Body, x => !c.Pieces.Contains(x.Id));
        if (items.Count == 0) { Msg.Text = "Every piece is already worn, or there are none yet: make one with New > Piece."; return; }
        var pick = await PickerDialog.One(this, "Put on which piece?", items, hint: "The preview shows it on this character's body."); if (pick == null) return;
        Edit(x => x.Pieces.Add(pick));
    }

    private void Roll()
    {
        var c = Ch; if (c == null) return;
        if (P.CharacterRules == null) { Msg.Text = "No generation rules yet. Open \"Generation rules...\" and press \"Make starter rules from my pieces\"."; return; }
        try
        {
            var spec = RandomCharacters.Generate(P.CharacterRules, c.Kind == "mob" ? "player" : c.Kind, (long)(_seed.Value ?? 1)); var made = RandomCharacters.ToCharacter(P, spec, _id);
            Edit(x => { x.Body = made.Body; x.Pieces = made.Pieces; x.HasWeapon = made.HasWeapon; x.Swatches = made.Swatches; });
            Msg.Text = $"Seed {spec.Seed}: body {spec.Body}, " + string.Join(", ", spec.Items.Select(kv => $"{kv.Key} {kv.Value ?? "none"}")) + "; swatches " + string.Join(", ", spec.Swatches.Select(kv => $"{kv.Key} {kv.Value}")) + ".";
        }
        catch (CommandException e) { Msg.Text = e.Message; }
    }

    private async void EditRules()
    {
        if (Owner == null) return;
        await new GenerationRulesDialog(S).ShowDialog(Owner);
        Msg.Text = P.CharacterRules == null ? "No rules saved." : "Rules: " + string.Join(", ", P.CharacterRules.Rules.Keys);
    }

    private async void ExportLayers()
    {
        var c = Ch; if (c == null || Owner == null) return;
        var folder = await Owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Folder for the layered character sheets" }); if (folder.Count == 0) return;
        try
        {
            var assets = LayeredExport.Build(P, [c]); int n = 0; string root = folder[0].Path.LocalPath;
            foreach (var a in assets) foreach (var (path, bytes) in a.Files) { string full = Path.GetFullPath(Path.Combine(root, path)); if (!full.StartsWith(Path.GetFullPath(root))) continue; Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllBytes(full, bytes); n++; }
            Msg.Text = $"Wrote {n} files for {assets.Count} layer asset(s) to {root}.";
        }
        catch (Exception e) when (e is CommandException or IOException or UnauthorizedAccessException) { Msg.Text = "Could not export: " + e.Message; }
    }

    private async void Delete()
    {
        if (Owner == null) return;
        if (!await new ConfirmDialog("Delete " + _id + "?", "This removes the character. Its built animations stay as documents. You can undo with Ctrl+Z.", "Delete", "Keep").ShowDialog<bool>(Owner)) return;
        Run(new DeleteCharacterCommand(_id));
    }
}

/// <summary>Edits characters.json: which bodies, pieces and swatches random characters pick from. The rules are plain JSON; the starter button writes a sensible first version from the pieces you have.</summary>
internal sealed class GenerationRulesDialog : Window
{
    private readonly ProjectSession _s; private readonly TextBox _json = new() { AcceptsReturn = true, FontFamily = new FontFamily("Consolas, monospace"), TextWrapping = TextWrapping.NoWrap };
    private readonly TextBlock _msg = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange };

    public GenerationRulesDialog(ProjectSession s)
    {
        _s = s; Title = "Generation rules"; Width = 760; Height = 640; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _json.Text = System.Text.Encoding.UTF8.GetString(GsJson.ToBytes(s.Project.CharacterRules ?? new CharacterRulesFile()));
        var starter = new Button { Content = "Make starter rules from my pieces" }; starter.Click += (_, _) => { _json.Text = System.Text.Encoding.UTF8.GetString(GsJson.ToBytes(Starter(_s.Project))); _msg.Text = "Starter rules written below. Press Save to keep them."; };
        var save = new Button { Content = "Save" }; save.Click += (_, _) => Save();
        var close = new Button { Content = "Close" }; close.Click += (_, _) => Close();
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(12), Children = { starter, save, close } };
        var help = new TextBlock { Text = "Per kind (player, woman, townsfolk): 'bodies' maps a body to a weight; 'slots' maps hair, outfit and accessory to the pieces that may fill them and their weights (an entry with no id means nothing); 'swatches' lists the swatch names each colour role may take. The same seed always gives the same character, in the app and in your game.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 8), Opacity = 0.8 };
        var dock = new DockPanel(); DockPanel.SetDock(help, Dock.Top); DockPanel.SetDock(bar, Dock.Bottom); DockPanel.SetDock(_msg, Dock.Bottom); dock.Children.Add(help); dock.Children.Add(bar); dock.Children.Add(_msg); dock.Children.Add(new ScrollViewer { Content = _json });
        Content = dock;
    }

    private void Save()
    {
        try { var f = GsJson.Read<CharacterRulesFile>(System.Text.Encoding.UTF8.GetBytes(_json.Text ?? ""), "characters", 1, "characters.json"); _s.Execute(new SetGenerationRulesCommand(f)); _msg.Text = "Saved."; }
        catch (Exception e) when (e is CommandException or FormatException2 or System.Text.Json.JsonException) { _msg.Text = e.Message; }
    }

    /// <summary>Bodies by kind, each game slot filled from the pieces of the matching slots, and a swatch per role from the theme's own ramps.</summary>
    public static CharacterRulesFile Starter(Project p)
    {
        var f = new CharacterRulesFile { Swatches = new() };
        foreach (var role in SwapRoles.All)
        {
            string mat = SwapRoles.MaterialOf(role)!; var names = p.Theme.File.Ramps.Keys.Where(k => k == mat || k.StartsWith(mat + "_")).ToList(); var d = new Dictionary<string, List<string>>();
            foreach (var n in names) { var ramp = p.Theme.File.Ramps[n]; d[n] = Enumerable.Range(0, SwapRoles.Levels).Select(i => p.Theme.Resolve(ramp[SwapRoles.KeyIndex(i, SwapRoles.Levels) * (ramp.Length - 1) / (SwapRoles.Levels - 1)]).ToHex()).ToList(); }
            if (d.Count == 0) d["default"] = RandomCharacters.DefaultSwatch(p.Theme, role).ToList();
            f.Swatches[role] = d;
        }
        List<RuleSlotEntry> Entries(params string[] slots) { var l = p.Pieces.Values.Where(x => slots.Contains(x.Slot)).Select(x => new RuleSlotEntry { Id = x.Id, Weight = 1 }).ToList(); l.Add(new RuleSlotEntry { Id = null, Weight = slots.Contains("hair") ? 0.25 : 1 }); return l; }
        foreach (var (kind, bodies) in new[] { ("player", new[] { "male" }), ("woman", ["female"]), ("townsfolk", ["male", "female"]) })
            f.Rules[kind] = new KindRules
            {
                Bodies = bodies.ToDictionary(b => b, _ => 1.0),
                Slots = new() { ["hair"] = Entries("hair"), ["outfit"] = Entries("torso", "legs", "feet"), ["accessory"] = Entries("head", "face", "back") },
                Swatches = SwapRoles.All.ToDictionary(r => r, r => f.Swatches[r].Keys.ToList()),
            };
        return f;
    }
}

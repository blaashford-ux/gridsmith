using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
namespace Gridsmith.App;

internal static class DialogKit
{
    public static TextBlock Err() => new() { Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap };
    public static TextBlock Note(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
    public static Control Buttons(Button ok, Button cancel) => new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { ok, cancel } };
    public static StackPanel Page(params Control[] items) { var p = new StackPanel { Margin = new Thickness(16), Spacing = 8 }; foreach (var i in items) p.Children.Add(i); return p; }
    public static bool ValidId(string s) => s.Length > 0 && s.Length <= 64 && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') && !char.IsDigit(s[0]);
}

public sealed record PickedTile(string Doc, string Name);
/// <summary>Choose the documents to copy into the tileset as tiles (search and preview in the picker). Each tile takes its document's name; edit it here for a different one.</summary>
public sealed class AddTilesDialog : Window
{
    public AddTilesDialog(string tilesetId, IReadOnlyList<(string Id, string Info)> docs)
    {
        Title = "Add tiles to " + tilesetId; Width = 460; Height = 520; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var names = new List<(string Doc, TextBox Name)>(); var list = new StackPanel { Spacing = 4 };
        var items = docs.Select(d => new PickItem(d.Id, d.Id, d.Info, null, () => AssetPreviews.Current == null ? null : AssetPreviews.DocPreview(AssetPreviews.Current, d.Id))).ToList();
        var choose = new Button { Content = docs.Count == 0 ? "No documents of the right size" : "Choose documents...", IsEnabled = docs.Count > 0 };
        choose.Click += async (_, _) =>
        {
            var picked = await PickerDialog.Many(this, "Documents to add as tiles", items, names.Select(n => n.Doc)); if (picked == null) return;
            var keep = names.ToDictionary(n => n.Doc, n => n.Name.Text); names.Clear(); list.Children.Clear();
            foreach (var id in picked)
            {
                var name = new TextBox { Text = keep.GetValueOrDefault(id) ?? id, Width = 200 }; names.Add((id, name));
                list.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new TextBlock { Text = id, Width = 190, VerticalAlignment = VerticalAlignment.Center }, name } });
            }
        };
        if (docs.Count == 0) list.Children.Add(DialogKit.Note("Make some with New > Tile, or run a recipe."));
        var err = DialogKit.Err(); var ok = new Button { Content = "Add tiles" }; var cancel = new Button { Content = "Cancel" };
        ok.Click += (_, _) =>
        {
            var picks = names.Select(r => new PickedTile(r.Doc, (r.Name.Text ?? "").Trim())).ToList();
            if (picks.Count == 0) { err.Text = "Choose at least one document."; return; }
            var bad = picks.FirstOrDefault(x => !DialogKit.ValidId(x.Name)); if (bad != null) { err.Text = $"'{bad.Name}' is not a valid tile name (letters, digits, underscores)."; return; }
            if (picks.Select(x => x.Name).Distinct().Count() != picks.Count) { err.Text = "Two tiles share a name."; return; }
            Close(picks);
        };
        cancel.Click += (_, _) => Close(null);
        var dock = new DockPanel { Margin = new Thickness(16) };
        var bottom = new StackPanel { Spacing = 8, Margin = new Thickness(0, 8, 0, 0), Children = { err, DialogKit.Buttons(ok, cancel) } }; DockPanel.SetDock(bottom, Dock.Bottom);
        DockPanel.SetDock(choose, Dock.Top);
        dock.Children.Add(bottom); dock.Children.Add(choose); dock.Children.Add(new ScrollViewer { Content = list });
        Content = dock;
    }
}

public sealed record TerrainResult(string Id, string Material, bool Solid);
public sealed class TerrainDialog : Window
{
    public TerrainDialog(IEnumerable<string> materials, string suggested, int tileCount, IReadOnlyList<string> warnings, string? blendsInto)
    {
        Title = "Make terrain from tiles"; Width = 460; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var id = new TextBox { Text = suggested }; var mat = new PickerButton { Items = AssetPreviews.Materials(materials), SelectedIndex = 0, MinWidth = 200, Heading = "Material" };
        var solid = new CheckBox { Content = "Solid: characters cannot walk on it (water, walls)" };
        var err = DialogKit.Err(); var ok = new Button { Content = "Make terrain" }; var cancel = new Button { Content = "Cancel" };
        ok.Click += (_, _) =>
        {
            string n = (id.Text ?? "").Trim(); if (!DialogKit.ValidId(n)) { err.Text = "The name must use letters, digits and underscores."; return; }
            Close(new TerrainResult(n, mat.SelectedItem as string ?? "grass", solid.IsChecked == true));
        };
        cancel.Click += (_, _) => Close(null);
        var page = DialogKit.Page(
            DialogKit.Note($"A terrain is a kind of ground (grass, dirt, sand, water) that you paint with in the map editor. The {tileCount} selected tile(s) become its variants: the map picks one per cell so the ground does not look repeated. Select only tiles that are the same kind of ground."),
            DialogKit.Note(blendsInto != null ? $"Where this terrain meets '{blendsInto}', soft transition tiles are made for you automatically, so you never draw along an edge." : "This is the first terrain in the set, so it becomes the base ground that later terrains blend into."));
        foreach (var w in warnings) page.Children.Add(new TextBlock { Text = "Note: " + w, Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap });
        foreach (var c in new Control[] { new TextBlock { Text = "Terrain name" }, id, new TextBlock { Text = "Material (colour family, used by map checks)" }, mat, solid, err, DialogKit.Buttons(ok, cancel) }) page.Children.Add(c);
        Content = page;
    }
}

public sealed record PicturesTerrain(string Id, string Material, bool Solid, List<string> Docs, string? EdgeSheet);
/// <summary>Makes a terrain straight from pictures: tick the pictures that are its variants (animated ones are fine, e.g. water) and optionally pick a 16-frame edge sheet.</summary>
public sealed class TerrainFromPicturesDialog : Window
{
    public TerrainFromPicturesDialog(IEnumerable<string> materials, IReadOnlyList<(string Id, string Info)> pics, IReadOnlyList<string> sheets, string? blendsInto)
    {
        Title = "Make terrain from pictures"; Width = 480; Height = 620; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var id = new TextBox { Text = "" }; var mat = new PickerButton { Items = AssetPreviews.Materials(materials), SelectedIndex = 0, MinWidth = 200, Heading = "Material" };
        var solid = new CheckBox { Content = "Solid: characters cannot walk on it (water, walls)" };
        var chosen = new List<string>(); var list = new StackPanel { Spacing = 2 };
        var picItems = pics.Select(d => new PickItem(d.Id, d.Id, d.Info, null, () => AssetPreviews.Current == null ? null : AssetPreviews.DocPreview(AssetPreviews.Current, d.Id))).ToList();
        var choosePics = new Button { Content = pics.Count == 0 ? "No pictures of the tile size" : "Choose the pictures...", IsEnabled = pics.Count > 0 };
        choosePics.Click += async (_, _) =>
        {
            var picked = await PickerDialog.Many(this, "Pictures that are variants of one ground", picItems, chosen); if (picked == null) return;
            chosen.Clear(); chosen.AddRange(picked); list.Children.Clear();
            foreach (var c in chosen) list.Children.Add(new TextBlock { Text = "• " + c });
        };
        if (pics.Count == 0) list.Children.Add(DialogKit.Note("Make some with New > Tile, or run a recipe."));
        var edgeItems = new List<PickItem> { new("", "(make the transitions automatically)", "Soft blends between this ground and the one below, made for you.", null, () => PickPreview.Text("Sixteen transition tiles are built from the terrain's own tiles.")) };
        edgeItems.AddRange(sheets.Select(d => new PickItem(d, d, "Your own 16-frame sheet", null, () => AssetPreviews.Current == null ? null : AssetPreviews.DocPreview(AssetPreviews.Current, d))));
        var edges = new PickerButton { Items = edgeItems, SelectedIndex = 0, MinWidth = 260, Heading = "Transition tiles" };
        var err = DialogKit.Err(); var ok = new Button { Content = "Make terrain" }; var cancel = new Button { Content = "Cancel" };
        ok.Click += (_, _) =>
        {
            string n = (id.Text ?? "").Trim(); if (!DialogKit.ValidId(n)) { err.Text = "Give the terrain a name (letters, digits, underscores)."; return; }
            var docs = chosen.ToList(); if (docs.Count == 0) { err.Text = "Choose at least one picture."; return; }
            Close(new PicturesTerrain(n, mat.SelectedItem as string ?? "grass", solid.IsChecked == true, docs, edges.SelectedIndex > 0 ? sheets[edges.SelectedIndex - 1] : null));
        };
        cancel.Click += (_, _) => Close(null);
        var top = new StackPanel { Spacing = 6, Children = { DialogKit.Note("Choose the pictures that are variants of ONE ground (animated pictures such as water work). They are added to the tileset and made into a terrain you paint with in the map editor." + (blendsInto != null ? $" Where it meets '{blendsInto}', transitions are made for you." : "")), new TextBlock { Text = "Terrain name" }, id, new TextBlock { Text = "Material (colour family)" }, mat, solid, new TextBlock { Text = "Pictures", FontWeight = FontWeight.Bold }, choosePics } };
        var bottom = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 0, 0), Children = { new TextBlock { Text = "Transition tiles (blend into " + (blendsInto ?? "the ground below") + ")" }, edges, err, DialogKit.Buttons(ok, cancel) } };
        var dock = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom); dock.Children.Add(top); dock.Children.Add(bottom); dock.Children.Add(new ScrollViewer { Content = list });
        Content = dock;
    }
}

public sealed record EdgesChoice(string? Document);
/// <summary>Where a terrain's transition tiles come from: made automatically, or taken from a 16-frame document you drew.</summary>
public sealed class EdgesDialog : Window
{
    public EdgesDialog(string terrain, string blendsInto, IReadOnlyList<string> sheets)
    {
        Title = "Transition tiles for " + terrain; Width = 460; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var auto = new Button { Content = "Make them automatically" };
        auto.Click += (_, _) => Close(new EdgesChoice(null));
        var pick = new PickerButton { Items = sheets.Select(d => new PickItem(d, d, "16-frame document", null, () => AssetPreviews.Current == null ? null : AssetPreviews.DocPreview(AssetPreviews.Current, d))).ToList(), SelectedIndex = sheets.Count > 0 ? 0 : -1, MinWidth = 220, Heading = "Your transition sheet" };
        var use = new Button { Content = "Use this document", IsEnabled = sheets.Count > 0 };
        use.Click += (_, _) => { if (pick.SelectedItem is string d) Close(new EdgesChoice(d)); };
        var cancel = new Button { Content = "Cancel" }; cancel.Click += (_, _) => Close(null);
        Content = DialogKit.Page(
            DialogKit.Note($"Transition tiles blend '{terrain}' into '{blendsInto}' wherever the two touch on a map: sixteen tiles, one for each way the corners can be shared. They are rebuilt from the terrain's current tiles."),
            auto, DialogKit.Note(sheets.Count > 0 ? "Or use a document you drew yourself: it must have 16 frames, frame number = corner combination, frame 0 empty." : "To use your own, make a document with 16 frames of the tile size (frame number = corner combination)."),
            pick, use, cancel);
    }
}

public sealed record ObjectResult(string Doc, string Id);
public sealed class ObjectDialog : Window
{
    public ObjectDialog(string tilesetId, IReadOnlyList<(string Id, string Info)> docs)
    {
        Title = "Add object to " + tilesetId; Width = 420; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var doc = new PickerButton { Items = docs.Select(d => new PickItem(d.Id, d.Id, d.Info, null, () => AssetPreviews.Current == null ? null : AssetPreviews.DocPreview(AssetPreviews.Current, d.Id))).ToList(), SelectedIndex = docs.Count > 0 ? 0 : -1, MinWidth = 220, Heading = "Art for the object" }; var id = new TextBox { Text = docs.Count > 0 ? docs[0].Id : "" };
        doc.SelectionChanged += (_, _) => { if (doc.SelectedItem is string s) id.Text = s; };
        var err = DialogKit.Err(); var ok = new Button { Content = "Add object" }; var cancel = new Button { Content = "Cancel" };
        ok.Click += (_, _) =>
        {
            if (doc.SelectedItem is not string d) { err.Text = "Pick a document to use as the art."; return; }
            string n = (id.Text ?? "").Trim(); if (!DialogKit.ValidId(n)) { err.Text = "The object name must use letters, digits and underscores."; return; }
            Close(new ObjectResult(d, n));
        };
        cancel.Click += (_, _) => Close(null);
        Content = DialogKit.Page(DialogKit.Note("An object (tree, rock, house) is a picture the map editor places on top of the ground. Its footprint and anchor come from the picture's size."),
            new TextBlock { Text = "Art" }, doc, new TextBlock { Text = "Object name" }, id, err, DialogKit.Buttons(ok, cancel));
    }
}

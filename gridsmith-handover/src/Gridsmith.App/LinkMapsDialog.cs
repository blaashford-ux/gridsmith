using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Gridsmith.Core.Commands;
using Gridsmith.Core.Maps;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Util;
namespace Gridsmith.App;

/// <summary>One end of a link: which map, what to call the marker, and where it goes. An existing marker keeps its place unless you say otherwise.</summary>
internal sealed class LinkEndEditor : StackPanel
{
    private readonly Project _p;
    private readonly PickerButton _map = new() { Heading = "Which map?", MinWidth = 180, Placeholder = "(choose a map)" };
    private readonly TextBox _marker = new() { Width = 180, Watermark = "marker name, e.g. east" };
    private readonly PickerButton _kind = new() { Heading = "Where does this end go?", MinWidth = 220 };
    private readonly PickerButton _edge = new() { Heading = "Which edge?", MinWidth = 120, Items = AssetPreviews.Choices(("east", "The right edge."), ("west", "The left edge."), ("north", "The top edge."), ("south", "The bottom edge.")) };
    private readonly NumericUpDown _offset = new() { Minimum = 0, Maximum = 999, Value = 0, FormatString = "0", Width = 100 };
    private readonly NumericUpDown _length = new() { Minimum = 1, Maximum = 999, Value = 1, FormatString = "0", Width = 100 };
    private readonly NumericUpDown _cx = new() { Minimum = 0, Maximum = 999, Value = 0, FormatString = "0", Width = 100 };
    private readonly NumericUpDown _cy = new() { Minimum = 0, Maximum = 999, Value = 0, FormatString = "0", Width = 100 };
    private readonly PickerButton _facing = new() { Heading = "Which way does the player face on arriving?", MinWidth = 120, AllowNone = true, Placeholder = "(any)", Items = AssetPreviews.Choices(("up", "Facing up."), ("down", "Facing down."), ("left", "Facing left."), ("right", "Facing right.")) };
    private readonly StackPanel _edgeRow, _cellRow;
    private readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, Opacity = 0.75, Width = 360 };

    public const string Auto = "Keep it, or place it automatically", ExitEdge = "An exit along a map edge", DoorCell = "A door at one cell";

    public LinkEndEditor(string heading, Project p, string? mapId, bool offerAuto)
    {
        _p = p; Spacing = 6; Width = 380;
        _map.Items = AssetPreviews.Choices(p.Maps.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => (k, $"{p.Maps[k].Size[0]}x{p.Maps[k].Size[1]} cells")).ToArray()); _map.SelectedItem = mapId;
        _kind.Items = AssetPreviews.Choices((Auto, offerAuto ? "An existing marker stays where it is. A new one goes on the opposite edge, in line with the other end." : "An existing marker stays where it is."), (ExitEdge, "A strip of cells along one edge of the map, such as the end of a road."), (DoorCell, "A single cell, such as the door of a house."));
        _kind.SelectedItem = offerAuto ? Auto : ExitEdge; _edge.SelectedItem = "east";
        _edgeRow = new StackPanel { Spacing = 4, Children = { Row("Edge", _edge), Row("First cell along it", _offset), Row("Cells long", _length) } };
        _cellRow = new StackPanel { Spacing = 4, Children = { Row("Cell x", _cx), Row("Cell y", _cy) } };
        _kind.SelectionChanged += (_, _) => Sync(); _map.SelectionChanged += (_, _) => Sync(); _marker.TextChanged += (_, _) => Sync();
        Children.Add(new TextBlock { Text = heading, FontWeight = FontWeight.Bold });
        Children.Add(Row("Map", _map)); Children.Add(Row("Marker", _marker)); Children.Add(Row("Place", _kind)); Children.Add(_edgeRow); Children.Add(_cellRow); Children.Add(Row("Facing on arrival", _facing)); Children.Add(_note);
        Sync();
    }

    private static Control Row(string label, Control c) { var d = new DockPanel(); d.Children.Add(new TextBlock { Text = label, Width = 130, VerticalAlignment = VerticalAlignment.Center }.WithDock(Dock.Left)); d.Children.Add(c); return d; }

    private void Sync()
    {
        string? k = _kind.SelectedItem as string; _edgeRow.IsVisible = k == ExitEdge; _cellRow.IsVisible = k == DoorCell;
        string id = (_marker.Text ?? "").Trim();
        if (_map.SelectedItem is string m && _p.Maps.TryGetValue(m, out var map))
        {
            bool exists = id.Length > 0 && map.Markers.Any(x => x.Id == id);
            _note.Text = exists ? $"'{id}' already exists on {m}: it keeps its place and other settings." : $"{m} is {map.Size[0]} by {map.Size[1]} cells.";
            _offset.Maximum = Math.Max(map.Size[0], map.Size[1]); _cx.Maximum = map.Size[0] - 1; _cy.Maximum = map.Size[1] - 1;
        }
    }

    public string? MapId => _map.SelectedItem as string;

    public LinkEnd Build(string which)
    {
        string map = MapId ?? throw new CommandException($"{which}: choose a map.");
        string id = (_marker.Text ?? "").Trim(); if (id.Length == 0) throw new CommandException($"{which}: give the marker a name.");
        Ids.Require(id, which + " marker");
        string? facing = _facing.SelectedItem as string; int T = _p.Maps[map].TileSize;
        return _kind.SelectedItem as string switch
        {
            ExitEdge => new LinkEnd(map, id, Edge: (_edge.SelectedItem as string)![0], Offset: (int)(_offset.Value ?? 0), Length: (int)(_length.Value ?? 1), Facing: facing),
            DoorCell => new LinkEnd(map, id, "door", At: [(int)(_cx.Value ?? 0) * T + T / 2, (int)(_cy.Value ?? 0) * T + T / 2], Facing: facing),
            _ => new LinkEnd(map, id, Facing: facing),
        };
    }
}

/// <summary>Join two maps with an exit or door at each end, as one undo step. This is the link_maps tool.</summary>
internal sealed class LinkMapsDialog : Window
{
    public LinkMapsDialog(Project p, string? fromMap = null, string? toMap = null)
    {
        Title = "Link two maps"; Width = 860; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var a = new LinkEndEditor("From (where the player leaves)", p, fromMap, offerAuto: false);
        var b = new LinkEndEditor("To (where the player arrives)", p, toMap, offerAuto: true);
        var two = new CheckBox { Content = "Both ways: the other end leads back here", IsChecked = true };
        var err = DialogKit.Err(); var ok = new Button { Content = "Link" }; var cancel = new Button { Content = "Cancel" };
        ok.Click += (_, _) =>
        {
            try { Close(WorldOps.LinkMaps(p, a.Build("From"), b.Build("To"), two.IsChecked == true)); }
            catch (CommandException e) { err.Text = e.Message; }
        };
        cancel.Click += (_, _) => Close(null);
        var ends = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Children = { a, b } };
        Content = DialogKit.Page(DialogKit.Note("Give one end a place (a strip along an edge, or a door cell). The other end is put on the opposite edge, in line with it, unless you place it too."), ends, two, err, DialogKit.Buttons(ok, cancel));
    }
}

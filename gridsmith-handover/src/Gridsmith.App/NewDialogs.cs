using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Gridsmith.Core.Characters;
using Gridsmith.Core.Projects;

namespace Gridsmith.App;

/// <summary>New > Character: a name, a kind, and a body (or, for a mob, the sprite that is its art).</summary>
internal sealed class NewCharacterDialog : Window
{
    public NewCharacterDialog(Project p)
    {
        Title = "New character"; Width = 480; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var name = new TextBox { Text = AssetModel.NewId(p, AssetKind.Character) };
        var kind = new PickerButton { Heading = "What kind of character?", MinWidth = 260, Items = AssetPreviews.Choices(("player", $"The hero. Field and battle animations ({Animations.TotalFrames("player")} frames)."), ("woman", $"A woman: field animations ({Animations.TotalFrames("woman")} frames)."), ("townsfolk", $"A townsperson: field animations ({Animations.TotalFrames("townsfolk")} frames)."), ("mob", $"A creature: move and battle animations ({Animations.TotalFrames("mob")} frames), drawn from its own sprite.")), SelectedItem = "player" };
        var body = new PickerButton { Heading = "Which body?", MinWidth = 260, Items = AssetPreviews.Bodies(p), SelectedItem = "male" };
        var source = new PickerButton { Heading = "The creature's sprite", MinWidth = 260, Placeholder = "(choose a sprite)", Items = AssetPreviews.Documents(p, d => d.Def.Kind == "sprite" && !d.Id.Contains('.')), IsVisible = false };
        var bodyType = new PickerButton { Heading = "Body type", MinWidth = 260, Items = AssetPreviews.Choices(Rigging.BodyTypes.Select(t => (t, "Picks the parts and the motion templates.")).ToArray()), SelectedItem = "quadruped", IsVisible = false };
        var weapon = new CheckBox { Content = "Has weapon" }; var err = DialogKit.Err(); var bodyLabel = new TextBlock { Text = "Body" };
        kind.SelectionChanged += (_, _) => { bool mob = kind.SelectedItem as string == "mob"; source.IsVisible = bodyType.IsVisible = mob; body.IsVisible = bodyLabel.IsVisible = !mob; if (kind.SelectedItem as string == "woman") body.SelectedItem = "female"; else if (!mob) body.SelectedItem = "male"; };
        var ok = new Button { Content = "Create" }; var cancel = new Button { Content = "Cancel" };
        ok.Click += (_, _) =>
        {
            string n = (name.Text ?? "").Trim(); if (!DialogKit.ValidId(n)) { err.Text = "The name must use letters, digits and underscores, starting with a letter."; return; }
            if (p.Characters.ContainsKey(n)) { err.Text = $"A character named '{n}' already exists."; return; }
            string k = kind.SelectedItem as string ?? "player";
            if (k == "mob" && source.SelectedItem is not string) { err.Text = "A creature needs a sprite for its art. Make one with New > Sprite first."; return; }
            Close(new CharacterFile { Id = n, Kind = k, Body = body.SelectedItem as string ?? "male", HasWeapon = weapon.IsChecked == true, Source = k == "mob" ? source.SelectedItem as string : null, BodyType = k == "mob" ? bodyType.SelectedItem as string ?? "quadruped" : "humanoid" });
        };
        cancel.Click += (_, _) => Close(null);
        Content = DialogKit.Page(new TextBlock { Text = "Name" }, name, new TextBlock { Text = "Kind" }, kind, bodyLabel, body, source, bodyType, weapon, err, DialogKit.Buttons(ok, cancel));
    }
}

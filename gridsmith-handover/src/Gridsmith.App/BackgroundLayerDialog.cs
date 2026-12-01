using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Recipes;
namespace Gridsmith.App;

/// <summary>What to draw a new background layer from: a recipe, a picture document of the project, or an image file.</summary>
public sealed record LayerSpec(string Id, string? Recipe, string? Document, string? ImagePath, long Seed, double[] Scroll);

/// <summary>Add a layer to a battle background. This is the add_layer action of the edit_background tool.</summary>
internal sealed class BackgroundLayerDialog : Window
{
    public BackgroundLayerDialog(Project p, string suggestedId)
    {
        Title = "Add a layer"; Width = 520; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var id = new TextBox { Text = suggestedId, Width = 200 };
        var kind = new PickerButton { Heading = "Draw the layer from...", MinWidth = 220, Items = AssetPreviews.Choices(("A recipe", "Draws the layer with a recipe, at the background's size, in your theme's colours."), ("A picture of this project", "Copies a picture you made, from its top-left corner."), ("An image file", "Uses a PNG or other image from your computer. The original is never changed.")), SelectedItem = "A recipe" };
        var recipes = new PickerButton { Heading = "Which recipe?", MinWidth = 220, Items = RecipeLibrary.Ids().Concat(p.Recipes.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal).Select(r => new PickItem(r, r, "recipe")).ToList() };
        var docs = new PickerButton { Heading = "Which picture?", MinWidth = 220, Items = AssetPreviews.Documents(p) };
        string? file = null; var fileText = new TextBlock { Text = "(no file chosen)", TextWrapping = TextWrapping.Wrap };
        var choose = new Button { Content = "Choose a file..." };
        choose.Click += async (_, _) =>
        {
            var f = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Image for the layer", FileTypeFilter = [FilePickerFileTypes.ImageAll] });
            if (f.Count > 0) { file = f[0].Path.LocalPath; fileText.Text = file; }
        };
        var seed = new NumericUpDown { Minimum = 0, Maximum = 99999, Value = 1, FormatString = "0", Width = 100 };
        var sx = new NumericUpDown { Minimum = 0, Maximum = 4, Increment = 0.05m, Value = 0.5m, FormatString = "0.00", Width = 100 }; var sy = new NumericUpDown { Minimum = 0, Maximum = 4, Increment = 0.05m, Value = 0, FormatString = "0.00", Width = 100 };
        var recipeRow = Row("Recipe", recipes); var seedRow = Row("Seed", seed); var docRow = Row("Picture", docs); var fileRow = Row("File", new StackPanel { Spacing = 4, Children = { choose, fileText } });
        void Sync() { string k = kind.SelectedItem as string ?? ""; recipeRow.IsVisible = seedRow.IsVisible = k == "A recipe"; docRow.IsVisible = k == "A picture of this project"; fileRow.IsVisible = k == "An image file"; }
        kind.SelectionChanged += (_, _) => Sync(); Sync();
        var err = DialogKit.Err(); var ok = new Button { Content = "Add layer" }; var cancel = new Button { Content = "Cancel" };
        ok.Click += (_, _) =>
        {
            string lid = (id.Text ?? "").Trim(); if (!DialogKit.ValidId(lid)) { err.Text = "Give the layer a name with letters, digits and underscores."; return; }
            string k = kind.SelectedItem as string ?? "";
            if (k == "A recipe" && recipes.SelectedItem is not string) { err.Text = "Choose a recipe."; return; }
            if (k == "A picture of this project" && docs.SelectedItem is not string) { err.Text = "Choose a picture."; return; }
            if (k == "An image file" && file == null) { err.Text = "Choose an image file."; return; }
            Close(new LayerSpec(lid, k == "A recipe" ? recipes.SelectedItem as string : null, k == "A picture of this project" ? docs.SelectedItem as string : null, k == "An image file" ? file : null, (long)(seed.Value ?? 1), [(double)(sx.Value ?? 0), (double)(sy.Value ?? 0)]));
        };
        cancel.Click += (_, _) => Close(null);
        Content = DialogKit.Page(DialogKit.Note("A layer is a full-size picture. Layers are drawn from the farthest (sky) to the nearest (foreground); the new one goes in front. Far layers scroll slowly, near ones fast."),
            Row("Name", id), Row("Draw it from", kind), recipeRow, seedRow, docRow, fileRow, Row("Scroll x, y", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { sx, sy } }), err, DialogKit.Buttons(ok, cancel));
    }

    private static StackPanel Row(string label, Control c) => new() { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = label, Width = 100, VerticalAlignment = VerticalAlignment.Center }, c } };
}

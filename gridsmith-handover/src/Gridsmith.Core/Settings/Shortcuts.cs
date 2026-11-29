using System.Text.Json;
namespace Gridsmith.Core.Settings;

public sealed record ShortcutCommand(string Id, string Label, string? Default);

/// <summary>The app's keyboard shortcuts: what each command is called, its default key and the user's own choices. The window that edits them and the menus both read this.</summary>
public sealed class Shortcuts
{
    public static readonly IReadOnlyList<ShortcutCommand> Commands =
    [
        new("project.new", "New project", "Ctrl+N"), new("project.open", "Open project", "Ctrl+O"), new("project.save", "Save", "Ctrl+S"), new("project.export_png", "Export PNG", "Ctrl+E"),
        new("edit.undo", "Undo", "Ctrl+Z"), new("edit.redo", "Redo", "Ctrl+Y"),
        new("view.assets", "Show or hide the asset browser", "Ctrl+B"), new("view.fit", "Fit to window", "Ctrl+0"), new("view.grid", "Toggle grid", "Ctrl+G"),
        new("tool.pencil", "Pencil", "B"), new("tool.eraser", "Eraser", "E"), new("tool.fill", "Fill", "G"), new("tool.eyedropper", "Pick colour", "I"),
        new("help.open", "Help", "F1"),
    ];

    /// <summary>Command id to the user's gesture. A missing id means the default; an empty string means no shortcut.</summary>
    public Dictionary<string, string> Overrides { get; set; } = new();

    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gridsmith", "shortcuts.json");

    public static ShortcutCommand Command(string id) => Commands.FirstOrDefault(c => c.Id == id) ?? throw new ArgumentException($"no shortcut command '{id}'. Known: {string.Join(", ", Commands.Select(c => c.Id))}.");

    /// <summary>The gesture a command uses now, or null for none.</summary>
    public string? Gesture(string id)
    {
        var cmd = Command(id);
        if (Overrides.TryGetValue(id, out var g)) return g.Length == 0 ? null : g;
        return cmd.Default;
    }

    /// <summary>Gestures are written like Ctrl+Shift+P: modifiers in the order Ctrl, Alt, Shift, then one key. Returns the tidy form, or throws with what is wrong.</summary>
    private static readonly string[] NamedKeys = ["Escape", "Enter", "Space", "Tab", "Delete", "Backspace", "Home", "End", "PageUp", "PageDown", "Up", "Down", "Left", "Right", "Insert"];

    public static string Normalize(string gesture)
    {
        var parts = gesture.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) throw new FormatException("a shortcut needs a key.");
        string key = parts[^1]; var mods = parts[..^1].Select(m => m.ToLowerInvariant()).ToList();
        foreach (var m in mods) if (m is not ("ctrl" or "alt" or "shift")) throw new FormatException($"'{m}' is not a modifier. Use Ctrl, Alt or Shift.");
        if (mods.Distinct().Count() != mods.Count) throw new FormatException("a modifier is repeated.");
        if (key.Length == 1) key = key.ToUpperInvariant();
        else if ((key[0] == 'F' || key[0] == 'f') && int.TryParse(key[1..], out int fn) && fn is >= 1 and <= 12) key = "F" + fn;
        else key = NamedKeys.FirstOrDefault(n => n.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? throw new FormatException($"'{key}' is not a key I know.");
        return string.Join("+", new[] { "Ctrl", "Alt", "Shift" }.Where(m => mods.Contains(m.ToLowerInvariant())).Append(key));
    }

    /// <summary>Sets a command's gesture (null or empty clears it). Refuses a gesture another command already uses unless that command is given up with takeOver.</summary>
    public void Set(string id, string? gesture, bool takeOver = false)
    {
        Command(id);
        if (string.IsNullOrWhiteSpace(gesture)) { Overrides[id] = ""; return; }
        string g = Normalize(gesture);
        var clash = Commands.Select(c => c.Id).FirstOrDefault(o => o != id && Gesture(o) == g);
        if (clash != null) { if (!takeOver) throw new InvalidOperationException($"{g} is already {Command(clash).Label}. Choose another key or take it over."); Overrides[clash] = ""; }
        Overrides[id] = g;
    }

    public void Reset(string id) { Command(id); Overrides.Remove(id); }
    public void ResetAll() => Overrides.Clear();

    /// <summary>Commands that share a gesture (possible only if the file was edited by hand).</summary>
    public List<(string Gesture, List<string> Commands)> Conflicts() =>
        Commands.Select(c => (c.Id, G: Gesture(c.Id))).Where(t => t.G != null).GroupBy(t => t.G!).Where(g => g.Count() > 1).Select(g => (g.Key, g.Select(t => t.Id).ToList())).ToList();

    public static Shortcuts Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
            {
                var s = JsonSerializer.Deserialize<Shortcuts>(File.ReadAllText(path)) ?? new();
                // keep only what is understood: an unknown command or a bad gesture falls back to the default
                foreach (var k in s.Overrides.Keys.ToList()) { if (Commands.All(c => c.Id != k)) { s.Overrides.Remove(k); continue; } if (s.Overrides[k].Length > 0) { try { s.Overrides[k] = Normalize(s.Overrides[k]); } catch (FormatException) { s.Overrides.Remove(k); } } }
                return s;
            }
        }
        catch (Exception e) when (e is JsonException or IOException) { /* a damaged file means the defaults */ }
        return new();
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath; Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}

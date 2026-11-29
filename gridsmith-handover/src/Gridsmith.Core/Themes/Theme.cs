using System.Reflection;
using System.Text.RegularExpressions;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Themes;

/// <summary>A colour theme: ordered colours plus named ramps by material (dark to light).</summary>
public sealed class Theme
{
    public ThemeFile File { get; }
    private readonly Dictionary<string, Rgb> _colors = new(StringComparer.Ordinal);

    public Theme(ThemeFile file)
    {
        File = file;
        var errors = Validate(file);
        if (errors.Count > 0) throw new FormatException2($"theme '{file.Id}': " + string.Join("; ", errors));
        foreach (var c in file.Colors) _colors[c.Id] = Rgb.FromHex(c.Hex);
    }

    public string Id => File.Id;
    public string Name => File.Name;
    public bool Has(string colorId) => _colors.ContainsKey(colorId);
    public Rgb Resolve(string colorId) =>
        _colors.TryGetValue(colorId, out var c) ? c : throw new CommandException($"colour '{colorId}' is not in theme '{Id}'.");
    public IReadOnlyList<string> Ramp(string material) =>
        File.Ramps.TryGetValue(material, out var r) ? r : throw new CommandException($"material '{material}' is not in theme '{Id}'. Known: {string.Join(", ", File.Ramps.Keys)}");
    public IEnumerable<string> Materials => File.Ramps.Keys;

    /// <summary>Colour id at a ramp level, clamped to the ramp (level 0 is darkest).</summary>
    public string RampColor(string material, int level)
    {
        var r = Ramp(material);
        return r[Math.Clamp(level, 0, r.Count - 1)];
    }

    public static List<string> Validate(ThemeFile f)
    {
        var errs = new List<string>();
        if (!Ids.IsValid(f.Id)) errs.Add($"id '{f.Id}' is not a valid id");
        if (f.Colors.Count == 0) errs.Add("colors: needs at least one colour");
        var seen = new HashSet<string>();
        foreach (var c in f.Colors)
        {
            if (!Ids.IsValid(c.Id)) errs.Add($"colors: bad id '{c.Id}'");
            else if (!seen.Add(c.Id)) errs.Add($"colors: duplicate id '{c.Id}'");
            if (!Regex.IsMatch(c.Hex ?? "", "^#[0-9a-fA-F]{6}$")) errs.Add($"colors.{c.Id}: hex '{c.Hex}' must look like #rrggbb");
        }
        foreach (var (mat, ids) in f.Ramps)
        {
            if (ids.Length == 0) errs.Add($"ramps.{mat}: empty ramp");
            foreach (var id in ids) if (!seen.Contains(id)) errs.Add($"ramps.{mat}: colour '{id}' is not in colors");
        }
        if (f.Outline != null && !seen.Contains(f.Outline)) errs.Add($"outline: colour '{f.Outline}' is not in colors");
        if (f.ColorSpace is not ("rgb24" or "rgb15" or "rgb9" or "fixed")) errs.Add($"colorSpace: '{f.ColorSpace}' must be rgb24, rgb15, rgb9 or fixed");
        return errs;
    }

    /// <summary>Pairs of materials whose ramps resolve to the same colours: they cannot be told apart on screen.</summary>
    public List<(string A, string B)> IndistinguishableMaterials()
    {
        var res = new List<(string, string)>();
        var keys = File.Ramps.Keys.ToList();
        string Sig(string m) => string.Join(",", File.Ramps[m].Select(id => _colors[id].ToHex()));
        for (int i = 0; i < keys.Count; i++)
            for (int j = i + 1; j < keys.Count; j++)
                if (Sig(keys[i]) == Sig(keys[j])) res.Add((keys[i], keys[j]));
        return res;
    }
}

public static class BundledThemes
{
    private static readonly Assembly Asm = typeof(BundledThemes).Assembly;

    public static IReadOnlyList<string> Ids() =>
        Asm.GetManifestResourceNames().Where(n => n.StartsWith("themes/") && n.EndsWith(".theme.json"))
           .Select(n => n["themes/".Length..^".theme.json".Length]).OrderBy(s => s, StringComparer.Ordinal).ToList();

    public static byte[] Bytes(string id)
    {
        using var s = Asm.GetManifestResourceStream($"themes/{id}.theme.json")
            ?? throw new CommandException($"no bundled theme '{id}'. Available: {string.Join(", ", Ids())}");
        using var ms = new MemoryStream(); s.CopyTo(ms); return ms.ToArray();
    }

    public static ThemeFile Load(string id) => GsJson.Read<ThemeFile>(Bytes(id), "theme", 1, $"theme {id}");
}

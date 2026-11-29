using Gridsmith.Core.Commands;
using Gridsmith.Core.Formats;
using Gridsmith.Core.Projects;
using Gridsmith.Core.Themes;
using Gridsmith.Core.Util;
namespace Gridsmith.Core.Characters;

// ---------- characters.json: how random characters are made ----------

public sealed class RuleSlotEntry { public string? Id { get; set; } public double Weight { get; set; } = 1; }

public sealed class KindRules
{
    /// <summary>body id to weight.</summary>
    public Dictionary<string, double> Bodies { get; set; } = new();
    /// <summary>Game slot (hair, outfit, accessory) to the pieces that may fill it and their weights. A null id is "nothing".</summary>
    public Dictionary<string, List<RuleSlotEntry>> Slots { get; set; } = new();
    /// <summary>Swap role (skin, hair, main) to the swatch names it may take.</summary>
    public Dictionary<string, List<string>>? Swatches { get; set; }
}

public sealed class CharacterRulesFile
{
    public string Format { get; set; } = "characters/1";
    public Dictionary<string, KindRules> Rules { get; set; } = new();
    /// <summary>role (skin, hair, main) to swatch name to four hex colours, dark to light. These are what the loader swaps the reserved key colours for.</summary>
    public Dictionary<string, Dictionary<string, List<string>>>? Swatches { get; set; }
}

/// <summary>A character as the game picks it: kind, seed, body, one piece per slot, one swatch per role.</summary>
public sealed class CharacterSpec
{
    public string Kind { get; set; } = "";
    public long Seed { get; set; }
    public string Body { get; set; } = "";
    public Dictionary<string, string?> Items { get; set; } = new();
    public Dictionary<string, string> Swatches { get; set; } = new();
}

public static class SwapRoles
{
    public static readonly string[] All = ["skin", "hair", "main"];
    public const int Levels = 4;
    /// <summary>The theme material a role recolours.</summary>
    public static string? MaterialOf(string role) => role switch { "skin" => "skin", "hair" => "hair", "main" => "cloth", _ => null };
    public static string? RoleOfMaterial(string material) => material switch { "skin" => "skin", "hair" => "hair", "cloth" => "main", _ => null };
    /// <summary>The reserved key colours the art uses for a role, dark to light. They are never theme colours.</summary>
    public static string[] Keys(string role) => role switch
    {
        "skin" => ["#ff00f1", "#ff00f2", "#ff00f3", "#ff00f4"], "hair" => ["#00fff1", "#00fff2", "#00fff3", "#00fff4"], "main" => ["#fff100", "#fff200", "#fff300", "#fff400"],
        _ => throw new CommandException($"role: '{role}' must be one of {string.Join(", ", All)}."),
    };
    public static int KeyIndex(int level, int rampLength) => rampLength <= 1 ? 0 : (int)Math.Round(level * (Levels - 1.0) / (rampLength - 1), MidpointRounding.AwayFromZero);
}

public static class RandomCharacters
{
    public static string GameSlot(string pieceSlot) => pieceSlot switch { "hair" => "hair", "torso" or "legs" or "feet" => "outfit", _ => "accessory" };

    private static (string? Id, int Index) Weighted(Pcg32 rng, IReadOnlyList<RuleSlotEntry> list)
    {
        double total = 0; foreach (var e in list) total += e.Weight;
        double r = rng.NextDouble() * total, acc = 0;
        for (int i = 0; i < list.Count; i++) { acc += list[i].Weight; if (r < acc) return (list[i].Id, i); }
        return (list[^1].Id, list.Count - 1);
    }

    /// <summary>The same seed always gives the same character. The sequence is: body, then each slot in the rules' order, then each swatch role in the rules' order. The loader's randomCharacter does the same steps.</summary>
    public static CharacterSpec Generate(CharacterRulesFile rules, string kind, long seed)
    {
        if (!rules.Rules.TryGetValue(kind, out var r)) throw new CommandException($"kind: no generation rules for '{kind}'. Rules exist for: {(rules.Rules.Count == 0 ? "(none: call set_generation_rules)" : string.Join(", ", rules.Rules.Keys))}.");
        if (r.Bodies.Count == 0) throw new CommandException($"rules.{kind}.bodies: name at least one body.");
        var rng = new Pcg32((ulong)seed);
        var bodies = r.Bodies.Select(b => new RuleSlotEntry { Id = b.Key, Weight = b.Value }).ToList();
        var spec = new CharacterSpec { Kind = kind, Seed = seed, Body = Weighted(rng, bodies).Id! };
        foreach (var (slot, list) in r.Slots) spec.Items[slot] = list.Count == 0 ? null : Weighted(rng, list).Id;
        foreach (var (role, names) in r.Swatches ?? new()) if (names.Count > 0) spec.Swatches[role] = names[(int)rng.NextBelow((uint)names.Count)];
        return spec;
    }

    /// <summary>Hex colours of the chosen swatch for each role, from characters.json.</summary>
    public static Dictionary<string, string[]> SwatchColors(CharacterRulesFile rules, Theme theme, CharacterSpec spec)
    {
        var res = new Dictionary<string, string[]>();
        foreach (var role in SwapRoles.All)
        {
            if (spec.Swatches.TryGetValue(role, out var name) && rules.Swatches != null && rules.Swatches.TryGetValue(role, out var all) && all.TryGetValue(name, out var cols)) res[role] = cols.ToArray();
            else res[role] = DefaultSwatch(theme, role);
        }
        return res;
    }

    /// <summary>The theme's own ramp for a role, four colours.</summary>
    public static string[] DefaultSwatch(Theme theme, string role)
    {
        string? mat = SwapRoles.MaterialOf(role); if (mat == null || !theme.File.Ramps.ContainsKey(mat)) return SwapRoles.Keys(role);
        var ramp = theme.Ramp(mat);
        return Enumerable.Range(0, SwapRoles.Levels).Select(i => theme.Resolve(ramp[SwapRoles.KeyIndex(i, SwapRoles.Levels) * (ramp.Count - 1) / (SwapRoles.Levels - 1)]).ToHex()).ToArray();
    }

    /// <summary>The piece-and-swatch character a spec describes, ready to render in the app. Swatches here are the theme-based ones; for the exact swatch colours render with <see cref="Recolor"/>.</summary>
    public static CharacterFile ToCharacter(Project p, CharacterSpec spec, string id = "random")
        => new() { Id = id, Kind = spec.Kind, Body = spec.Body, Pieces = spec.Items.Values.Where(v => v != null && p.Pieces.ContainsKey(v)).Select(v => v!).ToList(), HasWeapon = spec.Items.Values.Any(v => v != null && p.Pieces.TryGetValue(v, out var pc) && pc.IsOneSided) };

    /// <summary>Colours a picture as the game will: swappable roles in the chosen swatch's colours, everything else as the theme has it.</summary>
    public static byte[] Recolor(Project p, Img img, IReadOnlyDictionary<string, string[]> swatches, IReadOnlyDictionary<string, PieceFile>? piecesByLayer = null)
        => LayeredColors.ToRgba(p, img, role => swatches.TryGetValue(role, out var s) ? s : null, null);
}

/// <summary>Turns a picture of colour ids into RGBA, either as the game will see it (swatch colours) or with the reserved key colours the exported sheets carry.</summary>
public static class LayeredColors
{
    /// <summary>The role and key level of a pixel, or null when it is not swappable. Pieces name their swappable colours in their roles.</summary>
    public static (string Role, int Level)? RoleOf(Project p, Img img, int x, int y, PieceFile? piece, Dictionary<string, List<string>>? swap = null)
    {
        var c = img[x, y]; if (c == null) return null;
        if (swap != null)
        {
            foreach (var (swapRole, swapCols) in swap) if (swapCols.IndexOf(c) is >= 0 and var si) return (swapRole, SwapRoles.KeyIndex(si, swapCols.Count));
            return null;
        }
        if (piece != null)
        {
            foreach (var (_, r) in piece.Roles)
                if (r.Colors is { Count: > 0 } cols && SwapRoles.All.Contains(r.Swatch) && cols.IndexOf(c) is >= 0 and var i) return (r.Swatch, SwapRoles.KeyIndex(i, cols.Count));
            return null;
        }
        var sh = img.ShadeAt(p.Theme, x, y); if (sh == null) return null;
        var role = SwapRoles.RoleOfMaterial(sh.Value.Material); if (role == null) return null;
        return (role, SwapRoles.KeyIndex(sh.Value.Level, p.Theme.File.Ramps[sh.Value.Material].Length));
    }

    /// <param name="swatch">Colours for a role (four hex values) to draw instead of the theme's; null leaves the theme colour. For the exported sheets pass the key colours.</param>
    public static byte[] ToRgba(Project p, Img img, Func<string, string[]?> swatch, PieceFile? piece, Dictionary<string, List<string>>? portraitSwap = null)
    {
        var o = new byte[img.W * img.H * 4];
        for (int i = 0; i < img.C.Length; i++)
        {
            var c = img.C[i]; if (c == null) continue; int x = i % img.W, y = i / img.W;
            Rgb rgb;
            if (RoleOf(p, img, x, y, piece, portraitSwap) is { } rl && swatch(rl.Role) is { } cols) rgb = Rgb.FromHex(cols[Math.Clamp(rl.Level, 0, cols.Length - 1)]);
            else rgb = p.Theme.Resolve(c);
            o[i * 4] = rgb.R; o[i * 4 + 1] = rgb.G; o[i * 4 + 2] = rgb.B; o[i * 4 + 3] = 255;
        }
        return o;
    }
}

/// <summary>Saves characters.json.</summary>
public sealed class SetGenerationRulesCommand(CharacterRulesFile file) : Command
{
    private CharacterRulesFile? _old;
    public override string Name => "Set generation rules";
    public override void Validate(Project p)
    {
        foreach (var (kind, r) in file.Rules)
        {
            if (kind is not ("player" or "woman" or "townsfolk" or "mob")) throw new CommandException($"rules: kind '{kind}' must be player, woman, townsfolk or mob.");
            if (r.Bodies.Count == 0 || r.Bodies.Values.Any(w => w < 0) || r.Bodies.Values.All(w => w == 0)) throw new CommandException($"rules.{kind}.bodies: name at least one body with a positive weight.");
            foreach (var b in r.Bodies.Keys) BodyLibrary.Get(p, b, $"rules.{kind}.bodies");
            foreach (var (slot, list) in r.Slots)
            {
                if (list.Any(e => e.Weight < 0)) throw new CommandException($"rules.{kind}.slots.{slot}: weights cannot be negative.");
                foreach (var e in list) if (e.Id != null && !p.Pieces.ContainsKey(e.Id)) throw new CommandException($"rules.{kind}.slots.{slot}: piece '{e.Id}' does not exist. Pieces: {string.Join(", ", p.Pieces.Keys)}.");
            }
            foreach (var (role, names) in r.Swatches ?? new())
            {
                if (!SwapRoles.All.Contains(role)) throw new CommandException($"rules.{kind}.swatches: role '{role}' must be one of {string.Join(", ", SwapRoles.All)}.");
                foreach (var n in names) if (file.Swatches == null || !file.Swatches.TryGetValue(role, out var sw) || !sw.ContainsKey(n)) throw new CommandException($"rules.{kind}.swatches.{role}: swatch '{n}' is not defined. Define it under swatches.{role}.");
            }
        }
        foreach (var (role, all) in file.Swatches ?? new())
        {
            if (!SwapRoles.All.Contains(role)) throw new CommandException($"swatches: role '{role}' must be one of {string.Join(", ", SwapRoles.All)}.");
            foreach (var (n, cols) in all) { Ids.Require(n, $"swatches.{role}"); if (cols.Count != SwapRoles.Levels || cols.Any(h => !System.Text.RegularExpressions.Regex.IsMatch(h, "^#[0-9a-fA-F]{6}$"))) throw new CommandException($"swatches.{role}.{n}: needs exactly {SwapRoles.Levels} colours as #rrggbb, dark to light."); }
        }
    }
    public override void Apply(Project p) { _old = p.CharacterRules; p.CharacterRules = file; }
    public override void Undo(Project p) => p.CharacterRules = _old;
}

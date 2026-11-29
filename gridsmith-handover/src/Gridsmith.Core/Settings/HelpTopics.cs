using System.Reflection;
namespace Gridsmith.Core.Settings;

public sealed record HelpTopic(string Id, string Title, string Markdown);

/// <summary>The help shipped inside the app (docs/help/*.md) and the third-party notices.</summary>
public static class HelpTopics
{
    private static readonly Assembly Asm = typeof(HelpTopics).Assembly;
    private static List<HelpTopic>? _all;

    public static IReadOnlyList<HelpTopic> All
    {
        get
        {
            if (_all != null) return _all;
            var list = new List<HelpTopic>();
            foreach (var name in Asm.GetManifestResourceNames().Where(n => n.StartsWith("help/") && n.EndsWith(".md")).OrderBy(n => n, StringComparer.Ordinal))
            {
                string text = Read(name); string id = name["help/".Length..^3]; int dash = id.IndexOf('-'); if (dash > 0 && dash <= 3) id = id[(dash + 1)..];
                string title = text.Split('\n').FirstOrDefault(l => l.StartsWith("# "))?[2..].Trim() ?? id;
                list.Add(new HelpTopic(id, title, text));
            }
            return _all = list;
        }
    }

    public static HelpTopic Get(string id) => All.FirstOrDefault(t => t.Id == id) ?? throw new ArgumentException($"no help topic '{id}'. Topics: {string.Join(", ", All.Select(t => t.Id))}.");

    /// <summary>THIRD-PARTY-NOTICES.md as shipped.</summary>
    public static string Notices => Read("notices/THIRD-PARTY-NOTICES.md");

    private static string Read(string resource)
    {
        using var s = Asm.GetManifestResourceStream(resource) ?? throw new InvalidOperationException("missing resource " + resource);
        using var r = new StreamReader(s); return r.ReadToEnd();
    }
}

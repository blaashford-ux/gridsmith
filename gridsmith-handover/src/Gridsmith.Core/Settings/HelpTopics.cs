using System.Reflection;
using System.Text.RegularExpressions;
namespace Gridsmith.Core.Settings;

public sealed record HelpTopic(string Id, string Title, string Markdown)
{
    /// <summary>The topic ids this page links to, written [text](topic-id).</summary>
    public IReadOnlyList<string> Links => HelpTopics.LinkRx.Matches(Markdown).Select(m => m.Groups[2].Value).Where(t => !t.Contains("://")).Distinct().ToList();
}

/// <summary>One search result: the topic, how well it matched, and the line that matched best.</summary>
public sealed record HelpHit(HelpTopic Topic, int Score, string Snippet);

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

    /// <summary>[text](target): the target is a topic id, or a web address.</summary>
    internal static readonly Regex LinkRx = new(@"\[([^\]]+)\]\(([^)\s]+)\)", RegexOptions.Compiled);

    /// <summary>
    /// Searches every topic. All the words must appear somewhere in the page (case does not matter). A word in the title counts most, then one in a heading, then each use in the text.
    /// Results come best first, ties in page order.
    /// </summary>
    public static List<HelpHit> Search(string query)
    {
        var words = query.Split([' ', '\t'],StringSplitOptions.RemoveEmptyEntries).Select(w => w.ToLowerInvariant()).Distinct().ToList();
        var hits = new List<HelpHit>(); if (words.Count == 0) return hits;
        int order = 0; var ranked = new List<(HelpHit Hit, int Order)>();
        foreach (var t in All)
        {
            string body = t.Markdown.ToLowerInvariant(); string title = t.Title.ToLowerInvariant(); order++;
            if (words.Any(w => !body.Contains(w) && !title.Contains(w))) continue;
            int score = 0; string? best = null; int bestScore = -1;
            foreach (var w in words)
            {
                if (title.Contains(w)) score += 40;
                foreach (var line in t.Markdown.Split('\n'))
                {
                    string l = line.ToLowerInvariant(); if (!l.Contains(w)) continue;
                    int n = Regex.Matches(l, Regex.Escape(w)).Count; score += l.StartsWith('#') ? 12 : n;
                    int ls = words.Count(x => l.Contains(x)) * 10 + (l.StartsWith('#') ? 5 : 0) + Math.Min(n, 3);
                    if (ls > bestScore) { bestScore = ls; best = line; }
                }
            }
            ranked.Add((new HelpHit(t, score, Snippet(best ?? t.Title)), order));
        }
        return ranked.OrderByDescending(r => r.Hit.Score).ThenBy(r => r.Order).Select(r => r.Hit).ToList();
    }

    /// <summary>A line of markdown as plain text for a result list.</summary>
    public static string Snippet(string line)
    {
        string t = LinkRx.Replace(line, "$1").Replace("**", "").Replace("`", "").TrimStart('#', '-', '*', '|', ' ', '>').Trim();
        t = Regex.Replace(t, @"\s*\|\s*", "  ");
        return t.Length > 150 ? t[..147] + "..." : t;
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

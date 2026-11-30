namespace Gridsmith.Core.Audio;

/// <summary>The starter sounds shipped with the app. Read-only; save_sound copies one into a project so it can be changed.</summary>
public static class SoundLibrary
{
    private static readonly System.Reflection.Assembly Asm = typeof(SoundLibrary).Assembly;
    private static readonly Dictionary<string, SoundFile> Cache = new();

    public static IReadOnlyList<string> Ids() =>
        Asm.GetManifestResourceNames().Where(n => n.StartsWith("sounds/") && n.EndsWith(".sound.json")).Select(n => n["sounds/".Length..^".sound.json".Length]).OrderBy(s => s, StringComparer.Ordinal).ToList();

    public static SoundFile? Get(string id)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(id, out var r)) return r;
            using var s = Asm.GetManifestResourceStream($"sounds/{id}.sound.json"); if (s == null) return null;
            using var ms = new MemoryStream(); s.CopyTo(ms);
            return Cache[id] = SoundJson.Read(ms.ToArray(), $"library sound {id}");
        }
    }
}

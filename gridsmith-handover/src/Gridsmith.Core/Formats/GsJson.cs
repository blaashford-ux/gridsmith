using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace Gridsmith.Core.Formats;

public sealed class FormatException2(string message) : Exception(message);

public static class GsJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        IndentSize = 1,
        NewLine = "\n",
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Stable bytes: UTF-8 without BOM, indent 1, LF, trailing newline.</summary>
    public static byte[] ToBytes<T>(T value)
    {
        string s = JsonSerializer.Serialize(value, Options) + "\n";
        return new UTF8Encoding(false).GetBytes(s);
    }

    /// <summary>Stable bytes for a free-form JSON tree (manifests, sheet data): same formatting as typed files.</summary>
    public static byte[] NodeToBytes(System.Text.Json.Nodes.JsonNode node) =>
        new UTF8Encoding(false).GetBytes(node.ToJsonString(Options) + "\n");

    /// <summary>Reads a versioned file. Unknown major versions are refused with a clear message.</summary>
    public static T Read<T>(byte[] bytes, string expectedName, int supportedMajor, string what)
    {
        string text = Encoding.UTF8.GetString(bytes).TrimStart('﻿');
        string format;
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (!doc.RootElement.TryGetProperty("format", out var f) || f.ValueKind != JsonValueKind.String)
                throw new FormatException2($"{what}: missing 'format' field (expected \"{expectedName}/{supportedMajor}\").");
            format = f.GetString()!;
        }
        catch (JsonException e) { throw new FormatException2($"{what}: not valid JSON ({e.Message})"); }

        int slash = format.IndexOf('/');
        if (slash < 0 || format[..slash] != expectedName || !int.TryParse(format[(slash + 1)..], out int major))
            throw new FormatException2($"{what}: format \"{format}\" is not \"{expectedName}/N\".");
        if (major > supportedMajor)
            throw new FormatException2($"{what}: format \"{format}\" is newer than this version of Gridsmith supports ({expectedName}/{supportedMajor}). Update Gridsmith to open it.");
        // Older majors would be migrated here. None exist yet.
        try { return JsonSerializer.Deserialize<T>(text, Options) ?? throw new FormatException2($"{what}: empty file."); }
        catch (JsonException e) { throw new FormatException2($"{what}: {e.Message}"); }
    }

    /// <summary>Atomic write: temp file in the same folder, then replace.</summary>
    public static void WriteAtomic(string path, byte[] bytes)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        string tmp = path + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, path, overwrite: true);
    }
}

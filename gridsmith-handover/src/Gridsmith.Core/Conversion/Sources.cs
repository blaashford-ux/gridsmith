using System.Runtime.CompilerServices;
namespace Gridsmith.Core.Conversion;

/// <summary>Decoded source images, cached against the byte array that produced them.</summary>
public static class Sources
{
    private static readonly ConditionalWeakTable<byte[], SourceImage> Cache = new();
    public static SourceImage Get(string path, byte[] bytes)
    {
        _ = path;
        if (Cache.TryGetValue(bytes, out var img)) return img;
        img = SourceImage.Decode(bytes);
        Cache.Add(bytes, img);
        return img;
    }
}

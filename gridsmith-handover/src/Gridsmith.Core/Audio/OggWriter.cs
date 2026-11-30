using OggVorbisEncoder;
namespace Gridsmith.Core.Audio;

/// <summary>Ogg Vorbis for the game (mono). Uses the managed OggVorbisEncoder library (MIT) with a fixed stream serial, so the same samples give the same file.</summary>
public static class OggWriter
{
    private const int Chunk = 1024;

    public static byte[] Encode(float[] samples, int rate, float quality = 0.5f)
    {
        var info = VorbisInfo.InitVariableBitRate(1, rate, quality);
        var stream = new OggStream(4711);
        var comments = new Comments(); comments.AddTag("ENCODER", "Gridsmith");
        stream.PacketIn(HeaderPacketBuilder.BuildInfoPacket(info));
        stream.PacketIn(HeaderPacketBuilder.BuildCommentsPacket(comments));
        stream.PacketIn(HeaderPacketBuilder.BuildBooksPacket(info));
        using var ms = new MemoryStream();
        void Flush(bool force) { while (stream.PageOut(out OggPage page, force)) { ms.Write(page.Header, 0, page.Header.Length); ms.Write(page.Body, 0, page.Body.Length); } }
        Flush(true);

        var state = ProcessingState.Create(info);
        // The encoder's final page reports a position one chunk short (measured: always exactly 1024 samples), so a player would cut the end
        // off. Encoding 1024 silent samples more makes the reported length, and the audible length, exactly the sound's own.
        var padded = new float[samples.Length + Chunk]; Array.Copy(samples, padded, samples.Length);
        var channel = new float[1][]; channel[0] = padded; samples = padded;
        // write every chunk, then the end-of-stream marker (even when the length is not a multiple of the chunk size)
        for (int at = 0; ; at += Chunk)
        {
            bool end = at >= samples.Length;
            if (end) state.WriteEndOfStream(); else state.WriteData(channel, Math.Min(Chunk, samples.Length - at), at);
            while (!stream.Finished && state.PacketOut(out OggPacket packet)) { stream.PacketIn(packet); Flush(false); }
            if (end) break;
        }
        Flush(true);
        return ms.ToArray();
    }
}

using System.Buffers.Binary;
namespace Gridsmith.Core.Audio;

/// <summary>Mono 16-bit PCM WAV: written for export and for the app's SoundPlayer, read back by tests.</summary>
public static class Wav
{
    public static short[] ToPcm16(float[] x)
    {
        var o = new short[x.Length];
        for (int i = 0; i < x.Length; i++) o[i] = (short)Math.Clamp((int)Math.Round(x[i] * 32767.0), -32768, 32767);
        return o;
    }

    public static byte[] Write(float[] samples, int rate) => Write(ToPcm16(samples), rate);

    public static byte[] Write(short[] pcm, int rate)
    {
        int data = pcm.Length * 2; var b = new byte[44 + data];
        void S(int at, string s) { for (int i = 0; i < 4; i++) b[at + i] = (byte)s[i]; }
        S(0, "RIFF"); BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), 36 + data); S(8, "WAVE"); S(12, "fmt ");
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(16), 16); BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(20), 1); BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(24), rate); BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(28), rate * 2);
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(32), 2); BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(34), 16);
        S(36, "data"); BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(40), data);
        for (int i = 0; i < pcm.Length; i++) BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(44 + i * 2), pcm[i]);
        return b;
    }

    public static (float[] Samples, int Rate) Read(byte[] wav)
    {
        if (wav.Length < 44 || wav[0] != 'R' || wav[8] != 'W') throw new FormatException("not a WAV file");
        int rate = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24)), data = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(40));
        var o = new float[data / 2];
        for (int i = 0; i < o.Length; i++) o[i] = BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(44 + i * 2)) / 32768f;
        return (o, rate);
    }
}

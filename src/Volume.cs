using System.Buffers.Binary;

namespace Reframed;

static class Volume
{
    const double Level = 0.5;

    static readonly string Cache = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create),
        "Reframed", "sounds");

    public static string Quieter(string file)
    {
        try
        {
            var copy = Path.Combine(Cache, $"{(int)(Level * 100)}-{Path.GetFileName(file)}");
            if (File.Exists(copy) && File.GetLastWriteTimeUtc(copy) >= File.GetLastWriteTimeUtc(file)) return copy;
            var bytes = File.ReadAllBytes(file);
            if (!Lower(bytes)) return file;
            Directory.CreateDirectory(Cache);
            File.WriteAllBytes(copy, bytes);
            return copy;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return file; }
    }

    static bool Lower(Span<byte> wave)
    {
        if (wave.Length < 12 || !wave[..4].SequenceEqual("RIFF"u8) || !wave[8..12].SequenceEqual("WAVE"u8)) return false;
        int format = 0, bits = 0;
        for (var at = 12; at + 8 <= wave.Length;)
        {
            var name = wave.Slice(at, 4);
            var size = BinaryPrimitives.ReadInt32LittleEndian(wave[(at + 4)..]);
            if (size < 0) return false;
            var body = wave.Slice(at + 8, Math.Min(size, wave.Length - at - 8));
            if (name.SequenceEqual("fmt "u8) && body.Length >= 16)
            {
                format = BinaryPrimitives.ReadUInt16LittleEndian(body);
                bits = BinaryPrimitives.ReadUInt16LittleEndian(body[14..]);
                if (format == 0xFFFE && body.Length >= 26) format = BinaryPrimitives.ReadUInt16LittleEndian(body[24..]);
            }
            else if (name.SequenceEqual("data"u8)) return Scale(body, format, bits);
            at += 8 + size + (size & 1);
        }
        return false;
    }

    static bool Scale(Span<byte> data, int format, int bits)
    {
        switch (format, bits)
        {
            case (1, 16):
                for (var i = 0; i + 2 <= data.Length; i += 2)
                    BinaryPrimitives.WriteInt16LittleEndian(data[i..],
                        (short)(BinaryPrimitives.ReadInt16LittleEndian(data[i..]) * Level));
                return true;
            case (1, 24):
                for (var i = 0; i + 3 <= data.Length; i += 3)
                {
                    var sample = (int)((((data[i] << 8) | (data[i + 1] << 16) | (data[i + 2] << 24)) >> 8) * Level);
                    data[i] = (byte)sample;
                    data[i + 1] = (byte)(sample >> 8);
                    data[i + 2] = (byte)(sample >> 16);
                }
                return true;
            case (3, 32):
                for (var i = 0; i + 4 <= data.Length; i += 4)
                    BinaryPrimitives.WriteSingleLittleEndian(data[i..],
                        (float)(BinaryPrimitives.ReadSingleLittleEndian(data[i..]) * Level));
                return true;
            default:
                return false;
        }
    }
}

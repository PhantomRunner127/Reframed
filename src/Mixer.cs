using System.Buffers.Binary;
using System.Diagnostics;

namespace Reframed;

sealed class Mixer(string program, params string[] arguments)
{
    public const int Rate = 44100;
    const int Lead = Rate / 20, WakeUp = Rate / 12, Largest = Rate / 10, IdleLimit = Rate * 10;

    sealed class Voice(short[] samples, int frame)
    {
        public readonly short[] Samples = samples;
        public int Frame = frame;
    }

    readonly Lock _gate = new();
    readonly List<Voice> _voices = [];
    readonly Dictionary<string, short[]?> _clips = [];
    bool _running, _broken;

    public bool Play(string file)
    {
        lock (_gate)
        {
            if (_broken) return false;
            if (!_clips.TryGetValue(file, out var samples)) _clips[file] = samples = Decode(file);
            if (samples is null) return false;
            if (_voices.Count >= 8) _voices.RemoveAt(0);
            _voices.Add(new Voice(samples, _running ? 0 : -WakeUp));
            if (_running) return true;
            _running = true;
            new Thread(Run) { IsBackground = true, Name = "sounds" }.Start();
            return true;
        }
    }

    void Run()
    {
        try
        {
            var info = new ProcessStartInfo(program) { RedirectStandardInput = true };
            foreach (var argument in arguments) info.ArgumentList.Add(argument);
            info.Environment.Remove("LD_LIBRARY_PATH");
            info.Environment.Remove("LD_PRELOAD");
            using var process = Process.Start(info)!;
            var output = process.StandardInput.BaseStream;
            var clock = Stopwatch.StartNew();
            long written = 0;
            var idle = 0;
            var buffer = new byte[Largest * 4];

            while (true)
            {
                var target = (long)(clock.Elapsed.TotalSeconds * Rate) + Lead;
                var frames = (int)Math.Min(target - written, Largest);
                if (frames > 0)
                {
                    lock (_gate)
                    {
                        idle = _voices.Count == 0 ? idle + frames : 0;
                        if (idle > IdleLimit)
                        {
                            _running = false;
                            break;
                        }
                        Mix(buffer.AsSpan(0, frames * 4));
                    }
                    output.Write(buffer, 0, frames * 4);
                    output.Flush();
                    written = target;
                }
                Thread.Sleep(8);
            }
            process.StandardInput.Close();
            process.WaitForExit(2000);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            lock (_gate)
            {
                _broken = true;
                _running = false;
                _voices.Clear();
            }
        }
    }

    void Mix(Span<byte> buffer)
    {
        for (var frame = 0; frame < buffer.Length / 4; frame++)
        {
            int left = 0, right = 0;
            foreach (var voice in _voices)
            {
                var at = voice.Frame++ * 2;
                if (at < 0 || at + 1 >= voice.Samples.Length) continue;
                left += voice.Samples[at];
                right += voice.Samples[at + 1];
            }
            BinaryPrimitives.WriteInt16LittleEndian(buffer[(frame * 4)..], (short)Math.Clamp(left, short.MinValue, short.MaxValue));
            BinaryPrimitives.WriteInt16LittleEndian(buffer[(frame * 4 + 2)..], (short)Math.Clamp(right, short.MinValue, short.MaxValue));
        }
        _voices.RemoveAll(v => v.Frame * 2 >= v.Samples.Length);
    }

    static short[]? Decode(string file)
    {
        try
        {
            ReadOnlySpan<byte> wave = File.ReadAllBytes(file);
            if (wave.Length < 12 || !wave[..4].SequenceEqual("RIFF"u8) || !wave[8..12].SequenceEqual("WAVE"u8)) return null;
            int channels = 0, rate = 0, bits = 0;
            for (var at = 12; at + 8 <= wave.Length;)
            {
                var name = wave.Slice(at, 4);
                var size = BinaryPrimitives.ReadInt32LittleEndian(wave[(at + 4)..]);
                if (size < 0) return null;
                var body = wave.Slice(at + 8, Math.Min(size, wave.Length - at - 8));
                if (name.SequenceEqual("fmt "u8) && body.Length >= 16)
                {
                    channels = BinaryPrimitives.ReadUInt16LittleEndian(body[2..]);
                    rate = BinaryPrimitives.ReadInt32LittleEndian(body[4..]);
                    bits = BinaryPrimitives.ReadUInt16LittleEndian(body[14..]);
                }
                else if (name.SequenceEqual("data"u8))
                    return bits == 16 && channels is 1 or 2 && rate > 0 ? Convert(body, channels, rate) : null;
                at += 8 + size + (size & 1);
            }
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    static short[] Convert(ReadOnlySpan<byte> data, int channels, int rate)
    {
        var count = data.Length / (2 * channels);
        var frames = (int)((long)count * Rate / rate);
        var samples = new short[frames * 2];
        for (var i = 0; i < frames; i++)
        {
            var from = (int)((long)i * rate / Rate) * 2 * channels;
            samples[i * 2] = BinaryPrimitives.ReadInt16LittleEndian(data[from..]);
            samples[i * 2 + 1] = BinaryPrimitives.ReadInt16LittleEndian(data[(from + (channels - 1) * 2)..]);
        }
        return samples;
    }
}

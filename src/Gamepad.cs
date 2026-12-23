using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Reframed;

[Flags]
enum Pad
{
    None = 0, Up = 1, Down = 2, Left = 4, Right = 8, A = 16, B = 32, LB = 64, RB = 128, Start = 256,
}

sealed class EvdevState
{
    const ushort KeyEvent = 1, AxisEvent = 3;
    const short StickThreshold = 16000;

    readonly object _lock = new();
    Pad _buttons, _hat, _stick, _latched;

    public void Feed(ReadOnlySpan<byte> packet)
    {
        var type = BinaryPrimitives.ReadUInt16LittleEndian(packet[16..]);
        var code = BinaryPrimitives.ReadUInt16LittleEndian(packet[18..]);
        var value = BinaryPrimitives.ReadInt32LittleEndian(packet[20..]);

        lock (_lock)
        {
            if (type == KeyEvent)
            {
                var button = code switch
                {
                    0x130 => Pad.A, 0x131 => Pad.B, 0x136 => Pad.LB, 0x137 => Pad.RB, 0x13b => Pad.Start,
                    0x220 => Pad.Up, 0x221 => Pad.Down, 0x222 => Pad.Left, 0x223 => Pad.Right,
                    _ => Pad.None,
                };
                _buttons = value == 0 ? _buttons & ~button : _buttons | button;
            }
            else if (type == AxisEvent)
            {
                switch (code)
                {
                    case 0: _stick = Axis(_stick, Pad.Left, Pad.Right, value, StickThreshold); break;
                    case 1: _stick = Axis(_stick, Pad.Up, Pad.Down, value, StickThreshold); break;
                    case 16: _hat = Axis(_hat, Pad.Left, Pad.Right, value, 0); break;
                    case 17: _hat = Axis(_hat, Pad.Up, Pad.Down, value, 0); break;
                }
            }
            _latched |= _buttons | _hat | _stick;
        }
    }

    static Pad Axis(Pad current, Pad negative, Pad positive, int value, int threshold) =>
        (current & ~(negative | positive)) |
        (value < -threshold ? negative : value > threshold ? positive : Pad.None);

    public Pad Take()
    {
        lock (_lock)
        {
            var result = _buttons | _hat | _stick | _latched;
            _latched = Pad.None;
            return result;
        }
    }
}

sealed partial class Gamepad
{
    const long RepeatDelay = 420, RepeatEvery = 130;
    const Pad Directions = Pad.Up | Pad.Down | Pad.Left | Pad.Right;

    readonly Dictionary<string, EvdevState> _devices = [];
    Pad _held;
    long _nextScan, _nextRepeat;
    bool _xinput = OperatingSystem.IsWindows();

    [StructLayout(LayoutKind.Sequential)]
    struct XInputState
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    [LibraryImport("xinput1_4.dll")]
    private static partial uint XInputGetState(uint user, out XInputState state);

    public int DeviceCount
    {
        get { lock (_devices) return _devices.Count; }
    }

    public IEnumerable<Pad> Poll()
    {
        var now = Environment.TickCount64;
        var current = OperatingSystem.IsLinux() ? ReadEvdev(now) : ReadXInput();
        var pressed = current & ~_held;

        if ((pressed & Directions) != 0) _nextRepeat = now + RepeatDelay;
        else if ((current & Directions) != 0 && now >= _nextRepeat)
        {
            pressed |= current & Directions;
            _nextRepeat = now + RepeatEvery;
        }
        _held = current;

        return Enum.GetValues<Pad>().Where(p => p != Pad.None && pressed.HasFlag(p));
    }

    Pad ReadXInput()
    {
        var result = Pad.None;
        if (!_xinput) return result;
        try
        {
            for (uint user = 0; user < 4; user++)
            {
                if (XInputGetState(user, out var s) != 0) continue;
                if ((s.Buttons & 0x0001) != 0 || s.LeftY > 16000) result |= Pad.Up;
                if ((s.Buttons & 0x0002) != 0 || s.LeftY < -16000) result |= Pad.Down;
                if ((s.Buttons & 0x0004) != 0 || s.LeftX < -16000) result |= Pad.Left;
                if ((s.Buttons & 0x0008) != 0 || s.LeftX > 16000) result |= Pad.Right;
                if ((s.Buttons & 0x0010) != 0) result |= Pad.Start;
                if ((s.Buttons & 0x0100) != 0) result |= Pad.LB;
                if ((s.Buttons & 0x0200) != 0) result |= Pad.RB;
                if ((s.Buttons & 0x1000) != 0) result |= Pad.A;
                if ((s.Buttons & 0x2000) != 0) result |= Pad.B;
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { _xinput = false; }
        return result;
    }

    Pad ReadEvdev(long now)
    {
        if (now >= _nextScan)
        {
            _nextScan = now + 2000;
            Scan();
        }
        lock (_devices)
            return _devices.Values.Aggregate(Pad.None, (all, device) => all | device.Take());
    }

    void Scan()
    {
        try
        {
            foreach (var folder in Directory.GetDirectories("/sys/class/input", "event*"))
            {
                var path = "/dev/input/" + Path.GetFileName(folder);
                lock (_devices)
                    if (_devices.ContainsKey(path)) continue;
                if (IsGamepad(folder)) Open(path);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static bool IsGamepad(string folder)
    {
        var file = Path.Combine(folder, "device", "capabilities", "key");
        return File.Exists(file) && HasGamepadButton(File.ReadAllText(file));
    }

    public static bool HasGamepadButton(string capabilities)
    {
        const int button = 0x130;
        var words = capabilities.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var index = words.Length - 1 - button / 64;
        return index >= 0
            && ulong.TryParse(words[index].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var word)
            && (word & (1UL << (button % 64))) != 0;
    }

    void Open(string path)
    {
        FileStream stream;
        try { stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 0); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }

        var state = new EvdevState();
        lock (_devices) _devices[path] = state;

        new Thread(() =>
        {
            var packet = new byte[24];
            try
            {
                using (stream)
                    while (true)
                    {
                        stream.ReadExactly(packet);
                        state.Feed(packet);
                    }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            lock (_devices) _devices.Remove(path);
        }) { IsBackground = true }.Start();
    }
}

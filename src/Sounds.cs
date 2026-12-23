using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Reframed;

static partial class Sounds
{
    public const string Move = "deck_ui_navigation";
    public const string Activate = "deck_ui_default_activation";
    public const string Tab = "deck_ui_tab_transition_01";
    public const string Open = "deck_ui_into_game_detail";
    public const string Back = "deck_ui_out_of_game_detail";
    public const string Launch = "deck_ui_launch_game";
    public const string ShowModal = "deck_ui_show_modal";
    public const string HideModal = "deck_ui_hide_modal";
    public const string Success = "confirmation_positive";
    public const string Failure = "confirmation_negative";

    static readonly string? Folder = FindFolder();
    static readonly string? Player = OperatingSystem.IsLinux() ? FindPlayer() : null;
    static readonly Mixer? Stream = OperatingSystem.IsLinux() && Find("pacat") is { } pacat
        ? new Mixer(pacat, "--format=s16le", $"--rate={Mixer.Rate}", "--channels=2", "--latency-msec=40",
            "--client-name=Reframed")
        : null;
    static readonly Queue<string> Playing = new();
    static long _lastPlayed;
    static int _count;

    [LibraryImport("winmm.dll", EntryPoint = "mciSendStringW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MciSend(string command, IntPtr result, int length, IntPtr callback);

    static string? FindFolder()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roots = OperatingSystem.IsWindows()
            ? [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")]
            : new[] { Path.Combine(home, ".steam", "steam"), Path.Combine(home, ".local", "share", "Steam") };
        return roots.Select(r => Path.Combine(r, "steamui", "sounds")).FirstOrDefault(Directory.Exists);
    }

    static string? Find(string name) => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':')
        .Select(folder => Path.Combine(folder, name))
        .FirstOrDefault(File.Exists);

    static string? FindPlayer() => Find("pw-play") ?? Find("paplay") ?? Find("aplay");

    public static bool Enabled { get; set; } = true;

    public static void Play(string name)
    {
        if (!Enabled || Folder is null) return;
        var file = Path.Combine(Folder, name + ".wav");
        var now = Environment.TickCount64;
        if (!File.Exists(file) || (name == Move && now - _lastPlayed < 60)) return;
        _lastPlayed = now;

        try
        {
            var quiet = Volume.Quieter(file);
            if (OperatingSystem.IsWindows()) PlayOnWindows(quiet);
            else if (Stream?.Play(quiet) != true && Player is not null) Start(Player, quiet);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException
                                      or DllNotFoundException) { }
    }

    static void PlayOnWindows(string file)
    {
        var alias = $"reframed{_count++}";
        if (MciSend($"open \"{file}\" type mpegvideo alias {alias}", IntPtr.Zero, 0, IntPtr.Zero) != 0) return;
        MciSend($"play {alias}", IntPtr.Zero, 0, IntPtr.Zero);
        Playing.Enqueue(alias);
        if (Playing.Count > 12) MciSend($"close {Playing.Dequeue()}", IntPtr.Zero, 0, IntPtr.Zero);
    }

    static void Start(string player, string file)
    {
        var info = new ProcessStartInfo(player);
        info.ArgumentList.Add(file);
        info.Environment.Remove("LD_LIBRARY_PATH");
        info.Environment.Remove("LD_PRELOAD");
        var process = Process.Start(info);
        if (process is null) return;
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) => process.Dispose();
    }
}

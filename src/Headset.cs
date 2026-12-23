using System.Diagnostics;

namespace Reframed;

static class Headset
{
    public static readonly string? SteamOsVersion = ReadVersion();

    static string? ReadVersion()
    {
        try
        {
            return File.ReadLines("/etc/os-release")
                .Where(line => line.StartsWith("VERSION_ID=", StringComparison.Ordinal))
                .Select(line => line["VERSION_ID=".Length..].Trim('"', ' '))
                .FirstOrDefault();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static bool IsBroken(Mod mod, string? version) =>
        version is not null && mod.BrokenOn is { } broken
        && broken.Any(b => version == b || version.StartsWith(b + ".", StringComparison.Ordinal));

    public static async Task<bool> RestartAsync()
    {
        try
        {
            var info = new ProcessStartInfo("systemctl");
            info.ArgumentList.Add("reboot");
            info.Environment.Remove("LD_LIBRARY_PATH");
            info.Environment.Remove("LD_PRELOAD");
            using var process = Process.Start(info)!;
            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}

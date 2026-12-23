using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Reframed;

public sealed partial class ModRunner
{
    public static bool Preview => !OperatingSystem.IsLinux();

    readonly string _state = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create),
        "Reframed", Preview ? "preview" : "installed");

    Process? _process;
    bool _cancelled;

    public bool Cancelled => _cancelled;

    string Marker(Mod mod) => Path.Combine(_state, mod.Id);

    public string? InstalledVersion(Mod mod)
    {
        var version = File.Exists(Marker(mod)) ? File.ReadAllText(Marker(mod)).Trim() : null;
        if (Preview || string.IsNullOrEmpty(mod.Check)) return version;

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var path = mod.Check.StartsWith("~/") ? Path.Combine(home, mod.Check[2..]) : mod.Check;
        return File.Exists(path) || Directory.Exists(path) ? version ?? "" : null;
    }

    public async Task<bool> RunAsync(Mod mod, bool uninstall, Action<string> output)
    {
        var ok = await RunScriptAsync(mod.Id, uninstall ? mod.Uninstall : mod.Install, output);
        if (ok)
        {
            if (uninstall) File.Delete(Marker(mod));
            else await File.WriteAllTextAsync(Marker(mod), mod.Version);
        }
        return ok;
    }

    public async Task<bool> RunScriptAsync(string id, string commands, Action<string> output)
    {
        _cancelled = false;
        Directory.CreateDirectory(_state);
        if (!Preview) return await ExecuteAsync(id, commands, output);

        output("PREVIEW: this is not a Steam Frame, so nothing is executed.\n\n");
        foreach (var line in commands.Split('\n'))
        {
            if (_cancelled) break;
            output($"$ {line}\n");
            await Task.Delay(150);
        }
        return !_cancelled;
    }

    async Task<bool> ExecuteAsync(string id, string commands, Action<string> output)
    {
        var script = Path.Combine(_state, $".{id}.sh");
        await File.WriteAllTextAsync(script, $"set -e -o pipefail\ncd ~\n{commands}\n");

        var info = new ProcessStartInfo("script")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in new[] { "-qfec", $"bash '{script.Replace("'", "'\\''")}'", "/dev/null" })
            info.ArgumentList.Add(arg);
        info.Environment.Remove("LD_LIBRARY_PATH");
        info.Environment.Remove("LD_PRELOAD");
        info.Environment["TERM"] = "dumb";

        try
        {
            using var process = Process.Start(info)!;
            _process = process;
            await Task.WhenAll(Pump(process.StandardOutput, output), Pump(process.StandardError, output));
            await process.WaitForExitAsync();
            return !_cancelled && process.ExitCode == 0;
        }
        finally
        {
            _process = null;
            File.Delete(script);
        }
    }

    static async Task Pump(StreamReader reader, Action<string> output)
    {
        var buffer = new char[1024];
        int read;
        while ((read = await reader.ReadAsync(buffer)) > 0)
            output(AnsiCodes().Replace(new string(buffer, 0, read), ""));
    }

    public void Send(string line)
    {
        if (_process is not { } process) return;
        try
        {
            process.StandardInput.Write(line + "\n");
            process.StandardInput.Flush();
        }
        catch (Exception e) when (e is IOException or InvalidOperationException) { }
    }

    public void Cancel()
    {
        _cancelled = true;
        try { _process?.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { }
    }

    [GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-z]")]
    private static partial Regex AnsiCodes();
}

public sealed class Log
{
    readonly StringBuilder _text = new();
    bool _return;

    public void Append(string chunk)
    {
        foreach (var c in chunk)
        {
            if (c == '\r') { _return = true; continue; }
            if (_return && c != '\n')
                while (_text.Length > 0 && _text[^1] != '\n') _text.Length--;
            _return = false;
            _text.Append(c);
        }
        if (_text.Length > 60_000) _text.Remove(0, _text.Length - 50_000);
    }

    public override string ToString() => _text.ToString();
}

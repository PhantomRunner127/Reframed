using System.Globalization;

namespace Reframed;

sealed record InstallLog(string File, DateTime When, string Title, bool Ok);

static class InstallLogs
{
    const int Kept = 15;
    const string Stamp = "yyyyMMdd-HHmmss-fff";

    static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create),
        "Reframed", "logs");

    public static void Save(string title, bool ok, string output)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var name = $"{DateTime.Now.ToString(Stamp, CultureInfo.InvariantCulture)}.log";
            var header = $"{title}\n{(ok ? "ok" : "failed")}\n" +
                         $"Reframed {Updater.CurrentText}{(ModRunner.Preview ? " (preview)" : "")}\n\n";
            File.WriteAllText(Path.Combine(Folder, name), header + output);
            foreach (var old in Files().Skip(Kept)) File.Delete(old);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    static IEnumerable<string> Files() =>
        Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.log").OrderDescending() : [];

    public static List<InstallLog> List()
    {
        var logs = new List<InstallLog>();
        try
        {
            foreach (var file in Files())
            {
                var lines = File.ReadLines(file).Take(2).ToList();
                if (lines.Count < 2 || !DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file), Stamp,
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var when))
                    continue;
                logs.Add(new InstallLog(file, when, lines[0], lines[1] == "ok"));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return logs;
    }
}

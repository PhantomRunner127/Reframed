using System.Text.Json;

namespace Reframed;

static class Updater
{
    public const string Releases = "https://github.com/PhantomRunner127/Reframed/releases/latest";
    const string Api = "https://api.github.com/repos/PhantomRunner127/Reframed/releases/latest";

    static readonly Version Current = Trim(typeof(Updater).Assembly.GetName().Version!);

    public static string CurrentText => Current.ToString();

    static Version Trim(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    public static Version? Newer(string tag) =>
        Version.TryParse(tag.TrimStart('v', 'V'), out var parsed) && Trim(parsed) > Current ? Trim(parsed) : null;

    public static async Task<Version?> CheckAsync()
    {
        try
        {
            using var release = JsonDocument.Parse(await Http.Client.GetStringAsync(Api));
            return Newer(release.RootElement.GetProperty("tag_name").GetString() ?? "");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException
                                      or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    public static string Command
    {
        get
        {
            var script = Path.Combine(AppContext.BaseDirectory, "update.sh");
            return $"sh '{script.Replace("'", "'\\''")}'";
        }
    }
}

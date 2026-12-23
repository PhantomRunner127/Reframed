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

    public static string? Notes { get; private set; }

    public static async Task<(string Tag, string Notes)> LatestAsync()
    {
        using var release = JsonDocument.Parse(await Http.Client.GetStringAsync(Api));
        var tag = release.RootElement.GetProperty("tag_name").GetString() ?? "";
        var body = release.RootElement.TryGetProperty("body", out var text) ? text.GetString() : null;
        Notes = string.IsNullOrWhiteSpace(body) ? "This release has no changelog." : body;
        return (tag, Notes);
    }

    public static async Task<(Version? Newer, string Message)> CheckAsync()
    {
        try
        {
            var (tag, _) = await LatestAsync();
            return Newer(tag) is { } version
                ? (version, $"Version {version} is available. You have {CurrentText}.")
                : (null, $"You are up to date. You have {CurrentText}, the latest release is {tag}.");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException
                                      or KeyNotFoundException or InvalidOperationException)
        {
            return (null, $"Could not check for updates: {e.Message}");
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

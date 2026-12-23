using System.Text.RegularExpressions;

namespace Reframed;

static partial class ModUpdates
{
    static readonly HttpClient Client = Create();

    static HttpClient Create()
    {
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(10),
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Reframed");
        return client;
    }

    [GeneratedRegex(@"^https://github\.com/([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+?)(\.git)?(?:[/?#]|$)")]
    private static partial Regex Repository();

    public static async Task<string?> LatestAsync(Mod mod)
    {
        var match = Repository().Match(mod.Homepage ?? "");
        if (!match.Success) return null;
        var url = $"https://github.com/{match.Groups[1].Value}/{match.Groups[2].Value}/releases/latest";
        try
        {
            using var response = await Client.SendAsync(new HttpRequestMessage(HttpMethod.Head, url));
            var location = response.Headers.Location?.ToString();
            const string marker = "/releases/tag/";
            var at = location?.IndexOf(marker, StringComparison.Ordinal) ?? -1;
            if (at < 0) return null;
            var tag = Uri.UnescapeDataString(location![(at + marker.Length)..]);
            return Parse(tag) is null ? null : tag.TrimStart('v', 'V');
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return null; }
    }

    static Version? Parse(string text) =>
        Version.TryParse(text.TrimStart('v', 'V'), out var v)
            ? new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0))
            : null;

    public static bool IsNewer(string candidate, string current) =>
        Parse(candidate) is { } a && Parse(current) is { } b ? a > b : candidate != current;
}

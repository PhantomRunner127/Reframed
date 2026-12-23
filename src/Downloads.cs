using System.Text.Json;

namespace Reframed;

static class Downloads
{
    const string Repository = "PhantomRunner127/Reframed";
    const string Release = "counts";

    public static async Task<Dictionary<string, int>> LoadAsync()
    {
        var counts = new Dictionary<string, int>();
        try
        {
            using var release = JsonDocument.Parse(await Http.Client.GetStringAsync(
                $"https://api.github.com/repos/{Repository}/releases/tags/{Release}"));
            foreach (var asset in release.RootElement.GetProperty("assets").EnumerateArray())
                counts[Path.GetFileNameWithoutExtension(asset.GetProperty("name").GetString()!)] =
                    asset.GetProperty("download_count").GetInt32();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException
                                      or KeyNotFoundException or InvalidOperationException) { }
        return counts;
    }

    public static async Task AddAsync(string id)
    {
        try
        {
            await Http.Client.GetByteArrayAsync(
                $"https://github.com/{Repository}/releases/download/{Release}/{id}.txt");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { }
    }

    public static string Label(int count) => count == 1 ? "1 download" : $"{count:N0} downloads";
}

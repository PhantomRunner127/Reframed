using System.Net.Http.Headers;
using System.Text.Json;

namespace Reframed;

public sealed record Catalog(List<Mod> Mods, List<string> Errors);

public interface IModSource
{
    string Label { get; }
    Task<Catalog> LoadAsync();
    Task<byte[]?> ReadImageAsync(Mod mod);

    static IModSource Create(Settings s) => s.Source.ToLowerInvariant() switch
    {
        "github" => new GitHubSource(s.Github),
        "folder" => new FolderSource(Path.GetFullPath(s.Folder, AppContext.BaseDirectory)),
        _ => throw new InvalidDataException($"Unknown source \"{s.Source}\" in settings.json"),
    };
}

static class Http
{
    public static readonly HttpClient Client = Create();

    static HttpClient Create()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Reframed", "0.1"));
        return client;
    }

    public static Task<byte[]> ImageAsync(string url) =>
        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? Client.GetByteArrayAsync(url)
            : throw new InvalidDataException("Images must use https");

    public static bool IsUrl(string s) => s.Contains("://");
}

public sealed class FolderSource(string folder) : IModSource
{
    public string Label => $"Local folder: {folder}";

    public async Task<Catalog> LoadAsync()
    {
        var catalog = new Catalog([], []);
        if (!Directory.Exists(folder))
        {
            catalog.Errors.Add($"Folder not found: {folder}");
            return catalog;
        }
        foreach (var file in Directory.EnumerateFiles(folder, "*.json").Order())
        {
            try { catalog.Mods.Add(Mod.Parse(await File.ReadAllTextAsync(file))); }
            catch (Exception e) { catalog.Errors.Add($"{Path.GetFileName(file)}: {e.Message}"); }
        }
        return catalog;
    }

    public async Task<byte[]?> ReadImageAsync(Mod mod) =>
        string.IsNullOrEmpty(mod.Cover) ? null
        : Http.IsUrl(mod.Cover) ? await Http.ImageAsync(mod.Cover)
        : await File.ReadAllBytesAsync(Path.GetFullPath(mod.Cover, folder));
}

public sealed class GitHubSource(GitHubSettings repo) : IModSource
{
    public string Label => $"GitHub: {repo.Owner}/{repo.Repo}/{repo.Path} ({repo.Branch})";

    public async Task<Catalog> LoadAsync()
    {
        if (repo.Owner.Length == 0 || repo.Repo.Length == 0)
            throw new InvalidDataException("Set github.owner and github.repo in settings.json");

        var api = $"https://api.github.com/repos/{repo.Owner}/{repo.Repo}/contents/{repo.Path}?ref={repo.Branch}";
        using var listing = JsonDocument.Parse(await Http.Client.GetStringAsync(api));

        var files = listing.RootElement.EnumerateArray()
            .Where(f => f.GetProperty("type").GetString() == "file"
                        && f.GetProperty("name").GetString()!.EndsWith(".json"))
            .Select(f => (Name: f.GetProperty("name").GetString()!,
                          Url: f.GetProperty("download_url").GetString()!));

        var results = await Task.WhenAll(files.Select(async f =>
        {
            try { return (Mod: Mod.Parse(await Http.Client.GetStringAsync(f.Url)), Error: (string?)null); }
            catch (Exception e) { return (Mod: (Mod?)null, Error: $"{f.Name}: {e.Message}"); }
        }));

        return new Catalog(
            results.Where(r => r.Mod is not null).Select(r => r.Mod!).ToList(),
            results.Where(r => r.Error is not null).Select(r => r.Error!).ToList());
    }

    public async Task<byte[]?> ReadImageAsync(Mod mod) =>
        string.IsNullOrEmpty(mod.Cover) ? null
        : await Http.ImageAsync(Http.IsUrl(mod.Cover)
            ? mod.Cover
            : $"https://raw.githubusercontent.com/{repo.Owner}/{repo.Repo}/{repo.Branch}/{repo.Path}/{mod.Cover}");
}

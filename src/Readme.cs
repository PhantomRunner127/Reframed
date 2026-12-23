using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Svg.Skia;

namespace Reframed;

sealed record ReadmePage(string Html, Uri LinkBase, Uri ImageBase);

sealed record Shot(Uri Address, string Caption);

static partial class Readme
{
    static readonly Dictionary<string, ReadmePage> Pages = [];
    static readonly Dictionary<Uri, Bitmap?> Images = [];
    const int LargestImage = 12 * 1024 * 1024;

    [GeneratedRegex(@"^https://github\.com/([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+?)(\.git)?(?:[/?#]|$)")]
    private static partial Regex Repository();

    [GeneratedRegex("data-path=\"([^\"]*)\"")]
    private static partial Regex DataPath();

    public static (string Owner, string Name)? Parse(string? homepage)
    {
        var match = Repository().Match(homepage ?? "");
        return match.Success ? (match.Groups[1].Value, match.Groups[2].Value) : null;
    }

    public static async Task<ReadmePage> LoadAsync(string owner, string name)
    {
        var key = $"{owner}/{name}";
        if (Pages.TryGetValue(key, out var cached)) return cached;

        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{key}/readme");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github.html+json"));
        using var response = await Http.Client.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new InvalidDataException("This repo has no README.");
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            throw new InvalidDataException("GitHub is limiting requests right now. Try again later, or open it on GitHub.");
        response.EnsureSuccessStatusCode();

        var html = await response.Content.ReadAsStringAsync();
        var path = WebUtility.HtmlDecode(DataPath().Match(html).Groups[1].Value);
        return Pages[key] = new ReadmePage(html,
            new Uri($"https://github.com/{key}/blob/HEAD/{path}"),
            new Uri($"https://github.com/{key}/raw/HEAD/{path}"));
    }

    public static List<Shot> Shots(ReadmePage page)
    {
        var shots = new List<Shot>();
        foreach (var image in new HtmlParser().ParseDocument(page.Html).QuerySelectorAll("img"))
        {
            var address = image.GetAttribute("src");
            if (string.IsNullOrWhiteSpace(address) || !Uri.TryCreate(page.ImageBase, address, out var uri)
                || uri.Scheme != Uri.UriSchemeHttps) continue;
            var original = image.GetAttribute("data-canonical-src") ?? uri.AbsoluteUri;
            if (original.Contains("shields.io") || original.Contains("badge") || original.Split('?')[0].EndsWith(".svg"))
                continue;
            if (shots.All(s => s.Address != uri))
                shots.Add(new Shot(uri, image.GetAttribute("alt") ?? ""));
        }
        return shots;
    }

    public static async Task<Bitmap?> ImageAsync(Uri uri)
    {
        if (Images.TryGetValue(uri, out var cached)) return cached;
        try
        {
            using var response = await Http.Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > LargestImage) return Images[uri] = null;
            var bytes = await response.Content.ReadAsByteArrayAsync();
            var svg = response.Content.Headers.ContentType?.MediaType?.Contains("svg") == true
                || uri.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);
            return Images[uri] = svg ? DrawSvg(bytes) : new Bitmap(new MemoryStream(bytes));
        }
        catch (Exception) { return null; }
    }

    static Bitmap? DrawSvg(byte[] bytes)
    {
        using var svg = new SKSvg();
        if (svg.Load(new MemoryStream(bytes)) is not { } picture) return null;
        var size = picture.CullRect;
        if (size.Width < 1 || size.Height < 1) return null;
        var scale = Math.Min(2f, 1600f / Math.Max(size.Width, size.Height));
        var png = new MemoryStream();
        if (!svg.Save(png, SKColors.Transparent, SKEncodedImageFormat.Png, 100, scale, scale)) return null;
        png.Position = 0;
        var drawn = new Bitmap(png);
        return drawn.CreateScaledBitmap(new Avalonia.PixelSize(
            Math.Max(1, (int)size.Width), Math.Max(1, (int)size.Height)));
    }
}

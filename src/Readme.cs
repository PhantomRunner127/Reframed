using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;
using Avalonia.Media.Imaging;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using SkiaSharp;
using Svg.Skia;

namespace Reframed;

sealed record ReadmePage(string Html, Uri LinkBase, Uri ImageBase);

sealed record Shot(Uri Address, string Caption);

static partial class Readme
{
    static readonly Dictionary<string, ReadmePage> Pages = [];
    static readonly string[] FileNames =
        ["README.md", "readme.md", "Readme.md", "README.markdown", "README", ".github/README.md", "docs/README.md"];
    static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAlertBlocks()
        .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
        .UseAutoLinks()
        .UseEmojiAndSmiley(enableSmileys: false)
        .UseEmphasisExtras()
        .UseFootnotes()
        .UseMathematics()
        .UsePipeTables()
        .UseTaskLists()
        .UseYamlFrontMatter()
        .Build();
    static readonly Dictionary<Uri, Bitmap?> Images = [];
    static readonly MarkdownPipeline NotesPipeline = new MarkdownPipelineBuilder()
        .UseAutoLinks()
        .UseEmphasisExtras()
        .UsePipeTables()
        .UseTaskLists()
        .UseSoftlineBreakAsHardlineBreak()
        .Build();
    const int LargestImage = 12 * 1024 * 1024;

    [GeneratedRegex(@"^https://github\.com/([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+?)(\.git)?(?:[/?#]|$)")]
    private static partial Regex Repository();

    public static ReadmePage Notes(string markdown)
    {
        var address = new Uri(Updater.Releases);
        return new ReadmePage(Markdown.ToHtml(markdown, NotesPipeline), address, address);
    }

    public static (string Owner, string Name)? Parse(string? homepage)
    {
        var match = Repository().Match(homepage ?? "");
        return match.Success ? (match.Groups[1].Value, match.Groups[2].Value) : null;
    }

    public static async Task<ReadmePage> LoadAsync(string owner, string name)
    {
        var key = $"{owner}/{name}";
        if (Pages.TryGetValue(key, out var cached)) return cached;

        foreach (var file in FileNames)
        {
            var address = new Uri($"https://raw.githubusercontent.com/{key}/HEAD/{file}");
            using var response = await Http.Client.GetAsync(address);
            if (response.StatusCode == HttpStatusCode.NotFound) continue;
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new InvalidDataException("GitHub is limiting requests right now. Try again later, or open it on GitHub.");
            response.EnsureSuccessStatusCode();

            var html = Markdown.ToHtml(await response.Content.ReadAsStringAsync(), Pipeline);
            return Pages[key] = new ReadmePage(html, new Uri($"https://github.com/{key}/blob/HEAD/{file}"), address);
        }
        throw new InvalidDataException("This repo has no README.");
    }

    public static Uri? Resolve(string? address, Uri from)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        if (address.StartsWith('/') && !address.StartsWith("//"))
        {
            var root = from.Segments.TakeWhile(s => s != "HEAD/");
            from = new Uri(from, string.Concat(root) + "HEAD/");
            address = address.TrimStart('/');
        }
        return Uri.TryCreate(from, address, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri : null;
    }

    public static Uri? ResolveImage(string? address, Uri from)
    {
        var uri = Resolve(address, from);
        return uri is { Host: "github.com" } && uri.AbsolutePath.Contains("/blob/")
            ? new Uri(uri.AbsoluteUri.Replace("/blob/", "/raw/"))
            : uri;
    }

    public static List<Shot> Shots(ReadmePage page)
    {
        var shots = new List<Shot>();
        foreach (var image in new HtmlParser().ParseDocument(page.Html).QuerySelectorAll("img"))
        {
            if (ResolveImage(image.GetAttribute("src"), page.ImageBase) is not { } uri) continue;
            var original = uri.AbsoluteUri;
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

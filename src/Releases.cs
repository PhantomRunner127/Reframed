using System.Xml;
using System.Xml.Linq;

namespace Reframed;

sealed record Release(DateTimeOffset When, ReadmePage Notes);

static class Releases
{
    static readonly XNamespace Atom = "http://www.w3.org/2005/Atom";

    public static async Task<Release?> LoadAsync(Mod mod, string tag)
    {
        if (Readme.Parse(mod.Homepage) is not { } repo) return null;
        var home = $"https://github.com/{repo.Owner}/{repo.Name}";
        try
        {
            var feed = XDocument.Parse(await Http.Client.GetStringAsync($"{home}/releases.atom"));
            foreach (var entry in feed.Root?.Elements(Atom + "entry") ?? [])
            {
                var link = entry.Element(Atom + "link")?.Attribute("href")?.Value;
                if (link is null) continue;
                var found = Uri.UnescapeDataString(link[(link.LastIndexOf('/') + 1)..]).TrimStart('v', 'V');
                if (found != tag || !DateTimeOffset.TryParse(entry.Element(Atom + "updated")?.Value, out var when))
                    continue;
                var address = new Uri(link);
                var html = entry.Element(Atom + "content")?.Value;
                if (string.IsNullOrWhiteSpace(html)) html = "<p>This release has no notes.</p>";
                return new Release(when, new ReadmePage(html, address, address));
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or XmlException
                                      or UriFormatException) { }
        return null;
    }
}

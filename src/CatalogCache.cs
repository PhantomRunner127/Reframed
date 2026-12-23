using System.Text.Json;

namespace Reframed;

static class CatalogCache
{
    static string Folder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create),
        "Reframed", "cache");

    static string List => Path.Combine(Folder, "mods.json");

    static string Image(Mod mod) => Path.Combine(Folder, mod.Id + ".img");

    public static void Save(IEnumerable<Mod> mods) =>
        Try(() => File.WriteAllText(List, JsonSerializer.Serialize(mods, Json.Options)));

    public static (List<Mod> Mods, DateTime When)? Load()
    {
        try
        {
            using var saved = JsonDocument.Parse(File.ReadAllText(List));
            var mods = saved.RootElement.EnumerateArray().Select(m => Mod.Parse(m.GetRawText())).ToList();
            return mods.Count > 0 ? (mods, File.GetLastWriteTime(List)) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException
                                      or InvalidDataException or InvalidOperationException) { return null; }
    }

    public static void SaveImage(Mod mod, byte[] bytes) => Try(() => File.WriteAllBytes(Image(mod), bytes));

    public static byte[]? LoadImage(Mod mod)
    {
        try { return File.Exists(Image(mod)) ? File.ReadAllBytes(Image(mod)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    static void Try(Action write)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            write();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

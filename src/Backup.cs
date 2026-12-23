using System.Text.Json;

namespace Reframed;

static class Backup
{
    public static string Location => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "reframed-mods.json");

    public static void Save(IEnumerable<string> ids) =>
        File.WriteAllText(Location, JsonSerializer.Serialize(ids.ToArray()));

    public static string[] Load() => JsonSerializer.Deserialize<string[]>(File.ReadAllText(Location)) ?? [];
}

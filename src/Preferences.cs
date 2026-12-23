using System.Text.Json;

namespace Reframed;

sealed class Preferences
{
    public bool Sounds { get; set; } = true;
    public bool CountInstalls { get; set; } = true;
    public bool CheckUpdatesAtStartup { get; set; } = true;
    public bool ShowClock { get; set; } = true;
    public bool TwentyFourHour { get; set; } = true;
    public List<string> Favorites { get; set; } = [];
    public Dictionary<string, DateTime> FirstSeen { get; set; } = [];
    public string Sort { get; set; } = "SortAZ";

    static string Location => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create),
        "Reframed", "preferences.json");

    public static Preferences Load()
    {
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Location)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Location)!);
            File.WriteAllText(Location, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

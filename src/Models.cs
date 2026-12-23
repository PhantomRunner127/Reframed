using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Avalonia.Media;

namespace Reframed;

public sealed partial record Mod
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Author { get; init; } = "Unknown";
    public string Version { get; init; } = "1.0.0";
    public string Category { get; init; } = "Other";
    public string Summary { get; init; } = "";
    public string Description { get; init; } = "";
    public string? Homepage { get; init; }
    [JsonPropertyName("readme")]
    public bool UseReadme { get; init; }
    public string? Cover { get; init; }
    public string[]? Gradient { get; init; }
    [JsonConverter(typeof(ScriptConverter))]
    public string Install { get; init; } = "";
    [JsonConverter(typeof(ScriptConverter))]
    public string Uninstall { get; init; } = "";
    public string? Check { get; init; }
    public string? After { get; init; }
    public string[]? BrokenOn { get; init; }
    public string? BrokenNote { get; init; }

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,63}$")]
    private static partial Regex IdPattern();

    public static Mod Parse(string json)
    {
        var mod = JsonSerializer.Deserialize<Mod>(json, Json.Options)
                  ?? throw new InvalidDataException("file is empty");
        if (mod.Id is null || !IdPattern().IsMatch(mod.Id))
            throw new InvalidDataException("\"id\" must use only a-z, 0-9, '.', '_' or '-'");
        if (string.IsNullOrWhiteSpace(mod.Name))
            throw new InvalidDataException("\"name\" is missing");
        if (string.IsNullOrWhiteSpace(mod.Install))
            throw new InvalidDataException("\"install\" is missing");
        if (mod.Gradient is { } colors && (colors.Length < 2 || !colors.All(c => Color.TryParse(c, out _))))
            throw new InvalidDataException("\"gradient\" needs two or more colors such as \"#7B2FF7\"");
        return mod;
    }
}

sealed class ScriptConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        var text = reader.TokenType == JsonTokenType.StartArray
            ? string.Join('\n', JsonSerializer.Deserialize<string[]>(ref reader, options)!)
            : reader.GetString() ?? "";
        return text.Replace("\r", "");
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}

public sealed record GitHubSettings
{
    public string Owner { get; init; } = "";
    public string Repo { get; init; } = "";
    public string Branch { get; init; } = "main";
    public string Path { get; init; } = "mods";
}

public sealed record Settings
{
    public string Source { get; init; } = "folder";
    public string Folder { get; init; } = "mods";
    public GitHubSettings Github { get; init; } = new();

    public static Settings Load()
    {
        var file = System.IO.Path.Combine(AppContext.BaseDirectory, "settings.json");
        return File.Exists(file)
            ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(file), Json.Options) ?? new()
            : new();
    }
}

static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
}

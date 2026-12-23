using System.Globalization;
using System.Text.RegularExpressions;

namespace Reframed;

enum UpdateStage { Connecting, Downloading, Retrying, Unpacking, Installing }

sealed partial class UpdateProgress
{
    string _tail = "";

    public UpdateStage Stage { get; private set; } = UpdateStage.Connecting;
    public double Percent { get; private set; }

    [GeneratedRegex(@"(\d{1,3}(?:[.,]\d)?)%|Trying again|Unpacking\.\.\.|Installing\.\.\.")]
    private static partial Regex Marks();

    public void Read(string chunk)
    {
        var text = _tail + chunk;
        var used = 0;
        foreach (Match match in Marks().Matches(text))
        {
            used = match.Index + match.Length;
            if (match.Groups[1].Success)
            {
                if (Stage > UpdateStage.Retrying) continue;
                Stage = UpdateStage.Downloading;
                Percent = Math.Min(100, double.Parse(match.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture));
            }
            else
            {
                Stage = match.Value switch
                {
                    "Trying again" => UpdateStage.Retrying,
                    "Unpacking..." => UpdateStage.Unpacking,
                    _ => UpdateStage.Installing,
                };
                Percent = 0;
            }
        }
        _tail = text[Math.Max(used, text.Length - 16)..];
    }

    public bool Measured => Stage == UpdateStage.Downloading;

    public string Label => Stage switch
    {
        UpdateStage.Connecting => "Connecting to GitHub...",
        UpdateStage.Downloading => $"Downloading... {Percent:0}%",
        UpdateStage.Retrying => "The download stalled. Trying again...",
        UpdateStage.Unpacking => "Unpacking...",
        _ => "Installing...",
    };
}

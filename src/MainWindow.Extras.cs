using Avalonia.Controls;
using Avalonia.Media;

namespace Reframed;

public partial class MainWindow
{
    const string FavoriteMods = "Favorites";
    static readonly TimeSpan NewFor = TimeSpan.FromDays(7);

    readonly Dictionary<string, Release> _releases = [];
    string? _steamOs = Headset.SteamOsVersion;
    bool _restartArmed;

    void SetUpExtras()
    {
        OnClick("Favorite", ToggleFavorite);
        OnClick("ReportMod", async () => await ReportModAsync());
        OnClick("Reboot", async () => await RebootAsync());
        OnClick("SaveBackup", WriteBackup);
        OnClick("RestoreBackup", AskRestore);
    }

    bool IsFavorite(Mod mod) => _preferences.Favorites.Contains(mod.Id);

    bool IsNew(Mod mod) =>
        _preferences.FirstSeen.TryGetValue(mod.Id, out var seen) && DateTime.UtcNow - seen < NewFor;

    bool IsBroken(Mod mod) => Headset.IsBroken(mod, _steamOs);

    string BrokenWarning(Mod mod) =>
        $"Reported broken on SteamOS {_steamOs}."
        + (string.IsNullOrWhiteSpace(mod.BrokenNote) ? "" : $" {mod.BrokenNote}");

    void RememberMods()
    {
        if (_catalog.Count == 0) return;
        var seen = _preferences.FirstSeen;
        var when = seen.Count == 0 ? DateTime.UnixEpoch : DateTime.UtcNow;
        var added = false;
        foreach (var mod in _catalog)
            added |= seen.TryAdd(mod.Id, when);
        if (added) _preferences.Save();
    }

    void ToggleFavorite()
    {
        if (_open is not { } mod) return;
        Sounds.Play(Sounds.Activate);
        if (!_preferences.Favorites.Remove(mod.Id)) _preferences.Favorites.Add(mod.Id);
        _preferences.Save();
        Get<Button>("Favorite").Content = IsFavorite(mod) ? "★  Favorited" : "☆  Favorite";
    }

    async Task ReportModAsync()
    {
        if (_open is not { } mod) return;
        var fields = new (string Key, string Value)[]
        {
            ("template", "broken-mod.yml"),
            ("title", $"[Broken] {mod.Name}"),
            ("mod", mod.Name),
            ("version", _runner.InstalledVersion(mod) is { Length: > 0 } installed ? installed : Target(mod)),
            ("steamos", _steamOs ?? ""),
            ("reframed", Updater.CurrentText),
        };
        await OpenLinkAsync("https://github.com/PhantomRunner127/Reframed/issues/new?"
            + string.Join("&", fields.Select(f => $"{f.Key}={Uri.EscapeDataString(f.Value)}")));
    }

    Control NotesFor(IEnumerable<Mod> mods)
    {
        var panel = new StackPanel { Spacing = 8, Margin = new Avalonia.Thickness(0, 0, 0, 16) };
        foreach (var mod in mods)
        {
            panel.Children.Add(new TextBlock
            {
                Text = $"What's new in {mod.Name} {Target(mod)}", FontSize = 18, FontWeight = FontWeight.Bold,
                TextWrapping = TextWrapping.Wrap,
            });
            panel.Children.Add(_releases.TryGetValue(mod.Id, out var release)
                ? ReadmeView.Build(release.Notes, async link => await OpenLinkAsync(link.AbsoluteUri))
                : new TextBlock { Text = "No release notes found.", Opacity = 0.6 });
        }
        return panel;
    }

    void ShowReboot(bool visible)
    {
        _restartArmed = false;
        var button = Get<Button>("Reboot");
        button.Content = "Restart headset";
        button.IsVisible = visible;
    }

    async Task RebootAsync()
    {
        var button = Get<Button>("Reboot");
        Sounds.Play(Sounds.Activate);
        if (!_restartArmed)
        {
            _restartArmed = true;
            button.Content = "Press again to restart";
            return;
        }
        _restartArmed = false;
        if (ModRunner.Preview) button.Content = "Preview: not restarted";
        else if (!await Headset.RestartAsync()) button.Content = "Restart it from the Steam menu";
    }

    List<Mod> InstalledNow() => _catalog.Where(m => _runner.InstalledVersion(m) is not null).ToList();

    void WriteBackup()
    {
        Sounds.Play(Sounds.Activate);
        var note = Get<TextBlock>("BackupStatus");
        var ids = InstalledNow().Where(m => m.Id != "reframed").Select(m => m.Id).ToList();
        if (ids.Count == 0)
        {
            note.Text = "No installed mods to save yet.";
            return;
        }
        try
        {
            Backup.Save(ids);
            note.Text = $"Saved {ids.Count} to {Backup.Location}. Copy it off the headset before a reset.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            note.Text = $"Could not save: {e.Message}";
        }
    }

    void AskRestore()
    {
        var note = Get<TextBlock>("BackupStatus");
        string[] ids;
        try { ids = Backup.Load(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Sounds.Play(Sounds.Failure);
            note.Text = File.Exists(Backup.Location)
                ? $"Could not read {Backup.Location}."
                : $"No backup found at {Backup.Location}.";
            return;
        }
        var mods = _catalog.Where(m => ids.Contains(m.Id) && _runner.InstalledVersion(m) is null).ToList();
        if (mods.Count == 0)
        {
            Sounds.Play(Sounds.Activate);
            note.Text = "Everything in the backup is already installed.";
            return;
        }
        _confirmed = async () => { Sounds.Play(Sounds.Launch); await RunModBatchAsync(mods, "Installing mods...", "Mods installed", "Some mods were not installed"); };
        var broken = mods.Where(IsBroken).Select(m => m.Name).ToList();
        ShowConfirm($"Install {mods.Count} mod{(mods.Count == 1 ? "" : "s")} from your backup?",
            "These commands will run on your headset. Only continue if you trust these mods."
            + (broken.Count > 0 ? $"\nReported broken on your SteamOS: {string.Join(", ", broken)}." : ""),
            string.Join("\n\n", mods.Select(m => $"{m.Name}\n{m.Install}")),
            "Install all");
    }
}

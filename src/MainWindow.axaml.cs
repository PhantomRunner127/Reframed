using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace Reframed;

public partial class MainWindow : Window
{
    const string AllMods = "All Mods", InstalledMods = "Installed", Updates = "Updates";

    readonly ModRunner _runner = new();
    readonly Dictionary<string, Bitmap> _art = [];
    readonly Dictionary<string, byte[]> _animations = [];
    readonly TextBox _search, _input;
    IModSource? _source;
    List<Mod> _catalog = [];
    List<string> _tabs = [AllMods, InstalledMods];
    string _tab = AllMods;
    Mod? _open;
    Mod? _lastTile;
    Mod? _featured;
    bool _uninstalling, _running, _loading, _restartWhenDone, _viewingLog;
    Action _confirmed = () => { };
    Version? _update;
    string _readmeLink = "";
    bool _changelog;
    readonly List<(Bitmap Image, string Caption)> _shots = [];
    int _shot, _shotRequest;
    readonly Dictionary<string, string> _latest = [];
    bool _checkingMods;
    Dictionary<string, int> _downloads = [];
    string _section = "General";
    string _updateMessage = "";
    readonly Preferences _preferences = Preferences.Load();

    public MainWindow() : this([]) { }

    public MainWindow(string[] args)
    {
        AvaloniaXamlLoader.Load(this);
        _search = Get<TextBox>("Search");
        _input = Get<TextBox>("Input");
        foreach (var name in new[] { "Ambient", "Featured" })
            Get<TransitioningContentControl>(name).PageTransition = new CrossFade(TimeSpan.FromMilliseconds(220));

        _search.TextChanged += (_, _) => ShowTiles();
        Get<ScrollViewer>("Scroller").SizeChanged += (_, _) => SizeTiles();
        OnClick("Refresh", async () => { await ReloadAsync(); await LoadDownloadsAsync(); await CheckModsAsync(); await CheckForUpdateAsync(); });
        OnClick("UpdateMods", AskUpdateMods);
        OnClick("UpdateAllMods", AskUpdateMods);
        OnClick("SettingsButton", OpenSettings);
        OnClick("SettingsDone", CloseSettings);
        OnClick("SoundsToggle", () => Toggle(() => _preferences.Sounds = !_preferences.Sounds));
        OnClick("CountToggle", () => Toggle(() => _preferences.CountInstalls = !_preferences.CountInstalls));
        OnClick("ClockToggle", () => Toggle(() => _preferences.ShowClock = !_preferences.ShowClock));
        OnClick("HourToggle", () => Toggle(() => _preferences.TwentyFourHour = !_preferences.TwentyFourHour));
        OnClick("UpdatesToggle", () => Toggle(() => _preferences.CheckUpdatesAtStartup = !_preferences.CheckUpdatesAtStartup));
        OnClick("CheckUpdates", async () => await CheckFromSettingsAsync());
        foreach (var name in Sections)
        {
            var nav = Get<Button>("Nav" + name);
            nav.Click += (_, _) => { Sounds.Play(Sounds.Tab); ShowSection(name); };
            nav.GotFocus += (_, _) => ShowSection(name);
        }
        OnClick("Quit", Close);
        OnClick("Back", ClosePage);
        var readingArea = Get<ScrollViewer>("DetailScroll");
        readingArea.GotFocus += (_, _) => Get<Border>("ReadingFrame").BorderBrush =
            readingArea.IsFocused ? Brush.Parse("#66C0F4") : Brushes.Transparent;
        readingArea.LostFocus += (_, _) => Get<Border>("ReadingFrame").BorderBrush = Brushes.Transparent;
        foreach (var name in new[] { "Refresh", "Homepage", "Yes", "No", "Send", "Stop", "Done" })
            OnClick(name, () => Sounds.Play(Sounds.Activate));
        OnClick("Install", () => Ask(uninstall: false));
        OnClick("Uninstall", () => Ask(uninstall: true));
        OnClick("Homepage", async () =>
        {
            if (Uri.TryCreate(_open?.Homepage, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                await Launcher.LaunchUriAsync(uri);
        });
        OnClick("OpenReadme", async () => await OpenReadmeAsync());
        OnClick("ReadmeClose", CloseReadme);
        OnClick("ReadmeOnGitHub", async () => await OpenLinkAsync(_readmeLink));
        OnClick("Changelog", async () => await OpenChangelogAsync());
        OnClick("Screenshots", async () => await OpenShotsAsync());
        OnClick("ShotPrevious", () => TurnShot(-1));
        OnClick("ShotNext", () => TurnShot(1));
        OnClick("ShotClose", CloseShots);
        OnClick("UpdateCancel", _runner.Cancel);
        OnClick("UpdateDone", CloseUpdate);
        OnClick("UpdateCopy", async () => await CopyUpdateLogAsync());
        OnClick("SortButton", OpenSort);
        foreach (var (name, _) in Sorts) OnClick(name, () => ChooseSort(name));
        Get<Border>("SortMenu").PointerPressed += (_, e) =>
        {
            if (ReferenceEquals(e.Source, Get<Border>("SortMenu"))) CloseSort();
        };
        ShowSort();
        SetUpExtras();
        OnClick("Cancel", CloseConfirm);
        OnClick("Run", () => _confirmed());
        OnClick("UpdateApp", AskUpdate);
        OnClick("RemoveApp", AskRemoveApp);
        OnClick("Yes", () => _runner.Send("y"));
        OnClick("No", () => _runner.Send("n"));
        OnClick("Send", SendInput);
        OnClick("Stop", _runner.Cancel);
        OnClick("Done", CloseConsole);
        OnClick("CopyLog", async () => await CopyLogAsync());
        const string repo = "https://github.com/PhantomRunner127/Reframed";
        OnClick("RepoLink", async () => await OpenLinkAsync(repo));
        OnClick("IssueLink", async () => await OpenLinkAsync(repo + "/issues/new"));
        OnClick("SubmitLink", async () => await OpenLinkAsync(repo + "/issues/new?template=submit-mod.yml"));
        OnClick("RequestLink", async () => await OpenLinkAsync(repo + "/issues/new?template=suggest-mod.yml"));
        OnClick("RemovalLink", async () => await OpenLinkAsync(repo + "/issues/new?template=remove-mod.yml"));
        AddHandler(KeyDownEvent, HandleKey, RoutingStrategies.Tunnel);

        Closing += (_, e) => e.Cancel = _running;

        if (OperatingSystem.IsLinux()) WindowState = WindowState.FullScreen;
        else if (!args.Contains("--screenshot")) StartLarge();

        Sounds.Enabled = _preferences.Sounds;

        ShowClock();
        DispatcherTimer.Run(() => { ShowClock(); return true; }, TimeSpan.FromSeconds(5));

        Opened += async (_, _) =>
        {
            await ReloadAsync();
            await LoadDownloadsAsync();
            if (_preferences.CheckUpdatesAtStartup)
            {
                await CheckModsAsync();
                await CheckForUpdateAsync();
            }
            await ScreenshotIfAskedAsync(args);
        };
    }

    static readonly (string Name, string Label)[] Sorts =
        [("SortAZ", "A to Z"), ("SortZA", "Z to A"), ("SortMost", "Most downloads"), ("SortLeast", "Fewest downloads"),
         ("SortRecent", "Recently updated"), ("SortNew", "New mods first")];

    void ShowSort()
    {
        if (Sorts.All(s => s.Name != _preferences.Sort)) _preferences.Sort = Sorts[0].Name;
        foreach (var (name, label) in Sorts)
        {
            var chosen = name == _preferences.Sort;
            Get<Button>(name).Content = chosen ? $"✓  {label}" : $"     {label}";
            if (chosen) Get<Button>("SortButton").Content = $"Sort: {label}  ▾";
        }
    }

    void OpenSort()
    {
        Sounds.Play(Sounds.ShowModal);
        var button = Get<Button>("SortButton");
        var corner = button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), this) ?? default;
        var list = Get<Border>("SortList");
        list.Margin = new Thickness(Math.Max(0, corner.X - list.Width), corner.Y + 8, 0, 0);
        Get<Grid>("Page").IsEnabled = false;
        Get<Border>("SortMenu").IsVisible = true;
        FocusButton(_preferences.Sort);
    }

    void CloseSort()
    {
        Sounds.Play(Sounds.HideModal);
        Get<Border>("SortMenu").IsVisible = false;
        Get<Grid>("Page").IsEnabled = true;
        FocusButton("SortButton");
    }

    void ChooseSort(string name)
    {
        _preferences.Sort = name;
        _preferences.Save();
        ShowSort();
        _lastTile = null;
        CloseSort();
        ShowTiles();
    }

    IEnumerable<Mod> Sorted() => _preferences.Sort switch
    {
        "SortZA" => _catalog.OrderByDescending(m => m.Name),
        "SortMost" => _catalog.OrderByDescending(m => _downloads.GetValueOrDefault(m.Id)),
        "SortLeast" => _catalog.OrderBy(m => _downloads.GetValueOrDefault(m.Id)),
        "SortRecent" => _catalog.OrderByDescending(m => _releases.GetValueOrDefault(m.Id)?.When ?? DateTimeOffset.MinValue),
        "SortNew" => _catalog.OrderByDescending(m => _preferences.FirstSeen.GetValueOrDefault(m.Id)),
        _ => _catalog,
    };

    static readonly string[] Sections = ["General", "Updates", "Logs", "About"];

    void StartLarge()
    {
        if (Screens.Primary is not { } screen) return;
        if (screen.WorkingArea.Width <= 1920 || screen.WorkingArea.Height <= 1080)
        {
            WindowState = WindowState.Maximized;
            return;
        }
        Width = 1920 / screen.Scaling;
        Height = 1080 / screen.Scaling;
    }

    void ShowClock()
    {
        var clock = Get<TextBlock>("Clock");
        clock.IsVisible = _preferences.ShowClock;
        clock.Text = DateTime.Now.ToString(_preferences.TwentyFourHour ? "HH:mm" : "h:mm tt",
            System.Globalization.CultureInfo.InvariantCulture);
    }

    T Get<T>(string name) where T : Control => this.FindControl<T>(name)!;
    void OnClick(string name, Action action) => Get<Button>(name).Click += (_, _) => action();
    void SetStatus(string text) => Get<TextBlock>("StatusLine").Text = text;
    IEnumerable<Button> TileButtons => Get<WrapPanel>("Tiles").Children.OfType<Button>();


    async Task ReloadAsync()
    {
        if (_loading) return;
        _loading = true;
        SetStatus("Loading mod list...");
        try
        {
            var settings = Settings.Load();
            _source = IModSource.Create(settings);
            var online = !settings.Source.Equals("folder", StringComparison.OrdinalIgnoreCase);

            Catalog catalog;
            DateTime? saved = null;
            try { catalog = await _source.LoadAsync(); }
            catch (Exception e) when (online && CatalogCache.Load() is not null)
            {
                catalog = new Catalog([], [e.Message]);
            }
            if (online && catalog.Mods.Count == 0 && catalog.Errors.Count > 0 && CatalogCache.Load() is { } cache)
            {
                catalog = new Catalog(cache.Mods, []);
                saved = cache.When;
            }

            var duplicates = catalog.Mods.GroupBy(m => m.Id).Where(g => g.Count() > 1).Select(g => g.Key);
            catalog.Errors.AddRange(duplicates.Select(id => $"Duplicate id \"{id}\", only the first is shown"));
            _catalog = catalog.Mods.DistinctBy(m => m.Id).OrderBy(m => m.Name).ToList();
            if (online && saved is null && catalog.Errors.Count == 0) CatalogCache.Save(_catalog);

            _art.Clear();
            _animations.Clear();
            foreach (var mod in _catalog)
            {
                byte[]? bytes = null;
                try
                {
                    if (saved is null) bytes = await _source.ReadImageAsync(mod);
                    if (bytes is not null && online) CatalogCache.SaveImage(mod, bytes);
                }
                catch (Exception e)
                {
                    if (CatalogCache.LoadImage(mod) is null) catalog.Errors.Add($"{mod.Name} image: {e.Message}");
                }
                try
                {
                    bytes ??= online && !string.IsNullOrEmpty(mod.Cover) ? CatalogCache.LoadImage(mod) : null;
                    if (bytes is not null) _art[mod.Id] = new Bitmap(new MemoryStream(bytes));
                    if (bytes is not null && AnimatedCover.IsAnimated(bytes)) _animations[mod.Id] = bytes;
                }
                catch (Exception e) { catalog.Errors.Add($"{mod.Name} image: {e.Message}"); }
            }

            if (saved is { } when) SetStatus($"Could not reach GitHub. Showing the list saved {when:MMM d, HH:mm}.");
            else
            SetStatus(catalog.Errors.Count == 0
                ? (ModRunner.Preview ? "Preview mode: scripts are not run  ·  " : "") + $"{_catalog.Count} mods"
                : $"{catalog.Errors.Count} problem(s): {string.Join("; ", catalog.Errors)}");
        }
        catch (Exception e)
        {
            _catalog = [];
            SetStatus($"Could not load the mod list: {e.Message}");
        }
        _loading = false;

        RememberMods();
        RefreshLibrary();
        FocusTile();
    }

    string Target(Mod mod) =>
        _latest.TryGetValue(mod.Id, out var latest) && ModUpdates.IsNewer(latest, mod.Version) ? latest : mod.Version;

    List<Mod> Outdated() => _catalog.Where(m => HasUpdate(m, _runner.InstalledVersion(m))).ToList();

    void RefreshLibrary()
    {
        var outdated = Outdated();
        _tabs = [AllMods, .. _catalog.Any(IsFavorite) ? new[] { FavoriteMods } : [], InstalledMods, .. outdated.Count > 0 ? new[] { Updates } : [],
            .. _catalog.Select(m => m.Category).Distinct().Order()];
        if (!_tabs.Contains(_tab)) _tab = AllMods;

        var button = Get<Button>("UpdateMods");
        button.IsVisible = _tab == Updates;
        button.Content = $"Update all ({outdated.Count})";

        ShowTabs();
        ShowTiles();
    }

    async Task LoadDownloadsAsync()
    {
        var counts = await Downloads.LoadAsync();
        if (counts.Count == 0) return;
        foreach (var (id, count) in counts)
            _downloads[id] = Math.Max(count, _downloads.GetValueOrDefault(id));
        if (_open is null && !Get<Border>("Console").IsVisible && !Get<Border>("Confirm").IsVisible
            && !Get<Grid>("SettingsScreen").IsVisible)
            RefreshLibrary();
    }

    async Task CheckModsAsync()
    {
        if (_checkingMods) return;
        _checkingMods = true;
        var checks = _catalog.Select(async mod => (mod.Id, Latest: await ModUpdates.LatestAsync(mod))).ToList();
        foreach (var (id, latest) in await Task.WhenAll(checks))
            if (latest is not null) _latest[id] = latest;
        var notes = _catalog.Where(m => _latest.ContainsKey(m.Id))
            .Select(async mod => (mod.Id, Release: await Releases.LoadAsync(mod, _latest[mod.Id]))).ToList();
        foreach (var (id, release) in await Task.WhenAll(notes))
            if (release is not null) _releases[id] = release;
        _checkingMods = false;

        if (Get<Border>("Console").IsVisible || Get<Border>("Confirm").IsVisible
            || Get<Border>("ReadmeScreen").IsVisible || Get<Border>("ShotScreen").IsVisible
            || Get<Border>("UpdateScreen").IsVisible || Get<Border>("SortMenu").IsVisible) return;
        if (Get<Grid>("SettingsScreen").IsVisible) ShowSettings();
        else if (_open is { } open) OpenPage(open);
        else
        {
            var hadTile = TileButtons.Any(t => t.IsFocused);
            RefreshLibrary();
            if (hadTile) FocusTile();
        }
    }

    void ShowTabs()
    {
        var panel = Get<StackPanel>("Tabs");
        panel.Children.Clear();
        foreach (var name in _tabs)
        {
            var button = new Button { Content = TabContent(name), Classes = { "tab" }, Focusable = false };
            if (name == _tab) button.Classes.Add("selected");
            button.Click += (_, _) => SelectTab(name);
            panel.Children.Add(button);
        }
    }

    object TabContent(string name)
    {
        var label = name.ToUpperInvariant();
        var count = name == InstalledMods ? _catalog.Count(m => _runner.InstalledVersion(m) is not null)
            : name == Updates ? Outdated().Count : 0;
        if (count == 0) return label;
        return new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 10,
            Children =
            {
                new TextBlock { Text = label, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center },
                new Border
                {
                    Background = Brush.Parse(name == Updates ? "#1A6FB0" : "#2E6B30"),
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(9, 2),
                    Child = new TextBlock { Text = count.ToString(), Foreground = Brushes.White, FontSize = 13 },
                },
            },
        };
    }

    void SelectTab(string name)
    {
        Sounds.Play(Sounds.Tab);
        _tab = name;
        _lastTile = null;
        RefreshLibrary();
        FocusTile();
    }

    void ShowTiles()
    {
        var panel = Get<WrapPanel>("Tiles");
        var query = _search.Text?.Trim() ?? "";
        panel.Children.Clear();

        foreach (var mod in Sorted())
        {
            var installed = _runner.InstalledVersion(mod);
            if (_tab == InstalledMods && installed is null) continue;
            if (_tab == Updates && !HasUpdate(mod, installed)) continue;
            if (_tab == FavoriteMods && !IsFavorite(mod)) continue;
            if (_tab != AllMods && _tab != InstalledMods && _tab != Updates && _tab != FavoriteMods
                && mod.Category != _tab) continue;
            if (!$"{mod.Name}\n{mod.Author}\n{mod.Summary}".Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;

            var content = Visuals.Tile(mod, installed, HasUpdate(mod, installed), _art.GetValueOrDefault(mod.Id),
                _downloads.GetValueOrDefault(mod.Id, -1), IsBroken(mod), IsNew(mod), IsFavorite(mod));
            var tile = new Button { Classes = { "tile" }, Tag = mod, Content = content };
            if (_animations.TryGetValue(mod.Id, out var animation))
                Animate(tile, new AnimatedCover(animation, content.Children.OfType<Image>().First(), _art[mod.Id]));
            tile.Click += (_, _) => { Sounds.Play(Sounds.Open); OpenPage(mod); };
            tile.PointerEntered += (_, _) =>
            {
                if (!tile.IsFocused) Sounds.Play(Sounds.Move);
                tile.Focus(NavigationMethod.Pointer);
            };
            tile.GotFocus += (_, _) => { _lastTile = mod; Feature(mod); };
            panel.Children.Add(tile);
        }
        Get<TextBlock>("Empty").IsVisible = panel.Children.Count == 0;
        SizeTiles();

        var shown = panel.Children.Select(c => (Mod)c.Tag!).ToList();
        Get<Border>("FeaturedFrame").IsVisible = shown.Count > 0;
        _featured = null;
        if (shown.Count > 0) Feature(shown.FirstOrDefault(m => m.Id == _lastTile?.Id) ?? shown[0]);
    }

    static void Animate(Button tile, AnimatedCover cover)
    {
        tile.PointerEntered += (_, _) => cover.Play();
        tile.PointerExited += (_, _) => cover.Stop();
        tile.GotFocus += (_, e) =>
        {
            if (e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional) cover.Play();
        };
        tile.LostFocus += (_, _) => cover.Stop();
    }

    void SizeTiles()
    {
        var panel = Get<WrapPanel>("Tiles");
        var available = Get<ScrollViewer>("Scroller").Bounds.Width - panel.Margin.Left - panel.Margin.Right;
        if (available <= 0) return;

        const double gap = 20;
        var target = Math.Max(176, available / 7);
        var columns = Math.Max(1, (int)(available / target));
        var width = Math.Floor(available / columns) - gap;
        foreach (var tile in TileButtons)
        {
            tile.Width = width;
            tile.Height = Math.Round(width * 4 / 3);
        }
    }

    bool HasUpdate(Mod mod, string? installed) =>
        !string.IsNullOrEmpty(installed) && ModUpdates.IsNewer(Target(mod), installed);

    void Feature(Mod mod)
    {
        if (_featured == mod) return;
        _featured = mod;
        Get<TransitioningContentControl>("Featured").Content =
            Visuals.Banner(mod with { Version = Target(mod) }, _art.GetValueOrDefault(mod.Id),
                _downloads.GetValueOrDefault(mod.Id, -1));
        Get<TransitioningContentControl>("Ambient").Content = Visuals.Ambient(mod);
    }

    void FocusTile()
    {
        if (_open is not null) return;
        var tile = TileButtons.FirstOrDefault(t => ((Mod)t.Tag!).Id == _lastTile?.Id) ?? TileButtons.FirstOrDefault();
        Dispatcher.UIThread.Post(() => tile?.Focus(NavigationMethod.Directional), DispatcherPriority.Background);
    }


    void OpenPage(Mod mod)
    {
        if (_open?.Id != mod.Id) Get<ScrollViewer>("DetailScroll").Offset = default;
        _open = mod;
        var installed = _runner.InstalledVersion(mod);
        Visuals.Title(Get<TextBlock>("DetailName"), mod);
        Get<TextBlock>("DetailByline").Text = $"{mod.Author}  ·  v{Target(mod)}  ·  {mod.Category}"
            + (_downloads.TryGetValue(mod.Id, out var count) ? $"  ·  {Downloads.Label(count)}" : "")
            + (HasUpdate(mod, installed) ? $"  ·  installed: v{installed}" : installed is not null ? "  ·  installed" : "");
        Get<TextBlock>("DetailText").Text =
            string.IsNullOrWhiteSpace(mod.Description) ? mod.Summary : mod.Description;
        _ = ShowReadmeDescriptionAsync(mod);
        var warning = Get<TextBlock>("BrokenText");
        warning.IsVisible = IsBroken(mod);
        warning.Text = IsBroken(mod) ? BrokenWarning(mod) : "";
        Get<Button>("Favorite").Content = IsFavorite(mod) ? "★  Favorited" : "☆  Favorite";
        Get<Border>("Hero").Background = _art.TryGetValue(mod.Id, out var art) && art.PixelSize.Width > art.PixelSize.Height
            ? new ImageBrush(art) { Stretch = Stretch.UniformToFill, Opacity = 0.6 }
            : Visuals.Gradient(mod);

        var install = Get<Button>("Install");
        install.Content = HasUpdate(mod, installed) ? "Update" : installed is null ? "Install" : "Reinstall";
        Get<Button>("Uninstall").IsVisible = installed is not null && mod.Uninstall.Length > 0;
        Get<Button>("Homepage").IsVisible = !string.IsNullOrWhiteSpace(mod.Homepage);
        Get<Button>("Screenshots").IsVisible = Readme.Parse(mod.Homepage) is not null;
        Get<Button>("OpenReadme").IsVisible = !mod.UseReadme && Get<Button>("Screenshots").IsVisible;

        Get<Grid>("Library").IsVisible = false;
        Get<Grid>("Details").IsVisible = true;
        Dispatcher.UIThread.Post(() => install.Focus(NavigationMethod.Directional), DispatcherPriority.Background);
    }

    async Task ShowReadmeDescriptionAsync(Mod mod)
    {
        var holder = Get<ContentControl>("DetailReadme");
        var text = Get<TextBlock>("DetailText");
        holder.Content = null;
        text.IsVisible = true;
        if (!mod.UseReadme || Readme.Parse(mod.Homepage) is not { } repo) return;
        var status = new TextBlock { Text = "Loading Read Me...", FontSize = 18, Opacity = 0.6 };
        holder.Content = status;
        text.IsVisible = false;
        try
        {
            var page = await Readme.LoadAsync(repo.Owner, repo.Name);
            if (holder.Content != status) return;
            holder.Content = ReadmeView.Build(page, async link => await OpenLinkAsync(link.AbsoluteUri));
        }
        catch (Exception e)
        {
            if (holder.Content != status) return;
            status.Text = ReadmeFailure(e);
            text.IsVisible = true;
        }
    }

    static string ReadmeFailure(Exception e) =>
        "Failed to load Read Me. " + (e is InvalidDataException ? e.Message : "Check your connection.");

    void ClosePage()
    {
        Sounds.Play(Sounds.Back);
        _open = null;
        Get<Grid>("Details").IsVisible = false;
        Get<Grid>("Library").IsVisible = true;
        RefreshLibrary();
        FocusTile();
    }


    async Task OpenReadmeAsync()
    {
        if (_open is not { } mod || Readme.Parse(mod.Homepage) is not { } repo) return;
        Sounds.Play(Sounds.ShowModal);
        var body = Get<ContentControl>("ReadmeBody");
        var loading = new TextBlock { Text = "Loading Read Me...", FontSize = 18, Opacity = 0.6 };
        body.Content = loading;
        Get<TextBlock>("ReadmeTitle").Text = mod.Name;
        _readmeLink = $"https://github.com/{repo.Owner}/{repo.Name}#readme";
        Get<ScrollViewer>("ReadmeScroll").Offset = default;
        Get<Grid>("Page").IsEnabled = false;
        Get<Border>("ReadmeScreen").IsVisible = true;
        FocusButton("ReadmeClose");
        try
        {
            var page = await Readme.LoadAsync(repo.Owner, repo.Name);
            if (body.Content == loading)
                body.Content = ReadmeView.Build(page, async link => await OpenLinkAsync(link.AbsoluteUri));
        }
        catch (Exception e)
        {
            if (body.Content == loading)
                loading.Text = ReadmeFailure(e);
        }
    }

    async Task OpenChangelogAsync()
    {
        Sounds.Play(Sounds.ShowModal);
        var body = Get<ContentControl>("ReadmeBody");
        var loading = new TextBlock { Text = "Loading changelog...", FontSize = 18, Opacity = 0.6 };
        body.Content = loading;
        _changelog = true;
        _readmeLink = Updater.Releases;
        Get<TextBlock>("ReadmeTitle").Text = "Changelog";
        Get<ScrollViewer>("ReadmeScroll").Offset = default;
        Get<Grid>("SettingsScreen").IsVisible = false;
        Get<Border>("ReadmeScreen").IsVisible = true;
        FocusButton("ReadmeClose");
        try
        {
            var (tag, notes) = await Updater.LatestAsync();
            if (body.Content != loading) return;
            Get<TextBlock>("ReadmeTitle").Text = $"Changelog for {tag}";
            body.Content = ReadmeView.Build(Readme.Notes(notes), async link => await OpenLinkAsync(link.AbsoluteUri));
        }
        catch (Exception)
        {
            if (body.Content == loading) loading.Text = "Failed to load the changelog. Try again later.";
        }
    }

    void CloseReadme()
    {
        Sounds.Play(Sounds.HideModal);
        Get<Border>("ReadmeScreen").IsVisible = false;
        Get<ContentControl>("ReadmeBody").Content = null;
        if (_changelog)
        {
            _changelog = false;
            Get<Grid>("SettingsScreen").IsVisible = true;
            FocusButton("Changelog");
            return;
        }
        Get<Grid>("Page").IsEnabled = true;
        FocusButton("OpenReadme");
    }

    async Task OpenShotsAsync()
    {
        if (_open is not { } mod || Readme.Parse(mod.Homepage) is not { } repo) return;
        Sounds.Play(Sounds.ShowModal);
        var request = ++_shotRequest;
        _shots.Clear();
        _shot = 0;
        Get<TextBlock>("ShotTitle").Text = mod.Name;
        ShowShot("Loading...");
        Get<Grid>("Page").IsEnabled = false;
        Get<Border>("ShotScreen").IsVisible = true;
        FocusButton("ShotClose");
        var problem = "No screenshots in this mod's README.";
        try
        {
            var page = await Readme.LoadAsync(repo.Owner, repo.Name);
            foreach (var shot in Readme.Shots(page))
            {
                var image = await Readme.ImageAsync(shot.Address);
                if (request != _shotRequest) return;
                if (image is null || image.PixelSize.Width < 300 || image.PixelSize.Height < 160) continue;
                _shots.Add((image, shot.Caption));
                ShowShot("");
                if (_shots.Count == 2) FocusButton("ShotNext");
            }
        }
        catch (Exception e)
        {
            problem = e is InvalidDataException ? e.Message : "Could not load screenshots. Check your connection.";
        }
        if (request == _shotRequest && _shots.Count == 0) ShowShot(problem);
    }

    void ShowShot(string note)
    {
        var any = _shots.Count > 0;
        Get<Image>("ShotImage").Source = any ? _shots[_shot].Image : null;
        Get<TextBlock>("ShotCaption").Text = any ? _shots[_shot].Caption : "";
        Get<TextBlock>("ShotCount").Text = any ? $"{_shot + 1} / {_shots.Count}" : "";
        Get<TextBlock>("ShotNote").Text = any ? "" : note;
        Get<Button>("ShotPrevious").IsVisible = Get<Button>("ShotNext").IsVisible = _shots.Count > 1;
    }

    void TurnShot(int step)
    {
        if (_shots.Count < 2) return;
        Sounds.Play(Sounds.Move);
        _shot = (_shot + step + _shots.Count) % _shots.Count;
        ShowShot("");
    }

    void CloseShots()
    {
        Sounds.Play(Sounds.HideModal);
        _shotRequest++;
        Get<Border>("ShotScreen").IsVisible = false;
        Get<Image>("ShotImage").Source = null;
        Get<Grid>("Page").IsEnabled = true;
        FocusButton("Screenshots");
    }

    void Ask(bool uninstall)
    {
        if (_open is not { } mod) return;
        _uninstalling = uninstall;
        _confirmed = async () => { Sounds.Play(Sounds.Launch); await RunModAsync(); };
        var updating = !uninstall && HasUpdate(mod, _runner.InstalledVersion(mod));
        ShowConfirm($"{(uninstall ? "Uninstall" : updating ? "Update" : "Install")} {mod.Name}?",
            "These commands will run on your headset. Only continue if you trust this mod."
            + (!uninstall && IsBroken(mod) ? "\n" + BrokenWarning(mod) : ""),
            uninstall ? mod.Uninstall : mod.Install, "Run");
        if (updating) Get<ContentControl>("ConfirmNotes").Content = NotesFor([mod]);
    }

    void ShowConfirm(string title, string note, string details, string action)
    {
        Sounds.Play(Sounds.ShowModal);
        Get<TextBlock>("ConfirmTitle").Text = title;
        Get<TextBlock>("ConfirmNote").Text = note;
        Get<TextBlock>("ConfirmScript").Text = details;
        Get<ContentControl>("ConfirmNotes").Content = null;
        Get<ScrollViewer>("ConfirmScroll").Offset = default;
        Get<Button>("Run").Content = action;
        Get<Grid>("Page").IsEnabled = false;
        Get<Border>("Confirm").IsVisible = true;
        Dispatcher.UIThread.Post(() => Get<Button>("Cancel").Focus(NavigationMethod.Directional),
            DispatcherPriority.Background);
    }

    void CloseConfirm()
    {
        Sounds.Play(Sounds.HideModal);
        Get<Border>("Confirm").IsVisible = false;
        if (Get<Grid>("SettingsScreen").IsVisible)
        {
            FocusButton(Get<Button>("Run").Content as string == "Remove" ? "RemoveApp" : "RestoreBackup");
            return;
        }
        Get<Grid>("Page").IsEnabled = true;
        if (_open is null) FocusTile();
        else Get<Button>("Install").Focus(NavigationMethod.Directional);
    }

    void AskRemoveApp()
    {
        _confirmed = () => { Sounds.Play(Sounds.Activate); RemoveSelf(); };
        var installed = _catalog.Where(m => _runner.InstalledVersion(m) is not null).Select(m => m.Name).ToList();
        var mods = installed.Count == 0
            ? "Mods you installed are not removed."
            : $"These mods stay installed: {string.Join(", ", installed)}. To remove them, cancel and uninstall them first.";
        ShowConfirm("Remove Reframed?", mods,
            "Removes the app, its menu entry and its saved data.\n\nIf you added Reframed to Steam, remove that shortcut from your library yourself.",
            "Remove");
    }

    void RemoveSelf()
    {
        if (ModRunner.Preview)
        {
            CloseConfirm();
            SetStatus("Preview mode: nothing was removed");
            return;
        }
        try
        {
            var script = Path.Combine(AppContext.BaseDirectory, "uninstall.sh");
            var info = new ProcessStartInfo("sh") { WorkingDirectory = "/" };
            info.ArgumentList.Add(script);
            using var process = Process.Start(info)!;
            process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException("the uninstall script failed");
            Close();
        }
        catch (Exception e)
        {
            CloseConfirm();
            SetStatus($"Could not remove Reframed: {e.Message}");
        }
    }

    async Task CheckForUpdateAsync()
    {
        (_update, _updateMessage) = await Updater.CheckAsync();
        var button = Get<Button>("UpdateApp");
        button.IsVisible = _update is not null;
        button.Content = $"Update to v{_update}";
    }

    void OpenSettings()
    {
        Sounds.Play(Sounds.ShowModal);
        Get<Grid>("Page").IsEnabled = false;
        Get<Grid>("SettingsScreen").IsVisible = true;
        _updateMessage = _update is null ? $"You have version {Updater.CurrentText}." : _updateMessage;
        ShowSection("General");
        ShowSettings();
        FocusButton("NavGeneral");
    }

    void ShowSection(string section)
    {
        _section = section;
        Get<TextBlock>("SectionTitle").Text = section;
        foreach (var name in Sections)
        {
            Get<StackPanel>("Section" + name).IsVisible = name == section;
            Get<Button>("Nav" + name).Classes.Set("selected", name == section);
        }
        if (section == "Logs") ShowLogs();
        if (section == "About") Get<TextBlock>("AboutVersion").Text = $"Reframed {Updater.CurrentText}";
    }

    IEnumerable<Button> SectionControls => _section switch
    {
        "General" => Visible("SoundsToggle", "CountToggle", "ClockToggle", "HourToggle", "SaveBackup",
            "RestoreBackup", "RemoveApp"),
        "Logs" => Get<StackPanel>("LogList").Children.OfType<Button>(),
        "About" => Visible("RepoLink", "IssueLink", "SubmitLink", "RequestLink", "RemovalLink"),
        _ => Visible("CheckUpdates", "UpdateAllMods", "Changelog", "UpdatesToggle"),
    };

    void ShowLogs()
    {
        var panel = Get<StackPanel>("LogList");
        panel.Children.Clear();
        var logs = InstallLogs.List();
        Get<TextBlock>("LogsNote").Text = logs.Count == 0
            ? "Nothing yet. A log is saved each time you install, remove or update something."
            : "Open a log to read or copy it. If a mod fails, send the log to whoever is helping you.";

        foreach (var log in logs)
        {
            var row = new Button
            {
                Classes = { "row" },
                Content = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Classes = { "rowtitle" }, Text = log.Title },
                        new TextBlock
                        {
                            Classes = { "rowtext" },
                            Text = $"{log.When:MMM d, HH:mm}  ·  {(log.Ok ? "Worked" : "Failed")}",
                        },
                    },
                },
            };
            row.Click += (_, _) => OpenLog(log);
            panel.Children.Add(row);
        }
    }

    void OpenLog(InstallLog log)
    {
        string text;
        try { text = File.ReadAllText(log.File); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { text = e.Message; }

        Sounds.Play(Sounds.Open);
        _viewingLog = true;
        ShowReboot(false);
        Get<TextBlock>("ConsoleTitle").Text = log.Title;
        Get<SelectableTextBlock>("LogText").Text = text;
        Get<Grid>("InputRow").IsVisible = false;
        Get<Button>("Stop").IsVisible = false;
        Get<Button>("CopyLog").Content = "Copy log";
        Get<Button>("CopyLog").IsVisible = true;
        var done = Get<Button>("Done");
        done.Content = "Done";
        done.IsVisible = true;
        Get<Border>("Console").IsVisible = true;
        FocusButton("Done");
    }

    async Task OpenLinkAsync(string url)
    {
        Sounds.Play(Sounds.Activate);
        await Launcher.LaunchUriAsync(new Uri(url));
    }

    async Task CopyLogAsync()
    {
        if (Clipboard is null) return;
        await Clipboard.SetTextAsync(Get<SelectableTextBlock>("LogText").Text ?? "");
        Get<Button>("CopyLog").Content = "Copied";
    }

    void CloseSettings()
    {
        Sounds.Play(Sounds.HideModal);
        Get<Grid>("SettingsScreen").IsVisible = false;
        Get<Grid>("Page").IsEnabled = true;
        if (_open is null) FocusTile();
        else FocusButton("Install");
    }

    void Toggle(Action change)
    {
        change();
        Sounds.Enabled = _preferences.Sounds;
        Sounds.Play(Sounds.Activate);
        _preferences.Save();
        ShowSettings();
    }

    void ShowSettings()
    {
        Get<Border>("SoundsToggleTrack").Classes.Set("on", _preferences.Sounds);
        Get<Border>("CountToggleTrack").Classes.Set("on", _preferences.CountInstalls);
        Get<Border>("UpdatesToggleTrack").Classes.Set("on", _preferences.CheckUpdatesAtStartup);
        Get<Border>("ClockToggleTrack").Classes.Set("on", _preferences.ShowClock);
        Get<Border>("HourToggleTrack").Classes.Set("on", _preferences.TwentyFourHour);
        ShowClock();
        Get<Button>("CheckUpdates").Content = _update is null ? "Check for updates" : $"Update to v{_update}";
        Get<TextBlock>("UpdateStatus").Text = _updateMessage;

        var outdated = Outdated();
        Get<TextBlock>("ModStatus").Text = outdated.Count == 0
            ? "No mod updates found."
            : $"Updates available: {string.Join(", ", outdated.Select(m => m.Name))}";
        var all = Get<Button>("UpdateAllMods");
        all.IsVisible = outdated.Count > 0;
        all.Content = $"Update all ({outdated.Count})";
    }

    async Task CheckFromSettingsAsync()
    {
        Sounds.Play(Sounds.Activate);
        if (_update is not null)
        {
            AskUpdate();
            return;
        }
        Get<TextBlock>("UpdateStatus").Text = "Checking...";
        await CheckModsAsync();
        await CheckForUpdateAsync();
        ShowSettings();
    }

    void FocusButton(string name) =>
        Dispatcher.UIThread.Post(() => Get<Button>(name).Focus(NavigationMethod.Directional),
            DispatcherPriority.Background);

    void AskUpdate()
    {
        if (_update is not { } version) return;
        _confirmed = async () => { Sounds.Play(Sounds.Activate); await RunUpdateAsync(version); };
        ShowConfirm($"Update Reframed to v{version}?",
            $"You have v{Updater.CurrentText}. Your installed mods are not changed.",
            "",
            "Update");
        Get<ContentControl>("ConfirmNotes").Content = ReadmeView.Build(
            Readme.Notes(Updater.Notes ?? "This release has no changelog."),
            async link => await OpenLinkAsync(link.AbsoluteUri));
    }

    async Task RunUpdateAsync(Version version)
    {
        if (_running) return;
        _running = true;
        _restartWhenDone = false;
        var log = new Log();
        var progress = new UpdateProgress();
        var finished = false;

        Get<Grid>("Page").IsEnabled = false;
        Get<Border>("Confirm").IsVisible = false;
        Get<Grid>("SettingsScreen").IsVisible = false;
        Get<TextBlock>("UpdateTitle").Text = "Updating Reframed";
        Get<TextBlock>("UpdateVersions").Text = $"v{Updater.CurrentText}  →  v{version}";
        Get<Button>("UpdateDone").IsVisible = false;
        Get<Button>("UpdateCopy").IsVisible = false;
        Get<Button>("UpdateCancel").IsVisible = true;
        Get<Border>("UpdateScreen").IsVisible = true;
        ShowProgress(progress);
        FocusButton("UpdateCancel");

        void Write(string chunk) => Dispatcher.UIThread.Post(() =>
        {
            log.Append(chunk);
            if (finished) return;
            progress.Read(chunk);
            ShowProgress(progress);
        });

        bool ok;
        try
        {
            ok = ModRunner.Preview
                ? await PretendUpdateAsync(Write)
                : await _runner.RunScriptAsync("reframed-update", Updater.Command, Write);
        }
        catch (Exception e) { ok = false; Write($"\n{e.Message}\n"); }

        Dispatcher.UIThread.Post(() =>
        {
            finished = true;
            _running = false;
            _restartWhenDone = ok && !ModRunner.Preview;
            InstallLogs.Save("Updating Reframed", ok, log.ToString());
            Sounds.Play(ok ? Sounds.Success : Sounds.Failure);

            var bar = Get<ProgressBar>("UpdateBar");
            bar.IsIndeterminate = false;
            bar.Value = ok ? 100 : 0;
            Get<TextBlock>("UpdateTitle").Text = ok ? $"Updated to v{version}"
                : _runner.Cancelled ? "Update cancelled" : "Update failed";
            Get<TextBlock>("UpdateStep").Text = ok
                ? ModRunner.Preview ? "Preview mode: nothing was changed." : "Restart Reframed to use the new version."
                : _runner.Cancelled ? "The update was stopped." : "Check your connection and try again. Copy log has the details.";
            Get<Button>("UpdateCancel").IsVisible = false;
            Get<Button>("UpdateCopy").IsVisible = !ok;
            Get<Button>("UpdateCopy").Content = "Copy log";
            Get<Button>("UpdateCopy").Tag = log.ToString();
            var done = Get<Button>("UpdateDone");
            done.Content = _restartWhenDone ? "Restart Reframed" : "Done";
            done.IsVisible = true;
            Dispatcher.UIThread.Post(() => done.Focus(NavigationMethod.Directional), DispatcherPriority.Background);
        });
    }

    void ShowProgress(UpdateProgress progress)
    {
        var bar = Get<ProgressBar>("UpdateBar");
        bar.IsIndeterminate = !progress.Measured;
        bar.Value = progress.Percent;
        Get<TextBlock>("UpdateStep").Text = progress.Label;
        Get<Button>("UpdateCancel").IsEnabled = progress.Stage < UpdateStage.Installing;
    }

    async Task<bool> PretendUpdateAsync(Action<string> output)
    {
        for (var percent = 0; percent <= 100; percent += 4)
        {
            output($"\r{percent}.0%");
            await Task.Delay(120);
        }
        output("\nUnpacking...\n");
        await Task.Delay(900);
        output("Installing...\n");
        await Task.Delay(900);
        return true;
    }

    void CloseUpdate()
    {
        if (_restartWhenDone)
        {
            Restart();
            return;
        }
        Sounds.Play(Sounds.HideModal);
        Get<Border>("UpdateScreen").IsVisible = false;
        Get<Grid>("Page").IsEnabled = true;
        if (_open is { } mod) OpenPage(mod);
        else
        {
            RefreshLibrary();
            FocusTile();
        }
    }

    void Restart()
    {
        try
        {
            var app = Path.Combine(AppContext.BaseDirectory, "Reframed");
            using var process = Process.Start(new ProcessStartInfo(app) { WorkingDirectory = AppContext.BaseDirectory });
            Close();
        }
        catch (Exception e)
        {
            Get<TextBlock>("UpdateStep").Text = $"Could not restart: {e.Message}. Close Reframed and open it again.";
            _restartWhenDone = false;
            Get<Button>("UpdateDone").Content = "Done";
        }
    }

    async Task CopyUpdateLogAsync()
    {
        if (Clipboard is null) return;
        var button = Get<Button>("UpdateCopy");
        await Clipboard.SetTextAsync(button.Tag as string ?? "");
        button.Content = "Copied";
    }

    void AskUpdateMods()
    {
        var mods = Outdated();
        if (mods.Count == 0) return;
        _confirmed = async () =>
        {
            Sounds.Play(Sounds.Launch);
            await RunModBatchAsync(mods, "Updating mods...", "Mods updated", "Some mods were not updated");
        };
        ShowConfirm($"Update {mods.Count} mod{(mods.Count == 1 ? "" : "s")}?",
            "These commands will run on your headset. Only continue if you trust these mods.",
            string.Join("\n\n", mods.Select(m =>
                $"{m.Name}: {_runner.InstalledVersion(m)} to {Target(m)}\n{m.Install}")),
            "Update all");
        Get<ContentControl>("ConfirmNotes").Content = NotesFor(mods);
    }

    async Task RunModBatchAsync(List<Mod> mods, string running, string succeeded, string partly)
    {
        await RunInConsoleAsync(running, async write =>
        {
            var failed = new List<string>();
            foreach (var mod in mods)
            {
                write($"\n== {mod.Name} ==\n");
                bool ok;
                try { ok = await _runner.RunAsync(mod with { Version = Target(mod) }, false, write); }
                catch (Exception e) { ok = false; write($"\n{e.Message}\n"); }
                if (!ok) failed.Add(mod.Name);
                else if (!string.IsNullOrWhiteSpace(mod.After)) write($"\n{mod.After}\n");
                if (_runner.Cancelled) return false;
            }
            if (failed.Count > 0) write($"\nFailed: {string.Join(", ", failed)}\n");
            write("\nRestart your Steam Frame if a change does not work yet.\n");
            return failed.Count == 0;
        }, succeeded, partly);
    }

    async Task RunModAsync()
    {
        if (_open is not { } mod) return;
        var uninstall = _uninstalling;
        var verb = uninstall ? "Uninstalling" : "Installing";
        await RunInConsoleAsync($"{verb} {mod.Name}...", async write =>
        {
            var firstInstall = !uninstall && _runner.InstalledVersion(mod) is null;
            var ok = await _runner.RunAsync(mod with { Version = Target(mod) }, uninstall, write);
            if (ok && firstInstall && _preferences.CountInstalls && !ModRunner.Preview)
            {
                _downloads[mod.Id] = _downloads.GetValueOrDefault(mod.Id) + 1;
                _ = Downloads.AddAsync(mod.Id);
            }
            if (ok && !string.IsNullOrWhiteSpace(mod.After)) write($"\n{mod.After}\n");
            if (ok) write("\nRestart your Steam Frame if the change does not work yet. Most of the time it needs it.\n");
            return ok;
        }, $"{(uninstall ? "Uninstalled" : "Installed")} {mod.Name}", $"{verb} {mod.Name} failed");
    }

    async Task RunInConsoleAsync(string running, Func<Action<string>, Task<bool>> work, string succeeded, string failed)
    {
        if (_running) return;
        _running = true;
        var log = new Log();
        var title = Get<TextBlock>("ConsoleTitle");
        var text = Get<SelectableTextBlock>("LogText");
        var scroll = Get<ScrollViewer>("LogScroll");

        title.Text = running;
        text.Text = "";
        Get<Grid>("Page").IsEnabled = false;
        Get<Border>("Confirm").IsVisible = false;
        Get<Grid>("SettingsScreen").IsVisible = false;
        Get<Border>("Console").IsVisible = true;
        Get<Grid>("InputRow").IsVisible = !ModRunner.Preview;
        Get<Button>("Stop").IsVisible = true;
        Get<Button>("Done").IsVisible = false;
        Get<Button>("CopyLog").IsVisible = false;
        _viewingLog = false;
        ShowReboot(false);

        void Write(string chunk) => Dispatcher.UIThread.Post(() =>
        {
            log.Append(chunk);
            var all = log.ToString();
            text.Text = all;
            scroll.ScrollToEnd();
            var lastLine = all[(all.LastIndexOf('\n') + 1)..];
            _input.PasswordChar = lastLine.Contains("password", StringComparison.OrdinalIgnoreCase) ? '•' : '\0';
        });

        bool ok;
        try { ok = await work(Write); }
        catch (Exception e) { ok = false; Write($"\n{e.Message}\n"); }

        Dispatcher.UIThread.Post(() => InstallLogs.Save(running.TrimEnd('.'), ok, log.ToString()), DispatcherPriority.Background);
        _running = false;
        Sounds.Play(ok ? Sounds.Success : Sounds.Failure);
        title.Text = ok ? succeeded + (ModRunner.Preview ? " (preview)" : "") : failed;
        Get<Grid>("InputRow").IsVisible = false;
        Get<Button>("Stop").IsVisible = false;
        var done = Get<Button>("Done");
        done.Content = "Done";
        done.IsVisible = true;
        ShowReboot(ok);
        Dispatcher.UIThread.Post(() => done.Focus(NavigationMethod.Directional), DispatcherPriority.Background);
    }

    void SendInput()
    {
        _runner.Send(_input.Text ?? "");
        _input.Text = "";
    }

    void CloseConsole()
    {
        if (_viewingLog)
        {
            _viewingLog = false;
            Get<Border>("Console").IsVisible = false;
            FocusButton("NavLogs");
            return;
        }
        Get<Border>("Console").IsVisible = false;
        Get<Grid>("Page").IsEnabled = true;
        if (_open is { } mod) OpenPage(mod);
        else
        {
            RefreshLibrary();
            FocusTile();
        }
    }


    void HandleKey(object? sender, KeyEventArgs e)
    {
        if (Navigate(e.Key)) e.Handled = true;
    }

    bool Navigate(Key key)
    {
        var typing = FocusManager?.GetFocusedElement() is TextBox;
        var step = key is Key.Left or Key.Up ? -1 : 1;

        if (Get<Border>("SortMenu").IsVisible)
        {
            if (key == Key.Escape) CloseSort();
            else if (key is Key.Up or Key.Down) MoveFocus(Sorts.Select(s => Get<Button>(s.Name)), step);
            else return key is Key.Left or Key.Right or Key.F1;
            return true;
        }
        if (Get<Border>("UpdateScreen").IsVisible)
        {
            if (key == Key.Escape && !_running && !_restartWhenDone) CloseUpdate();
            else if (key is Key.Left or Key.Right) MoveFocus(Visible("UpdateCopy", "UpdateCancel", "UpdateDone"), step);
            else return key is Key.Escape or Key.Up or Key.Down or Key.F1;
            return true;
        }
        if (Get<Border>("Console").IsVisible)
        {
            if (key == Key.Enter && _input.IsFocused) SendInput();
            else if (key == Key.Escape && !_running) CloseConsole();
            else if (key is Key.Left or Key.Right && !typing)
                MoveFocus(Visible("Yes", "No", "Send", "Stop", "CopyLog", "Reboot", "Done"), step);
            else return false;
            return true;
        }
        if (Get<Border>("ShotScreen").IsVisible)
        {
            if (key == Key.Escape) CloseShots();
            else if (key is Key.Left or Key.Right) TurnShot(step);
            else if (key is Key.Up or Key.Down) MoveFocus(Visible("ShotPrevious", "ShotNext", "ShotClose"), step);
            else return false;
            return true;
        }
        if (Get<Border>("ReadmeScreen").IsVisible)
        {
            var reading = Get<ScrollViewer>("ReadmeScroll");
            if (key == Key.Escape) CloseReadme();
            else if (key is Key.Left or Key.Right) MoveFocus(Visible("ReadmeOnGitHub", "ReadmeClose"), step);
            else if (key is Key.Up or Key.Down) reading.Offset = reading.Offset.WithY(reading.Offset.Y + step * 90);
            else if (key == Key.PageUp) reading.PageUp();
            else if (key == Key.PageDown) reading.PageDown();
            else return false;
            return true;
        }
        if (Get<Border>("Confirm").IsVisible)
        {
            if (key == Key.Escape) CloseConfirm();
            else if (key is Key.Left or Key.Right) MoveFocus(Visible("Cancel", "Run"), step);
            else if (key is Key.Up or Key.Down)
            {
                var notes = Get<ScrollViewer>("ConfirmScroll");
                notes.Offset = notes.Offset.WithY(notes.Offset.Y + step * 90);
            }
            else return false;
            return true;
        }
        if (Get<Grid>("SettingsScreen").IsVisible)
        {
            var nav = Visible("NavGeneral", "NavUpdates", "NavLogs", "NavAbout", "SettingsDone").ToList();
            var inNav = nav.Any(b => b.IsFocused);
            if (key == Key.F1 || (key == Key.Escape && inNav)) CloseSettings();
            else if (key == Key.Escape || (key == Key.Left && !inNav)) FocusButton("Nav" + _section);
            else if (inNav && (key == Key.Right || (key == Key.Enter && !Get<Button>("SettingsDone").IsFocused)))
                MoveFocus(SectionControls, 0);
            else if (key is Key.Up or Key.Down) MoveFocus(inNav ? nav : SectionControls, step);
            else return false;
            return true;
        }
        if (key == Key.F1)
        {
            OpenSettings();
            return true;
        }
        if (_open is not null)
        {
            var scroll = Get<ScrollViewer>("DetailScroll");
            var reading = scroll.IsKeyboardFocusWithin;
            if (key == Key.Escape) ClosePage();
            else if (key is Key.PageUp) scroll.PageUp();
            else if (key is Key.PageDown) scroll.PageDown();
            else if (key is Key.Right && !reading)
            {
                Sounds.Play(Sounds.Move);
                scroll.Focus(NavigationMethod.Directional);
            }
            else if (key is Key.Left && reading)
            {
                Sounds.Play(Sounds.Move);
                Get<Button>("Install").Focus(NavigationMethod.Directional);
            }
            else if (key is Key.Up or Key.Down && reading)
                scroll.Offset = scroll.Offset.WithY(scroll.Offset.Y + step * 90);
            else if (key is Key.Up or Key.Down)
                MoveFocus(Visible("Install", "Uninstall", "Favorite", "OpenReadme", "Screenshots", "Homepage", "ReportMod",
                    "Back"), step);
            else return key is Key.Left or Key.Right;
            return true;
        }

        if (typing)
        {
            if (key == Key.Escape) _search.Text = "";
            if (key is not (Key.Escape or Key.Enter or Key.Down)) return false;
            _lastTile = null;
            FocusTile();
            return true;
        }

        var header = Visible("UpdateMods", "UpdateApp", "SortButton", "Refresh", "SettingsButton", "Quit").ToList();
        if (header.Any(b => b.IsFocused))
        {
            if (key is Key.Left or Key.Right) MoveFocus(header, step);
            else if (key is Key.Down or Key.Escape) FocusTile();
            else if (key is not Key.Up) return false;
            return true;
        }

        var tiles = TileButtons.ToList();
        var perRow = Math.Max(1, tiles.Count(t => tiles.Count > 0 && t.Bounds.Y == tiles[0].Bounds.Y));
        switch (key)
        {
            case Key.Q or Key.PageUp: Cycle(-1); break;
            case Key.E or Key.PageDown: Cycle(1); break;
            case Key.Left: MoveFocus(tiles, -1); break;
            case Key.Right: MoveFocus(tiles, 1); break;
            case Key.Up when tiles.FindIndex(t => t.IsFocused) < perRow:
                Sounds.Play(Sounds.Move);
                Get<Button>("SettingsButton").Focus(NavigationMethod.Directional);
                break;
            case Key.Up: MoveFocus(tiles, -perRow); break;
            case Key.Down: MoveFocus(tiles, perRow); break;
            default: return false;
        }
        return true;
    }

    IEnumerable<Button> Visible(params string[] names) => names.Select(Get<Button>).Where(b => b.IsVisible);

    void Cycle(int step) => SelectTab(_tabs[(_tabs.IndexOf(_tab) + step + _tabs.Count) % _tabs.Count]);

    static void MoveFocus(IEnumerable<Button> buttons, int step)
    {
        var list = buttons.ToList();
        if (list.Count == 0) return;
        var i = list.FindIndex(b => b.IsFocused);
        var target = list[i < 0 ? 0 : Math.Clamp(i + step, 0, list.Count - 1)];
        if (!target.IsFocused) Sounds.Play(Sounds.Move);
        target.Focus(NavigationMethod.Directional);
        target.BringIntoView();
    }


    async Task ScreenshotIfAskedAsync(string[] args)
    {
        var i = Array.IndexOf(args, "--screenshot");
        if (i < 0 || i + 1 >= args.Length) return;
        var view = Array.IndexOf(args, "--view") is var v and >= 0 && v + 1 < args.Length ? args[v + 1] : "";

        if (view == "settings") OpenSettings();
        else if (view == "remove") AskRemoveApp();
        else if (view == "update")
        {
            _ = RunUpdateAsync(new Version(9, 9, 9));
            var wait = Array.IndexOf(args, "--wait") is var w and >= 0 ? int.Parse(args[w + 1]) : 1500;
            await Task.Delay(wait);
        }
        else if (view == "changelog")
        {
            OpenSettings();
            _ = OpenChangelogAsync();
            await Task.Delay(3000);
        }
        else if (view == "whatsnew")
        {
            await Updater.LatestAsync();
            _update = new Version(9, 9, 9);
            AskUpdate();
        }
        else if (view == "sort")
        {
            await LoadDownloadsAsync();
            ChooseSort("SortMost");
            OpenSort();
        }
        else if (view == "shots")
        {
            var wanted = Array.IndexOf(args, "--mod") is var m and >= 0 && m + 1 < args.Length ? args[m + 1] : "";
            if ((_catalog.FirstOrDefault(x => x.Id == wanted) ?? _catalog.FirstOrDefault()) is { } seen)
            {
                OpenPage(seen);
                _ = OpenShotsAsync();
                await Task.Delay(8000);
            }
        }
        else if (view == "readme")
        {
            var wanted = Array.IndexOf(args, "--mod") is var m and >= 0 && m + 1 < args.Length ? args[m + 1] : "";
            if ((_catalog.FirstOrDefault(x => x.Id == wanted) ?? _catalog.FirstOrDefault()) is { } read)
            {
                OpenPage(read);
                await OpenReadmeAsync();
                await Task.Delay(5000);
            }
        }
        else if (view != "" && ModRunner.Preview && _catalog.FirstOrDefault() is { } mod)
        {
            OpenPage(mod);
            if (view is "confirm" or "console") Ask(uninstall: false);
            if (view == "console") await RunModAsync();
        }
        await Task.Delay(1000);

        using var bitmap = new RenderTargetBitmap(new PixelSize((int)Bounds.Width, (int)Bounds.Height));
        bitmap.Render(this);
        bitmap.Save(args[i + 1], new PngBitmapEncoderOptions());
        Close();
    }
}

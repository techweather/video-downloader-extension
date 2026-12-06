using System.Collections.ObjectModel;
using Dlwithit.Core.Engine;
using Dlwithit.Core.Models;

namespace Dlwithit.Core.ViewModels;

public enum ConnectionState { Starting, Connected, OtherAppRunning, Failed }

/// <summary>
/// Everything the windows show, kept in sync with the engine's event stream.
/// Port of mac/dlwithit/AppModel.swift. The rules (formats, routing, errors, project
/// folders) live in the engine; this only mirrors state and forwards what the user asked.
///
/// Threading: create it and call Start() on the UI thread. Awaits resume on the
/// captured SynchronizationContext, so every state change happens on the UI thread.
/// </summary>
public sealed class AppViewModel : ObservableObject
{
    private readonly Func<CancellationToken, Task<LaunchOutcome>> _connect;
    private readonly IPlatform _platform;
    private readonly IFileProbe _files;
    public AppPrefs Prefs { get; }

    public AppViewModel(Func<CancellationToken, Task<LaunchOutcome>> connect, IPlatform platform,
                        AppPrefs prefs, IFileProbe? files = null)
    {
        _connect = connect;
        _platform = platform;
        Prefs = prefs;
        _files = files ?? DiskFileProbe.Shared;
    }

    // MARK: - State

    private ConnectionState _connection = ConnectionState.Starting;
    public ConnectionState Connection
    {
        get => _connection;
        private set { if (Set(ref _connection, value)) { OnPropertyChanged(nameof(IsConnected)); OnPropertyChanged(nameof(StatusLine)); } }
    }
    public bool IsConnected => Connection == ConnectionState.Connected;

    private string _connectionMessage = "";
    public string ConnectionMessage { get => _connectionMessage; private set => Set(ref _connectionMessage, value); }

    public List<Job> Jobs { get; private set; } = [];                // in the list, newest first
    public List<Pick> Picks { get; private set; } = [];
    public List<LibraryEntry> Library { get; private set; } = [];
    public List<Project> Projects { get; private set; } = [];        // most recently used first

    private EngineSettings? _settings;
    public EngineSettings? Settings
    {
        get => _settings;
        private set
        {
            var oldProject = _settings?.CurrentProject?.Id;
            if (!Set(ref _settings, value)) return;
            OnPropertyChanged(nameof(CurrentProject));
            OnPropertyChanged(nameof(SaveFolderName));
            OnPropertyChanged(nameof(BaseSaveFolderName));
            if (oldProject != value?.CurrentProject?.Id) CurrentProjectChanged?.Invoke();
        }
    }

    private string? _engineVersion;
    public string? EngineVersion { get => _engineVersion; private set => Set(ref _engineVersion, value); }

    private string? _ytdlpVersion;
    public string? YtdlpVersion { get => _ytdlpVersion; private set => Set(ref _ytdlpVersion, value); }

    private UpdateInfo? _updateInfo;
    public UpdateInfo? UpdateInfo { get => _updateInfo; private set => Set(ref _updateInfo, value); }

    private bool _checkingForUpdates;
    public bool CheckingForUpdates { get => _checkingForUpdates; private set => Set(ref _checkingForUpdates, value); }

    public EngineClient? Client { get; private set; }

    /// <summary>A failed download whose details are showing, or null.</summary>
    private DisplayItem? _errorDetailsItem;
    public DisplayItem? ErrorDetailsItem { get => _errorDetailsItem; set => Set(ref _errorDetailsItem, value); }

    // MARK: - Events for the app shell (notifications, window, dialogs)

    /// <summary>A job left an active state (done, failed, cancelled, skipped).</summary>
    public event Action<Job>? JobFinished;
    /// <summary>Something wants the window: the first download, a notification click.</summary>
    public event Action? AttentionNeeded;
    /// <summary>A page sent videos to choose from: the picker needs the user, so the window comes to the front.</summary>
    public event Action? ChoiceNeeded;
    /// <summary>The first pick changed: show, refresh or close the picker.</summary>
    public event Action? PicksChanged;
    /// <summary>Title and message for an error dialog.</summary>
    public event Action<string, string>? AlertRaised;
    /// <summary>The current project switched (or closed).</summary>
    public event Action? CurrentProjectChanged;
    /// <summary>Jobs, library or projects changed: sidebar counts and sources need a redraw.</summary>
    public event Action? ContentChanged;

    public void RequestAttention() => AttentionNeeded?.Invoke();

    // MARK: - Connecting

    private CancellationTokenSource? _run;
    private bool _sawFirstJob;

    public void Start()
    {
        if (_run is not null) return;
        _run = new CancellationTokenSource();
        _ = ConnectLoopAsync(_run.Token);
    }

    public void RetryConnection()
    {
        _run?.Cancel();
        _run = null;
        Connection = ConnectionState.Starting;
        Start();
    }

    /// <summary>Stop following events; the app asks the launcher to stop the engine.</summary>
    public void Shutdown() => _run?.Cancel();

    private async Task ConnectLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            LaunchOutcome outcome;
            try { outcome = await _connect(ct); }
            catch (OperationCanceledException) { return; }
            switch (outcome)
            {
                case LaunchOutcome.OtherAppRunning:
                    Connection = ConnectionState.OtherAppRunning;
                    return;
                case LaunchOutcome.Failed failed:
                    ConnectionMessage = failed.Message;
                    Connection = ConnectionState.Failed;
                    return;
                case LaunchOutcome.Connected connected:
                    Client = connected.Client;
                    await FollowAsync(connected.Client, ct);
                    // The stream ended: the engine quit or restarted. Try again shortly.
                    if (ct.IsCancellationRequested) return;
                    Connection = ConnectionState.Starting;
                    try { await Task.Delay(1000, ct); } catch (OperationCanceledException) { return; }
                    break;
            }
        }
    }

    private async Task FollowAsync(EngineClient client, CancellationToken ct)
    {
        try
        {
            await foreach (var ev in client.EventsAsync(ct)) Apply(ev);
        }
        catch (OperationCanceledException) { }
        catch (HttpRequestException) { }
        catch (IOException) { }
        catch (EngineException) { }
    }

    /// <summary>Apply one engine event. Public so tests can drive the model without a server.</summary>
    public void Apply(EngineEvent ev)
    {
        switch (ev)
        {
            case EngineEvent.Snapshot { Value: var snap }:
                Jobs = snap.Jobs.ToList();
                Picks = snap.Picks.ToList();
                Settings = snap.Settings;
                Projects = snap.Projects?.ToList() ?? [];
                EngineVersion = snap.Version;
                YtdlpVersion = snap.YtdlpVersion;
                Connection = ConnectionState.Connected;
                _ = RefreshLibraryAsync();
                PicksChanged?.Invoke();
                if (Picks.Count > 0) ChoiceNeeded?.Invoke();
                break;

            case EngineEvent.JobChanged { Job: var job }:
                var i = Jobs.FindIndex(j => j.Id == job.Id);
                var previous = i >= 0 ? Jobs[i] : null;
                if (i >= 0)
                {
                    Jobs[i] = job;
                }
                else if (job.InList)
                {
                    Jobs.Insert(0, job);
                    if (!_sawFirstJob)
                    {
                        _sawFirstJob = true;
                        AttentionNeeded?.Invoke();
                    }
                }
                if (previous is not null && previous.State.IsActive() && !job.State.IsActive())
                {
                    JobFinished?.Invoke(job);
                    _ = RefreshLibraryAsync();
                }
                break;

            case EngineEvent.JobRemoved { Id: var id }:
                Jobs.RemoveAll(j => j.Id == id);
                break;

            case EngineEvent.PickChanged { Pick: var pick }:
                var p = Picks.FindIndex(x => x.Id == pick.Id);
                if (p >= 0) Picks[p] = pick;
                else
                {
                    Picks.Add(pick);
                    ChoiceNeeded?.Invoke();
                }
                PicksChanged?.Invoke();
                break;

            case EngineEvent.PickClosed { Id: var id }:
                Picks.RemoveAll(x => x.Id == id);
                PicksChanged?.Invoke();
                break;

            case EngineEvent.SettingsChanged { Settings: var s }:
                Settings = s;
                break;

            case EngineEvent.ProjectsChanged { Projects: var list }:
                Projects = list.ToList();
                OnPropertyChanged(nameof(RecentProjects));
                break;
        }
        Changed();
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(StatusLine));
        OnPropertyChanged(nameof(HasFinishedInList));
        ContentChanged?.Invoke();
    }

    // MARK: - Derived

    /// <summary>This session's downloads (the clearable list), newest first.</summary>
    public List<DisplayItem> RecentItems()
    {
        // A finished job's file may have been followed to a new place by the library.
        var paths = new Dictionary<string, string>();
        foreach (var e in Library)
            if (e.FilePath is { } path) paths.TryAdd(e.Id, path);
        return Jobs.Select(job =>
        {
            if (!job.State.IsActive() && paths.TryGetValue(job.Id, out var moved)) job = job with { FilePath = moved };
            return DisplayItem.FromJob(job, _files);
        }).ToList();
    }

    /// <summary>Everything: what's still in progress, then the library.</summary>
    public List<DisplayItem> LibraryItems()
    {
        var active = Jobs.Where(j => j.State.IsActive()).Select(j => DisplayItem.FromJob(j, _files)).ToList();
        var activeIds = active.Select(a => a.Id).ToHashSet();
        return active.Concat(Library.Where(e => !activeIds.Contains(e.Id))
                                    .Select(e => DisplayItem.FromEntry(e, _files))).ToList();
    }

    /// <summary>What a sidebar entry contains.</summary>
    public List<DisplayItem> Items(Collection c) => c.Kind switch
    {
        Collection.Kinds.Project => LibraryItems().Where(i => i.ProjectId == c.ProjectId).ToList(),
        Collection.Kinds.Recent => RecentItems(),
        Collection.Kinds.Library => LibraryItems(),
        Collection.Kinds.Downloading => LibraryItems().Where(i => i.IsActive).ToList(),
        Collection.Kinds.Attention => LibraryItems().Where(i => i.IsFailed || i.IsMissing).ToList(),
        _ => LibraryItems().Where(i => i.Source == c.Source).ToList(),
    };

    /// <summary>The notification-area panel: everything in progress, then the last four finished.</summary>
    public (List<DisplayItem> Active, List<DisplayItem> Finished) PanelItems()
    {
        var items = RecentItems();
        return (items.Where(i => i.IsActive).ToList(), items.Where(i => !i.IsActive).Take(4).ToList());
    }

    /// <summary>The panel's one line under the lists: where the next download goes.</summary>
    public string SavingToLine => CurrentProject is { } p ? $"Saving to the “{p.Name}” project" : $"Saving to {SaveFolderName}";

    public int ActiveCount =>Jobs.Count(j => j.State.IsActive() && j.State != JobState.Queued);
    public int QueuedCount => Jobs.Count(j => j.State == JobState.Queued);
    public bool HasFinishedInList => Jobs.Any(j => !j.State.IsActive());

    public string StatusLine
    {
        get
        {
            switch (Connection)
            {
                case ConnectionState.Starting: return "Starting…";
                case ConnectionState.OtherAppRunning:
                case ConnectionState.Failed: return "Not connected";
            }
            if (ActiveCount == 0 && QueuedCount == 0) return "Nothing downloading";
            var parts = new List<string>();
            if (ActiveCount > 0) parts.Add($"{ActiveCount} downloading");
            if (QueuedCount > 0) parts.Add($"{QueuedCount} queued");
            return string.Join(" · ", parts);
        }
    }

    /// <summary>Every source seen in the list or library, most used first.</summary>
    public List<string> Sources() =>
        LibraryItems().GroupBy(i => i.Source)
                      .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
                      .Select(g => g.Key).ToList();

    /// <summary>Where the next download goes, shortened: the project folder while one is current.</summary>
    public string SaveFolderName => Format.ShortPath(Settings?.SavePath);

    /// <summary>The save folder without a project (what Settings changes).</summary>
    public string BaseSaveFolderName => Format.ShortPath(Settings?.BaseSavePath ?? Settings?.SavePath);

    // MARK: - The visible list

    /// <summary>The sections the list and gallery show; see ShowCollection.</summary>
    /// <summary>
    /// Replaced by a new collection (with new sections) whenever the set of sections
    /// changes — see ShowCollection — so the views must re-read it then.
    /// </summary>
    public ObservableCollection<ItemGroup> Groups { get; private set; } = [];

    private Collection _shown = Collection.Recent;
    public Collection Shown => _shown;

    private string _shownShape = "";

    /// <summary>True when the last ShowCollection started the sections afresh (the views lose their selection).</summary>
    public bool LastShowWasReset { get; private set; }

    /// <summary>Recompute what the content area shows for `c`, keeping row view models by id.</summary>
    public void ShowCollection(Collection c)
    {
        _shown = c;
        var items = Items(c).Sorted(Prefs.SortKey, Prefs.SortAscending);
        var sections = new List<(string Key, string Header, List<DisplayItem> Items, bool ShowClear, int Missing)>();
        if (c.Kind == Collection.Kinds.Recent)
        {
            // Recent keeps what's running apart from what's done, with Clear on the latter.
            var active = items.Where(i => i.IsActive).ToList();
            var finished = items.Where(i => !i.IsActive).ToList();
            if (active.Count > 0) sections.Add((ItemGroup.ActiveKey, "In Progress", active, false, 0));
            if (finished.Count > 0) sections.Add((ItemGroup.FinishedKey, "Finished", finished, true, 0));
        }
        else if (items.Count > 0)
        {
            sections.Add((ItemGroup.AllKey, items.Count == 1 ? "1 item" : $"{items.Count} items", items, false,
                          items.Count(i => i.IsMissing)));
        }

        // WinUI's grouped list draws gaps and drops rows when its sections are moved,
        // added or emptied in place. When the collection, the sort or the set of
        // sections changes, start again with fresh sections (one Reset for the list);
        // otherwise update rows in place, so progress doesn't redraw the whole list.
        var shape = $"{c.Key}|{Prefs.SortKey}|{Prefs.SortAscending}|{string.Join(",", sections.Select(x => x.Key))}";
        LastShowWasReset = shape != _shownShape;
        if (LastShowWasReset)
        {
            // New sections in a new collection: the old ones are never touched again,
            // so a view still holding them can't trip over a change.
            _shownShape = shape;
            var reuse = Groups.SelectMany(g => g).GroupBy(vm => vm.Id).ToDictionary(g => g.Key, g => g.First());
            var fresh = new ObservableCollection<ItemGroup>();
            foreach (var (key, header, list, showClear, missing) in sections)
            {
                var group = new ItemGroup(key) { Header = header, ShowClear = showClear && HasFinishedInList, MissingCount = missing };
                foreach (var item in list)
                {
                    if (reuse.TryGetValue(item.Id, out var vm)) vm.Update(item); else vm = new ItemViewModel(item);
                    group.Add(vm);
                }
                fresh.Add(group);
            }
            Groups = fresh;
        }
        else
        {
            foreach (var (key, header, list, showClear, missing) in sections)
            {
                var group = Groups.First(g => g.Key == key);
                CollectionSync.Sync(group, list);
                group.Header = header;
                group.ShowClear = showClear && HasFinishedInList;
                group.MissingCount = missing;
            }
        }
        OnPropertyChanged(nameof(IsShownEmpty));
    }

    public bool IsShownEmpty => Groups.All(g => g.Count == 0);

    /// <summary>Title for the window and the content header.</summary>
    public string TitleOf(Collection c) =>
        c.Kind == Collection.Kinds.Project
            ? Projects.FirstOrDefault(p => p.Id == c.ProjectId)?.Name ?? CurrentProject?.Name ?? "Project"
            : c.Title;

    /// <summary>The project's name, then what's downloading; the title already names a project that's showing.</summary>
    public string SubtitleOf(Collection c) =>
        CurrentProject is { } p && c != Collection.ForProject(p.Id) ? $"{p.Name} · {StatusLine}" : StatusLine;

    /// <summary>What an empty collection says.</summary>
    public (string Title, string Body) EmptyText(Collection c) => c.Kind switch
    {
        Collection.Kinds.Project => ($"Nothing in {TitleOf(c)} yet",
            "Everything you download now saves to this project's folder and shows up here."),
        Collection.Kinds.Recent => ("Nothing recent",
            "Right-click a video or image in your browser and choose dlwithit. Everything you've downloaded is in Library."),
        Collection.Kinds.Downloading => ("Nothing downloading", ""),
        Collection.Kinds.Attention => ("Nothing needs attention", ""),
        _ => ("No downloads yet", "Everything you download is kept here, even after you clear Recent."),
    };

    // MARK: - Projects

    public Project? CurrentProject => Settings?.CurrentProject;

    /// <summary>The project menu's list: the last few used, most recent first.</summary>
    public List<Project> RecentProjects => Projects.Take(8).ToList();

    /// <summary>Make a project and switch to it. Throws the engine's message (e.g. a taken name) for the dialog.</summary>
    public async Task CreateProjectAsync(string name, string? location = null)
    {
        var client = Client ?? throw new EngineException("The download engine isn't running.");
        var body = EngineClient.Body(("name", name));
        if (location is not null) body["location"] = location;
        await client.PostAsync<Project>("app/projects", body);
    }

    /// <summary>Switch to a project, or back to No Project with null. Nothing on disk moves.</summary>
    public void SwitchProject(Project? project) => Perform("Couldn't switch projects", async client =>
    {
        Settings = await client.PostAsync<EngineSettings>("app/projects/current",
                                                          EngineClient.Body(("id", project?.Id)));
    });

    public void CloseProject() => SwitchProject(null);

    public async Task RenameProjectAsync(Project project, string name)
    {
        var client = Client ?? throw new EngineException("The download engine isn't running.");
        await client.PatchAsync<Project>($"app/projects/{project.Id}", EngineClient.Body(("name", name)));
        await RefreshLibraryAsync();     // its downloads' paths moved with the folder
    }

    public void DeleteProject(Project project) => Perform("Couldn't delete the project", async client =>
    {
        await client.DeleteAsync($"app/projects/{project.Id}");
        await RefreshLibraryAsync();     // its downloads now belong to no project
    });

    public void ShowProjectFolder(Project project)
    {
        try { Directory.CreateDirectory(project.Folder); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        _platform.Open(project.Folder);
    }

    // MARK: - Actions

    private void Perform(string title, Func<EngineClient, Task> action)
    {
        if (Client is not { } client) return;
        _ = RunAsync();

        async Task RunAsync()
        {
            try { await action(client); }
            catch (Exception e) when (e is EngineException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                AlertRaised?.Invoke(title, e.Message);
            }
        }
    }

    public void Cancel(DisplayItem item) => Perform("Couldn't cancel", c => c.PostAsync($"app/jobs/{item.Id}/cancel"));

    public void Retry(DisplayItem item)
    {
        if (item.Origin == DisplayItem.Origins.Job)
        {
            Perform("Couldn't retry", c => c.PostAsync($"app/jobs/{item.Id}/retry"));
            return;
        }
        // The job is gone (cleared, or from an earlier session): download the link again,
        // and once that's accepted, drop the failed entry so it isn't listed twice.
        if (item.Url is not { } url) return;
        Perform("Couldn't retry", async c =>
        {
            await c.PostAsync<QueuedJob>("app/jobs", EngineClient.Body(("url", url)));
            Library.RemoveAll(e => e.Id == item.Id);
            await c.DeleteAsync($"app/library/{item.Id}");
            Changed();
        });
    }

    public void Convert(DisplayItem item) => Perform("Couldn't convert", c => c.PostAsync($"app/jobs/{item.Id}/convert"));

    public void Remove(DisplayItem item)
    {
        if (item.Origin == DisplayItem.Origins.Job)
        {
            Perform("Couldn't remove", c => c.PostAsync($"app/jobs/{item.Id}/remove"));
            return;
        }
        Library.RemoveAll(e => e.Id == item.Id);
        Changed();
        Perform("Couldn't remove", c => c.DeleteAsync($"app/library/{item.Id}"));
    }

    public void ClearFinished()
    {
        Jobs.RemoveAll(j => !j.State.IsActive());
        Changed();
        Perform("Couldn't clear the list", c => c.PostAsync<RemovedIds>("app/jobs/clear-finished"));
    }

    public async Task<bool> SendErrorReportAsync(DisplayItem item)
    {
        if (Client is not { } client) return false;
        try
        {
            await client.PostAsync($"app/jobs/{item.Id}/report");
            return true;
        }
        catch (Exception e) when (e is EngineException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return false;
        }
    }

    public void AddLink(string link) =>
        Perform("Can't download that link", c => c.PostAsync<QueuedJob>("app/jobs", EngineClient.Body(("url", link))));

    public void Resolve(Pick pick, IEnumerable<int> indices)
    {
        Picks.RemoveAll(p => p.Id == pick.Id);
        PicksChanged?.Invoke();
        var list = indices.Order().ToList();
        Perform("Couldn't start those downloads",
                c => c.PostAsync<PickedJobs>($"app/picks/{pick.Id}", EngineClient.Body(("indices", list))));
    }

    public void Dismiss(Pick pick)
    {
        Picks.RemoveAll(p => p.Id == pick.Id);
        PicksChanged?.Invoke();
        Perform("Couldn't close the list", c => c.DeleteAsync($"app/picks/{pick.Id}"));
    }

    /// <summary>The latest version of a pick: real titles and thumbnails arrive after it opens.</summary>
    public Pick? LatestPick(string id) => Picks.FirstOrDefault(p => p.Id == id);
    public Pick? FirstPick => Picks.FirstOrDefault();

    /// <summary>PATCH /app/settings with engine-spelled keys, e.g. ("encode_vp9", true).</summary>
    public void UpdateSettings(params (string Key, object? Value)[] changes) =>
        Perform("Couldn't change that setting", async c =>
        {
            Settings = await c.PatchAsync<EngineSettings>("app/settings", EngineClient.Body(changes));
        });

    public async Task ChooseSaveFolderAsync()
    {
        var folder = await _platform.PickFolderAsync("Choose where dlwithit saves downloads",
                                                     Settings?.BaseSavePath ?? Settings?.SavePath);
        if (folder is null) return;
        UpdateSettings(("use_custom_location", true), ("custom_location", folder));
    }

    public void UseDefaultSaveFolder() => UpdateSettings(("use_custom_location", false));

    /// <summary>Show where downloads go; `baseFolder` shows the save folder itself even while a project is current.</summary>
    public void ShowSaveFolder(bool baseFolder = false)
    {
        var path = baseFolder ? Settings?.BaseSavePath ?? Settings?.SavePath : Settings?.SavePath;
        if (path is null) return;
        try { Directory.CreateDirectory(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        _platform.Open(path);
    }

    public async Task CheckForUpdatesAsync()
    {
        if (Client is not { } client || CheckingForUpdates) return;
        CheckingForUpdates = true;
        try { UpdateInfo = await client.GetAsync<UpdateInfo>("app/updates"); }
        catch (Exception e) when (e is EngineException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { }
        finally { CheckingForUpdates = false; }
    }

    private CancellationTokenSource? _libraryRefresh;

    public async Task RefreshLibraryAsync()
    {
        if (Client is not { } client) return;
        _libraryRefresh?.Cancel();
        var cts = _libraryRefresh = new CancellationTokenSource();
        try
        {
            var entries = await client.GetAsync<List<LibraryEntry>>("app/library", cts.Token);
            if (cts.IsCancellationRequested) return;
            Library = entries;
            Changed();
        }
        catch (Exception e) when (e is EngineException or HttpRequestException or OperationCanceledException or System.Text.Json.JsonException) { }
    }

    /// <summary>Point a missing download at where the user says the file is now.</summary>
    public async Task LocateAsync(DisplayItem item)
    {
        string? startIn = null;
        if (item.FilePath is { } old && Path.GetDirectoryName(old) is { } dir && Directory.Exists(dir)) startIn = dir;
        var file = await _platform.PickFileAsync($"Where is “{item.Title}” now?", startIn);
        if (file is null) return;
        Perform("Couldn't update that download", async c =>
        {
            await c.PatchAsync<LibraryEntry>($"app/library/{item.Id}", EngineClient.Body(("file_path", file)));
            await RefreshLibraryAsync();
        });
    }

    /// <summary>Forget every library entry whose file is gone. The files themselves are already gone.</summary>
    public void RemoveMissing() => Perform("Couldn't tidy the library", async c =>
    {
        await c.PostAsync<RemovedIds>("app/library/remove-missing");
        await RefreshLibraryAsync();
    });

    // MARK: - Files

    /// <summary>Explorer with the file selected; the folder for several files or a missing one.</summary>
    public void Reveal(DisplayItem item)
    {
        if (item.FilePath is not { } path) return;
        if (item.FileCount > 1 || !item.FileExists)
        {
            if (Path.GetDirectoryName(path) is { } folder) _platform.Open(folder);
        }
        else
        {
            _platform.Reveal(path);
        }
    }

    public void Open(DisplayItem item)
    {
        if (item.FilePath is { } path && item.FileExists) _platform.Open(path);
    }

    public void CopyLink(DisplayItem item)
    {
        if (item.Url is { } url) _platform.CopyText(url);
    }

    public void OpenReleasePage()
    {
        if (UpdateInfo?.ReleaseUrl is { Length: > 0 } url) _platform.OpenWebPage(url);
    }

    /// <summary>The clipboard text, if it looks like a web link (for Ctrl+V anywhere in the window).</summary>
    public static string? LinkFrom(string? text)
    {
        text = text?.Trim();
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme.StartsWith("http", StringComparison.Ordinal)
            ? text
            : null;
    }

    // MARK: - Settings lines

    public string AppUpdateLine => UpdateInfo switch
    {
        null => "Checks GitHub for a newer release",
        { LatestAppVersion.Length: 0 } => "Couldn't reach GitHub",
        { AppUpdateAvailable: true } u => $"Version {u.LatestAppVersion} is available",
        _ => "Up to date",
    };

    public string EngineLine
    {
        get
        {
            var current = YtdlpVersion is { } v ? $"yt-dlp {v}" : "yt-dlp";
            var latest = UpdateInfo?.LatestYtdlpVersion;
            return !string.IsNullOrEmpty(latest) && latest != YtdlpVersion
                ? $"{current} · {latest} arrives with the next dlwithit update"
                : $"{current} · updated with the app";
        }
    }
}

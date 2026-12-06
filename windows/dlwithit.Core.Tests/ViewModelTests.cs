using System.Collections.ObjectModel;
using System.Text.Json;
using Dlwithit.Core.Engine;
using Dlwithit.Core.Models;
using Dlwithit.Core.ViewModels;

namespace Dlwithit.Core.Tests;

internal static class Make
{
    public static Job Job(string id = "j1", string state = "downloading", string? filePath = null,
                          double createdAt = 100, double? finishedAt = null, int? projectId = null,
                          string source = "YouTube", string? error = null, bool inList = true, bool canConvert = false) =>
        JsonSerializer.Deserialize<Job>(Samples.Job(id: id, state: state, filePath: filePath, createdAt: createdAt,
                                                    finishedAt: finishedAt, projectId: projectId, source: source,
                                                    error: error, inList: inList, canConvert: canConvert),
                                        EngineJson.Options)!;

    public static EngineSnapshot Snapshot(params Job[] jobs) =>
        JsonSerializer.Deserialize<EngineSnapshot>(Samples.Snapshot(), EngineJson.Options)! with { Jobs = jobs };

    /// <summary>A model with no engine (Client stays null, so actions are no-ops).</summary>
    public static AppViewModel Model(FakeFiles? files = null, FakePlatform? platform = null) =>
        new(_ => Task.FromResult<LaunchOutcome>(new LaunchOutcome.Failed("test")),
            platform ?? new FakePlatform(), new AppPrefs(), files ?? new FakeFiles());
}

public class DisplayItemTests
{
    [Fact]
    public void Done_line_shows_source_size_and_kind()
    {
        var files = new FakeFiles(@"C:\d\clip.mp4");
        files.Sizes[@"C:\d\clip.mp4"] = 12_345_678;
        var item = DisplayItem.FromJob(Make.Job(state: "done", filePath: @"C:\d\clip.mp4"), files);
        Assert.Equal("YouTube · 12.3 MB · MP4", item.Detail);
        Assert.True(item.FileExists);
        Assert.False(item.IsDimmed);
    }

    [Fact]
    public void Missing_file()
    {
        var item = DisplayItem.FromJob(Make.Job(state: "done", filePath: @"C:\gone.mp4"), new FakeFiles());
        Assert.True(item.IsMissing);
        Assert.True(item.IsDimmed);
        Assert.Equal("YouTube · Missing — moved or deleted", item.Detail);
    }

    [Fact]
    public void Failed_job_can_retry_and_shows_its_error()
    {
        var item = DisplayItem.FromJob(Make.Job(state: "failed", error: "This video is private"), new FakeFiles());
        Assert.True(item.CanRetry);
        Assert.Equal("This video is private", item.Detail);
    }

    [Fact]
    public void Library_entry_without_a_link_cannot_retry()
    {
        var entry = new LibraryEntry { Id = "e", State = JobState.Failed, Url = null };
        Assert.False(DisplayItem.FromEntry(entry, new FakeFiles()).CanRetry);
    }

    [Fact]
    public void Active_shows_engine_status_text()
    {
        var item = DisplayItem.FromJob(Make.Job(), new FakeFiles());
        Assert.Equal("12.3MiB of 29.6MiB at 1.8MiB/s", item.Detail);
        Assert.True(item.IsActive);
        Assert.False(item.IsDimmed);
    }

    [Fact]
    public void Convert_only_when_done()
    {
        Assert.False(DisplayItem.FromJob(Make.Job(state: "converting", canConvert: true), new FakeFiles()).CanConvert);
        Assert.True(DisplayItem.FromJob(Make.Job(state: "done", canConvert: true), new FakeFiles()).CanConvert);
    }

    [Theory]
    [InlineData(@"C:\a\b.mp4", "MP4")]
    [InlineData("/Users/x/a.webm", "WEBM")]
    [InlineData("https://x.test/a/b.png?w=200#frag", "PNG")]
    [InlineData(@"C:\a\noext", "")]
    [InlineData(@"C:\a.dir\noext", "")]
    public void Extensions(string path, string ext) => Assert.Equal(ext, DisplayItem.Extension(path));
}

public class SortingAndFormatTests
{
    private static DisplayItem I(string title, double date, long? size = null, string source = "Web") =>
        new() { Id = title, Title = title, Date = date, SizeBytes = size, Source = source };

    [Fact]
    public void Date_newest_first_by_default()
    {
        var sorted = new[] { I("a", 1), I("b", 3), I("c", 2) }.Sorted(SortKey.Date, ascending: false);
        Assert.Equal(new[] { "b", "c", "a" }, sorted.Select(i => i.Title));
    }

    [Fact]
    public void Names_sort_naturally()
    {
        var sorted = new[] { I("clip 10", 1), I("Clip 2", 2), I("clip 1", 3) }.Sorted(SortKey.Name, ascending: true);
        Assert.Equal(new[] { "clip 1", "Clip 2", "clip 10" }, sorted.Select(i => i.Title));
    }

    [Fact]
    public void Ties_fall_back_to_newest_first()
    {
        var sorted = new[] { I("x", 1, source: "A"), I("y", 5, source: "A") }.Sorted(SortKey.Source, ascending: true);
        Assert.Equal(new[] { "y", "x" }, sorted.Select(i => i.Title));
    }

    [Fact]
    public void Unknown_sizes_sort_last_when_biggest_first()
    {
        var sorted = new[] { I("none", 1), I("big", 2, 900), I("small", 3, 10) }.Sorted(SortKey.Size, ascending: false);
        Assert.Equal(new[] { "big", "small", "none" }, sorted.Select(i => i.Title));
    }

    [Fact]
    public void Default_directions() => Assert.True(SortKey.Name.DefaultAscending() && !SortKey.Date.DefaultAscending());

    [Theory]
    [InlineData(0, "0 bytes")]
    [InlineData(1, "1 byte")]
    [InlineData(1_500, "2 KB")]          // whole KB, like Finder
    [InlineData(12_345_678, "12.3 MB")]
    [InlineData(250_000_000, "250 MB")]
    [InlineData(3_200_000_000, "3.2 GB")]
    public void Bytes(long bytes, string text) =>
        Assert.Equal(text, Format.Bytes(bytes).Replace(',', '.'));

    [Theory]
    [InlineData(61, "1:01")]
    [InlineData(3601, "1:00:01")]
    [InlineData(5, "0:05")]
    public void Durations(double s, string text) => Assert.Equal(text, Format.Duration(s));

    [Fact]
    public void Short_paths_drop_the_home_folder()
    {
        Assert.Equal(@"Downloads\dlwithit", Format.ShortPath(@"C:\Users\sam\Downloads\dlwithit", @"C:\Users\sam"));
        Assert.Equal(@"D:\Media", Format.ShortPath(@"D:\Media", @"C:\Users\sam"));
        Assert.Equal("Downloads", Format.ShortPath(null, @"C:\Users\sam"));
    }

    [Fact]
    public void Collection_keys_round_trip()
    {
        foreach (var c in new[] { Collection.Recent, Collection.Library, Collection.Downloading, Collection.Attention,
                                  Collection.ForProject(7), Collection.ForSource("YouTube") })
            Assert.Equal(c, Collection.FromKey(c.Key));
        Assert.Null(Collection.FromKey("nonsense"));
    }
}

public class AppViewModelTests
{
    [Fact]
    public void Snapshot_connects_and_fills_state()
    {
        var m = Make.Model();
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot(Make.Job("a"), Make.Job("b", state: "queued"))));
        Assert.Equal(ConnectionState.Connected, m.Connection);
        Assert.Equal("1 downloading · 1 queued", m.StatusLine);
        Assert.Equal("Nike Spring", m.CurrentProject!.Name);
        Assert.Equal("2.0.0", m.EngineVersion);
    }

    [Fact]
    public void Status_before_connecting() => Assert.Equal("Starting…", Make.Model().StatusLine);

    [Fact]
    public void Job_finishing_raises_JobFinished_once()
    {
        var m = Make.Model();
        var finished = new List<Job>();
        m.JobFinished += finished.Add;
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot(Make.Job("a"))));
        m.Apply(new EngineEvent.JobChanged(Make.Job("a", state: "downloading")));
        m.Apply(new EngineEvent.JobChanged(Make.Job("a", state: "done")));
        m.Apply(new EngineEvent.JobChanged(Make.Job("a", state: "done")));
        Assert.Single(finished);
    }

    [Fact]
    public void First_new_job_asks_for_the_window()
    {
        var m = Make.Model();
        var asked = 0;
        m.AttentionNeeded += () => asked++;
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot()));
        m.Apply(new EngineEvent.JobChanged(Make.Job("a")));
        m.Apply(new EngineEvent.JobChanged(Make.Job("b")));
        Assert.Equal(1, asked);
        Assert.Equal(new[] { "b", "a" }, m.Jobs.Select(j => j.Id));   // newest first
    }

    [Fact]
    public void New_pick_asks_for_a_choice_not_plain_attention()
    {
        var m = Make.Model();
        int choice = 0, attention = 0;
        m.ChoiceNeeded += () => choice++;
        m.AttentionNeeded += () => attention++;
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot()));
        var pick = JsonSerializer.Deserialize<Pick>(Samples.Pick, EngineJson.Options)!;
        m.Apply(new EngineEvent.PickChanged(pick));
        m.Apply(new EngineEvent.PickChanged(pick));   // an update to the same pick doesn't ask again
        Assert.Equal(1, choice);
        Assert.Equal(0, attention);
    }

    [Fact]
    public void Cleared_jobs_are_not_added()
    {
        var m = Make.Model();
        m.Apply(new EngineEvent.JobChanged(Make.Job("a", inList: false)));
        Assert.Empty(m.Jobs);
    }

    [Fact]
    public void Picks_open_update_and_close()
    {
        var m = Make.Model();
        var pick = JsonSerializer.Deserialize<Pick>(Samples.Pick, EngineJson.Options)!;
        var changes = 0;
        m.PicksChanged += () => changes++;
        m.Apply(new EngineEvent.PickChanged(pick));
        m.Apply(new EngineEvent.PickChanged(pick with { PageTitle = "Better title" }));
        Assert.Equal("Better title", m.FirstPick!.PageTitle);
        m.Apply(new EngineEvent.PickClosed(pick.Id));
        Assert.Null(m.FirstPick);
        Assert.Equal(3, changes);
    }

    [Fact]
    public void Collections_filter_like_the_mac_app()
    {
        var files = new FakeFiles(@"C:\ok.mp4");
        var m = Make.Model(files);
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot(
            Make.Job("run"),
            Make.Job("ok", state: "done", filePath: @"C:\ok.mp4", projectId: 3),
            Make.Job("gone", state: "done", filePath: @"C:\gone.mp4", source: "Vimeo"),
            Make.Job("bad", state: "failed"))));
        Assert.Equal(4, m.Items(Collection.Recent).Count);
        Assert.Equal(new[] { "run" }, m.Items(Collection.Downloading).Select(i => i.Id));
        // Library is empty here (no engine), so only the active job is in library-based collections.
        Assert.Empty(m.Items(Collection.ForProject(3)));
    }

    [Fact]
    public void Recent_splits_in_progress_from_finished()
    {
        var m = Make.Model();
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot(Make.Job("run"), Make.Job("done", state: "done"))));
        m.ShowCollection(Collection.Recent);
        Assert.Equal(new[] { ItemGroup.ActiveKey, ItemGroup.FinishedKey }, m.Groups.Select(g => g.Key));
        Assert.Equal("In Progress", m.Groups[0].Header);
        Assert.True(m.Groups[1].ShowClear);
    }

    [Fact]
    public void Other_collections_use_one_counted_section()
    {
        var m = Make.Model();
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot(Make.Job("run"))));
        m.ShowCollection(Collection.Library);
        var group = Assert.Single(m.Groups);
        Assert.Equal("1 item", group.Header);
        Assert.False(m.IsShownEmpty);
    }

    [Fact]
    public void Progress_updates_keep_the_same_row()
    {
        var m = Make.Model();
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot(Make.Job("a"))));
        m.ShowCollection(Collection.Recent);
        var row = m.Groups[0][0];
        m.Apply(new EngineEvent.JobChanged(Make.Job("a") with { Progress = 0.9 }));
        m.ShowCollection(Collection.Recent);
        Assert.Same(row, m.Groups[0][0]);
        Assert.Equal(90, row.Progress, precision: 6);
    }

    [Fact]
    public void Panel_shows_active_then_four_finished()
    {
        var m = Make.Model();
        var jobs = new[] { Make.Job("run") }
            .Concat(Enumerable.Range(1, 6).Select(n => Make.Job($"d{n}", state: "done"))).ToArray();
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot(jobs)));
        var (active, finished) = m.PanelItems();
        Assert.Equal(new[] { "run" }, active.Select(i => i.Id));
        Assert.Equal(4, finished.Count);
        Assert.Equal("Saving to the “Nike Spring” project", m.SavingToLine);
    }

    [Fact]
    public void Clear_finished_keeps_active_jobs()
    {
        var m = Make.Model();
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot(Make.Job("run"), Make.Job("done", state: "done"))));
        m.ClearFinished();
        Assert.Equal(new[] { "run" }, m.Jobs.Select(j => j.Id));
        Assert.False(m.HasFinishedInList);
    }

    [Fact]
    public void Subtitle_names_the_project_unless_it_is_showing()
    {
        var m = Make.Model();
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot()));
        Assert.Equal("Nike Spring · Nothing downloading", m.SubtitleOf(Collection.Recent));
        Assert.Equal("Nothing downloading", m.SubtitleOf(Collection.ForProject(3)));
        Assert.Equal("Nike Spring", m.TitleOf(Collection.ForProject(3)));
    }

    [Fact]
    public void Reveal_selects_one_file_and_opens_the_folder_otherwise()
    {
        var platform = new FakePlatform();
        var m = Make.Model(platform: platform);
        m.Reveal(new DisplayItem { FilePath = @"C:\d\a.mp4", FileExists = true });
        m.Reveal(new DisplayItem { FilePath = @"C:\d\b.mp4", FileExists = false });
        Assert.Equal(new[] { @"C:\d\a.mp4" }, platform.Revealed);
        Assert.Single(platform.Opened);
    }

    [Theory]
    [InlineData("  https://vimeo.com/1  ", "https://vimeo.com/1")]
    [InlineData("http://x.test", "http://x.test")]
    [InlineData("ftp://x.test", null)]
    [InlineData("just words", null)]
    [InlineData(null, null)]
    public void Clipboard_links(string? text, string? link) => Assert.Equal(link, AppViewModel.LinkFrom(text));

    [Fact]
    public void Settings_lines()
    {
        var m = Make.Model();
        Assert.Equal("Checks GitHub for a newer release", m.AppUpdateLine);
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot()));
        Assert.Equal("yt-dlp 2026.8.19 · updated with the app", m.EngineLine);
    }

    [Fact]
    public void Project_changes_are_announced()
    {
        var m = Make.Model();
        var changed = 0;
        m.CurrentProjectChanged += () => changed++;
        m.Apply(new EngineEvent.Snapshot(Make.Snapshot()));
        m.Apply(new EngineEvent.SettingsChanged(m.Settings! with { CurrentProject = null }));
        Assert.Equal(2, changed);
        Assert.Null(m.CurrentProject);
    }
}

public class CollectionSyncTests
{
    private static DisplayItem I(string id) => new() { Id = id, Title = id };

    [Fact]
    public void Inserts_moves_and_removes()
    {
        var target = new ObservableCollection<ItemViewModel>();
        CollectionSync.Sync(target, [I("a"), I("b"), I("c")]);
        var b = target[1];
        CollectionSync.Sync(target, [I("c"), I("b"), I("d")]);
        Assert.Equal(new[] { "c", "b", "d" }, target.Select(v => v.Id));
        Assert.Same(b, target[1]);
    }
}

public class DialogViewModelTests
{
    private static Pick Pick() => JsonSerializer.Deserialize<Pick>(Samples.Pick, EngineJson.Options)!;

    [Fact]
    public void Everything_starts_selected()
    {
        var vm = new PickerViewModel(Pick());
        Assert.Equal("2 videos found", vm.Heading);
        Assert.Equal("Download 2 Videos", vm.DownloadLabel);
        Assert.Equal("Select None", vm.SelectAllLabel);
        vm.ToggleAll();
        Assert.False(vm.CanDownload);
        Assert.Equal("Select All", vm.SelectAllLabel);
    }

    [Fact]
    public void Videos_from_a_second_scan_join_selected()
    {
        var pick = Pick();
        var vm = new PickerViewModel(pick);
        vm.Rows[0].IsSelected = false;
        var more = pick with { Videos = [.. pick.Videos, new PickVideo { Url = "https://cdn.example.com/c.webm" }] };
        vm.Update(more);
        Assert.Equal(new[] { 1, 2 }, vm.SelectedIndices());
    }

    [Fact]
    public void Row_subtitles()
    {
        var vm = new PickerViewModel(Pick());
        Assert.Equal("1:01 · Studio · MP4 · cdn.example.com", vm.Rows[0].Subtitle);
        Assert.Equal("Stream · cdn.example.com", vm.Rows[1].Subtitle);
        Assert.Equal("https://cdn.example.com/b.m3u8", vm.Rows[1].Title);
    }

    [Fact]
    public void Error_details_prepend_the_link_once()
    {
        var item = new DisplayItem { Title = "T", Url = "https://x.test/v", Error = "short", ErrorDetail = "long trace" };
        var vm = new ErrorDetailsViewModel(item, Make.Model());
        Assert.Equal("URL: https://x.test/v\n\nlong trace", vm.Details);
        var withUrl = new ErrorDetailsViewModel(item with { ErrorDetail = "at https://x.test/v" }, Make.Model());
        Assert.Equal("at https://x.test/v", withUrl.Details);
    }

    [Fact]
    public async Task Sending_without_an_engine_fails_softly()
    {
        var vm = new ErrorDetailsViewModel(new DisplayItem { Title = "T" }, Make.Model());
        Assert.False(await vm.SendAsync());
        Assert.True(vm.SendFailed);
        Assert.Equal("Send Report", vm.SendLabel);
    }

    [Fact]
    public async Task Project_name_errors_come_from_the_engine()
    {
        var vm = new ProjectNameViewModel(Make.Model()) { Name = "  " };
        Assert.False(vm.CanSubmit);
        vm.Name = "Nike";
        Assert.True(vm.CanSubmit);
        Assert.False(await vm.SubmitAsync());          // no engine running in tests
        Assert.Equal("The download engine isn't running.", vm.Error);
        vm.Name = "Nike 2";
        Assert.Null(vm.Error);                          // typing clears it
    }

    [Fact]
    public void Rename_starts_with_the_old_name()
    {
        var vm = new ProjectNameViewModel(Make.Model(), new Project { Id = 1, Name = "Old" });
        Assert.Equal("Old", vm.Name);
        Assert.Equal("Rename", vm.PrimaryLabel);
        Assert.False(vm.IsCreate);
    }
}

public class AppPrefsTests
{
    [Fact]
    public void Round_trip()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dlwithit-prefs-{Guid.NewGuid():N}", "app-prefs.json");
        var prefs = AppPrefs.Load(path);
        Assert.Equal(ViewMode.List, prefs.ViewMode);
        prefs.ViewMode = ViewMode.Gallery;
        prefs.SortKey = SortKey.Size;
        prefs.ShowInTray = false;
        prefs.Save();
        var again = AppPrefs.Load(path);
        Assert.Equal(ViewMode.Gallery, again.ViewMode);
        Assert.Equal(SortKey.Size, again.SortKey);
        Assert.False(again.ShowInTray);
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }

    [Fact]
    public void Corrupt_file_gives_defaults()
    {
        var path = Path.GetTempFileName();
        File.WriteAllText(path, "{not json");
        Assert.True(AppPrefs.Load(path).NotifyWhenDone);
        File.Delete(path);
    }
}

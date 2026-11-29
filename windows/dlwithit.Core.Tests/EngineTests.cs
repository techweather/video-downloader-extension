using System.Net;
using System.Text;
using System.Text.Json;
using Dlwithit.Core.Engine;
using Dlwithit.Core.Models;

namespace Dlwithit.Core.Tests;

public class ModelDecodingTests
{
    [Fact]
    public void Job_decodes_snake_case_and_state()
    {
        var job = JsonSerializer.Deserialize<Job>(Samples.Job(progress: 0.42, projectId: 3), EngineJson.Options)!;
        Assert.Equal("j1", job.Id);
        Assert.Equal(JobState.Downloading, job.State);
        Assert.Equal(0.42, job.Progress);
        Assert.Equal("https://www.youtube.com/watch?v=jNQXAC9IVRw", job.PageUrl);
        Assert.Equal("12.3MiB of 29.6MiB at 1.8MiB/s", job.StatusText);
        Assert.True(job.InList);
        Assert.Equal(3, job.ProjectId);
        Assert.Null(job.FinishedAt);
    }

    [Fact]
    public void Null_progress_stays_null()
    {
        var job = JsonSerializer.Deserialize<Job>(Samples.Job(progress: null), EngineJson.Options)!;
        Assert.Null(job.Progress);
    }

    [Theory]
    [InlineData("queued", JobState.Queued, true)]
    [InlineData("merging", JobState.Merging, true)]
    [InlineData("converting", JobState.Converting, true)]
    [InlineData("done", JobState.Done, false)]
    [InlineData("skipped", JobState.Skipped, false)]
    [InlineData("cancelled", JobState.Cancelled, false)]
    public void Every_state_decodes(string wire, JobState state, bool active)
    {
        var job = JsonSerializer.Deserialize<Job>(Samples.Job(state: wire), EngineJson.Options)!;
        Assert.Equal(state, job.State);
        Assert.Equal(active, job.State.IsActive());
    }

    [Fact]
    public void Settings_with_a_current_project()
    {
        var s = JsonSerializer.Deserialize<EngineSettings>(Samples.Settings, EngineJson.Options)!;
        Assert.Equal(MetadataOption.Sidecar, s.MetadataOption);
        Assert.Equal(@"C:\Users\sam\Downloads\dlwithit\Nike Spring", s.SavePath);
        Assert.Equal(@"C:\Users\sam\Downloads\dlwithit", s.BaseSavePath);
        Assert.Equal("Nike Spring", s.CurrentProject!.Name);
        Assert.Equal(12, s.CurrentProject.Count);
    }

    [Fact]
    public void Unknown_fields_are_ignored()
    {
        var json = Samples.Job().Replace("\"id\":", "\"added_later\": 1, \"id\":");
        Assert.Equal("j1", JsonSerializer.Deserialize<Job>(json, EngineJson.Options)!.Id);
    }

    [Fact]
    public void Library_entry()
    {
        const string json = """
            {"id": "e1", "url": null, "source": "Vimeo", "kind": "video", "title": null, "file_path": "C:\\v.mp4",
             "state": "done", "finished_at": 5.0, "exists": false, "project_id": null}
            """;
        var e = JsonSerializer.Deserialize<LibraryEntry>(json, EngineJson.Options)!;
        Assert.Equal(JobState.Done, e.State);
        Assert.False(e.Exists);
        Assert.Null(e.ProjectId);
    }

    [Fact]
    public void Metadata_option_wire_names()
    {
        Assert.Equal("embedded", MetadataOption.Embedded.WireName());
        Assert.Equal("Sidecar files", MetadataOption.Sidecar.Title());
    }
}

public class SseParserTests
{
    [Fact]
    public void Snapshot_then_job()
    {
        var p = new SseParser();
        Assert.Null(p.Feed("event: snapshot"));
        var snap = Assert.IsType<EngineEvent.Snapshot>(p.Feed("data: " + Samples.Snapshot(jobs: $"[{Samples.Job()}]")));
        Assert.Single(snap.Value.Jobs);
        Assert.Equal("2026.8.19", snap.Value.YtdlpVersion);
        Assert.Null(p.Feed(""));
        Assert.Null(p.Feed("event: job"));
        var job = Assert.IsType<EngineEvent.JobChanged>(p.Feed("data: " + Samples.Job(state: "done")));
        Assert.Equal(JobState.Done, job.Job.State);
    }

    [Fact]
    public void Keepalive_is_skipped()
    {
        Assert.Null(new SseParser().Feed(": keepalive"));
    }

    [Theory]
    [InlineData("job_removed", "{\"id\": \"j9\"}")]
    [InlineData("pick_closed", "{\"id\": \"j9\"}")]
    public void Id_only_events(string name, string data)
    {
        var p = new SseParser();
        p.Feed($"event: {name}");
        var ev = p.Feed($"data: {data}");
        var id = ev switch
        {
            EngineEvent.JobRemoved r => r.Id,
            EngineEvent.PickClosed c => c.Id,
            _ => null,
        };
        Assert.Equal("j9", id);
    }

    [Fact]
    public void Projects_and_settings_and_pick()
    {
        var p = new SseParser();
        p.Feed("event: projects");
        var projects = Assert.IsType<EngineEvent.ProjectsChanged>(p.Feed("data: [{\"id\": 1, \"name\": \"A\", \"folder\": \"C:\\\\A\"}]"));
        Assert.Equal("A", projects.Projects[0].Name);
        p.Feed("event: settings");
        Assert.IsType<EngineEvent.SettingsChanged>(p.Feed("data: " + Samples.Settings.ReplaceLineEndings(" ")));
        p.Feed("event: pick");
        var pick = Assert.IsType<EngineEvent.PickChanged>(p.Feed("data: " + Samples.Pick.ReplaceLineEndings(" ")));
        Assert.Equal(2, pick.Pick.Videos.Count);
    }

    [Fact]
    public void Unknown_event_and_bad_data_are_dropped()
    {
        var p = new SseParser();
        p.Feed("event: something_new");
        Assert.Null(p.Feed("data: {}"));
        p.Feed("event: job");
        Assert.Null(p.Feed("data: {not json"));
    }

    [Fact]
    public void Blank_line_forgets_the_event_name()
    {
        var p = new SseParser();
        p.Feed("event: job");
        p.Feed("");
        Assert.Null(p.Feed("data: " + Samples.Job()));
    }
}

public class EngineClientTests
{
    private static readonly Uri Base = new("http://127.0.0.1:5555/");

    [Fact]
    public async Task Sends_the_token_and_a_snake_case_body()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json("{\"status\": \"queued\", \"job_id\": \"j1\"}"));
        using var client = new EngineClient(Base, "secret", handler);
        var queued = await client.PostAsync<QueuedJob>("app/jobs", EngineClient.Body(("url", "https://x.test/v")));
        Assert.Equal("j1", queued.JobId);
        var (method, path, body, token) = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, method);
        Assert.Equal("/app/jobs", path);
        Assert.Equal("secret", token);
        Assert.Equal("{\"url\":\"https://x.test/v\"}", body);
    }

    [Fact]
    public async Task Null_values_are_sent_as_null()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json(Samples.Settings));
        using var client = new EngineClient(Base, "t", handler);
        await client.PostAsync<EngineSettings>("app/projects/current", EngineClient.Body(("id", null)));
        Assert.Equal("{\"id\":null}", handler.Requests[0].Body);
    }

    [Fact]
    public async Task Engine_error_message_becomes_the_exception()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json("{\"error\": \"A project with that name already exists\"}",
                                                             HttpStatusCode.BadRequest));
        using var client = new EngineClient(Base, "t", handler);
        var e = await Assert.ThrowsAsync<EngineException>(
            () => client.PostAsync<Project>("app/projects", EngineClient.Body(("name", "A"))));
        Assert.Equal("A project with that name already exists", e.Message);
        Assert.Equal(400, e.StatusCode);
    }

    [Fact]
    public async Task Error_without_a_body()
    {
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Content = new StringContent("oops"),
        });
        using var client = new EngineClient(Base, "t", handler);
        var e = await Assert.ThrowsAsync<EngineException>(() => client.DeleteAsync("app/library/x"));
        Assert.Equal("The download engine answered 503.", e.Message);
    }

    [Fact]
    public async Task Event_stream_yields_events_until_it_closes()
    {
        var stream = "event: snapshot\ndata: " + Samples.Snapshot().ReplaceLineEndings(" ") + "\n\n"
                   + ": keepalive\n\n"
                   + "event: job_removed\ndata: {\"id\": \"j1\"}\n\n";
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(stream, Encoding.UTF8, "text/event-stream"),
        });
        using var client = new EngineClient(Base, "t", handler);
        var events = new List<EngineEvent>();
        await foreach (var ev in client.EventsAsync()) events.Add(ev);
        Assert.Collection(events,
            e => Assert.IsType<EngineEvent.Snapshot>(e),
            e => Assert.Equal("j1", Assert.IsType<EngineEvent.JobRemoved>(e).Id));
        Assert.Equal("/app/events", handler.Requests[0].Path);
    }

    [Fact]
    public async Task Event_stream_refused()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json("{\"error\": \"bad token\"}", HttpStatusCode.Unauthorized));
        using var client = new EngineClient(Base, "t", handler);
        await Assert.ThrowsAsync<EngineException>(async () =>
        {
            await foreach (var _ in client.EventsAsync()) { }
        });
    }
}

public class EngineLauncherTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dlwithit-tests-" + Guid.NewGuid().ToString("N"));

    public EngineLauncherTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static FakeHandler Health(bool engine) =>
        new(_ => FakeHandler.Json($"{{\"status\": \"healthy\", \"engine\": {(engine ? "true" : "false")}}}"));

    [Fact]
    public async Task Attaches_to_a_running_engine()
    {
        File.WriteAllText(Path.Combine(_dir, "engine.json"), "{\"port\": 5555, \"token\": \"abc\", \"pid\": 42}");
        var launcher = new EngineLauncher(null, _dir, Health(engine: true));
        var outcome = await launcher.ConnectAsync();
        var connected = Assert.IsType<LaunchOutcome.Connected>(outcome);
        Assert.Equal("abc", connected.Client.Token);
        Assert.False(launcher.OwnsRunningEngine);
    }

    [Fact]
    public async Task Running_engine_without_its_details_file()
    {
        var outcome = await new EngineLauncher(null, _dir, Health(engine: true)).ConnectAsync();
        Assert.Contains("details file is missing", Assert.IsType<LaunchOutcome.Failed>(outcome).Message);
    }

    [Fact]
    public async Task Old_qt_app_holds_the_port()
    {
        var outcome = await new EngineLauncher(null, _dir, Health(engine: false)).ConnectAsync();
        Assert.IsType<LaunchOutcome.OtherAppRunning>(outcome);
    }

    [Fact]
    public async Task Nothing_running_and_no_engine_to_start()
    {
        var down = new FakeHandler(_ => throw new HttpRequestException("refused"));
        var outcome = await new EngineLauncher(null, _dir, down).ConnectAsync();
        Assert.Contains("Couldn't find the download engine", Assert.IsType<LaunchOutcome.Failed>(outcome).Message);
    }

    [Fact]
    public void Tokens_are_long_and_different()
    {
        var a = EngineLauncher.NewToken();
        Assert.Equal(64, a.Length);
        Assert.NotEqual(a, EngineLauncher.NewToken());
    }
}

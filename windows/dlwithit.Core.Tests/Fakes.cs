using System.Net;
using System.Text;
using Dlwithit.Core.ViewModels;

namespace Dlwithit.Core.Tests;

/// <summary>Answers HTTP requests from a function and remembers what was asked.</summary>
public sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<(HttpMethod Method, string Path, string? Body, string? Token)> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        request.Headers.TryGetValues("X-Dlwithit-Token", out var tokens);
        Requests.Add((request.Method, request.RequestUri!.AbsolutePath, body, tokens?.FirstOrDefault()));
        return respond(request);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

public sealed class FakePlatform : IPlatform
{
    public List<string> Opened { get; } = [];
    public List<string> Revealed { get; } = [];
    public List<string> Copied { get; } = [];
    public List<string> WebPages { get; } = [];
    public string? FolderToPick { get; set; }
    public string? FileToPick { get; set; }

    public void Open(string path) => Opened.Add(path);
    public void Reveal(string path) => Revealed.Add(path);
    public void CopyText(string text) => Copied.Add(text);
    public Task<string?> PickFolderAsync(string title, string? startIn) => Task.FromResult(FolderToPick);
    public Task<string?> PickFileAsync(string title, string? startIn) => Task.FromResult(FileToPick);
    public void OpenWebPage(string url) => WebPages.Add(url);
}

public sealed class FakeFiles(params string[] existing) : IFileProbe
{
    public HashSet<string> Existing { get; } = [.. existing];
    public Dictionary<string, long> Sizes { get; } = [];
    public bool Exists(string path) => Existing.Contains(path);
    public long? Size(string path) => Sizes.TryGetValue(path, out var s) ? s : null;
}

/// <summary>Engine JSON in the shapes ENGINE_API.md documents.</summary>
public static class Samples
{
    public static string Job(string id = "j1", string state = "downloading", double? progress = 0.42,
                             string? filePath = null, bool inList = true, int? projectId = null,
                             string kind = "video", string source = "YouTube", double createdAt = 100,
                             double? finishedAt = null, string? error = null, bool canConvert = false) =>
        System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = id,
            ["url"] = "https://www.youtube.com/watch?v=jNQXAC9IVRw",
            ["page_url"] = "https://www.youtube.com/watch?v=jNQXAC9IVRw",
            ["source"] = source,
            ["kind"] = kind,
            ["title"] = $"Me at the zoo {id}",
            ["thumbnail"] = "https://i.ytimg.com/vi/x/hq.jpg",
            ["state"] = state,
            ["progress"] = progress,
            ["status_text"] = "12.3MiB of 29.6MiB at 1.8MiB/s",
            ["file_path"] = filePath,
            ["file_count"] = 1,
            ["error"] = error,
            ["error_detail"] = null,
            ["can_convert"] = canConvert,
            ["created_at"] = createdAt,
            ["finished_at"] = finishedAt,
            ["in_list"] = inList,
            ["project_id"] = projectId,
        });

    public const string Settings = """
        {"encode_vp9": true, "keep_original": false, "organize_by_platform": true,
         "metadata_option": "sidecar", "use_custom_location": false, "custom_location": "",
         "save_path": "C:\\Users\\sam\\Downloads\\dlwithit\\Nike Spring",
         "base_save_path": "C:\\Users\\sam\\Downloads\\dlwithit",
         "default_save_path": "C:\\Users\\sam\\Downloads\\dlwithit",
         "current_project": {"id": 3, "name": "Nike Spring", "folder": "C:\\Users\\sam\\Downloads\\dlwithit\\Nike Spring",
                             "created_at": 1793700000.0, "last_used_at": 1793700000.0, "count": 12}}
        """;

    public const string Pick = """
        {"id": "pick_1", "page_url": "https://example.com/reel", "page_title": "Reel page", "source": "example.com",
         "videos": [{"url": "https://cdn.example.com/a.mp4", "title": "A", "thumbnail": null, "duration": 61.0, "uploader": "Studio"},
                    {"url": "https://cdn.example.com/b.m3u8", "title": null, "thumbnail": null, "duration": null, "uploader": null}],
         "from_playlist": false}
        """;

    public static string Snapshot(string jobs = "[]", string picks = "[]") =>
        $$"""
        {"jobs": {{jobs}}, "picks": {{picks}}, "settings": {{Settings}},
         "projects": [{"id": 3, "name": "Nike Spring", "folder": "C:\\x", "count": 12}],
         "version": "2.0.0", "ytdlp_version": "2026.8.19"}
        """;
}

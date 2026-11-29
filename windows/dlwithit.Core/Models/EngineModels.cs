using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dlwithit.Core.Models;

// What the engine sends. Contract: ENGINE_API.md (source of truth: api/flask_server.py).
// Mirrors mac/dlwithit/Models.swift.

public enum JobState
{
    Queued, Preparing, Downloading, Merging, Converting,
    Done, Skipped, Failed, Cancelled,
}

public static class JobStateExtensions
{
    /// <summary>Still going: queued, preparing, downloading, merging or converting.</summary>
    public static bool IsActive(this JobState state) => state is
        JobState.Queued or JobState.Preparing or JobState.Downloading or
        JobState.Merging or JobState.Converting;
}

public sealed record Job
{
    public string Id { get; init; } = "";
    public string Url { get; init; } = "";
    public string? PageUrl { get; init; }
    public string Source { get; init; } = "";
    public string Kind { get; init; } = "";          // "image" | "video" | "direct-video"
    public string Title { get; init; } = "";
    public string? Thumbnail { get; init; }
    public JobState State { get; init; }
    public double? Progress { get; init; }
    public string StatusText { get; init; } = "";
    public string? FilePath { get; init; }
    public int FileCount { get; init; } = 1;
    public string? Error { get; init; }
    public string? ErrorDetail { get; init; }
    public bool CanConvert { get; init; }
    public double CreatedAt { get; init; }
    public double? FinishedAt { get; init; }
    public bool InList { get; init; } = true;
    public int? ProjectId { get; init; }
}

public sealed record PickVideo
{
    public string Url { get; init; } = "";
    public string? Title { get; init; }
    public string? Thumbnail { get; init; }
    public double? Duration { get; init; }
    public string? Uploader { get; init; }
}

public sealed record Pick
{
    public string Id { get; init; } = "";
    public string PageUrl { get; init; } = "";
    public string PageTitle { get; init; } = "";
    public string Source { get; init; } = "";
    public IReadOnlyList<PickVideo> Videos { get; init; } = [];
    public bool FromPlaylist { get; init; }
}

public sealed record LibraryEntry
{
    public string Id { get; init; } = "";
    public string? Url { get; init; }
    public string? PageUrl { get; init; }
    public string? Source { get; init; }
    public string? Kind { get; init; }
    public string? Title { get; init; }
    public string? Thumbnail { get; init; }
    public string? FilePath { get; init; }
    public int? FileCount { get; init; }
    public JobState State { get; init; }
    public string? Error { get; init; }
    public double? FinishedAt { get; init; }
    public bool Exists { get; init; }
    public int? ProjectId { get; init; }
}

/// <summary>A named folder for one job's reference. While it's current, every download saves there.</summary>
public sealed record Project
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Folder { get; init; } = "";
    public double? CreatedAt { get; init; }
    public double? LastUsedAt { get; init; }
    public int? Count { get; init; }
}

public enum MetadataOption { None, Embedded, Sidecar }

public static class MetadataOptionExtensions
{
    public static string Title(this MetadataOption option) => option switch
    {
        MetadataOption.Embedded => "Embedded in file",
        MetadataOption.Sidecar => "Sidecar files",
        _ => "None",
    };

    /// <summary>The engine's spelling, for PATCH /app/settings.</summary>
    public static string WireName(this MetadataOption option) => option.ToString().ToLowerInvariant();
}

public sealed record EngineSettings
{
    public bool EncodeVp9 { get; init; }
    public bool KeepOriginal { get; init; }
    public bool OrganizeByPlatform { get; init; }
    public MetadataOption MetadataOption { get; init; }
    public bool UseCustomLocation { get; init; }
    public string CustomLocation { get; init; } = "";
    /// <summary>Where the next download goes: the project folder, if one is current.</summary>
    public string SavePath { get; init; } = "";
    /// <summary>The save folder without a project.</summary>
    public string? BaseSavePath { get; init; }
    public string DefaultSavePath { get; init; } = "";
    public Project? CurrentProject { get; init; }
}

public sealed record EngineSnapshot
{
    public IReadOnlyList<Job> Jobs { get; init; } = [];
    public IReadOnlyList<Pick> Picks { get; init; } = [];
    public EngineSettings Settings { get; init; } = new();
    public IReadOnlyList<Project>? Projects { get; init; }
    public string Version { get; init; } = "";
    public string? YtdlpVersion { get; init; }
}

public sealed record UpdateInfo
{
    public string AppVersion { get; init; } = "";
    public string LatestAppVersion { get; init; } = "";
    public bool AppUpdateAvailable { get; init; }
    public string ReleaseUrl { get; init; } = "";
    public string? YtdlpVersion { get; init; }
    public string LatestYtdlpVersion { get; init; } = "";
}

/// <summary>{"removed": [ids]} from clear-finished and remove-missing.</summary>
public sealed record RemovedIds
{
    public IReadOnlyList<string> Removed { get; init; } = [];
}

/// <summary>{"status": "queued", "job_id": …} from POST /app/jobs.</summary>
public sealed record QueuedJob
{
    public string Status { get; init; } = "";
    public string? JobId { get; init; }
}

/// <summary>{"job_ids": […]} from POST /app/picks/&lt;id&gt;.</summary>
public sealed record PickedJobs
{
    public IReadOnlyList<string> JobIds { get; init; } = [];
}

/// <summary>What GET /health says. `engine` is false when the old Qt app owns the port.</summary>
public sealed record Health
{
    public string? Status { get; init; }
    public bool? Engine { get; init; }
    public string? Version { get; init; }
}

/// <summary>engine.json, written by engine_main.py beside the library.</summary>
public sealed record EngineInfo
{
    public int Port { get; init; }
    public string Token { get; init; } = "";
    public int? Pid { get; init; }
}

public static class EngineJson
{
    /// <summary>snake_case on the wire, lower-case enum names, unknown fields ignored.</summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };
}

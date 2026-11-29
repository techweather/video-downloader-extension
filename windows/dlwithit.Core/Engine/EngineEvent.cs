using System.Text.Json;
using Dlwithit.Core.Models;

namespace Dlwithit.Core.Engine;

/// <summary>One message from the engine's live event stream (GET /app/events).</summary>
public abstract record EngineEvent
{
    public sealed record Snapshot(EngineSnapshot Value) : EngineEvent;
    public sealed record JobChanged(Job Job) : EngineEvent;
    public sealed record JobRemoved(string Id) : EngineEvent;
    public sealed record PickChanged(Pick Pick) : EngineEvent;
    public sealed record PickClosed(string Id) : EngineEvent;
    public sealed record SettingsChanged(EngineSettings Settings) : EngineEvent;
    public sealed record ProjectsChanged(IReadOnlyList<Project> Projects) : EngineEvent;

    internal sealed record IdOnly(string Id);

    /// <summary>Decode one event, or null for a name this app doesn't know or data it can't read.</summary>
    public static EngineEvent? Decode(string name, string data)
    {
        try
        {
            var o = EngineJson.Options;
            return name switch
            {
                "snapshot" => new Snapshot(JsonSerializer.Deserialize<EngineSnapshot>(data, o)!),
                "job" => new JobChanged(JsonSerializer.Deserialize<Job>(data, o)!),
                "job_removed" => new JobRemoved(JsonSerializer.Deserialize<IdOnly>(data, o)!.Id),
                "pick" => new PickChanged(JsonSerializer.Deserialize<Pick>(data, o)!),
                "pick_closed" => new PickClosed(JsonSerializer.Deserialize<IdOnly>(data, o)!.Id),
                "settings" => new SettingsChanged(JsonSerializer.Deserialize<EngineSettings>(data, o)!),
                "projects" => new ProjectsChanged(JsonSerializer.Deserialize<List<Project>>(data, o)!),
                _ => null,
            };
        }
        catch (Exception e) when (e is JsonException or NullReferenceException or NotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>
/// Turns Server-Sent Events lines into engine events. The engine sends exactly one
/// `data:` line per event (see sse_message() in api/flask_server.py), so an event is
/// complete as soon as its data line arrives. `: keepalive` comments are skipped.
/// </summary>
public sealed class SseParser
{
    private string _eventName = "";

    /// <summary>Feed one line (without its newline). Returns an event when the line completes one.</summary>
    public EngineEvent? Feed(string line)
    {
        if (line.Length == 0)
        {
            _eventName = "";            // blank line: end of an event block
            return null;
        }
        if (line[0] == ':') return null; // comment / keepalive
        if (line.StartsWith("event:", StringComparison.Ordinal))
        {
            _eventName = line["event:".Length..].TrimStart();
            return null;
        }
        if (line.StartsWith("data:", StringComparison.Ordinal))
        {
            var data = line["data:".Length..];
            if (data.StartsWith(' ')) data = data[1..];
            return EngineEvent.Decode(_eventName, data);
        }
        return null;                     // id:, retry: and anything else
    }
}

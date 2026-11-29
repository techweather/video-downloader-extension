using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Dlwithit.Core.Models;

namespace Dlwithit.Core.Engine;

/// <summary>The engine's own message for a refused request, e.g. a taken project name.</summary>
public sealed class EngineException(string message, int statusCode = 0) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>
/// Talks to the Python engine's /app/ endpoints (ENGINE_API.md). One per engine
/// connection; the token comes from the launcher. Port of mac/dlwithit/EngineClient.swift.
/// </summary>
public sealed class EngineClient : IDisposable
{
    public const string TokenHeader = "X-Dlwithit-Token";

    public Uri BaseUri { get; }
    public string Token { get; }

    private readonly HttpClient _http;      // requests: 60 s timeout
    private readonly HttpClient _stream;    // the event stream: no timeout (keepalives every 15 s)

    public EngineClient(Uri baseUri, string token, HttpMessageHandler? handler = null)
    {
        BaseUri = baseUri;
        Token = token;
        _http = Make(handler, TimeSpan.FromSeconds(60));
        _stream = Make(handler, Timeout.InfiniteTimeSpan);
    }

    private HttpClient Make(HttpMessageHandler? handler, TimeSpan timeout)
    {
        var client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = BaseUri;
        client.Timeout = timeout;
        client.DefaultRequestHeaders.Add(TokenHeader, Token);
        return client;
    }

    // MARK: Requests

    public Task<T> GetAsync<T>(string path, CancellationToken ct = default) =>
        SendAsync<T>(HttpMethod.Get, path, null, ct);

    public Task<T> PostAsync<T>(string path, object? body = null, CancellationToken ct = default) =>
        SendAsync<T>(HttpMethod.Post, path, body, ct);

    public Task PostAsync(string path, object? body = null, CancellationToken ct = default) =>
        SendAsync<JsonElement>(HttpMethod.Post, path, body, ct);

    public Task<T> PatchAsync<T>(string path, object body, CancellationToken ct = default) =>
        SendAsync<T>(HttpMethod.Patch, path, body, ct);

    public Task DeleteAsync(string path, CancellationToken ct = default) =>
        SendAsync<JsonElement>(HttpMethod.Delete, path, null, ct);

    internal sealed record ErrorBody(string? Error);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            // Bodies are dictionaries with the engine's snake_case keys already spelled out.
            request.Content = JsonContent.Create(body, body.GetType(), new MediaTypeHeaderValue("application/json"));
        }
        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            string? message = null;
            try { message = JsonSerializer.Deserialize<ErrorBody>(text, EngineJson.Options)?.Error; }
            catch (JsonException) { }
            throw new EngineException(message ?? $"The download engine answered {(int)response.StatusCode}.",
                                      (int)response.StatusCode);
        }
        return JsonSerializer.Deserialize<T>(text, EngineJson.Options)!;
    }

    // MARK: Live events

    /// <summary>
    /// Server-Sent Events from /app/events. Starts with a full snapshot; ends when the
    /// connection drops (the caller reconnects and gets a fresh snapshot).
    /// </summary>
    public async IAsyncEnumerable<EngineEvent> EventsAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "app/events");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        using var response = await _stream.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                                          .ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new EngineException("Couldn't subscribe to engine events.", (int)response.StatusCode);

        await using var body = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var reader = new StreamReader(body, Encoding.UTF8);
        var parser = new SseParser();
        while (!ct.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
            if (line is null) yield break;      // the engine closed the stream
            if (parser.Feed(line) is { } ev) yield return ev;
        }
    }

    // MARK: Body helpers

    /// <summary>A JSON body from snake_case keys, e.g. Body(("url", link)).</summary>
    public static Dictionary<string, object?> Body(params (string Key, object? Value)[] fields) =>
        fields.ToDictionary(f => f.Key, f => f.Value);

    public void Dispose()
    {
        _http.Dispose();
        _stream.Dispose();
    }
}

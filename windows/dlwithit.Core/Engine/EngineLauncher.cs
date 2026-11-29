using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Dlwithit.Core.Models;

namespace Dlwithit.Core.Engine;

/// <summary>How to start the engine: the bundled exe, or a dev Python running engine_main.py.</summary>
public sealed record EngineCommand(string FileName, IReadOnlyList<string> Arguments, string WorkingDirectory);

public abstract record LaunchOutcome
{
    public sealed record Connected(EngineClient Client) : LaunchOutcome;
    /// <summary>Something that isn't the engine (the old Qt dlwithit) holds the port.</summary>
    public sealed record OtherAppRunning : LaunchOutcome;
    public sealed record Failed(string Message) : LaunchOutcome;
}

/// <summary>
/// Finds a running dlwithit engine on 127.0.0.1:5555, or starts one.
/// Port of mac/dlwithit/EngineLauncher.swift. Uses only System.Diagnostics.Process,
/// so it lives here rather than in the WinUI project.
/// </summary>
public sealed class EngineLauncher(EngineCommand? command, string supportDir, HttpMessageHandler? handler = null)
{
    public const int Port = 5555;
    public static readonly Uri BaseUri = new($"http://127.0.0.1:{Port}/");

    private Process? _process;
    private StreamWriter? _log;

    public string LogPath => Path.Combine(supportDir, "engine.log");
    public bool OwnsRunningEngine => _process is { HasExited: false };

    public async Task<LaunchOutcome> ConnectAsync(CancellationToken ct = default)
    {
        var health = await HealthAsync(ct).ConfigureAwait(false);
        if (health is not null)
        {
            if (health.Engine == true && ReadEngineInfo() is { } info)
                return new LaunchOutcome.Connected(new EngineClient(BaseUri, info.Token, handler));
            return health.Engine == true
                ? new LaunchOutcome.Failed("A dlwithit engine is running but its details file is missing. Quit dlwithit and try again.")
                : new LaunchOutcome.OtherAppRunning();
        }
        return await LaunchAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Ask an engine we started to stop. Engines we merely attached to are left running.</summary>
    public void StopIfOwned(EngineClient? client)
    {
        if (_process is not { HasExited: false } process) return;
        if (client is not null)
        {
            try
            {
                // Synchronous on purpose: the app is quitting.
                client.PostAsync("app/shutdown").Wait(TimeSpan.FromSeconds(1.5));
            }
            catch { /* the engine may already be gone */ }
        }
        try
        {
            if (!process.WaitForExit(1500)) process.Kill(entireProcessTree: true);
        }
        catch { }
        _log?.Dispose();
    }

    // MARK: - Private

    private async Task<Health?> HealthAsync(CancellationToken ct)
    {
        using var http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        http.Timeout = TimeSpan.FromSeconds(1);
        try
        {
            using var response = await http.GetAsync(new Uri(BaseUri, "health"), ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            return await response.Content.ReadFromJsonAsync<Health>(EngineJson.Options, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    internal EngineInfo? ReadEngineInfo()
    {
        try
        {
            var text = File.ReadAllText(Path.Combine(supportDir, "engine.json"));
            return JsonSerializer.Deserialize<EngineInfo>(text, EngineJson.Options);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A secret the engine checks on every /app/ request; web pages can't learn it.</summary>
    internal static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private async Task<LaunchOutcome> LaunchAsync(CancellationToken ct)
    {
        if (command is null)
            return new LaunchOutcome.Failed("Couldn't find the download engine. Reinstall dlwithit.");

        var token = NewToken();
        var info = new ProcessStartInfo(command.FileName)
        {
            WorkingDirectory = command.WorkingDirectory,
            UseShellExecute = false,
            // The engine is a console program; this keeps its window from ever showing.
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in command.Arguments) info.ArgumentList.Add(arg);
        info.ArgumentList.Add("--parent-pid");
        info.ArgumentList.Add(Environment.ProcessId.ToString());
        info.Environment["DLWITHIT_TOKEN"] = token;
        info.Environment["PYTHONUNBUFFERED"] = "1";
        info.Environment["PYTHONIOENCODING"] = "utf-8";

        Directory.CreateDirectory(supportDir);
        _log = new StreamWriter(new FileStream(LogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
        {
            AutoFlush = true,
        };
        Process process;
        try
        {
            process = Process.Start(info) ?? throw new InvalidOperationException("Process.Start returned nothing.");
        }
        catch (Exception e)
        {
            return new LaunchOutcome.Failed($"Couldn't start the download engine: {e.Message}");
        }
        var log = _log;
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (log) log.WriteLine(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (log) log.WriteLine(e.Data); };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _process = process;

        // Python + yt-dlp take a moment to import (longer on the first run, while Defender scans).
        for (var i = 0; i < 80; i++)
        {
            await Task.Delay(250, ct).ConfigureAwait(false);
            if (process.HasExited)
                return new LaunchOutcome.Failed($"The download engine stopped while starting. Details are in {LogPath}.");
            if (await HealthAsync(ct).ConfigureAwait(false) is { Engine: true })
                return new LaunchOutcome.Connected(new EngineClient(BaseUri, token, handler));
        }
        try { process.Kill(entireProcessTree: true); } catch { }
        return new LaunchOutcome.Failed("The download engine took too long to start.");
    }
}

using Dlwithit.Core.Engine;
using Microsoft.Win32;

namespace Dlwithit.App.Services;

/// <summary>Where dlwithit keeps its own files: %LOCALAPPDATA%\dlwithit (same as core/oslayer.py).</summary>
public static class AppPaths
{
    public static string SupportDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "dlwithit");

    public static string PrefsFile => Path.Combine(SupportDir, "app-prefs.json");

    /// <summary>This exe, as the registry entries should name it.</summary>
    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "dlwithit.exe");
}

/// <summary>
/// The dlwithit:// URL scheme the browser extensions use to wake the app, under
/// HKCU\Software\Classes (no admin rights). The installer writes it too; doing it at
/// every start covers dev builds and a moved install. See windows/EXTENSION_WIRING.md.
/// </summary>
public static class ProtocolRegistration
{
    private const string KeyPath = @"Software\Classes\dlwithit";

    public static void EnsureRegistered()
    {
        var command = $"\"{AppPaths.ExePath}\" \"%1\"";
        try
        {
            using (var existing = Registry.CurrentUser.OpenSubKey($@"{KeyPath}\shell\open\command"))
            {
                if (existing?.GetValue(null) as string == command) return;   // already points here
            }
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
            key.SetValue(null, "URL:dlwithit");
            key.SetValue("URL Protocol", "");
            using (var icon = key.CreateSubKey("DefaultIcon")) icon.SetValue(null, $"\"{AppPaths.ExePath}\",0");
            using var open = key.CreateSubKey(@"shell\open\command");
            open.SetValue(null, command);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            // Not fatal: the extension falls back to "Open the app and try again".
        }
    }
}

/// <summary>Open at login: a per-user Run entry that starts dlwithit hidden in the notification area.</summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "dlwithit";
    public const string HiddenFlag = "--hidden";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string;
        }
    }

    /// <summary>Turn it on or off. Returns an error message, or null when it worked.</summary>
    public static string? Set(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) key.SetValue(ValueName, $"\"{AppPaths.ExePath}\" {HiddenFlag}");
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
            return null;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return e.Message;
        }
    }
}

/// <summary>Finds the engine to start: the one installed beside the app, else a dev checkout's Python.</summary>
public static class EngineLocator
{
    public static EngineCommand? Find()
    {
        // Installed: <install dir>\engine\dlwithit-engine.exe (windows/installer/dlwithit.iss).
        var bundled = Path.Combine(AppContext.BaseDirectory, "engine", "dlwithit-engine.exe");
        if (File.Exists(bundled))
            return new EngineCommand(bundled, [], Path.GetDirectoryName(bundled)!);

        // Development: walk up from bin\…\ to the repo root (where engine_main.py lives)
        // and use its .venv. DLWITHIT_PYTHON overrides the interpreter.
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var script = Path.Combine(dir.FullName, "engine_main.py");
            if (!File.Exists(script)) continue;
            var python = Environment.GetEnvironmentVariable("DLWITHIT_PYTHON");
            if (string.IsNullOrEmpty(python)) python = Path.Combine(dir.FullName, ".venv", "Scripts", "python.exe");
            return File.Exists(python) ? new EngineCommand(python, [script], dir.FullName) : null;
        }
        return null;
    }
}

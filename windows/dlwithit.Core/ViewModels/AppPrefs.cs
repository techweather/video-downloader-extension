using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dlwithit.Core.ViewModels;

public enum ViewMode { List, Gallery }

/// <summary>
/// App-only preferences (view, sort, tray, notifications), kept in
/// %LOCALAPPDATA%\dlwithit\app-prefs.json. Download settings belong to the engine,
/// so the extension and the app always agree on them. Mirrors Prefs in Settings.swift.
/// (An unpackaged app has no ApplicationData.LocalSettings, hence a plain file.)
/// </summary>
public sealed class AppPrefs
{
    public ViewMode ViewMode { get; set; } = ViewMode.List;
    public SortKey SortKey { get; set; } = SortKey.Date;
    public bool SortAscending { get; set; }
    /// <summary>Gallery thumbnails fill their card (true) or fit inside it.</summary>
    public bool GalleryFill { get; set; } = true;
    /// <summary>Show the notification-area icon; closing the window then keeps dlwithit running there.</summary>
    public bool ShowInTray { get; set; } = true;
    public bool NotifyWhenDone { get; set; } = true;
    /// <summary>Where the main window was last: x, y, width, height in screen pixels (null until it has moved or closed once).</summary>
    public int[]? WindowBounds { get; set; }
    public bool WindowMaximized { get; set; }

    [JsonIgnore] public string? FilePath { get; private set; }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppPrefs Load(string filePath)
    {
        AppPrefs prefs;
        try
        {
            prefs = JsonSerializer.Deserialize<AppPrefs>(File.ReadAllText(filePath), Json) ?? new AppPrefs();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            prefs = new AppPrefs();
        }
        prefs.FilePath = filePath;
        return prefs;
    }

    public void Save()
    {
        if (FilePath is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

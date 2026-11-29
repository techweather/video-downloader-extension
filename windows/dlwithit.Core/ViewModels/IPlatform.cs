namespace Dlwithit.Core.ViewModels;

/// <summary>
/// What the view models need from Windows (or from a test). The WinUI project
/// implements it with Explorer, the clipboard and file pickers.
/// </summary>
public interface IPlatform
{
    /// <summary>Open a file or folder with its default app.</summary>
    void Open(string path);

    /// <summary>Show a file selected in Explorer.</summary>
    void Reveal(string path);

    void CopyText(string text);

    /// <summary>A folder the user picks, or null if they cancel.</summary>
    Task<string?> PickFolderAsync(string title, string? startIn);

    /// <summary>A file the user picks, or null if they cancel.</summary>
    Task<string?> PickFileAsync(string title, string? startIn);

    /// <summary>Open a web page in the default browser.</summary>
    void OpenWebPage(string url);
}

/// <summary>File facts, behind an interface so tests don't need real files.</summary>
public interface IFileProbe
{
    bool Exists(string path);
    long? Size(string path);
}

/// <summary>The real disk. Sizes are cached: the list redraws several times a second.</summary>
public sealed class DiskFileProbe : IFileProbe
{
    public static readonly DiskFileProbe Shared = new();

    private readonly Dictionary<string, long> _sizes = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    public long? Size(string path)
    {
        lock (_lock)
        {
            if (_sizes.TryGetValue(path, out var known)) return known;
            try
            {
                var bytes = new FileInfo(path).Length;
                _sizes[path] = bytes;
                return bytes;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }
}

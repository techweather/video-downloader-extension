using System.Globalization;
using Dlwithit.Core.Models;

namespace Dlwithit.Core.ViewModels;

/// <summary>
/// One row in the list or card in the gallery, built from a live job or a library entry.
/// An immutable snapshot; ItemViewModel holds the live, bindable copy.
/// Port of DisplayItem in mac/dlwithit/Models.swift.
/// </summary>
public sealed record DisplayItem
{
    public enum Origins { Job, Library }

    public string Id { get; init; } = "";
    public Origins Origin { get; init; }
    public string Title { get; init; } = "";
    public string Source { get; init; } = "";
    public string? Url { get; init; }
    public string? ThumbnailUrl { get; init; }
    public string? FilePath { get; init; }
    public bool FileExists { get; init; }
    public int FileCount { get; init; } = 1;
    public bool IsImage { get; init; }
    public JobState State { get; init; }
    public double? Progress { get; init; }
    public string StatusText { get; init; } = "";
    public string? Error { get; init; }
    public string? ErrorDetail { get; init; }
    public bool CanConvert { get; init; }
    /// <summary>When it finished, or when it was asked for if still going (Unix seconds).</summary>
    public double Date { get; init; }
    public int? ProjectId { get; init; }
    public long? SizeBytes { get; init; }

    public bool IsActive => State.IsActive();
    public bool IsFailed => State == JobState.Failed;
    /// <summary>Failed or cancelled, and there's a way to try again: the job itself, or its link.</summary>
    public bool CanRetry => (IsFailed || State == JobState.Cancelled) && (Origin == Origins.Job || Url is not null);
    /// <summary>Downloaded, but the file isn't where we last saw it.</summary>
    public bool IsMissing => (State is JobState.Done or JobState.Skipped) && FilePath is not null && !FileExists;
    /// <summary>Shown faded: nothing on disk to open (missing, failed, cancelled).</summary>
    public bool IsDimmed => !FileExists && !IsActive;

    /// <summary>"MP4", "PNG"… from the file name, for sorting by kind.</summary>
    public string Kind
    {
        get
        {
            var ext = Extension(FilePath ?? Url ?? "");
            return ext.Length == 0 ? (IsImage ? "IMAGE" : "VIDEO") : ext;
        }
    }

    public static DisplayItem FromJob(Job job, IFileProbe files)
    {
        var exists = job.FilePath is { } p && files.Exists(p);
        return new DisplayItem
        {
            Id = job.Id,
            Origin = Origins.Job,
            Title = job.Title,
            Source = job.Source,
            Url = job.Url,
            ThumbnailUrl = job.Thumbnail,
            FilePath = job.FilePath,
            FileExists = exists,
            FileCount = job.FileCount,
            IsImage = job.Kind == "image",
            State = job.State,
            Progress = job.Progress,
            StatusText = job.StatusText,
            Error = job.Error,
            ErrorDetail = job.ErrorDetail,
            CanConvert = job.CanConvert && job.State == JobState.Done,
            Date = job.FinishedAt ?? job.CreatedAt,
            ProjectId = job.ProjectId,
            SizeBytes = exists ? files.Size(job.FilePath!) : null,
        };
    }

    public static DisplayItem FromEntry(LibraryEntry entry, IFileProbe files) => new()
    {
        Id = entry.Id,
        Origin = Origins.Library,
        Title = entry.Title ?? entry.Url ?? "Download",
        Source = entry.Source ?? "Web",
        Url = entry.Url,
        ThumbnailUrl = entry.Thumbnail,
        FilePath = entry.FilePath,
        FileExists = entry.Exists,
        FileCount = entry.FileCount ?? 1,
        IsImage = entry.Kind == "image",
        State = entry.State,
        Error = entry.Error,
        Date = entry.FinishedAt ?? 0,
        ProjectId = entry.ProjectId,
        SizeBytes = entry.Exists && entry.FilePath is { } p ? files.Size(p) : null,
    };

    /// <summary>The line under the title.</summary>
    public string Detail
    {
        get
        {
            switch (State)
            {
                case JobState.Failed: return Error ?? "Download failed";
                case JobState.Cancelled: return "Cancelled";
                case JobState.Skipped: return "Already downloaded";
                case JobState.Done:
                    if (FileCount > 1) return $"{Source} · {FileCount} files";
                    var parts = new List<string> { Source };
                    if (FilePath is { } path)
                    {
                        if (!FileExists) return $"{Source} · Missing — moved or deleted";
                        if (SizeBytes is { } bytes) parts.Add(Format.Bytes(bytes));
                        var ext = Extension(path);
                        if (ext.Length > 0) parts.Add(ext);
                    }
                    return string.Join(" · ", parts);
                default:
                    return StatusText;
            }
        }
    }

    /// <summary>Upper-case extension without the dot, or "" (works for links too).</summary>
    internal static string Extension(string pathOrUrl)
    {
        var s = pathOrUrl;
        var cut = s.IndexOfAny(['?', '#']);
        if (cut >= 0 && s.Contains("://")) s = s[..cut];
        var slash = Math.Max(s.LastIndexOf('/'), s.LastIndexOf('\\'));
        var name = slash >= 0 ? s[(slash + 1)..] : s;
        var dot = name.LastIndexOf('.');
        return dot > 0 && dot < name.Length - 1 ? name[(dot + 1)..].ToUpperInvariant() : "";
    }
}

public enum SortKey { Date, Name, Size, Source, Kind }

public static class Sorting
{
    public static string Title(this SortKey key) => key switch
    {
        SortKey.Date => "Date Downloaded",
        SortKey.Name => "Name",
        SortKey.Size => "Size",
        SortKey.Source => "Source",
        _ => "Kind",
    };

    /// <summary>Newest and biggest first feel natural; names, sources and kinds read A→Z.</summary>
    public static bool DefaultAscending(this SortKey key) => key is SortKey.Name or SortKey.Source or SortKey.Kind;

    public static List<DisplayItem> Sorted(this IEnumerable<DisplayItem> items, SortKey key, bool ascending)
    {
        var list = items.ToList();
        list.Sort((a, b) => ascending ? Compare(a, b, key) : Compare(b, a, key));
        return list;
    }

    // a before b in ascending order; ties fall back to newest first whichever way it's sorted.
    private static int Compare(DisplayItem a, DisplayItem b, SortKey key)
    {
        var order = key switch
        {
            SortKey.Date => a.Date.CompareTo(b.Date),
            SortKey.Name => NaturalCompare(a.Title, b.Title),
            SortKey.Size => (a.SizeBytes ?? -1).CompareTo(b.SizeBytes ?? -1),
            SortKey.Source => NaturalCompare(a.Source, b.Source),
            _ => NaturalCompare(a.Kind, b.Kind),
        };
        return order != 0 ? order : -a.Date.CompareTo(b.Date);
    }

    /// <summary>Like Finder and Explorer: case-insensitive, and "clip 2" before "clip 10".</summary>
    public static int NaturalCompare(string? x, string? y)
    {
        x ??= ""; y ??= "";
        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                int si = i, sj = j;
                while (i < x.Length && char.IsDigit(x[i])) i++;
                while (j < y.Length && char.IsDigit(y[j])) j++;
                var a = x[si..i].TrimStart('0');
                var b = y[sj..j].TrimStart('0');
                if (a.Length != b.Length) return a.Length.CompareTo(b.Length);
                var c = string.CompareOrdinal(a, b);
                if (c != 0) return c;
            }
            else
            {
                var c = string.Compare(x[i].ToString(), y[j].ToString(), CultureInfo.CurrentCulture,
                                       CompareOptions.IgnoreCase);
                if (c != 0) return c;
                i++; j++;
            }
        }
        return (x.Length - i).CompareTo(y.Length - j);
    }
}

public static class Format
{
    /// <summary>"12.3 MB": decimal units, like Explorer's tooltips and macOS.</summary>
    public static string Bytes(long bytes)
    {
        if (bytes < 1000) return bytes == 1 ? "1 byte" : $"{bytes} bytes";
        string[] units = ["KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = -1;
        while (value >= 1000 && unit < units.Length - 1) { value /= 1000; unit++; }
        var text = value >= 100 || unit == 0
            ? Math.Round(value).ToString("0", CultureInfo.CurrentCulture)
            : value.ToString("0.#", CultureInfo.CurrentCulture);
        return $"{text} {units[unit]}";
    }

    /// <summary>"1:01" or "1:00:01".</summary>
    public static string Duration(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Round(seconds));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    /// <summary>A folder shown without the user's home prefix: "Downloads\dlwithit".</summary>
    public static string ShortPath(string? path, string? home = null)
    {
        if (string.IsNullOrEmpty(path)) return "Downloads";
        home ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var sep = home.Contains('\\') ? '\\' : '/';
        var prefix = home.TrimEnd('\\', '/') + sep;
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? path[prefix.Length..] : path;
    }
}

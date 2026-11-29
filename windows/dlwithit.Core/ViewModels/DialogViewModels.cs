using System.Collections.ObjectModel;
using Dlwithit.Core.Engine;
using Dlwithit.Core.Models;

namespace Dlwithit.Core.ViewModels;

/// <summary>One video in the picker, with its checkbox.</summary>
public sealed class PickRowViewModel(int index, PickVideo video) : ObservableObject
{
    public int Index { get; } = index;
    private PickVideo _video = video;

    private bool _isSelected = true;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    public string Title => string.IsNullOrEmpty(_video.Title) ? _video.Url : _video.Title!;
    public string? Thumbnail => _video.Thumbnail;

    public void Update(PickVideo video)
    {
        if (_video == video) return;
        _video = video;
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Thumbnail));
        OnPropertyChanged(nameof(Subtitle));
    }

    /// <summary>"1:01 · Uploader · MP4 · vimeo.com".</summary>
    public string Subtitle
    {
        get
        {
            var parts = new List<string>();
            if (_video.Duration is > 0 and var d) parts.Add(Format.Duration(d));
            if (!string.IsNullOrEmpty(_video.Uploader)) parts.Add(_video.Uploader!);
            // Pages often offer the same clip in several formats under one title.
            if (FormatOf(_video.Url) is { } f) parts.Add(f);
            parts.Add(Uri.TryCreate(_video.Url, UriKind.Absolute, out var u) ? u.Host : _video.Url);
            return string.Join(" · ", parts);
        }
    }

    private static readonly HashSet<string> Known = ["mp4", "webm", "mov", "m4v", "mkv", "ogg", "ogv", "avi"];

    /// <summary>"MP4", "WEBM", "Stream" (HLS) from the link's extension, if it has one.</summary>
    internal static string? FormatOf(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var u)) return null;
        var ext = Path.GetExtension(u.AbsolutePath).TrimStart('.').ToLowerInvariant();
        if (ext == "m3u8") return "Stream";
        return Known.Contains(ext) ? ext.ToUpperInvariant() : null;
    }
}

/// <summary>Choose which videos to download from a page or playlist with several. Port of PickerSheet.swift.</summary>
public sealed class PickerViewModel : ObservableObject
{
    public string PickId { get; }
    public ObservableCollection<PickRowViewModel> Rows { get; } = [];

    private string _pageTitle = "";
    public string PageTitle { get => _pageTitle; private set => Set(ref _pageTitle, value); }

    public PickerViewModel(Pick pick)
    {
        PickId = pick.Id;
        Update(pick);
    }

    /// <summary>A newer version of the pick: titles filled in, or more videos from a second scan (they join selected).</summary>
    public void Update(Pick pick)
    {
        PageTitle = pick.PageTitle;
        for (var i = 0; i < pick.Videos.Count; i++)
        {
            if (i < Rows.Count) Rows[i].Update(pick.Videos[i]);
            else
            {
                var row = new PickRowViewModel(i, pick.Videos[i]);
                row.PropertyChanged += (_, _) => SelectionChanged();
                Rows.Add(row);
            }
        }
        SelectionChanged();
    }

    private void SelectionChanged()
    {
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(DownloadLabel));
        OnPropertyChanged(nameof(CanDownload));
        OnPropertyChanged(nameof(SelectAllLabel));
    }

    public string Heading => Rows.Count == 1 ? "1 video found" : $"{Rows.Count} videos found";
    public int SelectedCount => Rows.Count(r => r.IsSelected);
    public bool CanDownload => SelectedCount > 0;
    public string DownloadLabel => SelectedCount == 1 ? "Download 1 Video" : $"Download {SelectedCount} Videos";
    public string SelectAllLabel => SelectedCount == Rows.Count ? "Select None" : "Select All";

    public void ToggleAll()
    {
        var on = SelectedCount != Rows.Count;
        foreach (var r in Rows) r.IsSelected = on;
    }

    public List<int> SelectedIndices() => Rows.Where(r => r.IsSelected).Select(r => r.Index).ToList();
}

/// <summary>What went wrong with a failed download. Port of ErrorDetailsSheet.swift.</summary>
public sealed class ErrorDetailsViewModel(DisplayItem item, AppViewModel app) : ObservableObject
{
    public DisplayItem Item { get; } = item;

    public string Heading => $"Couldn't download “{Item.Title}”";
    public string Summary => Item.Error ?? "Download failed";
    public const string Privacy =
        "Sending a report shares this error, the link and the app version — nothing else. Your username is removed from file paths.";

    public string Details
    {
        get
        {
            var text = Item.ErrorDetail ?? Item.Error ?? "No details were recorded.";
            if (Item.Url is { } url && !text.Contains(url)) text = $"URL: {url}\n\n{text}";
            return text;
        }
    }

    private bool _sending;
    public bool Sending { get => _sending; private set { if (Set(ref _sending, value)) OnPropertyChanged(nameof(SendLabel)); } }
    public string SendLabel => Sending ? "Sending…" : "Send Report";

    private bool _sendFailed;
    public bool SendFailed { get => _sendFailed; private set => Set(ref _sendFailed, value); }

    private bool _copied;
    public bool Copied { get => _copied; private set { if (Set(ref _copied, value)) OnPropertyChanged(nameof(CopyLabel)); } }
    public string CopyLabel => Copied ? "Copied" : "Copy Details";

    public void MarkCopied() => Copied = true;

    /// <summary>True when sent (close the dialog); false shows "Couldn't send".</summary>
    public async Task<bool> SendAsync()
    {
        Sending = true;
        var ok = await app.SendErrorReportAsync(Item);
        Sending = false;
        SendFailed = !ok;
        return ok;
    }
}

/// <summary>New Project and Rename Project. Port of ProjectNameSheet in ProjectViews.swift.</summary>
public sealed class ProjectNameViewModel(AppViewModel app, Project? renaming = null) : ObservableObject
{
    public Project? Renaming { get; } = renaming;
    public bool IsCreate => Renaming is null;

    public string Heading => IsCreate ? "New Project" : "Rename Project";
    public string PrimaryLabel => IsCreate ? "Create" : "Rename";
    public string Explanation => IsCreate
        ? "Everything you download saves to a folder with this name, until you close the project. If the folder is already there, dlwithit uses it."
        : "The project's folder is renamed too. Downloads already in it stay with it.";

    private string _name = renaming?.Name ?? "";
    public string Name
    {
        get => _name;
        set { if (Set(ref _name, value)) { Error = null; OnPropertyChanged(nameof(CanSubmit)); } }
    }

    /// <summary>The folder the project's folder goes in; null means the save folder.</summary>
    private string? _location;
    public string? Location
    {
        get => _location;
        set { if (Set(ref _location, value)) { Error = null; OnPropertyChanged(nameof(LocationName)); } }
    }
    public string LocationName => Location is { } l ? Format.ShortPath(l) : app.BaseSaveFolderName;

    private string? _error;
    public string? Error { get => _error; private set { if (Set(ref _error, value)) OnPropertyChanged(nameof(HasError)); } }
    public bool HasError => Error is not null;

    private bool _working;
    public bool Working { get => _working; private set { if (Set(ref _working, value)) OnPropertyChanged(nameof(CanSubmit)); } }

    public bool CanSubmit => Name.Trim().Length > 0 && !Working;

    /// <summary>True when done (close the dialog); false leaves the engine's message in Error.</summary>
    public async Task<bool> SubmitAsync()
    {
        if (!CanSubmit) return false;
        Working = true;
        try
        {
            if (Renaming is { } p) await app.RenameProjectAsync(p, Name.Trim());
            else await app.CreateProjectAsync(Name.Trim(), Location);
            return true;
        }
        catch (Exception e) when (e is EngineException or HttpRequestException or TaskCanceledException)
        {
            Error = e.Message;
            return false;
        }
        finally
        {
            Working = false;
        }
    }
}

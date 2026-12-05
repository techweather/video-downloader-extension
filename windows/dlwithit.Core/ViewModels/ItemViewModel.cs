using System.Collections.ObjectModel;
using Dlwithit.Core.Models;

namespace Dlwithit.Core.ViewModels;

/// <summary>
/// The bindable version of a DisplayItem. The list keeps one per id and updates it in
/// place, so progress ticks don't rebuild rows (which would drop selection and scroll).
/// </summary>
public sealed class ItemViewModel(DisplayItem item) : ObservableObject
{
    private DisplayItem _item = item;

    public DisplayItem Item => _item;
    public string Id => _item.Id;

    /// <summary>Swap in a newer snapshot and announce whatever the views draw from it.</summary>
    public void Update(DisplayItem item)
    {
        if (_item == item) return;
        var old = _item;
        _item = item;
        OnPropertyChanged(nameof(Item));
        if (old.Title != item.Title) OnPropertyChanged(nameof(Title));
        if (old.ThumbnailUrl != item.ThumbnailUrl || old.FilePath != item.FilePath || old.FileExists != item.FileExists)
            OnPropertyChanged(nameof(ThumbnailKey));
        // Cheap to raise; the template reads them all.
        OnPropertyChanged(nameof(Detail));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(IsIndeterminate));
        OnPropertyChanged(nameof(ShowProgress));
        OnPropertyChanged(nameof(ShowConvert));
        OnPropertyChanged(nameof(ShowErrorDetails));
        OnPropertyChanged(nameof(ShowRetry));
        OnPropertyChanged(nameof(ShowCancel));
        OnPropertyChanged(nameof(ShowReveal));
        OnPropertyChanged(nameof(Opacity));
        OnPropertyChanged(nameof(Tag));
        OnPropertyChanged(nameof(IsDetailError));
    }

    public string Title => _item.Title;

    /// <summary>What a screen reader says for the row or card (otherwise it reads the class name).</summary>
    public override string ToString() => _item.Title;
    public string Detail => _item.Detail;
    public bool IsDetailError => _item.IsFailed || _item.IsMissing;
    public string Source => _item.Source;

    /// <summary>0–100 for a ProgressBar.</summary>
    public double Progress => (_item.Progress ?? 0) * 100;
    public bool IsIndeterminate => _item.IsActive && _item.Progress is null;
    public bool ShowProgress => _item.IsActive;

    public bool ShowConvert => _item.CanConvert;
    public bool ShowErrorDetails => _item.IsFailed && _item.Origin == DisplayItem.Origins.Job;
    public bool ShowRetry => _item.CanRetry;
    public bool ShowCancel => _item.IsActive;
    public bool ShowReveal => !_item.IsActive && _item.FileExists;

    public double Opacity => _item.IsDimmed ? 0.55 : 1.0;

    /// <summary>The small tag on a thumbnail: "Missing", "Failed", file count, or nothing.</summary>
    public string? Tag => _item switch
    {
        { IsMissing: true } => "Missing",
        { IsFailed: true } => "Failed",
        { State: JobState.Cancelled } => "Cancelled",
        { FileCount: > 1 } i => $"{i.FileCount} files",
        _ => null,
    };

    /// <summary>Changes when the thumbnail needs reloading: a local file once it exists, else the web thumbnail.</summary>
    public string? ThumbnailKey => _item.FileExists && _item.FileCount == 1 ? _item.FilePath : _item.ThumbnailUrl;
}

public static class CollectionSync
{
    /// <summary>
    /// Make `target` show `items` in order, reusing existing view models by id:
    /// updates in place, removes what's gone, inserts and moves the rest.
    /// </summary>
    public static void Sync(ObservableCollection<ItemViewModel> target, IReadOnlyList<DisplayItem> items)
    {
        var wanted = new HashSet<string>(items.Select(i => i.Id));
        for (var i = target.Count - 1; i >= 0; i--)
            if (!wanted.Contains(target[i].Id)) target.RemoveAt(i);

        var byId = target.ToDictionary(vm => vm.Id);
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            if (byId.TryGetValue(item.Id, out var vm))
            {
                vm.Update(item);
                var at = target.IndexOf(vm);
                if (at != index) target.Move(at, index);
            }
            else
            {
                var created = new ItemViewModel(item);
                byId[item.Id] = created;
                target.Insert(index, created);
            }
        }
    }
}

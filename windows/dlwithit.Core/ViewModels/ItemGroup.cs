using System.Collections.ObjectModel;
using System.ComponentModel;

namespace Dlwithit.Core.ViewModels;

/// <summary>
/// One section of the list or gallery: Recent shows "In Progress" and "Finished" (with
/// Clear); everything else shows one "N items" section (with Remove Missing when it applies).
/// Bound through a grouped CollectionViewSource.
/// </summary>
public sealed class ItemGroup(string key) : ObservableCollection<ItemViewModel>
{
    public const string ActiveKey = "active";
    public const string FinishedKey = "finished";
    public const string AllKey = "all";

    public string Key { get; } = key;

    private string _header = "";
    public string Header
    {
        get => _header;
        set { if (_header != value) { _header = value; OnPropertyChanged(new PropertyChangedEventArgs(nameof(Header))); } }
    }

    private bool _showClear;
    /// <summary>The Finished section's Clear button.</summary>
    public bool ShowClear
    {
        get => _showClear;
        set { if (_showClear != value) { _showClear = value; OnPropertyChanged(new PropertyChangedEventArgs(nameof(ShowClear))); } }
    }

    private int _missingCount;
    /// <summary>How many shown items are missing from disk: "Remove N Missing…" when above zero.</summary>
    public int MissingCount
    {
        get => _missingCount;
        set
        {
            if (_missingCount == value) return;
            _missingCount = value;
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(MissingCount)));
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(ShowRemoveMissing)));
            OnPropertyChanged(new PropertyChangedEventArgs(nameof(RemoveMissingLabel)));
        }
    }

    public bool ShowRemoveMissing => MissingCount > 0;

    /// <summary>What a screen reader says for the section.</summary>
    public override string ToString() => Header;
    public string RemoveMissingLabel => $"Remove {MissingCount} Missing…";
}

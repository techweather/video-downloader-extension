namespace Dlwithit.Core.ViewModels;

/// <summary>What the window shows, picked in the sidebar. List | Gallery only changes how.</summary>
public readonly record struct Collection(Collection.Kinds Kind, int ProjectId = 0, string Source = "")
{
    public enum Kinds { Project, Recent, Library, Downloading, Attention, Source }

    public static readonly Collection Recent = new(Kinds.Recent);
    public static readonly Collection Library = new(Kinds.Library);
    public static readonly Collection Downloading = new(Kinds.Downloading);
    public static readonly Collection Attention = new(Kinds.Attention);
    public static Collection ForProject(int id) => new(Kinds.Project, ProjectId: id);
    public static Collection ForSource(string source) => new(Kinds.Source, Source: source);

    /// <summary>The sidebar name. A project's comes from the model (AppViewModel.TitleOf).</summary>
    public string Title => Kind switch
    {
        Kinds.Project => "Project",
        Kinds.Recent => "Recent",
        Kinds.Library => "Library",
        Kinds.Downloading => "Downloading",
        Kinds.Attention => "Needs Attention",
        _ => Source,
    };

    /// <summary>A Segoe Fluent Icons glyph for the sidebar.</summary>
    public string Glyph => Kind switch
    {
        Kinds.Project => "",      // Folder
        Kinds.Recent => "",       // Recent
        Kinds.Library => "",      // Library
        Kinds.Downloading => "",  // Download
        Kinds.Attention => "",    // Warning
        _ => "",                  // Globe
    };

    /// <summary>A stable string for NavigationViewItem.Tag.</summary>
    public string Key => Kind switch
    {
        Kinds.Project => $"project:{ProjectId}",
        Kinds.Source => $"source:{Source}",
        _ => Kind.ToString().ToLowerInvariant(),
    };

    public static Collection? FromKey(string? key)
    {
        if (key is null) return null;
        if (key.StartsWith("project:", StringComparison.Ordinal) && int.TryParse(key[8..], out var id))
            return ForProject(id);
        if (key.StartsWith("source:", StringComparison.Ordinal)) return ForSource(key[7..]);
        return key switch
        {
            "recent" => Recent,
            "library" => Library,
            "downloading" => Downloading,
            "attention" => Attention,
            _ => null,
        };
    }
}

/// <summary>Dot colour for well-known sources in the sidebar, as #RRGGBB.</summary>
public static class SourceTint
{
    public static string For(string source) => source switch
    {
        "YouTube" => "#FF3B30",
        "Vimeo" => "#32ADE6",
        "Instagram" => "#FF2D55",
        "TikTok" => "#AF52DE",
        "archive.org" => "#8E8E93",
        "X" => "#808080",
        _ => "#34C759",
    };
}

using Dlwithit.Core.Models;
using Dlwithit.Core.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI.Core;

namespace Dlwithit.App;

/// <summary>
/// The main window's content. Port of MainWindow.swift (sidebar, toolbar, list, gallery).
/// Code-behind only wires controls to the AppViewModel; it makes no download decisions.
/// </summary>
public sealed partial class MainPage : Page
{
    private readonly AppViewModel _model;
    private readonly App _app;
    private Collection _collection = Collection.Recent;
    private readonly HashSet<string> _selection = [];   // shared by list and gallery
    private bool _syncingSelection;
    private readonly Dialogs _dialogs;
    private PickerDialog? _picker;

    public event Action<string>? TitleChanged;

    public MainPage(AppViewModel model, App app)
    {
        _model = model;
        _app = app;
        InitializeComponent();
        _dialogs = new Dialogs(this, app.Platform);

        ApplyViewMode();

        _model.ContentChanged += Refresh;
        _model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(AppViewModel.Connection) or nameof(AppViewModel.Settings)
                or nameof(AppViewModel.StatusLine))
                Refresh();
        };
        _model.CurrentProjectChanged += OnCurrentProjectChanged;
        _model.PicksChanged += OnPicksChanged;
        _model.AlertRaised += (title, message) => _ = _dialogs.AlertAsync(title, message);
        Loaded += (_, _) => { Refresh(); OnPicksChanged(); };
    }

    // MARK: - Refresh

    /// <summary>Redraw everything that depends on engine state. Cheap enough for every event.</summary>
    private void Refresh()
    {
        RefreshSidebar();
        RefreshToolbar();

        var connected = _model.IsConnected;
        StatusPanel.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;
        if (!connected) ShowConnectionState();

        if (connected)
        {
            // A fresh set of sections clears the views' selection; put ours back.
            _syncingSelection = true;
            _model.ShowCollection(_collection);
            _syncingSelection = false;
            if (_model.LastShowWasReset)
            {
                // A new set of sections: give both views a fresh grouped view of it.
                var view = new Microsoft.UI.Xaml.Data.CollectionViewSource { IsSourceGrouped = true, Source = _model.Groups }.View;
                _syncingSelection = true;
                ItemList.ItemsSource = view;
                ItemGallery.ItemsSource = view;
                _syncingSelection = false;
                DispatcherQueue.TryEnqueue(RestoreSelection);
            }
        }
        var empty = connected && _model.IsShownEmpty;
        EmptyPanel.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        if (empty) (EmptyTitle.Text, EmptyBody.Text) = _model.EmptyText(_collection);
        var showItems = connected && !empty;
        var gallery = _model.Prefs.ViewMode == ViewMode.Gallery;
        ItemList.Visibility = showItems && !gallery ? Visibility.Visible : Visibility.Collapsed;
        ItemGallery.Visibility = showItems && gallery ? Visibility.Visible : Visibility.Collapsed;

        var title = _model.TitleOf(_collection);
        HeaderTitle.Text = title;
        HeaderSubtitle.Text = _model.SubtitleOf(_collection);
        TitleChanged?.Invoke(title == "Recent" ? "dlwithit" : $"{title} — dlwithit");
    }

    private void ShowConnectionState()
    {
        var starting = _model.Connection == ConnectionState.Starting;
        StatusRing.IsActive = starting;
        StatusRing.Visibility = starting ? Visibility.Visible : Visibility.Collapsed;
        StatusIcon.Visibility = starting ? Visibility.Collapsed : Visibility.Visible;
        TryAgainButton.Visibility = starting ? Visibility.Collapsed : Visibility.Visible;
        (StatusTitle.Text, StatusBody.Text) = _model.Connection switch
        {
            ConnectionState.Starting => ("Starting the download engine…", ""),
            ConnectionState.OtherAppRunning => ("Another copy of dlwithit is running",
                "Something else is using port 5555 (an older dlwithit, or a dev engine). Quit it, then try again."),
            _ => ("Couldn't start downloads", _model.ConnectionMessage),
        };
    }

    // MARK: - Sidebar

    private string _sidebarShape = "";
    private readonly Dictionary<string, NavigationViewItem> _navItems = [];

    /// <summary>Rebuild the sidebar only when its entries change; otherwise just update counts.</summary>
    private void RefreshSidebar()
    {
        var project = _model.CurrentProject;
        var sources = _model.Sources();
        var shape = $"{project?.Id}|{project?.Name}|{string.Join("|", sources)}";
        if (shape != _sidebarShape)
        {
            _sidebarShape = shape;
            _navItems.Clear();
            Nav.MenuItems.Clear();
            if (project is not null) Add(Collection.ForProject(project.Id), project.Name);
            Add(Collection.Recent);
            Add(Collection.Library);
            Nav.MenuItems.Add(new NavigationViewItemHeader { Content = "Status" });
            Add(Collection.Downloading);
            Add(Collection.Attention);
            if (sources.Count > 0)
            {
                Nav.MenuItems.Add(new NavigationViewItemHeader { Content = "Sources" });
                foreach (var s in sources) Add(Collection.ForSource(s));
            }
            if (!_navItems.ContainsKey(_collection.Key)) _collection = Collection.Recent;
            Nav.SelectedItem = _navItems[_collection.Key];
        }
        foreach (var (key, item) in _navItems)
        {
            if (Collection.FromKey(key) is not { } c) continue;
            var count = _model.Items(c).Count;
            if (item.InfoBadge is { } badge)
            {
                badge.Value = count;
                badge.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        ProjectButtonText.Text = project?.Name ?? "No Project";

        void Add(Collection c, string? title = null)
        {
            var item = new NavigationViewItem
            {
                Content = title ?? c.Title,
                Tag = c.Key,
                InfoBadge = new InfoBadge { Style = (Style)Application.Current.Resources["AttentionValueInfoBadgeStyle"] },
            };
            item.Icon = c.Kind == Collection.Kinds.Source
                ? new FontIcon { Glyph = "", Foreground = TintBrush(c.Source), FontSize = 10 } // filled dot
                : new FontIcon { Glyph = c.Glyph };
            _navItems[c.Key] = item;
            Nav.MenuItems.Add(item);
        }
    }

    private static SolidColorBrush TintBrush(string source)
    {
        var hex = SourceTint.For(source).TrimStart('#');
        return new SolidColorBrush(Windows.UI.Color.FromArgb(255,
            System.Convert.ToByte(hex[..2], 16), System.Convert.ToByte(hex[2..4], 16), System.Convert.ToByte(hex[4..], 16)));
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem { Tag: string key } && Collection.FromKey(key) is { } c && c != _collection)
        {
            _collection = c;
            _selection.Clear();       // fresh selection per collection, like the Mac app
            Refresh();
            FocusContent();
        }
    }

    /// <summary>Starting or switching to a project shows it; closing one goes back to Recent.</summary>
    private void OnCurrentProjectChanged()
    {
        if (_model.CurrentProject is { } p) _collection = Collection.ForProject(p.Id);
        else if (_collection.Kind == Collection.Kinds.Project) _collection = Collection.Recent;
        _sidebarShape = "";
        Refresh();
    }

    // MARK: - Toolbar

    private void RefreshToolbar()
    {
        var gallery = _model.Prefs.ViewMode == ViewMode.Gallery;
        ListToggle.IsChecked = !gallery;
        GalleryToggle.IsChecked = gallery;
        AddLinkButton.IsEnabled = _model.IsConnected;

        if (_model.CurrentProject is { } p)
        {
            SaveToIcon.Glyph = "";        // FolderFill-ish: a project decides where things go
            SaveToText.Text = p.Name;
            ToolTipService.SetToolTip(SaveToButton, $"Saving to the “{p.Name}” project: {p.Folder}");
        }
        else
        {
            SaveToIcon.Glyph = "";
            SaveToText.Text = _model.SaveFolderName;
            ToolTipService.SetToolTip(SaveToButton, _model.Settings?.SavePath ?? "Where downloads are saved");
        }
    }

    private void SetViewMode(ViewMode mode)
    {
        _model.Prefs.ViewMode = mode;
        _model.Prefs.Save();
        ApplyViewMode();
        Refresh();
        RestoreSelection();
        FocusContent();
    }

    private void ApplyViewMode()
    {
        var gallery = _model.Prefs.ViewMode == ViewMode.Gallery;
        ListToggle.IsChecked = !gallery;
        GalleryToggle.IsChecked = gallery;
        FillFitGroup.Visibility = gallery ? Visibility.Visible : Visibility.Collapsed;
        FillToggle.IsChecked = _model.Prefs.GalleryFill;
        FitToggle.IsChecked = !_model.Prefs.GalleryFill;
    }

    private void OnFillToggleClick(object sender, RoutedEventArgs e) => SetGalleryFill(true);
    private void OnFitToggleClick(object sender, RoutedEventArgs e) => SetGalleryFill(false);

    /// <summary>Gallery thumbnails: Fill crops each picture to its tile, Fit shows all of it (the Mac's Fill/Fit switch).</summary>
    private void SetGalleryFill(bool fill)
    {
        _model.Prefs.GalleryFill = fill;
        _model.Prefs.Save();
        ApplyViewMode();
        foreach (var image in FindImages(ItemGallery))
            image.Stretch = fill ? Stretch.UniformToFill : Stretch.Uniform;
    }

    private static IEnumerable<Image> FindImages(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Image { Tag: "card" } image) yield return image;
            foreach (var nested in FindImages(child)) yield return nested;
        }
    }

    private void OnListToggleClick(object sender, RoutedEventArgs e) => SetViewMode(ViewMode.List);
    private void OnGalleryToggleClick(object sender, RoutedEventArgs e) => SetViewMode(ViewMode.Gallery);

    /// <summary>What to sort by, then which way (Finder-style; SortOptions in MainWindow.swift).</summary>
    private void OnSortMenuOpening(object sender, object e)
    {
        SortMenu.Items.Clear();
        foreach (var key in Enum.GetValues<SortKey>())
        {
            var item = new RadioMenuFlyoutItem { Text = key.Title(), GroupName = "key", IsChecked = _model.Prefs.SortKey == key };
            item.Click += (_, _) =>
            {
                if (_model.Prefs.SortKey != key) _model.Prefs.SortAscending = key.DefaultAscending();
                _model.Prefs.SortKey = key;
                SortChanged();
            };
            SortMenu.Items.Add(item);
        }
        SortMenu.Items.Add(new MenuFlyoutSeparator());
        var (up, down) = _model.Prefs.SortKey switch
        {
            SortKey.Date => ("Oldest First", "Newest First"),
            SortKey.Size => ("Smallest First", "Largest First"),
            _ => ("A to Z", "Z to A"),
        };
        foreach (var (label, ascending) in new[] { (up, true), (down, false) })
        {
            var item = new RadioMenuFlyoutItem { Text = label, GroupName = "order", IsChecked = _model.Prefs.SortAscending == ascending };
            item.Click += (_, _) => { _model.Prefs.SortAscending = ascending; SortChanged(); };
            SortMenu.Items.Add(item);
        }
    }

    private void SortChanged()
    {
        _model.Prefs.Save();
        Refresh();
    }

    private void OnSaveToMenuOpening(object sender, object e)
    {
        SaveToMenu.Items.Clear();
        if (_model.CurrentProject is { } p)
        {
            SaveToMenu.Items.Add(new MenuFlyoutItem { Text = $"Saving to the “{p.Name}” project", IsEnabled = false });
            AddItem(SaveToMenu, "Show in Explorer", () => _model.ShowProjectFolder(p));
            SaveToMenu.Items.Add(new MenuFlyoutSeparator());
            AddItem(SaveToMenu, "Close Project", _model.CloseProject);
        }
        else
        {
            AddItem(SaveToMenu, "Show in Explorer", () => _model.ShowSaveFolder());
            AddItem(SaveToMenu, "Choose Folder…", () => _ = _model.ChooseSaveFolderAsync());
            if (_model.Settings?.UseCustomLocation == true)
                AddItem(SaveToMenu, @"Use Downloads\dlwithit", _model.UseDefaultSaveFolder);
        }
    }

    /// <summary>The project switcher's menu (ProjectMenuItems in ProjectViews.swift).</summary>
    private void OnProjectMenuOpening(object sender, object e) => FillProjectMenu(ProjectMenu.Items);

    private void FillProjectMenu(IList<MenuFlyoutItemBase> items)
    {
        items.Clear();
        AddItem(items, "New Project…", () => _ = NewProjectAsync(), "");
        var current = _model.CurrentProject;
        var recent = _model.RecentProjects;
        if (recent.Count > 0)
        {
            items.Add(new MenuFlyoutSeparator());
            items.Add(new MenuFlyoutItem { Text = "Recent Projects", IsEnabled = false });
            foreach (var project in recent)
            {
                var item = new ToggleMenuFlyoutItem { Text = project.Name, IsChecked = current?.Id == project.Id };
                item.Click += (_, _) => { if (current?.Id != project.Id) _model.SwitchProject(project); };
                items.Add(item);
            }
        }
        items.Add(new MenuFlyoutSeparator());
        AddItem(items, "Close Project", _model.CloseProject, enabled: current is not null);
        AddItem(items, "Show in Explorer", () => { if (current is not null) _model.ShowProjectFolder(current); }, enabled: current is not null);
        AddItem(items, "Rename…", () => { if (current is not null) _ = RenameProjectAsync(current); }, enabled: current is not null);
        AddItem(items, "Delete…", () => { if (current is not null) _ = DeleteProjectAsync(current); }, enabled: current is not null);
    }

    /// <summary>The Mac app's File / Edit / View menu items that don't have a toolbar button.</summary>
    private void OnMoreMenuOpening(object sender, object e)
    {
        MoreMenu.Items.Clear();
        AddItem(MoreMenu, "New Project…", () => _ = NewProjectAsync(), enabled: _model.IsConnected, shortcut: "Ctrl+Shift+N");
        AddItem(MoreMenu, "Download Link…", OpenAddLink, enabled: _model.IsConnected, shortcut: "Ctrl+L");
        var recent = new MenuFlyoutSubItem { Text = "Open Recent Project", IsEnabled = _model.RecentProjects.Count > 0 };
        foreach (var project in _model.RecentProjects)
        {
            var item = new MenuFlyoutItem { Text = project.Name, IsEnabled = _model.CurrentProject?.Id != project.Id };
            item.Click += (_, _) => _model.SwitchProject(project);
            recent.Items.Add(item);
        }
        MoreMenu.Items.Add(recent);
        AddItem(MoreMenu, "Close Project", _model.CloseProject, enabled: _model.CurrentProject is not null);
        MoreMenu.Items.Add(new MenuFlyoutSeparator());
        AddItem(MoreMenu, "Clear Recent", _model.ClearFinished, enabled: _model.HasFinishedInList, shortcut: "Ctrl+K");
        AddItem(MoreMenu, "Select All", SelectAll, shortcut: "Ctrl+A");
        MoreMenu.Items.Add(new MenuFlyoutSeparator());
        AddItem(MoreMenu, "Settings", _app.ShowSettings, shortcut: "Ctrl+,");
        AddItem(MoreMenu, "Quit dlwithit", _app.Quit);
    }

    private static void AddItem(MenuFlyout menu, string text, Action action, string? glyph = null, bool enabled = true,
                                string? shortcut = null) =>
        AddItem(menu.Items, text, action, glyph, enabled, shortcut);

    private static void AddItem(IList<MenuFlyoutItemBase> items, string text, Action action, string? glyph = null,
                                bool enabled = true, string? shortcut = null)
    {
        // The shortcut text sits right-aligned in the menu; the page's own accelerators do the work.
        var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
        if (shortcut is not null) item.KeyboardAcceleratorTextOverride = shortcut;
        if (glyph is not null) item.Icon = new FontIcon { Glyph = glyph };
        item.Click += (_, _) => action();
        items.Add(item);
    }

    // MARK: - Quick settings (S2)

    private bool _fillingQuickSettings;

    private void OnQuickSettingsOpening(object sender, object e)
    {
        var s = _model.Settings;
        _fillingQuickSettings = true;
        QsConvert.IsOn = s?.EncodeVp9 ?? false;
        QsKeepOriginal.IsOn = s?.KeepOriginal ?? false;
        QsKeepOriginal.IsEnabled = s?.EncodeVp9 == true;
        QsOrganize.IsOn = s?.OrganizeByPlatform ?? false;
        QsMetadata.SelectedIndex = (int)(s?.MetadataOption ?? MetadataOption.None);
        foreach (var c in new Control[] { QsConvert, QsOrganize, QsMetadata }) c.IsEnabled = s is not null;
        _fillingQuickSettings = false;
    }

    private void OnQsToggled(object sender, RoutedEventArgs e)
    {
        if (_fillingQuickSettings || sender is not ToggleSwitch t) return;
        var key = t == QsConvert ? "encode_vp9" : t == QsKeepOriginal ? "keep_original" : "organize_by_platform";
        _model.UpdateSettings((key, t.IsOn));
        if (t == QsConvert) QsKeepOriginal.IsEnabled = t.IsOn;
    }

    private void OnQsMetadataChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_fillingQuickSettings || QsMetadata.SelectedIndex < 0) return;
        _model.UpdateSettings(("metadata_option", ((MetadataOption)QsMetadata.SelectedIndex).WireName()));
    }

    private void OnAllSettingsClick(object sender, RoutedEventArgs e)
    {
        QuickSettingsFlyout.Hide();
        _app.ShowSettings();
    }

    // MARK: - Download a link

    private void OpenAddLink()
    {
        if (!_model.IsConnected) return;
        AddLinkFlyout.ShowAt(AddLinkButton);
    }

    private void OnAddLinkOpened(object sender, object e)
    {
        LinkBox.Text = "";
        LinkBox.Focus(FocusState.Programmatic);
    }

    private void OnLinkBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter) { SubmitLink(); e.Handled = true; }
    }

    private void OnAddLinkSubmit(object sender, RoutedEventArgs e) => SubmitLink();
    private void OnAddLinkCancel(object sender, RoutedEventArgs e) => AddLinkFlyout.Hide();

    private void SubmitLink()
    {
        var link = LinkBox.Text.Trim();
        if (link.Length == 0) return;
        AddLinkFlyout.Hide();
        _model.AddLink(link);
    }

    /// <summary>Ctrl+V anywhere outside a text field downloads the copied link.</summary>
    private async void OnPasteInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (FocusManager.GetFocusedElement(XamlRoot) is TextBox or PasswordBox or AutoSuggestBox) return;
        args.Handled = true;
        var content = Clipboard.GetContent();
        if (!content.Contains(StandardDataFormats.Text)) return;
        if (AppViewModel.LinkFrom(await content.GetTextAsync()) is { } link) _model.AddLink(link);
    }

    // MARK: - Keyboard

    private void OnAddLinkInvoked(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { a.Handled = true; OpenAddLink(); }
    private void OnNewProjectInvoked(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { a.Handled = true; _ = NewProjectAsync(); }
    private void OnClearInvoked(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { a.Handled = true; _model.ClearFinished(); }
    private void OnListViewInvoked(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { a.Handled = true; SetViewMode(ViewMode.List); }
    private void OnGalleryViewInvoked(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs a) { a.Handled = true; SetViewMode(ViewMode.Gallery); }

    private void OnPagePreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        // Ctrl+, opens Settings, as in most Windows apps that copy the Mac shortcut.
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        if (ctrl && (int)e.Key == 188)
        {
            e.Handled = true;
            _app.ShowSettings();
        }
    }

    private void OnItemsKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var items = SelectedItems();
        switch (e.Key)
        {
            case VirtualKey.Enter:
                foreach (var i in items) _model.Open(i);
                e.Handled = items.Count > 0;
                break;
            case VirtualKey.Space:
                // No Quick Look on Windows: Space opens the file, like Enter.
                foreach (var i in items.Take(1)) _model.Open(i);
                e.Handled = items.Count > 0;
                break;
            case VirtualKey.Delete:
                foreach (var i in items.Where(i => !i.IsActive)) _model.Remove(i);
                e.Handled = items.Count > 0;
                break;
            case VirtualKey.Escape:
                ClearSelection();
                e.Handled = true;
                break;
        }
    }

    // MARK: - Selection

    private ListViewBase CurrentView => _model.Prefs.ViewMode == ViewMode.Gallery ? ItemGallery : ItemList;

    private List<DisplayItem> SelectedItems() =>
        CurrentView.SelectedItems.OfType<ItemViewModel>().Select(vm => vm.Item).ToList();

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingSelection || sender != CurrentView) return;
        foreach (var vm in e.RemovedItems.OfType<ItemViewModel>()) _selection.Remove(vm.Id);
        foreach (var vm in e.AddedItems.OfType<ItemViewModel>()) _selection.Add(vm.Id);
    }

    /// <summary>Switching List ↔ Gallery keeps what's selected.</summary>
    private void RestoreSelection()
    {
        _syncingSelection = true;
        var view = CurrentView;
        view.SelectedItems.Clear();
        foreach (var vm in _model.Groups.SelectMany(g => g).Where(vm => _selection.Contains(vm.Id)))
            view.SelectedItems.Add(vm);
        _syncingSelection = false;
    }

    private void SelectAll()
    {
        CurrentView.SelectAll();
        FocusContent();
    }

    private void ClearSelection()
    {
        CurrentView.SelectedItems.Clear();
        _selection.Clear();
    }

    /// <summary>Like Finder: picking a sidebar entry or a view puts the keyboard in the content.</summary>
    private void FocusContent() => DispatcherQueue.TryEnqueue(() => CurrentView.Focus(FocusState.Programmatic));

    private void OnItemDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is ItemViewModel vm) _model.Open(vm.Item);
    }

    private void OnCardImageLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is Image image)
            image.Stretch = _model.Prefs.GalleryFill ? Stretch.UniformToFill : Stretch.Uniform;
    }

    // MARK: - Row buttons

    private static DisplayItem? ItemOf(object sender) => ((sender as FrameworkElement)?.DataContext as ItemViewModel)?.Item;

    private void OnConvertClick(object sender, RoutedEventArgs e) { if (ItemOf(sender) is { } i) _model.Convert(i); }
    private void OnRetryClick(object sender, RoutedEventArgs e) { if (ItemOf(sender) is { } i) _model.Retry(i); }
    private void OnCancelClick(object sender, RoutedEventArgs e) { if (ItemOf(sender) is { } i) _model.Cancel(i); }
    private void OnRevealClick(object sender, RoutedEventArgs e) { if (ItemOf(sender) is { } i) _model.Reveal(i); }
    private void OnErrorDetailsClick(object sender, RoutedEventArgs e) { if (ItemOf(sender) is { } i) _ = _dialogs.ErrorDetailsAsync(i, _model); }
    private void OnClearClick(object sender, RoutedEventArgs e) => _model.ClearFinished();
    private void OnRemoveMissingClick(object sender, RoutedEventArgs e) => _ = ConfirmRemoveMissingAsync();
    private void OnTryAgainClick(object sender, RoutedEventArgs e) => _model.RetryConnection();

    // MARK: - Context menu (DownloadContextMenu + SelectionMenu)

    private void OnItemsContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        var view = (ListViewBase)sender;
        // Right-clicking an item that isn't selected selects it first (as in Finder and Explorer).
        if ((args.OriginalSource as FrameworkElement)?.DataContext is ItemViewModel clicked && !view.SelectedItems.Contains(clicked))
        {
            view.SelectedItems.Clear();
            view.SelectedItems.Add(clicked);
        }
        var items = SelectedItems();
        if (items.Count == 0) return;
        var menu = items.Count == 1 ? SingleMenu(items[0]) : SelectionMenu(items);
        if (args.TryGetPosition(view, out var point)) menu.ShowAt(view, point);
        else menu.ShowAt(args.OriginalSource as FrameworkElement ?? view);
        args.Handled = true;
    }

    private MenuFlyout SingleMenu(DisplayItem item)
    {
        var menu = new MenuFlyout();
        if (item.FileExists)
        {
            AddItem(menu, "Open", () => _model.Open(item));
            AddItem(menu, "Show in Explorer", () => _model.Reveal(item));
        }
        if (item.IsMissing) AddItem(menu, "Locate…", () => _ = _model.LocateAsync(item));
        if (item.CanConvert) AddItem(menu, "Convert to MP4", () => _model.Convert(item));
        if (item.Url is not null) AddItem(menu, "Copy Original Link", () => _model.CopyLink(item));
        if (item.CanRetry) AddItem(menu, "Retry", () => _model.Retry(item));
        if (item.IsFailed && item.Origin == DisplayItem.Origins.Job)
            AddItem(menu, "Error Details…", () => _ = _dialogs.ErrorDetailsAsync(item, _model));
        menu.Items.Add(new MenuFlyoutSeparator());
        if (item.IsActive) AddItem(menu, "Cancel Download", () => _model.Cancel(item));
        else if (item.Origin == DisplayItem.Origins.Library) AddItem(menu, "Remove from Library", () => _model.Remove(item));
        else AddItem(menu, "Remove from List", () => _model.Remove(item));
        return menu;
    }

    private MenuFlyout SelectionMenu(List<DisplayItem> items)
    {
        var menu = new MenuFlyout();
        var onDisk = items.Where(i => i.FileExists).ToList();
        var active = items.Where(i => i.IsActive).ToList();
        var finished = items.Where(i => !i.IsActive).ToList();
        if (onDisk.Count > 0)
        {
            AddItem(menu, $"Open {onDisk.Count} Items", () => onDisk.ForEach(_model.Open));
            AddItem(menu, $"Show {onDisk.Count} in Explorer", () => onDisk.ForEach(_model.Reveal));
        }
        if (active.Count > 0) AddItem(menu, $"Cancel {active.Count} Downloads", () => active.ForEach(_model.Cancel));
        if (finished.Count > 0)
        {
            var label = finished[0].Origin == DisplayItem.Origins.Library
                ? $"Remove {finished.Count} from Library" : $"Remove {finished.Count} from List";
            AddItem(menu, label, () => finished.ForEach(_model.Remove));
        }
        return menu;
    }

    // MARK: - Dialogs

    private async Task NewProjectAsync()
    {
        if (!_model.IsConnected) return;
        _app.ShowMainWindow();
        await _dialogs.ProjectNameAsync(new ProjectNameViewModel(_model));
    }

    private Task RenameProjectAsync(Project project) =>
        _dialogs.ProjectNameAsync(new ProjectNameViewModel(_model, project));

    private async Task DeleteProjectAsync(Project project)
    {
        var ok = await _dialogs.ConfirmAsync(
            $"Delete the project “{project.Name}”?",
            "dlwithit forgets the project. Its folder and files stay where they are on disk, and its downloads stay in Library.",
            "Delete Project");
        if (ok) _model.DeleteProject(project);
    }

    private async Task ConfirmRemoveMissingAsync()
    {
        var missing = _model.Items(_collection).Count(i => i.IsMissing);
        if (missing == 0) return;
        var ok = await _dialogs.ConfirmAsync(
            $"Remove {missing} missing {(missing == 1 ? "item" : "items")} from the Library?",
            "Their files were moved off this disk or deleted, so dlwithit can't find them. Nothing on disk changes. To keep one, right-click it and choose Locate….",
            "Remove");
        if (ok) _model.RemoveMissing();
    }

    /// <summary>Open the picker for the first waiting pick; keep it current while it's open.</summary>
    private void OnPicksChanged()
    {
        if (XamlRoot is null) return;        // not on screen yet; Loaded calls this again
        if (_picker is not null)
        {
            if (_model.LatestPick(_picker.ViewModel.PickId) is { } latest) _picker.ViewModel.Update(latest);
            else _picker.Hide();             // closed elsewhere (another window, or the engine)
            return;
        }
        if (_model.FirstPick is { } pick) _ = ShowPickerAsync(pick);
    }

    private async Task ShowPickerAsync(Pick pick)
    {
        _picker = new PickerDialog(new PickerViewModel(pick));
        var result = await _dialogs.ShowAsync(_picker);
        var vm = _picker.ViewModel;
        _picker = null;
        if (_model.LatestPick(vm.PickId) is { } still)
        {
            if (result == ContentDialogResult.Primary) _model.Resolve(still, vm.SelectedIndices());
            else _model.Dismiss(still);
        }
        OnPicksChanged();                    // the next page waiting, if any
    }

}

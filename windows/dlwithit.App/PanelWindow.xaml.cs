using System.Collections.ObjectModel;
using Dlwithit.Core.ViewModels;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Dlwithit.App;

/// <summary>
/// A borderless window above the notification area that hides when it loses focus,
/// the Windows stand-in for the Mac app's menu bar panel.
/// </summary>
public sealed partial class PanelWindow : Window
{
    private const int WidthDip = 360, HeightDip = 460;
    private readonly App _app;
    private readonly AppViewModel _model;
    private readonly ObservableCollection<ItemViewModel> _active = [];
    private readonly ObservableCollection<ItemViewModel> _finished = [];

    public PanelWindow(App app)
    {
        _app = app;
        _model = app.Model;
        InitializeComponent();

        if (DesktopAcrylicController.IsSupported()) SystemBackdrop = new DesktopAcrylicBackdrop();
        else Root.Background = (Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"];

        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
            p.IsResizable = false;
            p.IsMaximizable = false;
            p.IsMinimizable = false;
            p.IsAlwaysOnTop = true;
        }
        AppWindow.IsShownInSwitchers = false;
        // Esc closes the panel, like a menu.
        Root.KeyDown += (_, e) => { if (e.Key == Windows.System.VirtualKey.Escape) { e.Handled = true; Hide(); } };
        ActiveList.ItemsSource = _active;
        FinishedList.ItemsSource = _finished;

        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated) Hide();
        };
        _model.ContentChanged += () => { if (AppWindow.IsVisible) Refresh(); };
    }

    public void Toggle()
    {
        if (AppWindow.IsVisible) Hide();
        else ShowNearTray();
    }

    public void Hide() => AppWindow.Hide();

    /// <summary>Bottom-right of the work area of the display the pointer is on (where the taskbar icons are).</summary>
    private void ShowNearTray()
    {
        Refresh();
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var scale = GetDpiForWindow(hwnd) / 96.0;
        var w = (int)(WidthDip * scale);
        var h = (int)(HeightDip * scale);
        GetCursorPos(out var cursor);
        var area = DisplayArea.GetFromPoint(new Windows.Graphics.PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Primary).WorkArea;
        var margin = (int)(12 * scale);
        AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            area.X + area.Width - w - margin, area.Y + area.Height - h - margin, w, h));
        AppWindow.Show();
        Activate();
        // The tray click lets this process take the foreground; without it the panel
        // can show without focus and then never hears that you clicked elsewhere.
        SetForegroundWindow(hwnd);
    }

    private void Refresh()
    {
        StatusText.Text = _model.StatusLine;
        var (active, finished) = _model.PanelItems();
        CollectionSync.Sync(_active, active);
        CollectionSync.Sync(_finished, finished);
        ActiveHeader.Visibility = active.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        FinishedHeader.Visibility = finished.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var picks = _model.Picks.Count;
        PicksLink.Visibility = picks > 0 ? Visibility.Visible : Visibility.Collapsed;
        PicksLink.Content = picks == 1 ? "Choose videos to download…" : $"{picks} pages waiting for you to choose videos…";

        string? message = null;
        if (!_model.IsConnected)
            message = _model.Connection == ConnectionState.Starting ? "Starting…" : "Not connected — open the window for details.";
        else if (active.Count == 0 && finished.Count == 0)
            message = "Right-click a video or image in your browser and choose dlwithit.";
        MessageText.Text = message ?? "";
        MessageText.Visibility = message is null ? Visibility.Collapsed : Visibility.Visible;

        SavingText.Text = _model.SavingToLine;
        SavingAction.Content = _model.CurrentProject is null ? "Change" : "Show";
    }

    private static DisplayItem? ItemOf(object sender) => ((sender as FrameworkElement)?.DataContext as ItemViewModel)?.Item;

    private void OnConvertClick(object sender, RoutedEventArgs e) { if (ItemOf(sender) is { } i) _model.Convert(i); }
    private void OnCancelClick(object sender, RoutedEventArgs e) { if (ItemOf(sender) is { } i) _model.Cancel(i); }
    private void OnRevealClick(object sender, RoutedEventArgs e) { if (ItemOf(sender) is { } i) _model.Reveal(i); }
    private void OnClearClick(object sender, RoutedEventArgs e) => _model.ClearFinished();

    private void OnOpenWindowClick(object sender, RoutedEventArgs e)
    {
        Hide();
        _app.ShowMainWindow();
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        Hide();
        _app.ShowSettings();
    }

    private void OnSavingActionClick(object sender, RoutedEventArgs e)
    {
        if (_model.CurrentProject is { } p) _model.ShowProjectFolder(p);
        else
        {
            Hide();       // the folder picker would otherwise hide behind an always-on-top panel
            _ = _model.ChooseSaveFolderAsync();
        }
    }

    private struct POINT { public int X, Y; }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hwnd);
}

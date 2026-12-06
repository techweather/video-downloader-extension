using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Dlwithit.App;

/// <summary>
/// The main window (direction A: toolbar + list, with a List | Gallery switch).
/// Mica on Windows 11, a plain solid background on Windows 10. Closing it keeps
/// dlwithit running in the notification area, like the Mac app's menu bar.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly App _app;
    public MainPage Page { get; }

    public MainWindow(App app)
    {
        _app = app;
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        ApplyBackdrop();

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "dlwithit.ico"));
        if (!RestoreBounds()) AppWindow.Resize(new Windows.Graphics.SizeInt32(Scale(860), Scale(580)));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = Scale(620);
            presenter.PreferredMinimumHeight = Scale(420);
        }
        AppWindow.Closing += OnClosing;

        Page = new MainPage(app.Model, app);
        ContentFrame.Content = Page;
        Page.TitleChanged += title => { TitleText.Text = title; Title = title; };
    }

    public nint Hwnd => WinRT.Interop.WindowNative.GetWindowHandle(this);

    /// <summary>Is this the window the user is in? (Notifications only show when it isn't.)</summary>
    public bool IsForeground => AppWindow.IsVisible && GetForegroundWindow() == Hwnd;

    public void ShowAndActivate(bool bringToFront = false)
    {
        AppWindow.Show();
        if (_maximizeOnFirstShow)
        {
            _maximizeOnFirstShow = false;
            if (_app.Model.Prefs.WindowMaximized && AppWindow.Presenter is OverlappedPresenter op) op.Maximize();
        }
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        Activate();
        if (bringToFront) BringToFront();
        else SetForegroundWindow(Hwnd);
    }

    // Windows only lets the app you're in hand over the front; a background app asking
    // just flashes its taskbar button. Joining the front window's input for a moment
    // lifts that, so the picker can come forward while you're in the browser.
    private void BringToFront()
    {
        var fg = GetForegroundWindow();
        if (fg == Hwnd) return;
        uint fgThread = GetWindowThreadProcessId(fg, out _);
        uint me = GetCurrentThreadId();
        bool attached = fgThread != 0 && fgThread != me && AttachThreadInput(me, fgThread, true);
        try
        {
            BringWindowToTop(Hwnd);
            SetForegroundWindow(Hwnd);
        }
        finally
        {
            if (attached) AttachThreadInput(me, fgThread, false);
        }
    }

    /// <summary>Reopen where it was last, like the Mac window, if that spot is still on a screen.</summary>
    private bool RestoreBounds()
    {
        if (_app.Model.Prefs.WindowBounds is not [var x, var y, var w, var h] || w < 200 || h < 150) return false;
        var rect = new Windows.Graphics.RectInt32(x, y, w, h);
        var area = DisplayArea.GetFromRect(rect, DisplayAreaFallback.None);
        if (area is null) return false;   // that monitor is gone
        AppWindow.MoveAndResize(rect);
        return true;
    }

    private bool _maximizeOnFirstShow = true;

    /// <summary>Note the window's place for next time (called on close and quit).</summary>
    public void RememberBounds()
    {
        if (AppWindow.Presenter is not OverlappedPresenter p || p.State == OverlappedPresenterState.Minimized) return;
        _app.Model.Prefs.WindowMaximized = p.State == OverlappedPresenterState.Maximized;
        if (p.State == OverlappedPresenterState.Restored)
        {
            var pos = AppWindow.Position; var size = AppWindow.Size;
            _app.Model.Prefs.WindowBounds = [pos.X, pos.Y, size.Width, size.Height];
        }
    }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        RememberBounds();
        _app.Model.Prefs.Save();
        if (_app.KeepsRunningWhenClosed)
        {
            // Keep running in the notification area; Quit lives in its menu.
            args.Cancel = true;
            sender.Hide();
        }
        else
        {
            _app.Quit();
        }
    }

    /// <summary>Mica where Windows supports it (11); otherwise the theme's solid page background.</summary>
    private void ApplyBackdrop()
    {
        if (MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
        }
        else
        {
            Root.Background = (Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"];
        }
    }

    private int Scale(int px) => (int)Math.Round(px * (GetDpiForWindow(Hwnd) / 96.0));

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool attach);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool BringWindowToTop(nint hwnd);
}

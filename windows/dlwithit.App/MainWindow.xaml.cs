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
        AppWindow.Resize(new Windows.Graphics.SizeInt32(Scale(860), Scale(580)));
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

    public void ShowAndActivate()
    {
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        Activate();
        SetForegroundWindow(Hwnd);
    }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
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
}

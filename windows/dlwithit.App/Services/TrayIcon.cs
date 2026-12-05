using Dlwithit.Core.ViewModels;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
using Windows.UI.ViewManagement;

namespace Dlwithit.App.Services;

/// <summary>
/// The notification-area icon (the Mac app's menu bar icon, direction B): left click
/// opens the small panel, right click offers Open and Quit. The glyph is white on a
/// dark taskbar and black on a light one, and follows Windows theme changes.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    private readonly TaskbarIcon _icon;
    private readonly UISettings _ui = new();
    private System.Drawing.Icon? _current;

    public TrayIcon(Action togglePanel, Action openWindow, Action quit)
    {
        var menu = new MenuFlyout();
        // The native popup menu runs each item's Command; Click never fires there.
        var open = new MenuFlyoutItem { Text = "Open dlwithit", Command = new RelayCommand(openWindow) };
        var exit = new MenuFlyoutItem { Text = "Quit dlwithit", Command = new RelayCommand(quit) };
        menu.Items.Add(open);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(exit);

        _icon = new TaskbarIcon
        {
            ToolTipText = "dlwithit",
            ContextFlyout = menu,
            // A native Win32 menu: the most reliable kind from the notification area.
            ContextMenuMode = ContextMenuMode.PopupMenu,
            NoLeftClickDelay = true,
            LeftClickCommand = new RelayCommand(togglePanel),
        };
        ApplyTheme();
        _icon.ForceCreate();       // created in code, not in a XAML tree

        var dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _ui.ColorValuesChanged += (_, _) => dispatcher.TryEnqueue(ApplyTheme);
    }

    public string ToolTip { set => _icon.ToolTipText = value; }

    /// <summary>White glyph for a dark taskbar, black for a light one.</summary>
    private void ApplyTheme()
    {
        var name = TaskbarIsLight() ? "TrayLight.ico" : "TrayDark.ico";
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", name);
        if (!File.Exists(path)) return;
        var previous = _current;
        _current = new System.Drawing.Icon(path);
        _icon.Icon = _current;
        previous?.Dispose();
    }

    private static bool TaskbarIsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int light && light == 1;
    }

    public void Dispose()
    {
        _icon.Dispose();
        _current?.Dispose();
    }
}

using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppLifecycle;

namespace Dlwithit.App;

/// <summary>
/// Our own Main (DISABLE_XAML_GENERATED_MAIN) so only one dlwithit runs: a second
/// launch (Start menu, the extension's dlwithit://wake link, a notification click)
/// hands its activation to the first one and exits.
/// </summary>
public static class Program
{
    private const string InstanceKey = "dlwithit-main";

    [STAThread]
    private static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        var current = AppInstance.FindOrRegisterForKey(InstanceKey);
        if (!current.IsCurrent)
        {
            var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            // Redirect off the UI (STA) thread; waiting on it here is safe because
            // no XAML has started yet.
            Task.Run(() => current.RedirectActivationToAsync(activation).AsTask()).Wait();
            return 0;
        }
        current.Activated += (_, e) => App.Instance?.OnRedirectedActivation(e);

        Microsoft.UI.Xaml.Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
        return 0;
    }
}

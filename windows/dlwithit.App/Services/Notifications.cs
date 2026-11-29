using Dlwithit.Core.Models;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace Dlwithit.App.Services;

/// <summary>"Downloaded" / "Download failed" toasts. Clicking one brings the window forward.</summary>
public sealed class Notifications : IDisposable
{
    private bool _registered;

    public event Action? Clicked;

    public void Register()
    {
        try
        {
            AppNotificationManager.Default.NotificationInvoked += (_, _) => Clicked?.Invoke();
            // Unpackaged apps can register directly (Windows App SDK 1.3+).
            AppNotificationManager.Default.Register();
            _registered = true;
        }
        catch (Exception)
        {
            // Notifications are a nicety; never block startup on them.
        }
    }

    /// <summary>Port of AppDelegate.notify in DlwithitApp.swift: done or failed only.</summary>
    public void JobFinished(Job job)
    {
        if (!_registered || job.State is not (JobState.Done or JobState.Failed)) return;
        var done = job.State == JobState.Done;
        var notification = new AppNotificationBuilder()
            .AddText(done ? "Downloaded" : "Download failed")
            .AddText(done ? job.Title : $"{job.Title} — {job.Error ?? "something went wrong"}")
            .BuildNotification();
        notification.Tag = job.Id.Length <= 64 ? job.Id : job.Id[..64];
        try { AppNotificationManager.Default.Show(notification); } catch (Exception) { }
    }

    public void Dispose()
    {
        if (_registered)
        {
            try { AppNotificationManager.Default.Unregister(); } catch (Exception) { }
            _registered = false;
        }
    }
}

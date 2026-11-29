using Dlwithit.App.Services;
using Dlwithit.Core.Models;
using Dlwithit.Core.ViewModels;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Dlwithit.App;

/// <summary>
/// The full Settings window. Download settings go to the engine (PATCH /app/settings),
/// so the extension and app always agree; app-only ones live in app-prefs.json.
/// </summary>
public sealed partial class SettingsWindow : Window
{
    private readonly App _app;
    private readonly AppViewModel _model;
    private bool _filling;

    public SettingsWindow(App app)
    {
        _app = app;
        _model = app.Model;
        InitializeComponent();
        if (MicaController.IsSupported()) SystemBackdrop = new MicaBackdrop();
        else Root.Background = (Brush)Application.Current.Resources["ApplicationPageBackgroundThemeBrush"];
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "dlwithit.ico"));
        AppWindow.Resize(new Windows.Graphics.SizeInt32(560, 760));

        _model.PropertyChanged += OnModelChanged;
        Closed += (_, _) => _model.PropertyChanged -= OnModelChanged;
        Fill();
    }

    private void OnModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) =>
        DispatcherQueue.TryEnqueue(Fill);

    private void Fill()
    {
        _filling = true;
        var s = _model.Settings;
        SaveToButton.Content = _model.BaseSaveFolderName;
        Organize.IsOn = s?.OrganizeByPlatform ?? false;
        Metadata.SelectedIndex = (int)(s?.MetadataOption ?? MetadataOption.None);
        Convert.IsOn = s?.EncodeVp9 ?? false;
        KeepOriginal.IsOn = s?.KeepOriginal ?? false;
        KeepOriginal.IsEnabled = s?.EncodeVp9 == true;
        foreach (var c in new Control[] { SaveToButton, Organize, Metadata, Convert }) c.IsEnabled = s is not null;

        ShowInTray.IsOn = _model.Prefs.ShowInTray;
        OpenAtLogin.IsOn = StartupRegistration.IsEnabled;
        Notify.IsOn = _model.Prefs.NotifyWhenDone;

        AppVersionText.Text = $"dlwithit {_model.EngineVersion}";
        AppUpdateText.Text = _model.AppUpdateLine;
        EngineText.Text = _model.EngineLine;
        var checking = _model.CheckingForUpdates;
        var available = _model.UpdateInfo is { AppUpdateAvailable: true };
        UpdateRing.IsActive = checking;
        UpdateRing.Visibility = checking ? Visibility.Visible : Visibility.Collapsed;
        GetUpdateLink.Visibility = !checking && available ? Visibility.Visible : Visibility.Collapsed;
        GetUpdateLink.Content = $"Get {_model.UpdateInfo?.LatestAppVersion}";
        CheckNowButton.Visibility = !checking && !available ? Visibility.Visible : Visibility.Collapsed;
        CheckNowButton.IsEnabled = _model.IsConnected;
        _filling = false;
    }

    private void OnEngineToggle(object sender, RoutedEventArgs e)
    {
        if (_filling || sender is not ToggleSwitch t) return;
        var key = t == Convert ? "encode_vp9" : t == KeepOriginal ? "keep_original" : "organize_by_platform";
        _model.UpdateSettings((key, t.IsOn));
    }

    private void OnMetadataChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filling || Metadata.SelectedIndex < 0) return;
        _model.UpdateSettings(("metadata_option", ((MetadataOption)Metadata.SelectedIndex).WireName()));
    }

    private void OnAppToggle(object sender, RoutedEventArgs e)
    {
        if (_filling) return;
        if (sender == ShowInTray)
        {
            _model.Prefs.ShowInTray = ShowInTray.IsOn;
            _app.SetTrayVisible(ShowInTray.IsOn);
        }
        else if (sender == Notify)
        {
            _model.Prefs.NotifyWhenDone = Notify.IsOn;
        }
        else if (sender == OpenAtLogin)
        {
            var error = StartupRegistration.Set(OpenAtLogin.IsOn);
            LoginError.Text = error ?? "";
            LoginError.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
            _filling = true;
            OpenAtLogin.IsOn = StartupRegistration.IsEnabled;
            _filling = false;
        }
        _model.Prefs.Save();
    }

    private void OnSaveToMenuOpening(object sender, object e)
    {
        SaveToMenu.Items.Clear();
        Add("Show in Explorer", () => _model.ShowSaveFolder(baseFolder: true));
        Add("Choose Folder…", () => _ = _model.ChooseSaveFolderAsync());
        if (_model.Settings?.UseCustomLocation == true) Add(@"Use Downloads\dlwithit", _model.UseDefaultSaveFolder);

        void Add(string text, Action action)
        {
            var item = new MenuFlyoutItem { Text = text };
            item.Click += (_, _) => action();
            SaveToMenu.Items.Add(item);
        }
    }

    private void OnCheckNowClick(object sender, RoutedEventArgs e) => _ = _model.CheckForUpdatesAsync();
    private void OnGetUpdateClick(object sender, RoutedEventArgs e) => _model.OpenReleasePage();
}

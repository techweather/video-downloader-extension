using Dlwithit.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace Dlwithit.App;

/// <summary>
/// ContentDialogs for one window. WinUI allows only one open dialog per window, so
/// they queue here instead of throwing. The small ones are built in code.
/// </summary>
public sealed class Dialogs(FrameworkElement host, IPlatform platform)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        await _gate.WaitAsync();
        try
        {
            dialog.XamlRoot = host.XamlRoot;
            dialog.Style ??= (Style)Application.Current.Resources["DefaultContentDialogStyle"];
            return await dialog.ShowAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task AlertAsync(string title, string message) =>
        ShowAsync(new ContentDialog { Title = title, Content = Wrap(message), CloseButtonText = "OK" });

    /// <summary>A yes/no question whose yes is destructive (Delete, Remove).</summary>
    public async Task<bool> ConfirmAsync(string title, string message, string action)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = Wrap(message),
            PrimaryButtonText = action,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        return await ShowAsync(dialog) == ContentDialogResult.Primary;
    }

    /// <summary>Error details with Copy and Send Report. Port of ErrorDetailsSheet.swift.</summary>
    public async Task ErrorDetailsAsync(DisplayItem item, AppViewModel model)
    {
        var vm = new ErrorDetailsViewModel(item, model);
        var details = new TextBox
        {
            // AcceptsReturn before Text: a single-line TextBox keeps only the first line.
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            IsReadOnly = true,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 12,
            Height = 220,
            Text = vm.Details,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(details, ScrollBarVisibility.Auto);
        var failed = new TextBlock
        {
            Text = "Couldn't send — try copying instead.",
            Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
            Visibility = Visibility.Collapsed,
        };
        var body = new StackPanel { Spacing = 12, Width = 500 };
        body.Children.Add(new TextBlock { Text = vm.Summary, Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"], TextWrapping = TextWrapping.Wrap });
        body.Children.Add(details);
        body.Children.Add(new TextBlock { Text = ErrorDetailsViewModel.Privacy, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"] });
        body.Children.Add(failed);

        var dialog = new ContentDialog
        {
            Title = vm.Heading,
            Content = body,
            PrimaryButtonText = vm.SendLabel,
            SecondaryButtonText = vm.CopyLabel,
            CloseButtonText = "Close",
            // No Enter shortcut for Send: sending shares data, so it takes a deliberate click.
            DefaultButton = ContentDialogButton.Close,
        };
        dialog.SecondaryButtonClick += (_, args) =>
        {
            args.Cancel = true;              // stay open after copying
            var package = new DataPackage();
            package.SetText(vm.Details);
            Clipboard.SetContent(package);
            vm.MarkCopied();
            dialog.SecondaryButtonText = vm.CopyLabel;
        };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            dialog.PrimaryButtonText = "Sending…";
            dialog.IsPrimaryButtonEnabled = false;
            var ok = await vm.SendAsync();
            dialog.PrimaryButtonText = vm.SendLabel;
            dialog.IsPrimaryButtonEnabled = true;
            failed.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
            args.Cancel = !ok;               // close only when it went
            deferral.Complete();
        };
        await ShowAsync(dialog);
    }

    /// <summary>New Project / Rename Project. Port of ProjectNameSheet.</summary>
    public async Task ProjectNameAsync(ProjectNameViewModel vm)
    {
        var name = new TextBox { PlaceholderText = "Project name", Text = vm.Name };
        name.TextChanged += (_, _) => vm.Name = name.Text;
        var error = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.Resources["SystemFillColorCriticalBrush"],
            Visibility = Visibility.Collapsed,
        };
        var body = new StackPanel { Spacing = 12, Width = 360 };
        body.Children.Add(new TextBlock { Text = vm.Explanation, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"] });
        body.Children.Add(name);

        if (vm.IsCreate)
        {
            // "Save in:" — the save folder, or any folder the user picks.
            var location = new DropDownButton { Content = vm.LocationName };
            var menu = new MenuFlyout();
            var inSaveFolder = new MenuFlyoutItem { Text = "The save folder" };
            inSaveFolder.Click += (_, _) => { vm.Location = null; location.Content = vm.LocationName; };
            var other = new MenuFlyoutItem { Text = "Other…" };
            other.Click += async (_, _) =>
            {
                if (await platform.PickFolderAsync("Choose where the project's folder goes", vm.Location) is { } folder)
                {
                    vm.Location = folder;
                    location.Content = vm.LocationName;
                }
            };
            menu.Items.Add(inSaveFolder);
            menu.Items.Add(new MenuFlyoutSeparator());
            menu.Items.Add(other);
            location.Flyout = menu;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            row.Children.Add(new TextBlock { Text = "Save in:", VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(location);
            body.Children.Add(row);
        }
        body.Children.Add(error);

        var dialog = new ContentDialog
        {
            Title = vm.Heading,
            Content = body,
            PrimaryButtonText = vm.PrimaryLabel,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = vm.CanSubmit,
        };
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProjectNameViewModel.CanSubmit)) dialog.IsPrimaryButtonEnabled = vm.CanSubmit;
            if (e.PropertyName == nameof(ProjectNameViewModel.Error))
            {
                error.Text = vm.Error ?? "";
                error.Visibility = vm.HasError ? Visibility.Visible : Visibility.Collapsed;
            }
        };
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            args.Cancel = !await vm.SubmitAsync();   // stay open on a refused name
            deferral.Complete();
        };
        dialog.Opened += (_, _) => { name.Focus(FocusState.Programmatic); name.SelectAll(); };
        await ShowAsync(dialog);
    }

    private static TextBlock Wrap(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
}

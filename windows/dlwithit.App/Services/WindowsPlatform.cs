using System.Diagnostics;
using Dlwithit.Core.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;

namespace Dlwithit.App.Services;

/// <summary>IPlatform on Windows: Explorer, the clipboard and the system file pickers.</summary>
public sealed class WindowsPlatform(Func<nint> ownerWindow) : IPlatform
{
    public void Open(string path) => ShellOpen(path);

    public void Reveal(string path)
    {
        // explorer.exe /select,"C:\path\file.mp4" opens the folder with the file highlighted.
        try { Process.Start("explorer.exe", $"/select,\"{path}\""); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    public void CopyText(string text)
    {
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
        Clipboard.Flush();      // keep it after dlwithit quits
    }

    public async Task<string?> PickFolderAsync(string title, string? startIn)
    {
        // The system picker can't start in an arbitrary folder; it remembers the last one per app.
        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.Downloads,
            CommitButtonText = "Select Folder",
        };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, ownerWindow());
        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    public async Task<string?> PickFileAsync(string title, string? startIn)
    {
        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.Downloads,
            CommitButtonText = "Use This File",
        };
        picker.FileTypeFilter.Add("*");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, ownerWindow());
        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    public void OpenWebPage(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http") ShellOpen(url);
    }

    private static void ShellOpen(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }
}

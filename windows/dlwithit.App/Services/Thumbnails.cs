using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace Dlwithit.App.Services;

/// <summary>
/// Thumbnails.Source="{x:Bind ThumbnailKey}" on an Image: a local file gets the
/// shell's own thumbnail of the real file (like Quick Look on the Mac); a web
/// address loads the site's thumbnail.
/// </summary>
public static class Thumbnails
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.RegisterAttached(
        "Source", typeof(string), typeof(Thumbnails), new PropertyMetadata(null, OnSourceChanged));

    public static string? GetSource(DependencyObject d) => (string?)d.GetValue(SourceProperty);
    public static void SetSource(DependencyObject d, string? value) => d.SetValue(SourceProperty, value);

    private static readonly SemaphoreSlim Gate = new(4);

    /// <summary>The shell's thumbnail of the file at `path`, read on a worker thread.</summary>
    private static async Task<StorageItemThumbnail?> LoadAsync(string path)
    {
        await Gate.WaitAsync();
        try
        {
            return await Task.Run(async () =>
            {
                var file = await StorageFile.GetFileFromPathAsync(path);
                return await file.GetThumbnailAsync(ThumbnailMode.SingleItem, 320, ThumbnailOptions.ResizeThumbnail);
            });
        }
        finally { Gate.Release(); }
    }

    private static async void OnSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Image image) return;
        var key = e.NewValue as string;
        image.Source = null;
        if (string.IsNullOrEmpty(key)) return;

        if (Uri.TryCreate(key, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
        {
            image.Source = new BitmapImage(uri) { DecodePixelWidth = 320 };
            return;
        }
        try
        {
            // A file that was just written often has no thumbnail yet, and the shell
            // answers with the generic file icon. Keep the placeholder and ask again.
            foreach (var wait in new[] { 0, 1500, 4000, 10000 })
            {
                if (wait > 0) await Task.Delay(wait);
                if (GetSource(image) != key) return;   // a newer key arrived meanwhile
                // Ask the shell off the UI thread, a few at a time: calling it while the
                // list is building its rows crashed the app when a whole list redrew.
                var thumb = await LoadAsync(key);
                if (thumb is null) return;
                using (thumb)
                {
                    if (GetSource(image) != key) return;
                    if (thumb.Type == ThumbnailType.Icon) continue;   // still no picture: the placeholder stays
                    var bitmap = new BitmapImage();
                    await bitmap.SetSourceAsync(thumb);
                    if (GetSource(image) == key) image.Source = bitmap;
                    return;
                }
            }
        }
        catch (Exception)
        {
            // Missing file, no thumbnail handler: the placeholder glyph behind the Image shows.
        }
    }
}

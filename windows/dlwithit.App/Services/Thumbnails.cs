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
            var file = await StorageFile.GetFileFromPathAsync(key);
            using var thumb = await file.GetThumbnailAsync(ThumbnailMode.SingleItem, 320,
                                                           ThumbnailOptions.ResizeThumbnail);
            if (thumb is null || GetSource(image) != key) return;   // a newer key arrived meanwhile
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(thumb);
            if (GetSource(image) == key) image.Source = bitmap;
        }
        catch (Exception)
        {
            // Missing file, no thumbnail handler: the placeholder glyph behind the Image shows.
        }
    }
}

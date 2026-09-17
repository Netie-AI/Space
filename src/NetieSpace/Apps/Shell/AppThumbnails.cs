using System.IO;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NetieSpace.Helpers;
using NetieSpace.Services;

namespace NetieSpace.Apps.Shell;

/// <summary>File card thumbnails: first PDF page (Windows PDF renderer), decoded images, shell thumbnails for the rest.</summary>
public static class AppThumbnails
{
    private static readonly string[] ImageExts = { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic", ".ico" };

    public static async Task LoadIntoAsync(Image target, string path, int size)
    {
        try
        {
            var source = await LoadAsync(path, size);
            if (source is not null)
                target.Source = source;
        }
        catch (Exception ex)
        {
            AppLogger.Warn($"Thumbnail {IoPath.GetFileName(path)}: {ex.Message}");
        }
    }

    public static async Task<ImageSource?> LoadAsync(string path, int size)
    {
        var ext = IoPath.GetExtension(path).ToLowerInvariant();
        if (ext == ".pdf")
            return await PdfFirstPageAsync(path, size);
        if (ImageExts.Contains(ext))
            return await Task.Run(() => DecodeImage(path, size));
        return ShellThumbnail.TryGetBitmapSource(path, size);
    }

    private static ImageSource? DecodeImage(string path, int size)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bmp.DecodePixelWidth = size;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static async Task<ImageSource?> PdfFirstPageAsync(string path, int size)
    {
        try
        {
            var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(IoPath.GetFullPath(path));
            var doc = await Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(file);
            if (doc.PageCount == 0)
                return null;
            using var page = doc.GetPage(0);
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            await page.RenderToStreamAsync(stream, new Windows.Data.Pdf.PdfPageRenderOptions { DestinationWidth = (uint)size });
            stream.Seek(0);
            using var net = stream.AsStreamForRead();
            var ms = new MemoryStream();
            await net.CopyToAsync(ms);
            ms.Position = 0;
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            // Password-protected or damaged PDFs have no thumbnail; the card keeps its icon.
            return null;
        }
    }
}

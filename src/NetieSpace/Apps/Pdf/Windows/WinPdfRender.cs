using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Streams;

namespace NetieSpace.Apps.Pdf.WinRt;

/// <summary>
/// Shared page rendering for the tools that start from a Windows.Data.Pdf page. Compiled only for the
/// Windows TFM, so Windows CI is its only proof.
/// </summary>
internal static class WinPdfRender
{
    // Windows.Data.Pdf reports page sizes in 96-per-inch units, and PdfPageRenderOptions.DestinationWidth/Height
    // are device-independent pixels (multiplied by the system display scale internally by RenderToStreamAsync).
    public const double PageUnitsPerInch = 96.0;
    public const int MaxSidePixels = 20000;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForSystem();

    private static double SystemDipScale()
    {
        try
        {
            var dpi = GetDpiForSystem();
            return dpi >= 48 ? dpi / 96.0 : 1.0;
        }
        catch
        {
            return 1.0;
        }
    }

    public static async Task<PdfDocument> OpenAsync(string input, CancellationToken ct)
    {
        try
        {
            var file = await StorageFile.GetFileFromPathAsync(IoPath.GetFullPath(input)).AsTask(ct);
            return await PdfDocument.LoadFromFileAsync(file).AsTask(ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("cannot open " + input + " as a PDF: " + ex.Message, ex);
        }
    }

    /// <summary>Pixel size of a page at the given dots per inch; throws when it is empty or absurdly large.</summary>
    public static (uint Width, uint Height) PixelSize(PdfPage page, int dpi, string input, int pageNumber)
    {
        var width = (uint)Math.Round(page.Size.Width / PageUnitsPerInch * dpi);
        var height = (uint)Math.Round(page.Size.Height / PageUnitsPerInch * dpi);
        if (width == 0 || height == 0 || width > MaxSidePixels || height > MaxSidePixels)
            throw new InvalidOperationException(
                $"page {pageNumber} of {input} would be {width}x{height} pixels at {dpi} dpi; lower option 'dpi'");
        return (width, height);
    }

    /// <summary>Renders one page onto white paper into a new stream positioned at 0 at exact physical pixel dimensions.</summary>
    public static async Task<InMemoryRandomAccessStream> RenderAsync(
        PdfPage page, uint width, uint height, Guid encoderId, int pageNumber, string input, CancellationToken ct)
    {
        var dipScale = SystemDipScale();
        var options = new PdfPageRenderOptions
        {
            DestinationWidth = Math.Max(1u, (uint)Math.Round(width / dipScale)),
            DestinationHeight = Math.Max(1u, (uint)Math.Round(height / dipScale)),
            BitmapEncoderId = encoderId,
            // Without a paper colour a transparent page comes out black in JPEG and confuses OCR.
            BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255),
        };
        var stream = new InMemoryRandomAccessStream();
        try
        {
            await page.RenderToStreamAsync(stream, options).AsTask(ct);
            if (stream.Size == 0)
                throw new InvalidOperationException($"page {pageNumber} of {input} rendered to nothing");
            stream.Seek(0);

            var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(ct);
            if (decoder.PixelWidth == width && decoder.PixelHeight == height)
            {
                stream.Seek(0);
                return stream;
            }

            // Compensate any residual display-DPI rounding so callers always receive exact physical pixels.
            using var bitmap = await decoder.GetSoftwareBitmapAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied,
                new BitmapTransform
                {
                    ScaledWidth = width,
                    ScaledHeight = height,
                    InterpolationMode = BitmapInterpolationMode.Fant,
                },
                ExifOrientationMode.IgnoreExifOrientation,
                ColorManagementMode.DoNotColorManage).AsTask(ct);
            stream.Dispose();

            var exact = new InMemoryRandomAccessStream();
            try
            {
                var encoder = await BitmapEncoder.CreateAsync(encoderId, exact).AsTask(ct);
                encoder.SetSoftwareBitmap(bitmap);
                await encoder.FlushAsync().AsTask(ct);
                exact.Seek(0);
                return exact;
            }
            catch
            {
                exact.Dispose();
                throw;
            }
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>A path in the folder that neither exists nor was handed out in this run.</summary>
    public static string FreePath(string dir, string stem, string ext, ICollection<string> taken)
    {
        IoDirectory.CreateDirectory(dir);
        for (var n = 1; ; n++)
        {
            var name = n == 1 ? stem + ext : $"{stem}-{n}{ext}";
            var path = IoPath.Combine(dir, name);
            if (!IoFile.Exists(path) && !taken.Contains(path))
                return path;
        }
    }

    public static void DeleteQuietly(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try { IoFile.Delete(path); } catch { /* ignore */ }
        }
    }
}

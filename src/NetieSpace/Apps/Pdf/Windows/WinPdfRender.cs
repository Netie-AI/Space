using System;
using System.Collections.Generic;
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
    // Windows.Data.Pdf reports page sizes in 96-per-inch units.
    public const double PageUnitsPerInch = 96.0;
    public const int MaxSidePixels = 20000;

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

    // Windows renders DestinationWidth/Height in device-independent pixels: on a display scaled to 150% or
    // 200% the bitmap comes out that much larger, even in a process that sees 96 dpi. The pixels-per-unit
    // factor is learned from the first render and reused; 0 means not measured yet.
    private static double _pixelsPerUnit;

    /// <summary>
    /// Renders one page onto white paper into a new stream positioned at 0, exactly
    /// <paramref name="width"/> x <paramref name="height"/> pixels whatever the display scale.
    /// </summary>
    public static async Task<InMemoryRandomAccessStream> RenderAsync(
        PdfPage page, uint width, uint height, Guid encoderId, int pageNumber, string input, CancellationToken ct)
    {
        var known = Volatile.Read(ref _pixelsPerUnit);
        var factor = known > 0 ? known : 1.0;
        var stream = await RenderOnceAsync(page, Ask(width, factor), Ask(height, factor), encoderId, pageNumber, input, ct);
        try
        {
            var (w, h) = await PixelsOfAsync(stream);
            if (w == width && h == height)
                return stream;

            var measured = (double)w / Ask(width, factor);
            Volatile.Write(ref _pixelsPerUnit, measured);
            if (known <= 0 && Math.Abs(measured - 1.0) > 0.01)
            {
                // First render on a scaled display: render again at the corrected size.
                stream.Dispose();
                stream = await RenderOnceAsync(page, Ask(width, measured), Ask(height, measured), encoderId, pageNumber, input, ct);
                (w, h) = await PixelsOfAsync(stream);
                if (w == width && h == height)
                    return stream;
            }

            // Rounding left it a pixel or two off: resample to the exact size asked for.
            var exact = await ResampleAsync(stream, width, height, encoderId, ct);
            stream.Dispose();
            return exact;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static uint Ask(uint pixels, double factor) => (uint)Math.Max(1, Math.Round(pixels / factor));

    private static async Task<InMemoryRandomAccessStream> RenderOnceAsync(
        PdfPage page, uint width, uint height, Guid encoderId, int pageNumber, string input, CancellationToken ct)
    {
        var options = new PdfPageRenderOptions
        {
            DestinationWidth = width,
            DestinationHeight = height,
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
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static async Task<(uint Width, uint Height)> PixelsOfAsync(InMemoryRandomAccessStream stream)
    {
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var size = (decoder.PixelWidth, decoder.PixelHeight);
        stream.Seek(0);
        return size;
    }

    private static async Task<InMemoryRandomAccessStream> ResampleAsync(
        InMemoryRandomAccessStream source, uint width, uint height, Guid encoderId, CancellationToken ct)
    {
        source.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(source).AsTask(ct);
        var transform = new BitmapTransform
        {
            ScaledWidth = width,
            ScaledHeight = height,
            InterpolationMode = BitmapInterpolationMode.Fant,
        };
        var pixels = await decoder.GetPixelDataAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, transform,
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(ct);
        var output = new InMemoryRandomAccessStream();
        try
        {
            var encoder = await BitmapEncoder.CreateAsync(encoderId, output).AsTask(ct);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, width, height, 96, 96, pixels.DetachPixelData());
            await encoder.FlushAsync().AsTask(ct);
            output.Seek(0);
            return output;
        }
        catch
        {
            output.Dispose();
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

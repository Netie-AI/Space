using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NetieSpace.Apps.Tools;
using PdfSharpCore;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using static NetieSpace.Apps.Pdf.PdfToolSupport;

namespace NetieSpace.Apps.Pdf;

/// <summary>Scan to PDF: enhanced phone photos of documents into a multi-page PDF.</summary>
internal static class PdfScanTool
{
    public static Task<IReadOnlyList<string>> RunAsync(ToolRequest req, IProgress<ToolProgress>? progress, CancellationToken ct) =>
        Work(ct, () =>
        {
            var enhance = OptChoice(req, "enhance", "doc-clear", "doc-clear", "bw", "color");
            var pageSize = OptChoice(req, "pagesize", "A4", "A4", "letter", "fit");
            var marginName = OptChoice(req, "margin", "small", "none", "small", "big");
            var margin = marginName switch { "small" => 18.0, "big" => 36.0, _ => 0.0 };
            var names = new OutputNamer(req.OutDir);
            using var doc = new PdfDocument();
            for (var i = 0; i < req.Files.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                using var image = Load(req.Files[i]);
                image.Mutate(x => x.AutoOrient());
                var work = enhance == "color" ? image.Clone() : Enhance(image, enhance);
                using (work)
                {
                    var png = EncodePng(work);
                    AddPage(doc, png, pageSize, margin, work.Width, work.Height);
                }
                Report(progress, i + 1, req.Files.Count, IoPath.GetFileName(req.Files[i]));
            }
            var path = names.Next(Stem(req.Files[0]) + (req.Files.Count > 1 ? "_scan" : ""), ".pdf");
            doc.Save(path);
            return new[] { path };
        });

    private static Image<Rgba32> Load(string path)
    {
        try { return SixLabors.ImageSharp.Image.Load<Rgba32>(path); }
        catch (Exception ex) when (OperatingSystem.IsWindows())
        {
            return WicLoad(path, ex);
        }
    }

    private static Image<Rgba32> WicLoad(string path, Exception first)
    {
        try
        {
            using var bmp = new Bitmap(path);
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            return SixLabors.ImageSharp.Image.Load<Rgba32>(ms.ToArray());
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"cannot decode image {path}: {first.Message}; WIC: {ex.Message}", first);
        }
    }

    private static Image<Rgba32> Enhance(Image<Rgba32> src, string mode)
    {
        var clone = src.Clone();
        if (mode == "bw")
        {
            clone.Mutate(x => x.Grayscale());
            AdaptiveBw(clone);
            return clone;
        }
        DocumentClear(clone);
        return clone;
    }

    private static long[] BuildLuminanceIntegral(Image<Rgba32> img)
    {
        var w = img.Width;
        var h = img.Height;
        var stride = w + 1;
        var integral = new long[stride * (h + 1)];
        for (var y = 0; y < h; y++)
        {
            long rowSum = 0;
            var rowOff = (y + 1) * stride;
            var prevOff = y * stride;
            for (var x = 0; x < w; x++)
            {
                var p = img[x, y];
                var lum = (77 * p.R + 150 * p.G + 29 * p.B) >> 8;
                rowSum += lum;
                integral[rowOff + x + 1] = integral[prevOff + x + 1] + rowSum;
            }
        }
        return integral;
    }

    private static double BoxMean(long[] integral, int w, int h, int x, int y, int radius)
    {
        var x0 = Math.Max(0, x - radius);
        var y0 = Math.Max(0, y - radius);
        var x1 = Math.Min(w, x + radius + 1);
        var y1 = Math.Min(h, y + radius + 1);
        var stride = w + 1;
        var sum = integral[y1 * stride + x1]
                - integral[y0 * stride + x1]
                - integral[y1 * stride + x0]
                + integral[y0 * stride + x0];
        return sum / (double)((x1 - x0) * (y1 - y0));
    }

    private static void DocumentClear(Image<Rgba32> img)
    {
        var w = img.Width;
        var h = img.Height;
        var integral = BuildLuminanceIntegral(img);
        var radius = Math.Max(12, Math.Min(w, h) / 20);
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var p = img[x, y];
                var lum = 0.299 * p.R + 0.587 * p.G + 0.114 * p.B;
                var bg = Math.Max(40.0, BoxMean(integral, w, h, x, y, radius));
                var norm = Math.Clamp(lum / bg * 255.0, 0.0, 255.0);
                norm = (norm - 24.0) * (255.0 / 212.0);
                var v = (byte)Math.Clamp(norm, 0.0, 255.0);
                img[x, y] = new Rgba32(v, v, v, 255);
            }
        }
    }

    private static void AdaptiveBw(Image<Rgba32> img)
    {
        var w = img.Width;
        var h = img.Height;
        var integral = BuildLuminanceIntegral(img);
        var radius = Math.Max(8, Math.Min(w, h) / 24);
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var mean = BoxMean(integral, w, h, x, y, radius);
                var p = img[x, y];
                var lum = 0.299 * p.R + 0.587 * p.G + 0.114 * p.B;
                var v = (byte)(lum < mean - 8.0 ? 0 : 255);
                img[x, y] = new Rgba32(v, v, v, 255);
            }
        }
    }

    private static byte[] EncodePng(Image<Rgba32> img)
    {
        using var ms = new MemoryStream();
        img.Save(ms, new PngEncoder());
        return ms.ToArray();
    }

    private static void AddPage(PdfDocument doc, byte[] png, string pageSize, double margin, int iw, int ih)
    {
        var page = doc.AddPage();
        double pw, ph;
        if (pageSize == "fit")
        {
            pw = iw * 0.75 + margin * 2;
            ph = ih * 0.75 + margin * 2;
        }
        else
        {
            var size = pageSize == "A4" ? PageSize.A4 : PageSize.Letter;
            var s = PageSizeConverter.ToSize(size);
            pw = s.Width;
            ph = s.Height;
        }
        page.Width = pw;
        page.Height = ph;
        using var ximg = XImage.FromStream(() => new MemoryStream(png));
        var scale = Math.Min((pw - margin * 2) / ximg.PixelWidth, (ph - margin * 2) / ximg.PixelHeight);
        var dw = ximg.PixelWidth * scale;
        var dh = ximg.PixelHeight * scale;
        using var gfx = XGraphics.FromPdfPage(page);
        gfx.DrawImage(ximg, (pw - dw) / 2, (ph - dh) / 2, dw, dh);
    }
}
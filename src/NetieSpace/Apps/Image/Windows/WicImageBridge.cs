using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace NetieSpace.Apps.Image;

/// <summary>
/// Windows Imaging Component decode for TIFF and WebP, and the tolerant byte decode img-repair uses
/// when ImageSharp refuses a truncated scan. Installed at startup. A PC without a WebP codec gets a
/// message that names the codec, not a generic failure. Compiled only into the Windows build.
/// </summary>
internal static class WicImageBridge
{
    private const int ComponentNotFound = unchecked((int)0x88982F50);

    [ModuleInitializer]
    internal static void Install()
    {
        ImageIo.WicLoadPath = LoadPath;
        ImageIo.WicLoadBytes = TryLoadBytes;
    }

    private static (Image<Rgba32> Image, ImageKind Kind) LoadPath(string path)
    {
        var ext = IoPath.GetExtension(path);
        var decoded = Sta(() =>
        {
            try
            {
                using var stream = IoFile.OpenRead(path);
                return Decode(stream, ext, path);
            }
            catch (InvalidOperationException) { throw; }
            catch (NotSupportedException) { throw; }
            catch (Exception ex) { throw Map(ex, ext, path); }
        });
        return (FromBgra(decoded), ImageKind.Png);
    }

    private static Image<Rgba32>? TryLoadBytes(byte[] data)
    {
        try
        {
            var decoded = Sta(() =>
            {
                using var stream = new MemoryStream(data, writable: false);
                return Decode(stream, "", "image");
            });
            return FromBgra(decoded);
        }
        catch (InvalidOperationException) { throw; }
        catch { return null; }
    }

    private readonly struct Decoded
    {
        public Decoded(int w, int h, byte[] bgra, int stride)
        {
            W = w; H = h; Bgra = bgra; Stride = stride;
        }
        public int W { get; }
        public int H { get; }
        public byte[] Bgra { get; }
        public int Stride { get; }
    }

    private static Decoded Decode(Stream stream, string ext, string path)
    {
        BitmapDecoder decoder;
        try
        {
            decoder = BitmapDecoder.Create(
                stream,
                BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.DelayCreation,
                BitmapCacheOption.OnLoad);
        }
        catch (Exception ex)
        {
            throw Map(ex, ext, path);
        }
        if (decoder.Frames.Count < 1)
            throw new InvalidOperationException("Windows imaging (WIC) decoded no frame: " + path);
        var frame = decoder.Frames[0];
        var w = frame.PixelWidth;
        var h = frame.PixelHeight;
        if (w < 1 || h < 1)
            throw new InvalidOperationException("Windows imaging (WIC) decoded an empty frame: " + path);
        ImageIo.CheckPixelBudget(w, h, "image " + path);

        BitmapSource src = frame;
        if (frame.Format != PixelFormats.Bgra32)
        {
            var conv = new FormatConvertedBitmap();
            conv.BeginInit();
            conv.Source = frame;
            conv.DestinationFormat = PixelFormats.Bgra32;
            conv.EndInit();
            if (conv.CanFreeze) conv.Freeze();
            src = conv;
        }
        var stride = w * 4;
        var pixels = new byte[stride * h];
        src.CopyPixels(pixels, stride, 0);
        return new Decoded(w, h, pixels, stride);
    }

    private static Image<Rgba32> FromBgra(Decoded d)
    {
        var img = new Image<Rgba32>(d.W, d.H);
        for (var y = 0; y < d.H; y++)
        {
            var row = img.GetPixelRowSpan(y);
            var o = y * d.Stride;
            for (var x = 0; x < d.W; x++)
            {
                row[x] = new Rgba32(d.Bgra[o + 2], d.Bgra[o + 1], d.Bgra[o], d.Bgra[o + 3]);
                o += 4;
            }
        }
        return img;
    }

    private static Exception Map(Exception ex, string ext, string path)
    {
        var webp = ext.Equals(".webp", StringComparison.OrdinalIgnoreCase);
        var missing = ex.HResult == ComponentNotFound
            || (ex.InnerException is not null && ex.InnerException.HResult == ComponentNotFound)
            || ex.Message.Contains("codec", StringComparison.OrdinalIgnoreCase);
        if (webp && missing)
            return new NotSupportedException(
                "this PC has no WebP codec for Windows imaging (WIC). Install the WebP Image Extension and try again: " + path, ex);
        return new InvalidOperationException(
            "Windows imaging (WIC) could not decode " + path + " (" + ex.Message + ")", ex);
    }

    private static T Sta<T>(Func<T> work)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            return work();
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { result = work(); }
            catch (Exception ex) { error = ex; }
        })
        { IsBackground = true, Name = "wic-decode" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}

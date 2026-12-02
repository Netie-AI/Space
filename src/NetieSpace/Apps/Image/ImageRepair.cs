using System;
using System.Collections.Generic;
using System.IO;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SImage = SixLabors.ImageSharp.Image;

namespace NetieSpace.Apps.Image;

/// <summary>
/// img-repair. Strips trailing junk after a JPEG EOI or a PNG IEND, pads a missing JPEG EOI, then
/// decodes. ImageSharp 1.0.4 is tried first; <see cref="ImageIo.WicLoadBytes"/> (Windows WIC) is the
/// tolerant fallback for a truncated scan. A 0-byte file or bytes that are not an image is refused
/// before anything is written.
/// </summary>
public static class ImageRepair
{
    public static OutFile RepairFile(string input, IReadOnlyDictionary<string, string> o)
    {
        var format = ImageIo.StrOpt(o, "format", "auto").Trim().ToLowerInvariant();
        if (format is not ("auto" or "png" or "jpg"))
            throw new ArgumentException("option 'format' must be auto, png or jpg");

        byte[] raw;
        try { raw = File.ReadAllBytes(input); }
        catch (Exception ex)
        {
            throw new InvalidOperationException("could not read " + input + " (" + ex.Message + ")");
        }
        if (raw.Length == 0)
            throw new InvalidOperationException("image is empty (0 bytes); nothing to repair: " + input);

        var sniff = Sniff(raw);
        if (sniff == "unknown")
            throw new InvalidOperationException("not a recognizable image; refusing to repair random data: " + input);

        Image<Rgba32>? decoded;
        if (sniff is "tiff" or "webp")
        {
            var (loaded, _) = ImageIo.Load(input);
            decoded = loaded;
        }
        else
        {
            var prepared = sniff switch
            {
                "jpeg" => PrepareJpeg(raw),
                "png" => PreparePng(raw),
                _ => raw,
            };
            decoded = DecodeBytes(prepared);
        }

        if (decoded is null)
            throw new InvalidOperationException(
                "could not recover a picture from " + input + "; the file is damaged beyond repair and no file was written");

        using (decoded)
        {
            if (decoded.Width < 1 || decoded.Height < 1 || decoded.Frames.Count < 1)
                throw new InvalidOperationException("decoded frame is empty; refusing to write an output: " + input);
            ImageIo.CheckPixelBudget(decoded.Width, decoded.Height, "repaired image " + input);

            var outKind = format switch
            {
                "png" => ImageKind.Png,
                "jpg" => ImageKind.Jpeg,
                _ => sniff == "png" ? ImageKind.Png : ImageKind.Jpeg,
            };
            var spec = outKind == ImageKind.Jpeg
                ? new EncodeSpec(ImageKind.Jpeg, 95)
                : ImageOps.DefaultSpec(ImageKind.Png);
            Image<Rgba32> frame = decoded.Frames.Count > 1 ? decoded.Frames.CloneFrame(0) : decoded;
            try
            {
                if (frame.Width < 1 || frame.Height < 1)
                    throw new InvalidOperationException("decoded frame is empty; refusing to write an output: " + input);
                var bytes = ImageOps.Encode(frame, spec);
                if (bytes.Length == 0)
                    throw new InvalidOperationException("re-encode produced an empty file; refusing to write an output: " + input);
                return new OutFile(bytes, outKind, "-repaired", frame.Width, frame.Height, spec);
            }
            finally
            {
                if (!ReferenceEquals(frame, decoded)) frame.Dispose();
            }
        }
    }

    /// <summary>Bytes up to and including the first EOI, or the same bytes plus an EOI when the marker is missing.</summary>
    public static byte[] PrepareJpeg(byte[] raw)
    {
        if (raw.Length < 2 || raw[0] != 0xFF || raw[1] != 0xD8)
            throw new InvalidOperationException("not a jpeg");
        var eoi = FindEoi(raw);
        if (eoi >= 0)
        {
            var end = eoi + 2;
            if (end == raw.Length) return raw;
            var cut = new byte[end];
            Buffer.BlockCopy(raw, 0, cut, 0, end);
            return cut;
        }
        var padded = new byte[raw.Length + 2];
        Buffer.BlockCopy(raw, 0, padded, 0, raw.Length);
        padded[padded.Length - 2] = 0xFF;
        padded[padded.Length - 1] = 0xD9;
        return padded;
    }

    /// <summary>Bytes up to and including the IEND chunk. Extra bytes after it are dropped.</summary>
    public static byte[] PreparePng(byte[] raw)
    {
        var idx = IndexOf(raw, new byte[] { 0x49, 0x45, 0x4E, 0x44 }); // IEND
        if (idx < 4) return raw;
        var end = idx + 8; // type (4) + CRC (4); IEND's length field sits just before the type
        if (end > raw.Length || end == raw.Length) return raw;
        var cut = new byte[end];
        Buffer.BlockCopy(raw, 0, cut, 0, end);
        return cut;
    }

    private static Image<Rgba32>? DecodeBytes(byte[] data)
    {
        try
        {
            using var ms = new MemoryStream(data, writable: false);
            IImageInfo? info = null;
            try { info = SImage.Identify(ms); }
            catch (UnknownImageFormatException) { info = null; }
            catch (InvalidImageContentException) { info = null; }
            if (info is not null)
            {
                if (info.Width < 1 || info.Height < 1) return null;
                ImageIo.CheckPixelBudget(info.Width, info.Height, "image");
            }
            ms.Position = 0;
            var img = SImage.Load<Rgba32>(ms);
            if (img.Width < 1 || img.Height < 1 || img.Frames.Count < 1)
            {
                img.Dispose();
                return null;
            }
            return img;
        }
        catch (InvalidOperationException)
        {
            throw;
        }
        catch
        {
            return TryWic(data);
        }
    }

    private static Image<Rgba32>? TryWic(byte[] data)
    {
        if (ImageIo.WicLoadBytes is null) return null;
        try { return ImageIo.WicLoadBytes(data); }
        catch (InvalidOperationException) { throw; }
        catch { return null; }
    }

    private static int FindEoi(byte[] raw)
    {
        for (var i = 2; i < raw.Length - 1; i++)
            if (raw[i] == 0xFF && raw[i + 1] == 0xD9) return i;
        return -1;
    }

    private static int IndexOf(byte[] hay, byte[] needle)
    {
        if (needle.Length == 0 || hay.Length < needle.Length) return -1;
        for (var i = 0; i <= hay.Length - needle.Length; i++)
        {
            var ok = true;
            for (var j = 0; j < needle.Length; j++)
                if (hay[i + j] != needle[j]) { ok = false; break; }
            if (ok) return i;
        }
        return -1;
    }

    private static string Sniff(byte[] b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "jpeg";
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "png";
        if (b.Length >= 6 && b[0] == (byte)'G' && b[1] == (byte)'I' && b[2] == (byte)'F') return "gif";
        if (b.Length >= 2 && b[0] == (byte)'B' && b[1] == (byte)'M') return "bmp";
        if (b.Length >= 4 && b[0] == (byte)'I' && b[1] == (byte)'I' && b[2] == 42 && b[3] == 0) return "tiff";
        if (b.Length >= 4 && b[0] == (byte)'M' && b[1] == (byte)'M' && b[2] == 0 && b[3] == 42) return "tiff";
        if (b.Length >= 12 && b[0] == (byte)'R' && b[1] == (byte)'I' && b[2] == (byte)'F' && b[3] == (byte)'F'
            && b[8] == (byte)'W' && b[9] == (byte)'E' && b[10] == (byte)'B' && b[11] == (byte)'P')
            return "webp";
        return "unknown";
    }
}

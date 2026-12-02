using System;
using System.Collections.Generic;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace NetieSpace.Apps.Image;

/// <summary>
/// img-photo-editor. One pixel path for the runner and the live preview: EXIF auto-orient, then rotate,
/// flip, a filter, the four sliders, sharpen, vignette, and an optional caption. ImageSharp 1.0.4 spans
/// only (Apache-2.0). TIFF and WebP are decoded by <see cref="ImageIo"/> through Windows WIC when that
/// codec is installed; this type never references WPF.
/// </summary>
public static class ImagePhotoEditor
{
    public static OutFile EditFile(string input, IReadOnlyDictionary<string, string> o)
    {
        var quality = Slider(o, "quality", 92, 1, 100);
        var (src, kind) = ImageIo.Load(input);
        using (src)
        using (var img = ImageOps.FirstFrame(src))
        {
            Apply(img, o);
            var spec = kind == ImageKind.Jpeg
                ? ImageOps.DefaultSpec(ImageKind.Jpeg, quality)
                : ImageOps.DefaultSpec(kind);
            return new OutFile(ImageOps.Encode(img, spec), kind, "-edited", img.Width, img.Height, spec);
        }
    }

    /// <summary>The real output size after rotate. Filters and the caption do not change the canvas.</summary>
    public static (int W, int H) OutputSize(int w, int h, IReadOnlyDictionary<string, string> o)
    {
        var rot = Choice(o, "rotate", "0", "0", "90", "180", "270");
        return rot is "90" or "270" ? (h, w) : (w, h);
    }

    /// <summary>Mutates <paramref name="img"/> in place. Safe to call on the preview's reduced copy.</summary>
    public static void Apply(Image<Rgba32> img, IReadOnlyDictionary<string, string> o)
    {
        var filter = Choice(o, "filter", "none", "none", "vivid", "bw", "sepia", "warm", "cool", "doc-clear");
        var brightness = Slider(o, "brightness", 0, -100, 100);
        var contrast = Slider(o, "contrast", 0, -100, 100);
        var saturation = Slider(o, "saturation", 0, -100, 100);
        var warmth = Slider(o, "warmth", 0, -100, 100);
        var sharpen = Slider(o, "sharpen", 0, 0, 100);
        var vignette = Slider(o, "vignette", 0, 0, 100);
        var rot = Choice(o, "rotate", "0", "0", "90", "180", "270");
        var flip = Choice(o, "flip", "none", "none", "horizontal", "vertical");
        var position = ImageIo.StrOpt(o, "position", "bottom-center");

        img.Mutate(x => x.AutoOrient());
        if (rot != "0")
            ImageOps.Rotate(img, int.Parse(rot));
        if (flip == "horizontal") FlipHorizontal(img);
        else if (flip == "vertical") FlipVertical(img);

        if (filter == "doc-clear") ApplyDocClear(img);
        else if (filter != "none") ApplyFilter(img, filter);

        if (brightness != 0 || contrast != 0 || saturation != 0 || warmth != 0)
            ApplySliders(img, brightness, contrast, saturation, warmth);
        if (sharpen > 0) ApplySharpen(img, sharpen / 100f * 2f);
        if (vignette > 0) ApplyVignette(img, vignette);

        if (o.TryGetValue("text", out var text) && !string.IsNullOrWhiteSpace(text))
            DrawCaption(img, text, position);
    }

    private static void ApplyFilter(Image<Rgba32> img, string filter)
    {
        ForEach(img, (image, y) =>
        {
            var row = image.GetPixelRowSpan(y);
            for (var x = 0; x < row.Length; x++)
            {
                var p = row[x];
                float r = p.R, g = p.G, b = p.B;
                switch (filter)
                {
                    case "vivid":
                        Contrast(ref r, ref g, ref b, 18);
                        Saturate(ref r, ref g, ref b, 45);
                        break;
                    case "bw":
                        var lum = Luma(r, g, b);
                        r = g = b = lum;
                        break;
                    case "sepia":
                        var nr = r * 0.393f + g * 0.769f + b * 0.189f;
                        var ng = r * 0.349f + g * 0.686f + b * 0.168f;
                        var nb = r * 0.272f + g * 0.534f + b * 0.131f;
                        r = nr; g = ng; b = nb;
                        break;
                    case "warm":
                        Warm(ref r, ref g, ref b, 55);
                        break;
                    case "cool":
                        Warm(ref r, ref g, ref b, -55);
                        break;
                }
                row[x] = new Rgba32(Clamp(r), Clamp(g), Clamp(b), p.A);
            }
        });
    }

    private static void ApplySliders(Image<Rgba32> img, int brightness, int contrast, int saturation, int warmth)
    {
        ForEach(img, (image, y) =>
        {
            var row = image.GetPixelRowSpan(y);
            for (var x = 0; x < row.Length; x++)
            {
                var p = row[x];
                float r = p.R, g = p.G, b = p.B;
                if (brightness != 0)
                {
                    var d = brightness / 100f * 255f;
                    r += d; g += d; b += d;
                }
                if (contrast != 0) Contrast(ref r, ref g, ref b, contrast);
                if (saturation != 0) Saturate(ref r, ref g, ref b, saturation);
                if (warmth != 0) Warm(ref r, ref g, ref b, warmth);
                row[x] = new Rgba32(Clamp(r), Clamp(g), Clamp(b), p.A);
            }
        });
    }

    /// <summary>
    /// Photographed paper: stretch luminance so the dark ink percentile lands on black and the paper
    /// percentile lands on white, lift the highlights toward white, then a light unsharp (clarity).
    /// Flat regions away from an edge are unchanged by the unsharp, so a block of paper stays paper.
    /// </summary>
    private static void ApplyDocClear(Image<Rgba32> img)
    {
        var hist = new int[256];
        var total = 0;
        ForEach(img, (image, y) =>
        {
            var row = image.GetPixelRowSpan(y);
            for (var x = 0; x < row.Length; x++)
            {
                var p = row[x];
                hist[Clamp(Luma(p.R, p.G, p.B))]++;
                total++;
            }
        });
        if (total == 0) return;
        var black = Percentile(hist, total, 0.10);
        var white = Percentile(hist, total, 0.90);
        if (white - black < 8)
        {
            black = Math.Max(0, black - 40);
            white = Math.Min(255, white + 40);
        }
        if (white <= black) white = Math.Min(255, black + 1);
        var scale = 255f / (white - black);
        ForEach(img, (image, y) =>
        {
            var row = image.GetPixelRowSpan(y);
            for (var x = 0; x < row.Length; x++)
            {
                var p = row[x];
                float r = (p.R - black) * scale;
                float g = (p.G - black) * scale;
                float b = (p.B - black) * scale;
                var lum = Luma(r, g, b);
                if (lum > 200f)
                {
                    var t = Math.Min(1f, (lum - 200f) / 40f) * 0.90f;
                    r += (255f - r) * t;
                    g += (255f - g) * t;
                    b += (255f - b) * t;
                }
                row[x] = new Rgba32(Clamp(r), Clamp(g), Clamp(b), p.A);
            }
        });
        if (img.Width >= 3 && img.Height >= 3)
            ApplySharpen(img, 0.55f);
    }

    /// <summary>Unsharp mask against a 3x3 box blur. <paramref name="gain"/> is 0..2 (sharpen 100 is 2).</summary>
    private static void ApplySharpen(Image<Rgba32> img, float gain)
    {
        if (gain <= 0 || img.Width < 2 || img.Height < 2) return;
        var w = img.Width;
        var h = img.Height;
        var src = new byte[w * h * 3];
        for (var y = 0; y < h; y++)
        {
            var row = img.GetPixelRowSpan(y);
            var o = y * w * 3;
            for (var x = 0; x < w; x++)
            {
                src[o++] = row[x].R;
                src[o++] = row[x].G;
                src[o++] = row[x].B;
            }
        }
        for (var y = 0; y < h; y++)
        {
            var row = img.GetPixelRowSpan(y);
            for (var x = 0; x < w; x++)
            {
                int rs = 0, gs = 0, bs = 0, n = 0;
                for (var dy = -1; dy <= 1; dy++)
                {
                    var yy = y + dy;
                    if ((uint)yy >= (uint)h) continue;
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var xx = x + dx;
                        if ((uint)xx >= (uint)w) continue;
                        var i = (yy * w + xx) * 3;
                        rs += src[i];
                        gs += src[i + 1];
                        bs += src[i + 2];
                        n++;
                    }
                }
                var i0 = (y * w + x) * 3;
                float r = src[i0], g = src[i0 + 1], b = src[i0 + 2];
                float br = rs / (float)n, bg = gs / (float)n, bb = bs / (float)n;
                row[x] = new Rgba32(
                    Clamp(r + (r - br) * gain),
                    Clamp(g + (g - bg) * gain),
                    Clamp(b + (b - bb) * gain),
                    row[x].A);
            }
        }
    }

    /// <summary>Darkens toward the corners. The centre pixel of an odd-sized picture is unchanged.</summary>
    private static void ApplyVignette(Image<Rgba32> img, int amount)
    {
        var w = img.Width;
        var h = img.Height;
        var cx = (w - 1) / 2.0;
        var cy = (h - 1) / 2.0;
        var maxR = Math.Sqrt(cx * cx + cy * cy);
        if (maxR < 1) return;
        var strength = amount / 100.0;
        for (var y = 0; y < h; y++)
        {
            var row = img.GetPixelRowSpan(y);
            for (var x = 0; x < w; x++)
            {
                var d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / maxR;
                var v = (d - 0.35) / 0.65;
                if (v < 0) v = 0;
                else if (v > 1) v = 1;
                v *= v;
                var factor = 1.0 - strength * v;
                var p = row[x];
                row[x] = new Rgba32(
                    Clamp((float)(p.R * factor)),
                    Clamp((float)(p.G * factor)),
                    Clamp((float)(p.B * factor)),
                    p.A);
            }
        }
    }

    private static void DrawCaption(Image<Rgba32> img, string text, string position)
    {
        var clean = ImageText.CleanText("text", text);
        var family = ImageText.ResolveFamily();
        var maxW = Math.Max(8f, img.Width * 0.90f);
        var maxH = Math.Max(8f, img.Height * 0.28f);
        var size = Math.Max(8f, img.Height / 12f);
        ImageText.Ink ink;
        while (true)
        {
            ink = ImageText.Layout(clean, family, size, true, maxW);
            if (ink.Width <= maxW + 0.5f && ink.Height <= maxH + 0.5f) break;
            if (size <= 6f)
                throw new InvalidOperationException("the caption is too long to fit on this image; shorten it");
            size = Math.Max(6f, size * 0.88f);
        }
        var ow = Math.Min(img.Width, Math.Max(1, (int)Math.Ceiling(ink.Width)));
        var oh = Math.Min(img.Height, Math.Max(1, (int)Math.Ceiling(ink.Height)));
        var (x, y) = ImageGeometry.OverlayOrigin(img.Width, img.Height, ow, oh, position);
        var outline = Math.Max(1f, size / 14f);
        ImageText.Draw(img, ink, x, y, new Rgba32(255, 255, 255, 255), 1f, outline, new Rgba32(0, 0, 0, 255));
    }

    private static void FlipHorizontal(Image<Rgba32> img)
    {
        for (var y = 0; y < img.Height; y++)
            img.GetPixelRowSpan(y).Reverse();
    }

    private static void FlipVertical(Image<Rgba32> img)
    {
        var h = img.Height;
        var buf = new Rgba32[img.Width];
        for (var y = 0; y < h / 2; y++)
        {
            var a = img.GetPixelRowSpan(y);
            var b = img.GetPixelRowSpan(h - 1 - y);
            a.CopyTo(buf);
            b.CopyTo(a);
            buf.AsSpan(0, b.Length).CopyTo(b);
        }
    }

    private static void ForEach(Image<Rgba32> img, Action<Image<Rgba32>, int> row)
    {
        for (var y = 0; y < img.Height; y++)
            row(img, y);
    }

    private static void Contrast(ref float r, ref float g, ref float b, int contrast)
    {
        var f = (100f + contrast) / 100f;
        r = (r - 128f) * f + 128f;
        g = (g - 128f) * f + 128f;
        b = (b - 128f) * f + 128f;
    }

    private static void Saturate(ref float r, ref float g, ref float b, int saturation)
    {
        var y = Luma(r, g, b);
        var s = (100f + saturation) / 100f;
        r = y + (r - y) * s;
        g = y + (g - y) * s;
        b = y + (b - y) * s;
    }

    private static void Warm(ref float r, ref float g, ref float b, int warmth)
    {
        var d = warmth / 100f * 48f;
        r += d;
        b -= d;
    }

    private static float Luma(float r, float g, float b) => 0.2126f * r + 0.7152f * g + 0.0722f * b;

    private static int Percentile(int[] hist, int total, double p)
    {
        var goal = Math.Max(1, (int)Math.Ceiling(total * p));
        var seen = 0;
        for (var i = 0; i < hist.Length; i++)
        {
            seen += hist[i];
            if (seen >= goal) return i;
        }
        return 255;
    }

    private static byte Clamp(float v)
    {
        if (v <= 0f) return 0;
        if (v >= 255f) return 255;
        return (byte)Math.Round(v);
    }

    private static string Choice(IReadOnlyDictionary<string, string> o, string key, string fallback, params string[] allowed)
    {
        var v = ImageIo.StrOpt(o, key, fallback).Trim().ToLowerInvariant();
        foreach (var a in allowed)
            if (string.Equals(a, v, StringComparison.Ordinal)) return a;
        throw new ArgumentException("option '" + key + "': '" + v + "' is not one of [" + string.Join(", ", allowed) + "]");
    }

    private static int Slider(IReadOnlyDictionary<string, string> o, string key, int fallback, int lo, int hi)
    {
        if (!o.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw)) return fallback;
        if (!int.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n))
            throw new ArgumentException("option '" + key + "' is not an integer");
        if (n < lo || n > hi)
            throw new ArgumentException("option '" + key + "' must be from " + lo + " to " + hi);
        return n;
    }
}

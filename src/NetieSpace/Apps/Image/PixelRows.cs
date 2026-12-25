using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Advanced; // harmless if the method is on Image itself
using SixLabors.ImageSharp.PixelFormats;

/// <summary>
/// ImageSharp 2.x removed <c>Image&lt;TPixel&gt;.GetPixelRowSpan</c>. This keeps the row loops written
/// against 1.x unchanged. As before, the span is only valid while the image is alive.
/// Global namespace on purpose, so the Windows-only tool providers see it without a new using.
/// </summary>
internal static class PixelRows
{
    public static Span<TPixel> GetPixelRowSpan<TPixel>(this Image<TPixel> image, int y)
        where TPixel : unmanaged, IPixel<TPixel>
        => image.DangerousGetPixelRowMemory(y).Span;
}

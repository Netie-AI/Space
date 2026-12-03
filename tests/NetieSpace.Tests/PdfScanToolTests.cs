using NetieSpace.Apps.Tools;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace NetieSpace.Tests;

public class PdfScanToolTests
{
  private static string ShadowedPage(string dir, string name)
  {
        var path = IoPath.Combine(dir, name + ".png");
        using var img = new Image<Rgba32>(400, 520);
        for (var y = 0; y < img.Height; y++)
        for (var x = 0; x < img.Width; x++)
        {
            var shade = (byte)(140 + x / 8 + y / 10);
            img[x, y] = new Rgba32(shade, shade, shade, 255);
        }
        for (var y = 80; y < 420; y++)
        for (var x = 60; x < 340; x++)
            if ((x + y) % 17 != 0)
                img[x, y] = new Rgba32(60, 60, 60, 255);
        img.SaveAsPng(path);
        return path;
    }

    [Theory]
    [InlineData("doc-clear")]
    [InlineData("bw")]
    public void Scan_enhance_modes_produce_multi_page_pdf(string enhance)
    {
        var dir = PdfKit.NewDir();
        var a = ShadowedPage(dir, "a");
        var b = ShadowedPage(dir, "b");
        var pdf = Assert.Single(PdfKit.RunOk("pdf-scan", new[] { a, b }, PdfKit.NewDir(), ("enhance", enhance)));
        Assert.Equal(2, PdfKit.PageCount(pdf));
        using var d = PdfKit.Open(pdf);
        Assert.True(d.NumberOfPages == 2);
    }

    [Fact]
    public void Pdf_scan_tool_is_available_with_openxml_engine_probe()
    {
        var reg = ToolRegistry.Load(probe: FuncProbe.AlwaysPresent());
        var t = reg.Find("pdf-scan");
        Assert.NotNull(t!.Runner);
        Assert.True(t.Availability.Available);
    }
}
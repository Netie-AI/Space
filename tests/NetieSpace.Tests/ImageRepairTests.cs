using NetieSpace.Apps.Image;
using NetieSpace.Apps.Tools;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using static NetieSpace.Tests.ImageToolTestSupport;
using SImage = SixLabors.ImageSharp.Image;

namespace NetieSpace.Tests;

/// <summary>img-repair: missing JPEG EOI, trailing junk, and a refusal of random bytes.</summary>
public class ImageRepairTests
{
    private static string Dir() => ToolTestSupport.NewTempDir();

    private static ToolRegistry Available() => ToolRegistry.Load(probe: FuncProbe.AlwaysPresent());

    private static async Task<ToolResult> Repair(string input, string outDir, string format = "auto")
    {
        var reg = Available();
        var tool = reg.Find("img-repair")!;
        return await ToolRunner.RunAsync(
            tool,
            new ToolRequest(new[] { input }, outDir, new Dictionary<string, string> { ["format"] = format }),
            null,
            CancellationToken.None);
    }

    private static byte[] Jpeg(int w = 24, int h = 16)
    {
        using var img = new Image<Rgba32>(w, h, new Rgba32(180, 40, 40, 255));
        using var ms = new MemoryStream();
        img.Save(ms, new JpegEncoder { Quality = 90 });
        return ms.ToArray();
    }

    private static byte[] Png(int w = 20, int h = 12)
    {
        using var img = new Image<Rgba32>(w, h, new Rgba32(10, 120, 200, 255));
        img[1, 1] = new Rgba32(255, 0, 0, 255);
        using var ms = new MemoryStream();
        img.Save(ms, new PngEncoder());
        return ms.ToArray();
    }

    private static byte[] WithoutEoi(byte[] jpg)
    {
        for (var i = jpg.Length - 2; i >= 2; i--)
            if (jpg[i] == 0xFF && jpg[i + 1] == 0xD9)
            {
                var cut = new byte[i];
                Buffer.BlockCopy(jpg, 0, cut, 0, i);
                return cut;
            }
        throw new InvalidOperationException("fixture jpeg has no EOI");
    }

    [Fact]
    public void Repair_is_registered_and_available_when_wic_is_present()
    {
        var forced = Available().Find("img-repair")!;
        Assert.NotNull(forced.Runner);
        Assert.True(forced.Availability.Available, forced.Availability.Text);
        Assert.Contains(ToolRegistry.DiscoverProviders(typeof(ImageRepairProvider).Assembly), p => p is ImageRepairProvider);
        Assert.Equal(new[] { "auto", "png", "jpg" }, forced.Entry.Options.Single(o => o.Key == "format").Choices);
        if (!OperatingSystem.IsWindows()) return;
        var real = Registry().Find("img-repair")!;
        Assert.True(real.Availability.Available, real.Availability.Text);
    }

    [Fact]
    public async Task A_jpeg_missing_its_eoi_is_repaired_to_the_same_size()
    {
        var d = Dir();
        var src = IoPath.Combine(d, "cut.jpg");
        var raw = WithoutEoi(Jpeg(24, 16));
        Assert.False(raw[^2] == 0xFF && raw[^1] == 0xD9);
        IoFile.WriteAllBytes(src, raw);
        var r = await Repair(src, Dir());
        Assert.True(r.Ok, r.Error);
        Assert.Equal(ToolOutcome.Ok, r.Outcome);
        var o = Assert.Single(r.Outputs);
        Assert.EndsWith("-repaired.jpg", o, StringComparison.OrdinalIgnoreCase);
        Assert.True(IsJpg(o));
        var info = SImage.Identify(o);
        Assert.Equal((24, 16), (info.Width, info.Height));
        var tail = IoFile.ReadAllBytes(o);
        Assert.Equal(0xFF, tail[^2]);
        Assert.Equal(0xD9, tail[^1]);
    }

    [Fact]
    public async Task Trailing_garbage_after_a_jpeg_eoi_and_a_png_iend_is_dropped()
    {
        var d = Dir();
        var jpg = IoPath.Combine(d, "junk.jpg");
        var png = IoPath.Combine(d, "junk.png");
        var j = Jpeg();
        var p = Png();
        IoFile.WriteAllBytes(jpg, j.Concat(System.Text.Encoding.ASCII.GetBytes("TRAILJUNKXX")).ToArray());
        IoFile.WriteAllBytes(png, p.Concat(System.Text.Encoding.ASCII.GetBytes("TRAILJUNKXX")).ToArray());

        var rj = await Repair(jpg, Dir());
        Assert.True(rj.Ok, rj.Error);
        Assert.DoesNotContain("TRAILJUNKXX", System.Text.Encoding.ASCII.GetString(IoFile.ReadAllBytes(rj.Outputs[0])));
        Assert.Equal((24, 16), (SImage.Identify(rj.Outputs[0]).Width, SImage.Identify(rj.Outputs[0]).Height));

        var rp = await Repair(png, Dir());
        Assert.True(rp.Ok, rp.Error);
        Assert.EndsWith("-repaired.png", rp.Outputs[0], StringComparison.OrdinalIgnoreCase);
        Assert.True(IsPng(rp.Outputs[0]));
        Assert.DoesNotContain("TRAILJUNKXX", System.Text.Encoding.ASCII.GetString(IoFile.ReadAllBytes(rp.Outputs[0])));
        using var back = Open(rp.Outputs[0]);
        Assert.Equal((20, 12), (back.Width, back.Height));
        AssertClose(new Rgba32(255, 0, 0, 255), back[1, 1], 0, "png pixel");
    }

    [Fact]
    public async Task Format_png_forces_a_png_even_for_a_jpeg()
    {
        var d = Dir();
        var src = IoPath.Combine(d, "a.jpg");
        IoFile.WriteAllBytes(src, Jpeg(8, 8));
        var r = await Repair(src, Dir(), "png");
        Assert.True(r.Ok, r.Error);
        Assert.True(IsPng(r.Outputs[0]));
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("random")]
    public async Task Empty_or_random_bytes_fail_and_leave_no_file(string kind)
    {
        var d = Dir();
        var outDir = IoPath.Combine(d, "out");
        var src = IoPath.Combine(d, kind + ".jpg");
        if (kind == "empty") IoFile.WriteAllBytes(src, Array.Empty<byte>());
        else IoFile.WriteAllBytes(src, Enumerable.Range(0, 64).Select(i => (byte)(i * 17)).ToArray());
        var r = await Repair(src, outDir);
        Assert.False(r.Ok);
        Assert.Equal(ToolOutcome.Failed, r.Outcome);
        Assert.Contains(kind == "empty" ? "0 byte" : "random", r.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(IoPath.GetFileName(src), r.Error, StringComparison.OrdinalIgnoreCase);
        if (IoDirectory.Exists(outDir))
            Assert.Empty(IoDirectory.GetFiles(outDir));
    }

    [Fact]
    public void A_truncated_scan_is_padded_and_does_not_throw_past_the_runner()
    {
        var jpg = Jpeg(32, 24);
        var cut = jpg.Length > 40 ? jpg.Take(jpg.Length * 2 / 3).ToArray() : jpg;
        if (cut.Length >= 2 && cut[^2] == 0xFF && cut[^1] == 0xD9)
            cut = cut.Take(cut.Length - 2).ToArray();
        var prepared = ImageRepair.PrepareJpeg(cut);
        Assert.Equal(0xFF, prepared[^2]);
        Assert.Equal(0xD9, prepared[^1]);
        var d = Dir();
        var src = IoPath.Combine(d, "short.jpg");
        var outDir = IoPath.Combine(d, "out");
        IoFile.WriteAllBytes(src, cut);
        var reg = Available();
        var tool = reg.Find("img-repair")!;
        var r = ToolRunner.RunAsync(
            tool,
            new ToolRequest(new[] { src }, outDir, new Dictionary<string, string>()),
            null,
            CancellationToken.None).GetAwaiter().GetResult();
        Assert.True(r.Outcome is ToolOutcome.Ok or ToolOutcome.Failed, r.Error);
        if (r.Ok)
            Assert.True(SImage.Identify(r.Outputs[0]).Width > 0);
        else if (IoDirectory.Exists(outDir))
            Assert.Empty(IoDirectory.GetFiles(outDir));
    }
}

using NetieSpace.Apps.Image;
using NetieSpace.Apps.Tools;
using NetieSpace.Apps.Tools.Catalog;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using static NetieSpace.Tests.ImageToolTestSupport;
using SImage = SixLabors.ImageSharp.Image;

namespace NetieSpace.Tests;

/// <summary>img-photo-editor: filters, sliders, geometry, caption, and the live preview.</summary>
public class ImagePhotoEditorTests
{
    private static string Dir() => ToolTestSupport.NewTempDir();

    private static Dictionary<string, string> O(params (string K, string V)[] kv) =>
        kv.ToDictionary(x => x.K, x => x.V, StringComparer.Ordinal);

    private static Image<Rgba32> Solid(int w, int h, byte r, byte g, byte b)
    {
        var img = new Image<Rgba32>(w, h);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                img[x, y] = new Rgba32(r, g, b, 255);
        return img;
    }

    private static Image<Rgba32> Edit(Image<Rgba32> src, params (string K, string V)[] kv)
    {
        var copy = src.Clone();
        ImagePhotoEditor.Apply(copy, O(kv));
        return copy;
    }

    [Fact]
    public void Catalog_options_match_the_editor_and_labels_are_not_how_to_copy()
    {
        var e = ImageCatalog.Entries.Single(x => x.Id == "img-photo-editor");
        Assert.Equal(EngineLicense.Apache2, e.Engine.License);
        Assert.Contains("ImageSharp", e.Engine.Name);
        Assert.Equal(
            new[] { "filter", "brightness", "contrast", "saturation", "warmth", "sharpen", "vignette", "rotate", "flip", "text", "position", "quality" },
            e.Options.Select(o => o.Key).ToArray());
        Assert.Equal("none", e.Options.Single(o => o.Key == "filter").Default);
        Assert.Contains("doc-clear", e.Options.Single(o => o.Key == "filter").Choices!);
        Assert.Equal(-100, e.Options.Single(o => o.Key == "brightness").Min);
        Assert.Equal(100, e.Options.Single(o => o.Key == "brightness").Max);
        Assert.Equal(0, e.Options.Single(o => o.Key == "sharpen").Min);
        Assert.Equal("92", e.Options.Single(o => o.Key == "quality").Default);
        Assert.Equal("bottom-center", e.Options.Single(o => o.Key == "position").Default);
        Assert.All(e.Options, o =>
        {
            Assert.DoesNotContain("how", o.Label, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("click", o.Label, StringComparison.OrdinalIgnoreCase);
        });
        var reg = ToolRegistry.Load(probe: FuncProbe.AlwaysPresent());
        var tool = reg.Find("img-photo-editor")!;
        Assert.NotNull(tool.Runner);
        Assert.True(tool.Availability.Available, tool.Availability.Text);
        Assert.Contains(ToolRegistry.DiscoverProviders(typeof(ImagePhotoEditorProvider).Assembly), p => p is ImagePhotoEditorProvider);
    }

    [Fact]
    public void The_real_windows_probe_reports_the_editor_available()
    {
        if (!OperatingSystem.IsWindows()) return;
        var t = Registry().Find("img-photo-editor")!;
        Assert.True(t.Availability.Available, t.Availability.Text);
        Assert.NotNull(t.Runner);
    }

    [Fact]
    public void An_untouched_png_keeps_every_pixel()
    {
        using var src = Solid(8, 6, 20, 40, 60);
        using var img = Edit(src);
        Assert.Equal(src[3, 2], img[3, 2]);
        Assert.Equal((8, 6), (img.Width, img.Height));
    }

    [Fact]
    public void Black_and_white_uses_rec709_luminance()
    {
        using var src = Solid(4, 4, 255, 0, 0);
        using var img = Edit(src, ("filter", "bw"));
        Assert.Equal(new Rgba32(54, 54, 54, 255), img[1, 1]);
    }

    [Fact]
    public void Sepia_of_pure_red_is_the_standard_matrix()
    {
        using var src = Solid(4, 4, 255, 0, 0);
        using var img = Edit(src, ("filter", "sepia"));
        Assert.Equal(new Rgba32(100, 89, 69, 255), img[0, 0]);
    }

    [Fact]
    public void Vivid_increases_chroma_of_a_muted_red()
    {
        using var src = Solid(4, 4, 160, 100, 100);
        using var img = Edit(src, ("filter", "vivid"));
        int Spread(Rgba32 p) => Math.Max(p.R, Math.Max(p.G, p.B)) - Math.Min(p.R, Math.Min(p.G, p.B));
        Assert.True(Spread(img[1, 1]) > Spread(src[1, 1]));
        Assert.True(img[1, 1].R > img[1, 1].G);
    }

    [Fact]
    public void Warm_and_cool_push_grey_toward_orange_and_blue()
    {
        using var src = Solid(4, 4, 128, 128, 128);
        using var warm = Edit(src, ("filter", "warm"));
        using var cool = Edit(src, ("filter", "cool"));
        Assert.True(warm[0, 0].R > warm[0, 0].G && warm[0, 0].G > warm[0, 0].B);
        Assert.True(cool[0, 0].B > cool[0, 0].G && cool[0, 0].G > cool[0, 0].R);
    }

    [Fact]
    public void Doc_clear_turns_paper_white_and_ink_black()
    {
        using var src = new Image<Rgba32>(40, 40);
        for (var y = 0; y < 40; y++)
            for (var x = 0; x < 40; x++)
                src[x, y] = x >= 12 && x < 28 && y >= 12 && y < 28
                    ? new Rgba32(40, 40, 40, 255)
                    : new Rgba32(180, 180, 180, 255);
        using var img = Edit(src, ("filter", "doc-clear"));
        Assert.Equal(new Rgba32(255, 255, 255, 255), img[2, 2]);
        Assert.Equal(new Rgba32(0, 0, 0, 255), img[20, 20]);
    }

    [Theory]
    [InlineData(50, 100, 228)]
    [InlineData(-100, 128, 0)]
    [InlineData(100, 10, 255)]
    public void Brightness_is_an_offset_of_the_full_range(int amount, byte start, byte expect)
    {
        using var src = Solid(3, 3, start, start, start);
        using var img = Edit(src, ("brightness", amount.ToString()));
        Assert.Equal(expect, img[1, 1].R);
        Assert.Equal(expect, img[1, 1].G);
    }

    [Fact]
    public void Contrast_scales_around_mid_grey()
    {
        using var src = Solid(6, 2, 64, 64, 64);
        src[3, 0] = new Rgba32(192, 192, 192, 255);
        using var flat = Edit(src, ("contrast", "-100"));
        Assert.Equal(new Rgba32(128, 128, 128, 255), flat[0, 0]);
        using var strong = Edit(src, ("contrast", "100"));
        Assert.Equal(0, strong[0, 0].R);
        Assert.Equal(255, strong[3, 0].R);
    }

    [Fact]
    public void Saturation_minus_100_is_grey_and_plus_100_doubles_chroma()
    {
        using var src = Solid(4, 4, 255, 0, 0);
        using var grey = Edit(src, ("saturation", "-100"));
        Assert.Equal(new Rgba32(54, 54, 54, 255), grey[0, 0]);
        using var rich = Edit(src, ("saturation", "100"));
        Assert.Equal(255, rich[0, 0].R);
        Assert.Equal(0, rich[0, 0].G);
    }

    [Fact]
    public void Warmth_100_shifts_grey_by_48_toward_orange()
    {
        using var src = Solid(4, 4, 128, 128, 128);
        using var img = Edit(src, ("warmth", "100"));
        Assert.Equal(new Rgba32(176, 128, 80, 255), img[1, 1]);
    }

    [Fact]
    public void Sharpen_100_deepens_a_step_edge()
    {
        using var src = new Image<Rgba32>(10, 10);
        for (var y = 0; y < 10; y++)
            for (var x = 0; x < 10; x++)
                src[x, y] = new Rgba32(x < 5 ? (byte)64 : (byte)192, x < 5 ? (byte)64 : (byte)192, x < 5 ? (byte)64 : (byte)192, 255);
        using var img = Edit(src, ("sharpen", "100"));
        Assert.Equal(64, img[1, 5].R);
        Assert.Equal(0, img[4, 5].R);
        Assert.Equal(255, img[5, 5].R);
    }

    [Fact]
    public void Vignette_leaves_the_centre_and_darkens_the_corner()
    {
        using var src = Solid(21, 21, 200, 200, 200);
        using var img = Edit(src, ("vignette", "100"));
        Assert.Equal(200, img[10, 10].R);
        Assert.Equal(0, img[0, 0].R);
    }

    [Fact]
    public void Rotate_90_moves_the_top_left_pixel_and_swaps_the_sides()
    {
        using var src = new Image<Rgba32>(40, 20, new Rgba32(255, 255, 255, 255));
        src[0, 0] = new Rgba32(255, 0, 0, 255);
        src[39, 0] = new Rgba32(0, 255, 0, 255);
        using var img = Edit(src, ("rotate", "90"));
        Assert.Equal((20, 40), (img.Width, img.Height));
        Assert.Equal(new Rgba32(255, 0, 0, 255), img[19, 0]);
        Assert.Equal(new Rgba32(0, 255, 0, 255), img[19, 39]);
    }

    [Fact]
    public void Flip_horizontal_and_vertical_swap_the_named_edges()
    {
        using var src = new Image<Rgba32>(8, 6, new Rgba32(0, 0, 0, 255));
        src[0, 0] = new Rgba32(255, 0, 0, 255);
        src[0, 5] = new Rgba32(0, 0, 255, 255);
        using var h = Edit(src, ("flip", "horizontal"));
        Assert.Equal(new Rgba32(255, 0, 0, 255), h[7, 0]);
        Assert.Equal(new Rgba32(0, 0, 0, 255), h[0, 0]);
        using var v = Edit(src, ("flip", "vertical"));
        Assert.Equal(new Rgba32(255, 0, 0, 255), v[0, 5]);
        Assert.Equal(new Rgba32(0, 0, 255, 255), v[0, 0]);
    }

    [Fact]
    public void A_caption_is_drawn_at_the_bottom_and_leaves_the_top_clear()
    {
        using var src = Solid(160, 90, 30, 30, 30);
        using var img = Edit(src, ("text", "Hi"), ("position", "bottom-center"));
        var top = 0;
        var bottom = 0;
        for (var x = 0; x < img.Width; x++)
        {
            if (img[x, 2] != src[x, 2]) top++;
            if (img[x, img.Height - 8] != src[x, img.Height - 8]) bottom++;
        }
        Assert.Equal(0, top);
        Assert.True(bottom > 4, "caption pixels at the bottom: " + bottom);
    }

    [Fact]
    public async Task The_runner_writes_a_png_and_a_lower_quality_jpg_is_smaller()
    {
        var d = Dir();
        var png = CornerImage(d, "pic.png");
        var r = await Run("img-photo-editor", new[] { png }, Dir(), ("filter", "bw"));
        Assert.True(r.Ok, r.Error);
        Assert.Equal(ToolOutcome.Ok, r.Outcome);
        var o = Assert.Single(r.Outputs);
        Assert.EndsWith("-edited.png", o, StringComparison.OrdinalIgnoreCase);
        using var img = Open(o);
        Assert.Equal(img[0, 0].R, img[0, 0].G);

        var noisy = NoisyImage(d, "n.jpg", "jpg", 80, 60);
        var hi = await Run("img-photo-editor", new[] { noisy }, Dir(), ("quality", "92"));
        var lo = await Run("img-photo-editor", new[] { noisy }, Dir(), ("quality", "30"));
        Assert.True(hi.Ok, hi.Error);
        Assert.True(lo.Ok, lo.Error);
        Assert.True(new FileInfo(lo.Outputs[0]).Length < new FileInfo(hi.Outputs[0]).Length);
    }

    [Fact]
    public void Live_preview_matches_the_black_and_white_run_and_a_rotate()
    {
        var d = Dir();
        var src = CornerImage(d, "pic.png", 40, 20);
        using var flow = FlowSource.Open(src);
        var frame = flow.After("img-photo-editor", O(("filter", "bw")));
        using var preview = SImage.Load<Rgba32>(frame.Png);
        Assert.Equal((40, 20), (frame.PixelWidth, frame.PixelHeight));
        Assert.Equal(preview[0, 0].R, preview[0, 0].G);
        Assert.Equal(preview[0, 0].G, preview[0, 0].B);

        var turned = flow.After("img-photo-editor", O(("rotate", "90")));
        Assert.Equal((20, 40), (turned.PixelWidth, turned.PixelHeight));
        using var turnedPng = SImage.Load<Rgba32>(turned.Png);
        Assert.Equal((20, 40), (turnedPng.Width, turnedPng.Height));
        Assert.Equal(new Rgba32(255, 0, 0, 255), turnedPng[19, 0]);

        var measured = ImageFlow.Measure(src, "img-photo-editor", O(("rotate", "180"), ("filter", "sepia")));
        Assert.Null(measured.Error);
        Assert.True(measured.Bytes > 0);
        Assert.Equal((40, 20), (measured.PixelWidth, measured.PixelHeight));
        Assert.Equal(FlowStage.BeforeAfter, ImageFlow.StageOf("img-photo-editor"));
        Assert.True(ImageFlow.ShowsSize("img-photo-editor"));
        Assert.Equal(3, ImagePresets.For("img-photo-editor").Count);
    }

    [Fact]
    public void Exif_orientation_is_baked_in_before_the_filter()
    {
        var d = Dir();
        var path = IoPath.Combine(d, "turned.jpg");
        using (var img = new Image<Rgba32>(40, 20, new Rgba32(255, 255, 255, 255)))
        {
            img[0, 0] = new Rgba32(255, 0, 0, 255);
            img.Metadata.ExifProfile = new SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifProfile();
            img.Metadata.ExifProfile.SetValue(SixLabors.ImageSharp.Metadata.Profiles.Exif.ExifTag.Orientation, (ushort)6);
            img.Save(path, new SixLabors.ImageSharp.Formats.Jpeg.JpegEncoder { Quality = 100 });
        }
        var file = ImagePhotoEditor.EditFile(path, O(("filter", "none")));
        using var outImg = SImage.Load<Rgba32>(file.Bytes);
        Assert.Equal(20, outImg.Width);
        Assert.Equal(40, outImg.Height);
    }
}

#if WINDOWS
public class ImageWicBridgeTests
{
    [Fact]
    public async Task Tiff_round_trips_through_convert_to_jpg_and_the_photo_editor()
    {
        var dir = ToolTestSupport.NewTempDir();
        var tiff = WriteTiff(dir);
        var jpg = await Run("img-to-jpg", new[] { tiff }, ToolTestSupport.NewTempDir(), ("quality", "95"));
        Assert.True(jpg.Ok, jpg.Error);
        Assert.True(IsJpg(jpg.Outputs[0]));
        using (var decoded = Open(jpg.Outputs[0]))
        {
            Assert.Equal((32, 16), (decoded.Width, decoded.Height));
            AssertClose(new Rgba32(255, 0, 0, 255), decoded[4, 8], 18, "red half");
            AssertClose(new Rgba32(0, 255, 0, 255), decoded[24, 8], 18, "green half");
        }

        var edited = await Run("img-photo-editor", new[] { tiff }, ToolTestSupport.NewTempDir(), ("rotate", "90"), ("filter", "none"));
        Assert.True(edited.Ok, edited.Error);
        Assert.EndsWith("-edited.png", edited.Outputs[0], StringComparison.OrdinalIgnoreCase);
        using var png = Open(edited.Outputs[0]);
        Assert.Equal((16, 32), (png.Width, png.Height));
        AssertClose(new Rgba32(255, 0, 0, 255), png[7, 4], 2, "rotated red");
    }

    private static string WriteTiff(string dir)
    {
        var path = IoPath.Combine(dir, "scan.tif");
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                const int w = 32, h = 16;
                var pixels = new byte[w * h * 4];
                for (var y = 0; y < h; y++)
                    for (var x = 0; x < w; x++)
                    {
                        var o = (y * w + x) * 4;
                        var red = x < w / 2;
                        pixels[o] = 0;
                        pixels[o + 1] = red ? (byte)0 : (byte)255;
                        pixels[o + 2] = red ? (byte)255 : (byte)0;
                        pixels[o + 3] = 255;
                    }
                var bmp = System.Windows.Media.Imaging.BitmapSource.Create(
                    w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, w * 4);
                var enc = new System.Windows.Media.Imaging.TiffBitmapEncoder
                {
                    Compression = System.Windows.Media.Imaging.TiffCompressOption.None,
                };
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                using var fs = IoFile.Create(path);
                enc.Save(fs);
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        if (error is not null) throw error;
        return path;
    }
}
#endif

using System.Text;
using NetieSpace.Apps.Tools;
using NetieSpace.Apps.Video;
using static NetieSpace.Tests.VideoToolTestSupport;

namespace NetieSpace.Tests;

/// <summary>Multi-image GIF creator and GIF studio: real files, read back with ffprobe.</summary>
public class VideoGifCreatorTests
{
    [Fact]
    public void Catalog_exposes_gif_creator_and_studio_options()
    {
        var creator = Registry.Find("vid-to-gif")!.Entry;
        Assert.Equal(int.MaxValue, creator.MaxFiles);
        Assert.Contains(creator.Options, o => o.Key == "loop" && o.Kind == ToolOptionKind.Int && o.Default == "0" && o.Min == 0 && o.Max == 20);
        Assert.Contains(creator.Options, o => o.Key == "boomerang" && o.Kind == ToolOptionKind.Bool && o.Default == "false");
        Assert.Contains(creator.Options, o => o.Key == "text" && o.Kind == ToolOptionKind.Text && o.Default is null);

        var studio = Registry.Find("vid-gif-editor")!.Entry;
        Assert.Contains(studio.Options, o => o.Key == "reverse" && o.Kind == ToolOptionKind.Bool && o.Default == "false");
        Assert.Contains(studio.Options, o => o.Key == "boomerang" && o.Kind == ToolOptionKind.Bool);
        Assert.Contains(studio.Options, o => o.Key == "loop" && o.Kind == ToolOptionKind.Int && o.Max == 20);
        Assert.Contains(studio.Options, o => o.Key == "text" && o.Kind == ToolOptionKind.Text);
    }

    [Fact]
    public void ToGif_stacks_stills_into_one_even_gif_and_boomerang_doubles_the_frames()
    {
        var dir = NewDir();
        var red = ColorPng(dir, "red.png", "red", "80x60");
        var green = ColorPng(dir, "green.png", "green", "100x40");
        var blue = ColorPng(dir, "blue.png", "blue", "50x90");
        var before = IoFile.ReadAllBytes(red);
        var outDir = IoPath.Combine(dir, "out");

        var gif = RunOk1("vid-to-gif", outDir, new[] { red, green, blue }, ("fps", "10"), ("width", "160"), ("loop", "0"));
        var info = Probe(gif);
        Assert.Equal("gif", info.VideoCodec);
        Assert.Null(info.AudioCodec);
        Assert.Equal(160, info.Width);
        Assert.Equal(120, info.Height);
        Assert.Equal(0, info.Width % 2);
        Assert.Equal(0, info.Height % 2);
        var frames = CountFrames(gif);
        Assert.InRange(frames, 3, 5);
        Assert.Equal(0, GifLoop(gif));
        Assert.Equal(before, IoFile.ReadAllBytes(red));
        Assert.NotEqual(FrameMean(gif, 0), FrameMean(gif, frames - 1));

        var boom = RunOk1("vid-to-gif", IoPath.Combine(dir, "boom"), new[] { red, green, blue },
            ("fps", "10"), ("width", "160"), ("boomerang", "true"), ("loop", "4"));
        var boomFrames = CountFrames(boom);
        Assert.InRange(boomFrames, frames * 2 - 1, frames * 2 + 2);
        Assert.Equal(4, GifLoop(boom));
        Assert.True(MeanAbsDiff(FrameGray(gif, 0), FrameGray(boom, 0)) < 8);
    }

    [Fact]
    public void ToGif_video_keeps_the_window_and_takes_loop_boomerang_and_caption()
    {
        var dir = NewDir();
        var input = MakeVideo(dir, "clip.mp4", seconds: 1, rate: 10);
        var plain = RunOk1("vid-to-gif", IoPath.Combine(dir, "plain"), new[] { input },
            ("fps", "8"), ("width", "160"), ("duration", "1"), ("loop", "3"));
        Assert.Equal("gif", Probe(plain).VideoCodec);
        Assert.InRange(CountFrames(plain), 6, 10);
        Assert.Equal(3, GifLoop(plain));

        var boom = RunOk1("vid-to-gif", IoPath.Combine(dir, "boom"), new[] { input },
            ("fps", "8"), ("width", "160"), ("duration", "1"), ("boomerang", "true"));
        Assert.InRange(CountFrames(boom), CountFrames(plain) * 2 - 2, CountFrames(plain) * 2 + 3);

        var caption = RunOk1("vid-to-gif", IoPath.Combine(dir, "cap"), new[] { input },
            ("fps", "8"), ("width", "160"), ("duration", "1"), ("text", "Hi"));
        Assert.True(MeanAbsDiff(FrameGray(plain, 0), FrameGray(caption, 0)) > 1.5);
    }

    [Fact]
    public void ToGif_refuses_an_unreadable_picture_and_a_mix()
    {
        var dir = NewDir();
        var bad = IoPath.Combine(dir, "bad.png");
        IoFile.WriteAllBytes(bad, new byte[] { 1, 2, 3, 4, 5 });
        var refused = Run("vid-to-gif", IoPath.Combine(dir, "out"), new[] { bad });
        Assert.False(refused.Ok);
        Assert.Contains("could not be read", refused.Error);
        Assert.Empty(IoDirectory.Exists(IoPath.Combine(dir, "out")) ? IoDirectory.GetFiles(IoPath.Combine(dir, "out")) : Array.Empty<string>());

        var png = ColorPng(dir, "ok.png", "red", "32x32");
        var clip = MakeVideo(dir, "clip.mp4", seconds: 1);
        var mix = Run("vid-to-gif", IoPath.Combine(dir, "mix"), new[] { clip, png });
        Assert.False(mix.Ok);
        Assert.Contains("not both", mix.Error);
    }

    [Fact]
    public async Task GifStudio_reverse_boomerang_caption_fps_and_progress_and_cleans_up()
    {
        var dir = NewDir();
        var clip = MakeVideo(dir, "clip.mp4", seconds: 2, rate: 10);
        var plain = RunOk1("vid-gif-editor", IoPath.Combine(dir, "plain"), new[] { clip },
            ("fps", "8"), ("width", "160"), ("duration", "1"));
        Assert.InRange(CountFrames(plain), 6, 10);

        var tones = TwoTone(dir);
        var forward = RunOk1("vid-gif-editor", IoPath.Combine(dir, "fwd"), new[] { tones },
            ("fps", "8"), ("width", "160"));
        var reversed = RunOk1("vid-gif-editor", IoPath.Combine(dir, "rev"), new[] { tones },
            ("fps", "8"), ("width", "160"), ("reverse", "true"));
        Assert.True(FrameMean(forward, 0) > FrameMean(reversed, 0) + 20);

        var boom = RunOk1("vid-gif-editor", IoPath.Combine(dir, "boom"), new[] { clip },
            ("fps", "8"), ("width", "160"), ("duration", "1"), ("boomerang", "true"), ("loop", "2"));
        Assert.InRange(CountFrames(boom), CountFrames(plain) * 2 - 2, CountFrames(plain) * 2 + 3);
        Assert.Equal(2, GifLoop(boom));

        var caption = RunOk1("vid-gif-editor", IoPath.Combine(dir, "cap"), new[] { clip },
            ("fps", "8"), ("width", "160"), ("duration", "1"), ("text", "Hi"));
        Assert.True(MeanAbsDiff(FrameGray(plain, 0), FrameGray(caption, 0)) > 1.5);

        var progress = new ListProgress();
        var tool = Registry.Find("vid-gif-editor")!;
        var req = new ToolRequest(new[] { clip }, IoPath.Combine(dir, "prog"),
            new Dictionary<string, string> { ["fps"] = "8", ["width"] = "160", ["duration"] = "1" });
        var ran = await ToolRunner.RunAsync(tool, req, progress, CancellationToken.None);
        Assert.True(ran.Ok, ran.Error);
        Assert.Contains(progress.Reports, p => p.Percent is > 0 and < 100);

        var before = CaptionTemps();
        var bad = IoPath.Combine(dir, "bad.gif");
        IoFile.WriteAllBytes(bad, Encoding.ASCII.GetBytes("GIF89a-not-really"));
        var failed = Run("vid-gif-editor", IoPath.Combine(dir, "fail"), new[] { bad }, ("text", "Hi"));
        Assert.False(failed.Ok);
        Assert.Empty(IoDirectory.Exists(IoPath.Combine(dir, "fail")) ? IoDirectory.GetFiles(IoPath.Combine(dir, "fail")) : Array.Empty<string>());
        Assert.Equal(before, CaptionTemps());
    }

    private static string TwoTone(string dir)
    {
        var path = IoPath.Combine(dir, "twotone.mp4");
        var (code, _, err) = Exec("ffmpeg", "-y", "-v", "error",
            "-f", "lavfi", "-i", "color=c=red:s=320x180:r=10:d=1",
            "-f", "lavfi", "-i", "color=c=blue:s=320x180:r=10:d=1",
            "-filter_complex", "[0:v][1:v]concat=n=2:v=1:a=0",
            "-t", "2", path);
        Assert.True(code == 0, err);
        return path;
    }

    private static string ColorPng(string dir, string name, string color, string size)
    {
        var path = IoPath.Combine(dir, name);
        var (code, _, err) = Exec("ffmpeg", "-y", "-v", "error", "-f", "lavfi", "-i",
            "color=c=" + color + ":s=" + size + ":r=1", "-frames:v", "1", path);
        Assert.True(code == 0, err);
        return path;
    }

    private static int GifLoop(string path)
    {
        var bytes = IoFile.ReadAllBytes(path);
        var marker = Encoding.ASCII.GetBytes("NETSCAPE2.0");
        for (var i = 0; i + marker.Length + 5 < bytes.Length; i++)
        {
            var hit = true;
            for (var j = 0; j < marker.Length; j++)
                if (bytes[i + j] != marker[j]) { hit = false; break; }
            if (!hit) continue;
            var k = i + marker.Length;
            if (bytes[k] == 3 && bytes[k + 1] == 1)
                return bytes[k + 2] | (bytes[k + 3] << 8);
        }
        throw new InvalidOperationException("GIF has no NETSCAPE loop block: " + path);
    }

    private static int FrameMean(string path, int n)
    {
        var gray = FrameGray(path, n);
        return (int)gray.Average(b => (int)b);
    }

    private static int CaptionTemps()
    {
        var n = 0;
        foreach (var dir in new[] { Path.GetTempPath(), AppContext.BaseDirectory })
        {
            if (!Directory.Exists(dir)) continue;
            n += Directory.GetFiles(dir, "_ns_gifcap_*").Length;
        }
        return n;
    }
}

using NetieSpace.Helpers;
using NetieSpace.Models;
using NetieSpace.Services;
using Shell = NetieSpace.Apps.Shell;
using static NetieSpace.Tests.VideoToolTestSupport;

namespace NetieSpace.Tests;

/// <summary>Issue 338: audio peek kind, trim that keeps the container, original bytes left alone.</summary>
public class AudioPeekTests
{
    [Theory]
    [InlineData(".mp3")]
    [InlineData(".wav")]
    [InlineData(".m4a")]
    [InlineData(".aac")]
    [InlineData(".flac")]
    [InlineData(".ogg")]
    public void Audio_extensions_parse_as_audio_not_shell(string ext)
    {
        Assert.Equal(PreviewKind.Audio, ContentParserService.KindForExtension(ext));
        Assert.Equal(PreviewKind.Audio, ContentParserService.KindForExtension(ext.TrimStart('.').ToUpperInvariant()));
        Assert.Equal(Shell.AppIdentity.Video, Shell.PeekBridge.ForKind("Audio"));
    }

    [Fact]
    public void Parser_uses_the_audio_kind_before_shell_info()
    {
        Assert.Equal(PreviewKind.Unknown, ContentParserService.KindForExtension(".mp4"));
        Assert.Equal(PreviewKind.Unknown, ContentParserService.KindForExtension(".exe"));
        var src = File.ReadAllText(Path.Combine(ProjectRoot.Find(), "src", "NetieSpace", "Services", "ContentParserService.cs"));
        var audio = src.IndexOf("KindForExtension(extension) == PreviewKind.Audio", StringComparison.Ordinal);
        var shell = src.LastIndexOf("ShellInfoPreview.Build(filePath)", StringComparison.Ordinal);
        Assert.True(audio >= 0 && shell > audio, "audio must be classified before the ShellInfo fallback");
    }

    [Fact]
    public void Trim_catalog_accepts_audio_extensions()
    {
        var types = Registry.Find("vid-trim")!.Entry.AcceptedTypes;
        foreach (var ext in new[] { ".mp3", ".wav", ".m4a", ".aac", ".flac", ".ogg" })
            Assert.Contains(ext, types);
    }

    [Theory]
    [InlineData("tone.mp3", ".mp3")]
    [InlineData("tone.wav", ".wav")]
    [InlineData("tone.m4a", ".m4a")]
    [InlineData("tone.aac", ".aac")]
    [InlineData("tone.flac", ".flac")]
    [InlineData("tone.ogg", ".ogg")]
    [InlineData("clip.mp4", ".mp4")]
    [InlineData("clip.mov", ".mp4")]
    public void SiblingOutput_keeps_an_audio_extension(string name, string ext)
    {
        var input = Path.Combine(@"C:\clips", name);
        var output = FfmpegService.SiblingOutput(input, "trim");
        Assert.Equal(ext, Path.GetExtension(output).ToLowerInvariant());
        Assert.NotEqual(Path.GetFullPath(input), Path.GetFullPath(output));
        Assert.Contains("_trim_", Path.GetFileName(output));
    }

    [Fact]
    public async Task Ffmpeg_trim_writes_a_new_wav_and_leaves_the_original_bytes()
    {
        var dir = NewDir();
        var input = MakeAudio(dir, "tone.wav", seconds: 2);
        var before = IoFile.ReadAllBytes(input);
        var ffmpeg = new FfmpegService();
        Assert.True(ffmpeg.IsAvailable);
        var result = await ffmpeg.TrimAsync(input, TimeSpan.FromSeconds(0.4), TimeSpan.FromSeconds(1.2));
        Assert.True(result.Success, result.Error);
        Assert.EndsWith(".wav", result.OutputPath, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(IoPath.GetFullPath(input), IoPath.GetFullPath(result.OutputPath!));
        Assert.Equal(before, IoFile.ReadAllBytes(input));
        var info = Probe(result.OutputPath!);
        Assert.Equal("pcm_s16le", info.AudioCodec);
        Assert.Null(info.VideoCodec);
        Assert.InRange(info.Duration, 0.55, 1.05);
    }

    [Theory]
    [InlineData("tone.wav", "pcm_s16le")]
    [InlineData("tone.mp3", "mp3")]
    public void Vid_trim_on_audio_keeps_the_container_and_the_original(string name, string codec)
    {
        var dir = NewDir();
        var input = MakeAudio(dir, name, seconds: 3);
        var before = IoFile.ReadAllBytes(input);
        var output = RunOk1("vid-trim", IoPath.Combine(dir, "out"), new[] { input }, ("start", "0.5"), ("end", "1.5"));
        Assert.Equal(IoPath.GetExtension(input), IoPath.GetExtension(output), StringComparer.OrdinalIgnoreCase);
        var info = Probe(output);
        Assert.Equal(codec, info.AudioCodec);
        Assert.Null(info.VideoCodec);
        Assert.InRange(info.Duration, 0.8, 1.3);
        Assert.Equal(before, IoFile.ReadAllBytes(input));
        Assert.NotEqual(IoPath.GetFullPath(input), IoPath.GetFullPath(output));
    }
}

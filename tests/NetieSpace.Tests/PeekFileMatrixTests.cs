using System.IO.Compression;
using System.Text;
using NetieSpace.Helpers;
using NetieSpace.Models;
using NetieSpace.Services;

namespace NetieSpace.Tests;

/// <summary>
/// Epic 359 ticket 6: every claimed type, plus corrupt, large and non-ASCII names, shows
/// content or details -- never a blank pane. Pure (no WPF); Windows CI also drives the exe.
/// </summary>
public sealed class PeekFileMatrixTests : IDisposable
{
    private readonly string _dir = IoDirectory.CreateTempSubdirectory("peek-matrix-").FullName;

    public void Dispose() => IoDirectory.Delete(_dir, recursive: true);

    private string Write(string name, byte[] bytes)
    {
        var path = IoPath.Combine(_dir, name);
        IoDirectory.CreateDirectory(IoPath.GetDirectoryName(path)!);
        IoFile.WriteAllBytes(path, bytes);
        return path;
    }

    private string Write(string name, string text) => Write(name, Encoding.UTF8.GetBytes(text));

    [Theory]
    [InlineData("hello.ts", "export const x = 1;\n", true)]
    [InlineData("cafe notes.ts", "let y: string = 'ok';\n", true)]
    [InlineData("你好.ts", "const z = 2;\n", true)]
    [InlineData("файлы/app.ts", "type A = number;\n", true)]
    public void Non_ascii_and_spaced_typescript_is_source(string name, string text, bool source)
    {
        var path = Write(name, text);
        Assert.Equal(source, FileSniffer.IsTypeScriptSource(path));
        Assert.True(IoFile.Exists(path));
    }

    [Fact]
    public void Non_ascii_unknown_text_is_shown()
    {
        var path = Write("很大.txt", "all:\n\techo héllo 你好\n");
        var content = FileSniffer.TextPreview(path, (text, cut) => $"<pre>{text}</pre>{cut}")!;
        Assert.Equal(PreviewKind.Html, content.Kind);
        Assert.Contains("héllo 你好", content.RawText);
        Assert.False(string.IsNullOrWhiteSpace(content.RenderedHtml));
    }

    [Fact]
    public void Non_ascii_skill_lists_and_renders()
    {
        var path = IoPath.Combine(_dir, "技能.skill");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            using var writer = new StreamWriter(zip.CreateEntry("SKILL.md").Open());
            writer.Write("# 标题\n\nDo the thing.");
        }
        var content = ArchivePreview.Build(path);
        Assert.Equal(PreviewKind.Html, content.Kind);
        Assert.Contains("标题", content.RenderedHtml);
        Assert.False(string.IsNullOrWhiteSpace(content.RawText));
    }

    [Fact]
    public void Large_unknown_text_is_cut_not_blank()
    {
        var path = Write("huge.log", new string('z', 2_000_000));
        var content = FileSniffer.TextPreview(path, (text, cut) => $"<pre>{text}</pre> cut={cut}", maxChars: 4000)!;
        Assert.Equal(PreviewKind.Html, content.Kind);
        Assert.StartsWith(new string('z', 4000), content.RawText);
        Assert.Contains("truncated", content.RawText);
        Assert.Contains("cut=True", content.RenderedHtml);
    }

    [Theory]
    [InlineData("坏了.zip", "this is not a zip")]
    [InlineData("empty.skill", "")]
    [InlineData("cut.zip", "PK\u0003\u0004 then nothing")]
    public void Corrupt_archive_still_says_so(string name, string bytes)
    {
        var content = ArchivePreview.Build(Write(name, bytes));
        Assert.Equal(PreviewKind.Html, content.Kind);
        Assert.Contains("could not be opened", content.RenderedHtml);
    }

    [Theory]
    [InlineData(".opus")]
    [InlineData(".wma")]
    [InlineData(".aiff")]
    [InlineData(".aif")]
    [InlineData(".flac")]
    [InlineData(".ogg")]
    public void Sound_types_are_audio(string ext) =>
        Assert.Equal(PreviewKind.Audio, ContentParserService.KindForExtension(ext));

    [Fact]
    public void Binary_unknown_is_left_to_details_not_text()
    {
        var path = Write("blob.weird", new byte[] { 0, 1, 2, 0, 255 });
        Assert.Null(FileSniffer.TextPreview(path, (t, c) => t));
    }
}

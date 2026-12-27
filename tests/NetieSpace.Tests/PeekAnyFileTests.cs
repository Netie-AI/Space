using System.IO.Compression;
using System.Text;
using NetieSpace.Helpers;
using NetieSpace.Models;
using NetieSpace.Services;

namespace NetieSpace.Tests;

/// <summary>Epic 359, tickets 1-4: any selected file shows its content or its details.</summary>
public sealed class PeekAnyFileTests : IDisposable
{
    private readonly string _dir = IoDirectory.CreateTempSubdirectory("peek-any-").FullName;

    public void Dispose() => IoDirectory.Delete(_dir, recursive: true);

    private string Write(string name, byte[] bytes)
    {
        var path = IoPath.Combine(_dir, name);
        IoFile.WriteAllBytes(path, bytes);
        return path;
    }

    private string Write(string name, string text) => Write(name, Encoding.UTF8.GetBytes(text));

    private string Zip(string name, params (string Entry, string Text)[] entries)
    {
        var path = IoPath.Combine(_dir, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entry, text) in entries)
        {
            using var writer = new StreamWriter(zip.CreateEntry(entry).Open());
            writer.Write(text);
        }
        return path;
    }

    // ── .skill and .zip ────────────────────────────────────────────────────────

    [Theory]
    [InlineData("a.skill", "SKILL.md")]
    [InlineData("b.skill", "my-skill/SKILL.md")]
    [InlineData("c.zip", "skill.MD")]
    public void Skill_lists_entries_and_renders_its_markdown_read_only(string name, string entry)
    {
        var path = Zip(name, (entry, "---\nname: demo\n---\n# Heading one\n\nDo the thing."), ("res/data.txt", "x"));
        var before = IoFile.ReadAllBytes(path);
        var content = ArchivePreview.Build(path);

        Assert.Equal(PreviewKind.Html, content.Kind);
        Assert.Contains(">Heading one</h1>", content.RenderedHtml);
        Assert.Contains("name: demo", content.RenderedHtml);
        Assert.Contains("res/data.txt", content.RenderedHtml);
        Assert.Contains("Do the thing.", content.RawText);
        Assert.Equal(before, IoFile.ReadAllBytes(path));
        Assert.Single(IoDirectory.GetFileSystemEntries(_dir)); // nothing extracted
    }

    [Fact]
    public void Plain_zip_lists_its_entries()
    {
        var html = ArchivePreview.Build(Zip("p.zip", ("one.txt", "1"), ("dir/two.bin", "22"))).RenderedHtml!;
        Assert.Contains("Files in this archive (2)", html);
        Assert.Contains("dir/two.bin", html);
    }

    [Fact]
    public void Hostile_markdown_cannot_script_load_or_navigate()
    {
        var md = "<script>alert(1)</script>\n\n<img src=x onerror=alert(1)>\n\n[a](javascript:alert(2)) " +
                 "![p](http://evil.example/p.png) [b](http://evil.example/) <http://evil.example/auto> " +
                 "http://evil.example/bare [c](file:///C:/x.exe) [d](other.html) [ok](#top)\n\n" +
                 "[r][ref] {onclick=alert(3)}\n\n[ref]: https://evil.example/ref";
        var html = ArchivePreview.Build(Zip("h.skill", ("SKILL.md", md))).RenderedHtml!;

        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<a "));
        Assert.Contains("<a href=\"#top\"", html);
        Assert.DoesNotContain("onclick=\"", html);
        Assert.Contains("default-src 'none'", html);
    }

    [Fact]
    public void Hostile_entry_names_are_escaped()
    {
        var html = ArchivePreview.Build(Zip("n.zip", ("../../<script>x</script>", "y"))).RenderedHtml!;
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Fact]
    public void Zip_bomb_skill_file_is_read_only_up_to_the_cap()
    {
        // 64 MB of one letter packs to about 64 KB.
        var path = Zip("bomb.skill", ("SKILL.md", new string('a', 64 * 1024 * 1024)));
        Assert.True(new FileInfo(path).Length < 200_000);

        var content = ArchivePreview.Build(path);

        Assert.True(content.RawText!.Length < ArchivePreview.MaxSkillBytes + 2000, content.RawText.Length.ToString());
        Assert.True(content.RenderedHtml!.Length < ArchivePreview.MaxSkillBytes + 20_000);
        Assert.Contains("Only its first 256 KB", content.RenderedHtml);
    }

    [Fact]
    public void Too_many_entries_are_capped_in_the_list()
    {
        var entries = Enumerable.Range(0, 700).Select(i => ($"f{i:000}.txt", "")).ToArray();
        var html = ArchivePreview.Build(Zip("many.zip", entries)).RenderedHtml!;
        Assert.Contains("Files in this archive (700)", html);
        Assert.Contains("And 200 more.", html);
        Assert.DoesNotContain("f650.txt", html);
    }

    [Fact]
    public void A_directory_over_the_read_budget_is_not_loaded()
    {
        var entries = Enumerable.Range(0, 2000).Select(i => ($"f{i:0000}.txt", "")).ToArray();
        var content = ArchivePreview.Build(Zip("huge.zip", entries), maxReadBytes: 32 * 1024);
        Assert.Contains("too much to list", content.RenderedHtml);
        Assert.DoesNotContain("f0001.txt", content.RenderedHtml);
    }

    [Theory]
    [InlineData("junk.zip", "this is not a zip at all, only words")]
    [InlineData("empty.skill", "")]
    [InlineData("cut.zip", "PK\u0003\u0004 then nothing")]
    public void Corrupt_archive_says_so(string name, string bytes)
    {
        var content = ArchivePreview.Build(Write(name, bytes));
        Assert.Equal(PreviewKind.Html, content.Kind);
        Assert.Contains("could not be opened", content.RenderedHtml);
    }

    [Fact]
    public void Encrypted_archive_says_so_and_shows_no_content()
    {
        var path = Zip("enc.skill", ("SKILL.md", "# secret words"));
        var bytes = IoFile.ReadAllBytes(path);
        // Set the "encrypted" bit in the local and the directory record.
        for (var i = 0; i + 10 < bytes.Length; i++)
        {
            if (bytes[i] != 'P' || bytes[i + 1] != 'K')
                continue;
            if (bytes[i + 2] == 3 && bytes[i + 3] == 4) bytes[i + 6] |= 1;
            if (bytes[i + 2] == 1 && bytes[i + 3] == 2) bytes[i + 8] |= 1;
        }
        IoFile.WriteAllBytes(path, bytes);

        var content = ArchivePreview.Build(path);
        Assert.Contains("password protected", content.RenderedHtml);
        Assert.Contains("SKILL.md", content.RenderedHtml);
        Assert.DoesNotContain("secret words", content.RenderedHtml);
    }

    // ── .ts ────────────────────────────────────────────────────────────────────

    private static byte[] TransportStream(int packets, int packetSize = 188, int lead = 0)
    {
        var bytes = new byte[lead + packets * packetSize];
        for (var i = 0; i < packets; i++)
        {
            var at = i * packetSize + lead;
            bytes[at] = 0x47;
            bytes[at + 1] = 0x40;
            bytes[at + 8] = 0xFF;
        }
        return bytes;
    }

    [Theory]
    [InlineData("export const x: number = 1;\n")]
    [InlineData("")]
    [InlineData("Game over, but only one G at the start and none at byte 188.")]
    public void Ts_source_is_typescript(string text) =>
        Assert.True(FileSniffer.IsTypeScriptSource(Write("app.ts", text)));

    [Theory]
    [InlineData(188, 0)]
    [InlineData(192, 4)] // M2TS-style packets saved as .ts
    [InlineData(188, 57)] // capture that starts mid-packet
    public void Ts_transport_stream_stays_video(int packetSize, int lead) =>
        Assert.False(FileSniffer.IsTypeScriptSource(Write("clip.ts", TransportStream(20, packetSize, lead))));

    [Fact]
    public void Parser_asks_the_sniffer_before_calling_ts_video()
    {
        var src = IoFile.ReadAllText(IoPath.Combine(ProjectRoot.Find(), "src", "NetieSpace", "Services", "ContentParserService.cs"));
        Assert.Contains("VideoExtensions.Contains(extension) && !FileSniffer.IsTypeScriptSource(filePath)", src);
        Assert.Contains("ArchivePreview.Build(filePath)", src);
        Assert.Contains("FileSniffer.TextPreview(filePath", src);
        Assert.Contains("FileSniffer.IsAnimatedGif(filePath)", src);
    }

    // ── unknown and extensionless text ─────────────────────────────────────────

    private PreviewContent? Sniff(string name, byte[] bytes, int maxChars = 400_000) =>
        FileSniffer.TextPreview(Write(name, bytes), (text, cut) => $"<pre>{text}</pre>{cut}", maxChars);

    [Theory]
    [InlineData("Makefile")]
    [InlineData(".gitignore")]
    [InlineData("notes.weird")]
    public void Unknown_text_is_shown_read_only(string name)
    {
        var content = Sniff(name, Encoding.UTF8.GetBytes("all:\n\techo héllo 你好\n"))!;
        Assert.Equal(PreviewKind.Html, content.Kind); // Text would offer Edit and autosave
        Assert.Contains("héllo 你好", content.RawText);
    }

    [Fact]
    public void A_character_cut_at_the_sample_edge_is_still_text()
    {
        var bytes = Encoding.UTF8.GetBytes(new string('a', FileSniffer.SampleBytes - 1) + "好 tail");
        Assert.NotNull(Sniff("cut", bytes));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Utf16_with_a_bom_is_text(bool bigEndian)
    {
        var enc = bigEndian ? Encoding.BigEndianUnicode : Encoding.Unicode;
        var content = Sniff("u16", [.. enc.GetPreamble(), .. enc.GetBytes("wide words")])!;
        Assert.Equal("wide words", content.RawText);
    }

    [Theory]
    [InlineData(new byte[] { 1, 2, 0, 3 })]
    [InlineData(new byte[] { 0x80, 0x81, 0x41 })]
    [InlineData(new byte[] { 0x41, 0xE4, 0xBD })] // whole file ends inside a character
    [InlineData(new byte[0])]
    public void Binary_or_empty_files_are_left_to_the_details_view(byte[] bytes) =>
        Assert.Null(Sniff("blob", bytes));

    [Fact]
    public void A_long_unknown_text_is_cut()
    {
        var content = Sniff("long", Encoding.UTF8.GetBytes(new string('z', 5000)), maxChars: 1000)!;
        Assert.StartsWith("<pre>" + new string('z', 1000) + "</pre>True", content.RenderedHtml);
    }

    [Theory]
    [InlineData("whole file", false, true)]
    [InlineData("start of a file", true, false)]
    [InlineData("bad \uFFFD byte", false, false)]
    public void Editing_is_offered_only_when_saving_keeps_the_file(string text, bool truncated, bool ok) =>
        Assert.Equal(ok, FileSniffer.SafeToEdit(text, truncated));

    // ── pictures and sound ─────────────────────────────────────────────────────

    private static byte[] Gif(int frames)
    {
        var bytes = new List<byte>("GIF89a"u8.ToArray());
        bytes.AddRange([1, 0, 1, 0, 0x80, 0, 0, 0, 0, 0, 255, 255, 255]);
        for (var i = 0; i < frames; i++)
        {
            bytes.AddRange([0x21, 0xF9, 4, 0, 10, 0, 0, 0]);
            bytes.AddRange([0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0, 2, 2, 0x44, 1, 0]);
        }
        bytes.Add(0x3B);
        return [.. bytes];
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(5, true)]
    public void Only_a_gif_with_more_than_one_frame_is_animated(int frames, bool animated) =>
        Assert.Equal(animated, FileSniffer.IsAnimatedGif(Write("a.gif", Gif(frames))));

    [Theory]
    [InlineData(".opus")]
    [InlineData(".wma")]
    [InlineData(".aiff")]
    [InlineData(".aif")]
    public void New_sound_types_are_audio(string ext)
    {
        Assert.Equal(PreviewKind.Audio, ContentParserService.KindForExtension(ext));
        Assert.Equal(ext, IoPath.GetExtension(FfmpegService.SiblingOutput(IoPath.Combine(_dir, "a" + ext), "trim")));
    }

    [Fact]
    public void Explorer_probe_finds_the_new_types_when_extensions_are_hidden()
    {
        var src = IoFile.ReadAllText(IoPath.Combine(ProjectRoot.Find(), "src", "NetieSpace", "Services", "ExplorerFileService.cs"));
        var list = src[src.IndexOf("DesktopHiddenProbeExtensions =", StringComparison.Ordinal)..];
        list = list[..list.IndexOf("];", StringComparison.Ordinal)];
        foreach (var ext in new[] { ".skill", ".zip", ".jfif", ".avif", ".apng", ".gif", ".opus", ".wma", ".aiff", ".aif", ".flac", ".ogg", ".ts" })
            Assert.Contains($"\"{ext}\"", list);
    }

    [Theory]
    [InlineData(".flac", "flac")]
    [InlineData(".ogg", "libvorbis")]
    [InlineData(".opus", "libopus")]
    [InlineData(".wma", "wmav2")]
    [InlineData(".aiff", "pcm_s16be")]
    public async Task Audio_fallback_makes_an_aac_copy_and_leaves_the_original(string ext, string codec)
    {
        var ffmpeg = new FfmpegService();
        Assert.True(ffmpeg.IsAvailable);
        var input = IoPath.Combine(_dir, "tone" + ext);
        Assert.True(await ffmpeg.RunPublicAsync($"-y -f lavfi -i sine=frequency=440:duration=1 -c:a {codec} \"{input}\"", input));
        var before = IoFile.ReadAllBytes(input);

        var copy = await ffmpeg.EnsurePlayableAudioAsync(input, IoPath.Combine(_dir, "cache"));

        Assert.NotNull(copy);
        var info = VideoToolTestSupport.Probe(copy!);
        Assert.Equal("aac", info.AudioCodec);
        Assert.Null(info.VideoCodec);
        Assert.Equal(before, IoFile.ReadAllBytes(input));
        Assert.Equal(copy, await ffmpeg.EnsurePlayableAudioAsync(input, IoPath.Combine(_dir, "cache")));
        Assert.Single(IoDirectory.GetFiles(IoPath.Combine(_dir, "cache")));
    }
}

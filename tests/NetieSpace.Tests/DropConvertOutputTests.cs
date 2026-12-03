using NetieSpace.Apps.Md;
using NetieSpace.Helpers;

namespace NetieSpace.Tests;

/// <summary>
/// SP-PEEK: peek of DropConvert output (folder X holding X.md, or an .md beside X.assets).
/// Fixture: tests/fixtures/dropconvert/Quarterly (Quarterly.md + Quarterly.assets/fig1.png).
/// </summary>
public class DropConvertOutputTests : IDisposable
{
    private static readonly string Fixture =
        IoPath.Combine(ProjectRoot.Find(), "tests", "fixtures", "dropconvert", "Quarterly");

    private static readonly string FixtureMd = IoPath.Combine(Fixture, "Quarterly.md");

    private readonly string _tmp = IoPath.Combine(IoPath.GetTempPath(), "netie-dc-" + Guid.NewGuid().ToString("N"));

    public DropConvertOutputTests() => IoDirectory.CreateDirectory(_tmp);

    public void Dispose() => IoDirectory.Delete(_tmp, true);

    private static string? Find(string path) => DropConvertOutput.FindMarkdown(path, IoFile.Exists, IoDirectory.Exists);

    private static string Resolve(string html, string folder, out IReadOnlyList<DropConvertPictureNote> notes) =>
        DropConvertOutput.ResolvePictures(
            html, folder, IoFile.Exists, p => new FileInfo(p).Length, IoFile.ReadAllBytes, out notes);

    // ---- detection ----

    [Fact]
    public void A_folder_holding_its_own_md_opens_that_md()
    {
        Assert.Equal(FixtureMd, Find(Fixture));
        Assert.Equal(FixtureMd, Find(Fixture + IoPath.DirectorySeparatorChar));
    }

    [Fact]
    public void An_md_with_a_sibling_assets_folder_opens_itself()
    {
        Assert.Equal(FixtureMd, Find(FixtureMd));
    }

    [Fact]
    public void An_md_without_assets_and_a_folder_without_its_md_are_not_dropconvert()
    {
        var plainMd = IoPath.Combine(_tmp, "notes.md");
        IoFile.WriteAllText(plainMd, "# notes");
        var folder = IoPath.Combine(_tmp, "Other");
        IoDirectory.CreateDirectory(folder);
        IoFile.WriteAllText(IoPath.Combine(folder, "readme.md"), "# readme");
        var assetsOnly = IoPath.Combine(_tmp, "Pic.assets");
        IoDirectory.CreateDirectory(assetsOnly);

        Assert.Null(Find(plainMd));
        Assert.Null(Find(folder));
        Assert.Null(Find(assetsOnly));
        Assert.Null(Find(IoPath.Combine(_tmp, "Pic.md"))); // assets folder, but no .md
        Assert.Null(Find(""));
        Assert.Null(Find(null));
    }

    [Fact]
    public void A_txt_beside_an_assets_folder_is_not_dropconvert()
    {
        IoDirectory.CreateDirectory(IoPath.Combine(_tmp, "a.assets"));
        var txt = IoPath.Combine(_tmp, "a.txt");
        IoFile.WriteAllText(txt, "x");
        Assert.Null(Find(txt));
    }

    [Fact]
    public void Assets_folder_is_the_md_stem_plus_assets()
    {
        Assert.Equal(IoPath.Combine(Fixture, "Quarterly.assets"), DropConvertOutput.AssetsFolderOf(FixtureMd));
    }

    // ---- relative-path resolver on the fixture ----

    [Fact]
    public void Fixture_picture_in_assets_is_embedded_as_data_uri()
    {
        var png = IoFile.ReadAllBytes(IoPath.Combine(Fixture, "Quarterly.assets", "fig1.png"));
        var html = "<p><img src=\"Quarterly.assets/fig1.png\" alt=\"Figure 1: revenue chart\" /></p>";

        var result = Resolve(html, Fixture, out var notes);

        Assert.Equal(new[] { DropConvertPictureNote.Shown }, notes);
        Assert.Contains("src=\"data:image/png;base64," + Convert.ToBase64String(png) + "\"", result);
        Assert.Contains("alt=\"Figure 1: revenue chart\"", result);
        Assert.DoesNotContain("Quarterly.assets/fig1.png", result);
    }

    [Theory]
    [InlineData("./Quarterly.assets/fig1.png")]
    [InlineData("Quarterly.assets\\fig1.png")]
    [InlineData("Quarterly.assets/../Quarterly.assets/fig1.png")]
    [InlineData("Quarterly.assets/fig1.png?raw=1")]
    public void Relative_forms_resolve_to_the_same_file(string src)
    {
        Resolve($"<img src=\"{src}\">", Fixture, out var notes);
        Assert.Equal(new[] { DropConvertPictureNote.Shown }, notes);
    }

    [Fact]
    public void Html_encoded_src_is_decoded_once()
    {
        var dir = IoPath.Combine(_tmp, "R&D.assets");
        IoDirectory.CreateDirectory(dir);
        IoFile.WriteAllBytes(IoPath.Combine(dir, "a b.png"), new byte[] { 1, 2, 3 });

        var result = Resolve("<img src=\"R&amp;D.assets/a%20b.png\">", _tmp, out var notes);

        Assert.Equal(new[] { DropConvertPictureNote.Shown }, notes);
        Assert.Contains("data:image/png;base64,AQID", result);
    }

    [Fact]
    public void Remote_missing_and_escaping_pictures_become_visible_notes_and_nothing_is_fetched()
    {
        var html =
            "<img src=\"https://example.com/logo.png\" alt=\"Remote logo\">" +
            "<img src=\"//cdn.example.com/x.png\">" +
            "<img src=\"Quarterly.assets/missing.png\" alt=\"Figure 9\">" +
            "<img src=\"../outside.png\" alt=\"Escape\">" +
            "<img src=\"file:///C:/Windows/win.ini\">" +
            "<img src=\"C:\\Windows\\x.png\">" +
            "<img src=\"Quarterly.figures.json\">";

        var result = Resolve(html, Fixture, out var notes);

        Assert.Equal(new[]
        {
            DropConvertPictureNote.Remote, DropConvertPictureNote.Remote, DropConvertPictureNote.Missing,
            DropConvertPictureNote.Blocked, DropConvertPictureNote.Blocked, DropConvertPictureNote.Blocked,
            DropConvertPictureNote.Blocked,
        }, notes);
        Assert.DoesNotContain("<img", result);
        Assert.Contains("Remote picture not loaded (local files only): Remote logo", result);
        Assert.Contains("Missing picture: Figure 9", result);
        Assert.Contains("Picture outside this folder or not a picture: Escape", result);
    }

    [Fact]
    public void Inline_data_picture_is_kept()
    {
        const string tag = "<img src=\"data:image/png;base64,AQID\">";
        var result = Resolve(tag, Fixture, out var notes);
        Assert.Equal(tag, result);
        Assert.Equal(new[] { DropConvertPictureNote.Shown }, notes);
    }

    [Fact]
    public void Oversize_picture_is_a_note_not_a_read()
    {
        var reads = 0;
        var result = DropConvertOutput.ResolvePictures(
            "<img src=\"Quarterly.assets/fig1.png\">", Fixture, IoFile.Exists,
            _ => DropConvertOutput.MaxPictureBytes + 1,
            p => { reads++; return IoFile.ReadAllBytes(p); },
            out var notes);

        Assert.Equal(0, reads);
        Assert.Equal(new[] { DropConvertPictureNote.TooLarge }, notes);
        Assert.Contains("Picture too large for peek", result);
    }

    [Fact]
    public void Total_budget_stops_embedding_after_the_cap()
    {
        var each = DropConvertOutput.MaxPictureBytes;
        var count = (int)(DropConvertOutput.MaxTotalBytes / each) + 1;
        var html = string.Concat(Enumerable.Repeat("<img src=\"Quarterly.assets/fig1.png\">", count));

        DropConvertOutput.ResolvePictures(
            html, Fixture, IoFile.Exists, _ => each, _ => new byte[each], out var notes);

        Assert.Equal(count - 1, notes.Count(n => n == DropConvertPictureNote.Shown));
        Assert.Equal(DropConvertPictureNote.TooLarge, notes[^1]);
    }

    [Fact]
    public void Unreadable_picture_says_so()
    {
        var result = DropConvertOutput.ResolvePictures(
            "<img src=\"Quarterly.assets/fig1.png\">", Fixture, IoFile.Exists, _ => 10,
            _ => throw new IOException("locked"), out var notes);

        Assert.Equal(new[] { DropConvertPictureNote.Missing }, notes);
        Assert.Contains("Picture could not be read: locked", result);
    }

    [Fact]
    public void Fixture_md_has_a_table_and_a_picture_in_its_assets()
    {
        var md = IoFile.ReadAllText(FixtureMd);
        Assert.Contains("| Quarter | Revenue (RM) | Growth |", md);
        Assert.Contains("](Quarterly.assets/fig1.png)", md);
    }

    // ---- page policy ----

    [Fact]
    public void Local_only_policy_goes_first_in_head()
    {
        var page = DropConvertOutput.WithLocalOnlyPolicy("<!DOCTYPE html><html><head><meta charset=\"utf-8\"/></head><body></body></html>");
        Assert.StartsWith("<!DOCTYPE html><html><head>" + DropConvertOutput.ContentSecurityPolicy, page);
        Assert.Contains("default-src 'none'", DropConvertOutput.ContentSecurityPolicy);
        Assert.Contains("img-src data:", DropConvertOutput.ContentSecurityPolicy);
        Assert.DoesNotContain("http", DropConvertOutput.ContentSecurityPolicy.Replace("http-equiv", ""));
    }

    [Fact]
    public void Local_only_policy_without_head_is_prepended()
    {
        Assert.StartsWith(DropConvertOutput.ContentSecurityPolicy, DropConvertOutput.WithLocalOnlyPolicy("<p>x</p>"));
    }

    [Theory]
    [InlineData("a.PNG", "image/png")]
    [InlineData("a.jpeg", "image/jpeg")]
    [InlineData("a.svg", "image/svg+xml")]
    [InlineData("a.webp", "image/webp")]
    public void Mime_follows_extension(string name, string mime) => Assert.Equal(mime, DropConvertOutput.MimeOf(name));
}

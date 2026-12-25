using System.Text.Json;
using System.Text.RegularExpressions;
using NetieSpace.Apps.Md;
using NetieSpace.Helpers;

namespace NetieSpace.Tests;

/// <summary>The reader page: DropConvert's viewer layout inside Space, with contents, pictures and files on the left.</summary>
public class ReaderPageTests : IDisposable
{
    private static string Asset(string name) => IoFile.ReadAllText(IoPath.Combine(ProjectRoot.Find(), "src", "NetieSpace", "Assets", "markdown", name));

    private readonly string _tmp = IoPath.Combine(IoPath.GetTempPath(), "netie-reader-" + Guid.NewGuid().ToString("N"));

    public ReaderPageTests() => IoDirectory.CreateDirectory(_tmp);

    public void Dispose() => IoDirectory.Delete(_tmp, true);

    private string Put(string relative, string text = "x")
    {
        var path = IoPath.Combine(_tmp, relative.Replace('/', IoPath.DirectorySeparatorChar));
        IoDirectory.CreateDirectory(IoPath.GetDirectoryName(path)!);
        IoFile.WriteAllText(path, text);
        return path;
    }

    private string Build(string engineHtml, string? original = null, ReaderFiles? files = null, IReadOnlyList<string>? issues = null, string title = "report.md") =>
        ReaderPage.Build(new ReaderInput(title, engineHtml, _tmp, files ?? ReaderFiles.None, original, issues), Asset("reader.html"), Asset("viewer.css"), IoFile.Exists, "NONCE1");

    private static string Doc(string page) => Regex.Match(page, @"<main class=""dc-doc""[^>]*>(.*?)</main>", RegexOptions.Singleline).Groups[1].Value;

    private static string Contents(string page) => Regex.Match(page, @"<nav class=""sp-pane dc-toc""[^>]*><ul>(.*?)</ul>", RegexOptions.Singleline).Groups[1].Value;

    private static JsonElement Config(string page) =>
        JsonDocument.Parse(Regex.Match(page, @"<script id=""dc-config"" type=""application/json"">(.*?)</script>", RegexOptions.Singleline).Groups[1].Value).RootElement;

    // ---- the page

    [Fact]
    public void Every_slot_of_the_template_is_filled()
    {
        var page = Build("<h1>Hello</h1><p>words</p>");
        Assert.DoesNotMatch(@"__[A-Z_]+__", page.Replace(Asset("viewer.css"), ""));
        Assert.Contains("script-src 'nonce-NONCE1'", page);
        Assert.Contains("<script nonce=\"NONCE1\">", page);
    }

    [Fact]
    public void A_slot_name_written_in_the_document_stays_text()
    {
        var page = Build("<p>__CONFIG__ and __NONCE__</p>");
        Assert.Contains("__CONFIG__ and __NONCE__", Doc(page));
    }

    [Fact]
    public void Class_names_are_those_of_the_DropConvert_viewer()
    {
        var css = Asset("viewer.css");
        var page = Build("<!-- page 1 --><h1>A</h1><table><tr><td>1</td></tr></table>");
        foreach (var name in new[] { "dc-viewer", "dc-bar", "dc-layout", "dc-toc", "dc-doc", "dc-page", "dc-source", "dc-table-wrap", "dc-fig" })
            Assert.Contains("." + name, css);
        Assert.Contains("class=\"dc-page\" id=\"page-1\" data-page=\"1\"", page);
        Assert.Contains("<div class=\"dc-table-wrap\"><table class=\"dc-table\" id=\"table-1\">", page);
    }

    [Fact]
    public void Page_marks_become_sections_and_contents_rows_named_by_their_first_heading()
    {
        var page = Build("<h1>Report</h1><!-- page 1 --><h2>Scope</h2><p>a</p><h2>Power</h2><!-- page 2 --><p>no heading here</p>");
        var doc = Doc(page);
        Assert.Equal(2, Regex.Matches(doc, "<section ").Count);
        Assert.Equal(2, Regex.Matches(doc, "</section>").Count);
        var rows = Regex.Matches(Contents(page), "<li class=\"dc-toc-(\\w+)\"><a href=\"#([^\"]+)\"[^>]*><span>([^<]*)</span>").Select(m => $"{m.Groups[1].Value}:{m.Groups[2].Value}:{m.Groups[3].Value}");
        Assert.Equal(["h1:report:Report", "page:page-1:Scope", "h2:power:Power", "page:page-2:Page 2"], rows);
    }

    [Fact]
    public void Slides_are_pages_and_keep_their_title_in_the_text()
    {
        var page = Build("<h2>Slide 1 of 2 \u00b7 Quarter review</h2><p>a</p><h2>Slide 2 of 2</h2><p>b</p>");
        Assert.Contains(">Quarter review</h2>", Doc(page));
        Assert.Contains("<span>Quarter review</span>", Contents(page));
        Assert.Contains("<span>Page 2</span>", Contents(page));
        Assert.True(ReaderPage.IsSlides("# Deck\n\n## Slide 1 of 2 · A\n"));
        Assert.False(ReaderPage.IsSlides("# Notes\n\n## Slides\n"));
    }

    [Fact]
    public void Pictures_come_from_the_documents_folder_and_nothing_is_fetched()
    {
        Put("r.assets/p2-1.png");
        var page = Build("<!-- page 2 --><p><img src=\"r.assets/p2-1.png\" alt=\"Figure p2-1: Load by hour\"></p>" +
                         "<p><img src=\"https://example.com/x.png\" alt=\"Logo\"></p><p><img src=\"../out.png\" alt=\"Out\"></p>");
        var doc = Doc(page);
        Assert.Contains("src=\"https://netie-md-doc.local/r.assets/p2-1.png\"", doc);
        Assert.Contains("data-name=\"Load by hour\" data-page=\"2\"", doc);
        Assert.DoesNotContain("example.com", doc);
        Assert.Contains("remote picture", doc);
        Assert.Contains("picture blocked", doc);
        Assert.Contains("default-src 'none'", page);
    }

    [Theory]
    [InlineData("<script>alert(1)</script><p>ok</p>")]
    [InlineData("<p>ok</p><iframe src=\"https://x\"></iframe><meta http-equiv=\"refresh\" content=\"0;url=https://x\">")]
    [InlineData("<style>body{display:none}</style><p>ok</p><form action=\"https://x\"><input name=\"q\"></form>")]
    public void Active_markup_in_a_document_is_dropped(string html)
    {
        var doc = Doc(Build(html));
        Assert.Contains("ok", doc);
        Assert.DoesNotMatch("(?i)<(script|iframe|meta|style|form|input)", doc);
    }

    [Fact]
    public void Task_list_boxes_stay() =>
        Assert.Contains("type=\"checkbox\"", Doc(Build("<ul class=\"contains-task-list\"><li><input disabled=\"disabled\" type=\"checkbox\" checked=\"checked\" /> done</li></ul>")));

    [Fact]
    public void A_file_name_cannot_break_out_of_the_page_and_its_path_is_not_in_it()
    {
        var files = new ReaderFiles([new("</script><b>x.md", "/secret/place/x.md", "MD", true), new("b.md", "/secret/place/b.md", "MD", false)], false, 3);
        var page = Build("<p>a</p>", files: files, title: "</title><b>t");
        Assert.DoesNotContain("</script><b>", page);
        Assert.DoesNotContain("</title><b>", page);
        Assert.DoesNotContain("/secret/place", page);
        var c = Config(page);
        Assert.Equal("</script><b>x.md", c.GetProperty("files")[0].GetProperty("n").GetString());
        Assert.Equal(3, c.GetProperty("filesMore").GetInt32());
    }

    [Fact]
    public void Facts_line_counts_and_conversion_notes_are_shown()
    {
        var page = Build("<!-- page 1 --><h2>Load</h2><p>two words \u4f60\u597d</p><table><tr><td>x</td></tr></table>", issues: ["page 3 had no text", "<b>odd"]);
        Assert.Contains("<b>1</b> page", page);
        Assert.Contains("<b>1</b> table", page);
        Assert.Contains("2 notes from the conversion", page);
        Assert.Contains("<li>&lt;b&gt;odd</li>", page);
        Assert.Equal(4, ReaderPage.CountWords("<p>two words \u4f60\u597d</p>"));
        Assert.Equal(3, ReaderPage.CountWords("<p>1,200.5 don't re-check</p>"));
    }

    [Theory]
    [InlineData("a.pdf", "pdf")]
    [InlineData("a.PNG", "image")]
    [InlineData("a.pptx", "other")]
    [InlineData(null, "none")]
    public void The_original_decides_what_the_right_pane_does(string? name, string kind) =>
        Assert.Equal(kind, Config(Build("<p>a</p>", original: name is null ? null : IoPath.Combine(_tmp, name))).GetProperty("src").GetString());

    [Fact]
    public void Front_matter_is_not_read_out()
    {
        Assert.Equal("# A\n", ReaderPage.WithoutFrontMatter("---\r\ntitle: x\r\n---\r\n# A\n"));
        Assert.Equal("# A\n\n---\n\nb\n\n---\n", ReaderPage.WithoutFrontMatter("# A\n\n---\n\nb\n\n---\n")); // rules inside the text stay
    }

    [Fact]
    public void A_long_document_without_pages_is_cut_into_parts_at_headings_and_loses_nothing()
    {
        var html = string.Concat(Enumerable.Range(1, 400).Select(i => $"<h2>Part {i}</h2><p>{new string('w', 900)}{i}.</p>"));
        var doc = Doc(Build(html));
        var parts = Regex.Matches(doc, "<div class=\"sp-chunk\">").Count;
        Assert.InRange(parts, 4, 12);
        Assert.Equal(parts, Regex.Matches(doc, "</div>").Count);
        Assert.Equal(400, Regex.Matches(doc, "<h2 id=").Count);
        Assert.DoesNotContain("sp-chunk", Doc(Build("<h2>Short</h2><p>a</p>")));
    }

    [Fact]
    public void A_thousand_pages_build_in_well_under_two_seconds()
    {
        var html = string.Concat(Enumerable.Range(1, 1000).Select(i => $"<!-- page {i} --><h2>Section {i}</h2>" + string.Concat(Enumerable.Repeat($"<p>{string.Join(' ', Enumerable.Repeat("word", 120))}</p>", 4))));
        Build("<p>warm up</p>");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var page = Build(html);
        Assert.True(clock.ElapsedMilliseconds < 2000, $"{clock.ElapsedMilliseconds} ms");
        Assert.Equal(1000, Regex.Matches(page, "<section class=\"dc-page\"").Count);
    }

    // ---- what lies around the document

    [Fact]
    public void The_library_is_listed_for_a_converted_file_newest_first()
    {
        var a = Put("A/A.md");
        var b = Put("B/B.md");
        Put("_trash/_trash.md");
        Put("Empty/other.md");
        IoDirectory.SetLastWriteTimeUtc(IoPath.GetDirectoryName(a)!, DateTime.UtcNow.AddDays(-2));
        IoDirectory.SetLastWriteTimeUtc(IoPath.GetDirectoryName(b)!, DateTime.UtcNow);
        var files = ReaderPage.ListFiles(a);
        Assert.True(files.Library);
        Assert.Equal(["B", "A"], files.Items.Select(f => f.Name));
        Assert.Equal("A", files.Items.Single(f => f.Current).Name);
        Assert.Equal(b, files.Items[0].Path);
    }

    [Fact]
    public void The_folder_is_listed_for_any_other_file_and_a_cut_list_keeps_the_open_one()
    {
        for (var i = 0; i < 30; i++)
            Put($"many/n{i:00}.md");
        Put("many/.hidden");
        var files = ReaderPage.ListFiles(IoPath.Combine(_tmp, "many", "n25.md"), max: 10);
        Assert.False(files.Library);
        Assert.Equal(10, files.Items.Count);
        Assert.Equal(20, files.More);
        Assert.Equal("n25.md", files.Items.Single(f => f.Current).Name);
        Assert.DoesNotContain(files.Items, f => f.Name == ".hidden");
    }

    [Fact]
    public void The_original_is_found_only_inside_a_conversion()
    {
        var md = Put("Report/Report.md");
        var pdf = Put("Report/Report.pdf");
        Put("Report/Report.tables.xlsx");
        Put("Report/Report.view.html");
        Assert.Equal(pdf, ReaderPage.FindOriginal(md));
        var plain = Put("notes/plan.md");
        Put("notes/plan.pdf");
        Assert.Null(ReaderPage.FindOriginal(plain)); // two files that share a name in a normal folder
    }

    [Fact]
    public void An_earlier_conversion_is_used_only_when_it_is_the_same_file()
    {
        var md = Put("lib/Report/Report.md");
        Put("lib/Report/Report.pdf", "same bytes");
        var lib = IoPath.Combine(_tmp, "lib");
        Assert.Equal(md, ReaderPage.FindConverted(Put("desk/Report.pdf", "same bytes"), lib));
        Assert.Null(ReaderPage.FindConverted(Put("desk2/Report.pdf", "other byte"), lib)); // same name, same size
        Assert.Null(ReaderPage.FindConverted(Put("desk3/New.pdf"), lib));
        Assert.Equal(md, ReaderPage.FindConverted(IoPath.Combine(lib, "Report", "Report.pdf"), null));
    }
}

using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NetieSpace.Apps.Md;

/// <summary>One row of the Files pane. <paramref name="Path"/> never enters the page: a press sends the row's number back.</summary>
public sealed record ReaderFile(string Name, string Path, string Kind, bool Current);

/// <summary>What the Files pane lists: the DropConvert library, or the folder the file is in.</summary>
public sealed record ReaderFiles(IReadOnlyList<ReaderFile> Items, bool Library, int More)
{
    public static ReaderFiles None { get; } = new([], false, 0);
}

/// <summary>Everything the page needs. Pure data, so the page is tested without a window.</summary>
public sealed record ReaderInput(
    string Title,
    string EngineHtml,
    string Folder,
    ReaderFiles Files,
    string? OriginalPath = null,
    IReadOnlyList<string>? Issues = null,
    string? CutNote = null);

/// <summary>
/// The document page of the peek: contents, pictures and files on the left, the document in the middle, the
/// original page on the right. Same layout and class names as DropConvert's viewer (Assets/markdown/viewer.css is
/// its file, unchanged), so a converted file looks the same in both. Pure string work: no WPF, no Markdig.
/// </summary>
public static class ReaderPage
{
    public const int MaxFiles = 2000;
    public const int MaxContents = 3000;

    /// <summary>A document without page marks is cut into parts of about this size, so a long one opens at once.</summary>
    public const int ChunkChars = 60_000;

    private static readonly Regex FrontMatter = new(@"\A\uFEFF?---\r?\n.*?\r?\n---[ \t]*(\r?\n|\z)", RegexOptions.Singleline | RegexOptions.CultureInvariant);
    private static readonly Regex NeverShown = new(
        @"<(script|style|iframe|object|noscript|template)\b.*?</\1\s*>|</?(?:script|style|iframe|object|embed|form|meta|base|link|input(?![^>]*type=""checkbox""))\b[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant);

    // One pass, in document order. Text inside code is already escaped, so a mark in a code sample never matches.
    private static readonly Regex Part = new(
        @"<!--\s*page\s+(?<page>\d+)\s*-->" +
        @"|<!--\s*summary:\s*(?<note>.*?)\s*-->" +
        @"|<!--.*?-->" +
        @"|<h(?<lvl>[1-6]) id=""(?<id>[^""]*)"">(?<head>.*?)</h\k<lvl>>" +
        @"|<p>\s*(?<img><img\b[^>]*>|<span class=""md-pic [^""]*"">.*?</span></span>)\s*</p>" +
        @"|(?<table><table\b[^>]*>)|(?<end></table>)",
        RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private static readonly Regex SlideHead = new(@"^Slide\s+(\d+)(?:\s+of\s+\d+)?\s*(.*)$", RegexOptions.CultureInvariant);
    private static readonly Regex Alt = new(@"\balt=""([^""]*)""", RegexOptions.CultureInvariant);
    private static readonly Regex AltSpan = new(@"<span class=""md-alt"">(.*?)</span>", RegexOptions.CultureInvariant);
    private static readonly Regex AnchorTag = new(@"<a class=""md-anchor"".*?</a>", RegexOptions.CultureInvariant);
    private static readonly Regex FigureName = new(@"^(?:Figure|Picture|Image)?\s*p?\d+-\d+\s*[:.]?\s*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Tags = new("<[^>]*>", RegexOptions.CultureInvariant);

    /// <summary>The YAML block DropConvert (and most note apps) put on top is data, not text to read.</summary>
    public static string WithoutFrontMatter(string markdown) => FrontMatter.Replace(markdown, "", 1);

    /// <summary>Slide text is one point per line, so its line ends are kept. Prose from a PDF is wrapped, so they are not.</summary>
    public static bool IsSlides(string markdown) => Regex.IsMatch(markdown, @"^## Slide \d+", RegexOptions.Multiline | RegexOptions.CultureInvariant);

    public static bool IsPending(string markdown) => markdown.Contains("<!-- dropconvert:pending", StringComparison.Ordinal);

    public static string Build(ReaderInput doc, string template, string viewerCss, Func<string, bool> fileExists, string? nonce = null)
    {
        nonce ??= MdShell.NewNonce();
        var safe = NeverShown.Replace(doc.EngineHtml, "");
        var body = Shape(MdHtml.Process(safe, doc.Folder, fileExists).Html);
        var issues = doc.Issues ?? [];
        var (src, srcUrl) = SourceOf(doc);
        var config = JsonSerializer.Serialize(new
        {
            src,
            srcUrl,
            srcName = doc.OriginalPath is null ? "" : IoPath.GetFileName(doc.OriginalPath),
            library = doc.Files.Library,
            filesMore = doc.Files.More,
            files = doc.Files.Items.Select(f => new { n = f.Name, k = f.Kind, on = f.Current }),
        }); // the default encoder writes < and > as \u003C, so the text cannot end the script block

        var html = body.Html.Length > 0 ? body.Html : "<p class=\"dc-empty\">This file has no text.</p>";
        if (!string.IsNullOrEmpty(doc.CutNote))
            html = $"<p class=\"dc-empty\">{E(doc.CutNote)}</p>" + html;

        // One pass over the template: text of the document that happens to hold a slot name stays text.
        return Slot.Replace(template, m => m.Groups[1].Value switch
        {
            "CSP" => MdShell.Csp(nonce),
            "TITLE" => E(doc.Title),
            "VIEWER_CSS" => viewerCss,
            "FACTS" => Facts(body, issues.Count),
            "ISSUES" => issues.Count == 0 ? "" :
                "<details class=\"dc-issues\" hidden><summary>Notes from the conversion</summary><ul>" +
                string.Concat(issues.Take(200).Select(i => $"<li>{E(i)}</li>")) + "</ul></details>",
            "TOC" => body.Contents,
            "DOC" => html,
            "CONFIG" => config,
            "NONCE" => nonce,
            _ => m.Value,
        });
    }

    private static readonly Regex Slot = new("__([A-Z_]+?)__", RegexOptions.CultureInvariant);

    private static (string Kind, string Url) SourceOf(ReaderInput doc)
    {
        if (doc.OriginalPath is null)
            return ("none", "");
        var ext = IoPath.GetExtension(doc.OriginalPath).ToLowerInvariant();
        if (ext == ".pdf")
            return ("pdf", "");
        if (ext is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp")
            return ("image", MdPictures.HostOrigin + Uri.EscapeDataString(IoPath.GetFileName(doc.OriginalPath)));
        return ("other", "");
    }

    internal sealed record Shaped(string Html, string Contents, int Pages, int Pictures, int Tables, int Words);

    /// <summary>Marks pages, pictures and tables the way DropConvert's viewer does and collects the contents list.</summary>
    internal static Shaped Shape(string html)
    {
        var contents = new List<(string Kind, string Id, string Label, string Number)>();
        int pages = 0, pictures = 0, tables = 0, deepTable = 0, lastCut = 0;
        var page = "";
        var note = "";
        var waiting = -1;      // the contents row of a page that has no heading yet
        var open = false;
        var used = new HashSet<string>(StringComparer.Ordinal);
        var paged = html.Contains("<!-- page ", StringComparison.Ordinal) || Regex.IsMatch(html, @"<h2 id=""[^""]*"">Slide \d+");
        var chunk = !paged && html.Length > ChunkChars * 2;

        string StartPage(string number, string label)
        {
            page = number;
            pages++;
            var id = MdHtml.UniqueId("page-" + number, used);
            waiting = contents.Count;
            contents.Add(("page", id, label, number));
            var start = $"<section class=\"dc-page\" id=\"{id}\" data-page=\"{number}\">" +
                        $"<button type=\"button\" class=\"dc-page-label\" data-page=\"{number}\">Page {number}</button>";
            var closed = open ? "</section>" : "";
            open = true;
            return closed + start;
        }

        var shaped = Part.Replace(html, m =>
        {
            if (m.Groups["page"].Success)
                return StartPage(m.Groups["page"].Value, "");
            if (m.Groups["note"].Success)
            {
                note = WebUtility.HtmlDecode(m.Groups["note"].Value).Trim();
                return "";
            }
            if (m.Groups["lvl"].Success)
            {
                var level = m.Groups["lvl"].Value[0] - '0';
                var title = MdHtml.TitleOf(AnchorTag.Replace(m.Groups["head"].Value, ""));
                if (level == 2 && SlideHead.Match(title) is { Success: true } slide)
                {
                    var name = slide.Groups[2].Value.Trim(' ', ':', '-', '\u00b7', '\u2013', '\u2014');
                    return StartPage(slide.Groups[1].Value, name) + (name.Length > 0 ? $"<h2 id=\"{m.Groups["id"].Value}\">{E(name)}</h2>" : "");
                }
                if (waiting >= 0 && contents[waiting].Label.Length == 0)
                    contents[waiting] = contents[waiting] with { Label = title }; // "4  Budget", not "Page 4" and then "Budget"
                else if (level <= 3)
                    contents.Add(("h" + level, m.Groups["id"].Value, title, ""));
                waiting = -1;
                if (chunk && deepTable == 0 && level <= 3 && m.Index - lastCut > ChunkChars)
                {
                    lastCut = m.Index;
                    return "</div><div class=\"sp-chunk\">" + m.Value;
                }
                return m.Value;
            }
            if (m.Groups["img"].Success)
            {
                pictures++;
                var tag = m.Groups["img"].Value;
                var alt = Alt.Match(tag) is { Success: true } a ? a.Groups[1].Value : AltSpan.Match(tag).Groups[1].Value;
                var name = FigureName.Replace(WebUtility.HtmlDecode(alt), "").Trim();
                var id = MdHtml.UniqueId("fig-" + pictures, used);
                var caption = name.Length > 0 ? $"<span class=\"dc-cap\">{E(name)}</span>" : "";
                if (note.Length > 0 && note != name)
                    caption += $"<span class=\"dc-note\">{E(note)}</span>";
                var label = name.Length > 0 ? name : note;
                note = "";
                return $"<figure class=\"dc-fig\" id=\"{id}\" data-name=\"{E(Short(label))}\"" + (page.Length > 0 ? $" data-page=\"{page}\"" : "") + ">" +
                       tag.Replace("<img ", "<img loading=\"lazy\" decoding=\"async\" ") +
                       (caption.Length > 0 ? $"<figcaption>{caption}</figcaption>" : "") + "</figure>";
            }
            if (m.Groups["table"].Success)
            {
                if (deepTable++ > 0)
                    return m.Value;
                tables++;
                var id = MdHtml.UniqueId("table-" + tables, used);
                var caption = note.Length > 0 ? $"<caption>{E(note)}</caption>" : "";
                if (note.Length > 0)
                    contents.Add(("table", id, note, ""));
                note = "";
                return $"<div class=\"dc-table-wrap\"><table class=\"dc-table\" id=\"{id}\">{caption}";
            }
            if (m.Groups["end"].Success)
            {
                deepTable = Math.Max(0, deepTable - 1);
                return deepTable == 0 ? "</table></div>" : m.Value;
            }
            return ""; // any other comment
        });
        if (open)
            shaped += "</section>";
        if (chunk)
            shaped = "<div class=\"sp-chunk\">" + shaped + "</div>";

        var list = new StringBuilder();
        foreach (var (kind, id, label, number) in contents.Take(MaxContents))
        {
            var text = label.Length > 0 ? label : "Page " + number;
            var num = number.Length > 0 && label.Length > 0 ? $"<i class=\"sp-num\">{number}</i>" : "";
            list.Append("<li class=\"dc-toc-").Append(kind).Append("\"><a href=\"#").Append(E(id)).Append("\" title=\"").Append(E(Short(text)))
                .Append("\"><span>").Append(E(Short(text))).Append("</span>").Append(num).Append("</a></li>");
        }
        return new Shaped(shaped.Trim(), list.ToString(), pages, pictures, tables, CountWords(shaped));
    }

    /// <summary>Counted facts, never written by a model: this line took the place of the AI summary strip.</summary>
    internal static string Facts(Shaped b, int issues)
    {
        var parts = new List<string>();
        void Add(int n, string one, string many)
        {
            if (n > 0)
                parts.Add($"<b>{n.ToString("N0", CultureInfo.InvariantCulture)}</b> {(n == 1 ? one : many)}");
        }
        Add(b.Pages, "page", "pages");
        Add(b.Words, "word", "words");
        Add(b.Tables, "table", "tables");
        Add(b.Pictures, "picture", "pictures");
        if (issues > 0)
            parts.Add($"<button type=\"button\" class=\"sp-warn\" id=\"sp-issues\">{issues} {(issues == 1 ? "note" : "notes")} from the conversion</button>");
        return string.Join(" \u00b7 ", parts);
    }

    /// <summary>Latin words plus each Chinese, Japanese or Korean character, the way Word counts them.</summary>
    public static int CountWords(string html)
    {
        var words = 0;
        var inside = false;
        var tag = false;
        foreach (var c in html)
        {
            if (c == '<') { tag = true; inside = false; continue; }
            if (tag) { if (c == '>') tag = false; continue; }
            if (c is >= '\u3400' and <= '\u9fff' or >= '\u3040' and <= '\u30ff' or >= '\uac00' and <= '\ud7af') { words++; inside = false; }
            else if (char.IsLetterOrDigit(c)) { if (!inside) { words++; inside = true; } }
            else if (c is not ('\'' or '\u2019' or '-' or '.' or ',' or '_')) inside = false;
        }
        return words;
    }

    private static string Short(string s) => s.Length <= 120 ? s : s[..119] + "\u2026";

    private static string E(string s) => WebUtility.HtmlEncode(s);

    // ---- what sits around the document on disk

    /// <summary>
    /// The file DropConvert made this Markdown from, or null. It lies in the same folder under the same stem
    /// (<c>report\report.pdf</c> beside <c>report\report.md</c>); every output has a role in its name.
    /// </summary>
    public static string? FindOriginal(string markdownPath)
    {
        try
        {
            var dir = IoPath.GetDirectoryName(markdownPath);
            if (string.IsNullOrEmpty(dir))
                return null;
            var stem = IoPath.GetFileNameWithoutExtension(markdownPath);
            // Only a converted item: folder X holding X.md. In any other folder a.pdf beside a.md may be unrelated.
            if (!string.Equals(IoPath.GetFileName(dir), stem, StringComparison.OrdinalIgnoreCase) && !IoDirectory.Exists(DropConvertOutput.AssetsFolderOf(markdownPath)))
                return null;
            return IoDirectory.EnumerateFiles(dir)
                .Where(f => string.Equals(IoPath.GetFileNameWithoutExtension(f), stem, StringComparison.OrdinalIgnoreCase)
                            && !MdLinks.IsMarkdownFile(f))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The Markdown already made from a file, or null: then Read opens at once and converts nothing.</summary>
    public static string? FindConverted(string path, string? library)
    {
        var stem = IoPath.GetFileNameWithoutExtension(path);
        var dir = IoPath.GetDirectoryName(path) ?? "";
        if (stem.Length == 0)
            return null;
        // Beside it, when the file is looked at inside its own output folder.
        if (string.Equals(IoPath.GetFileName(dir), stem, StringComparison.OrdinalIgnoreCase) && IoFile.Exists(IoPath.Combine(dir, stem + ".md")))
            return IoPath.Combine(dir, stem + ".md");
        if (string.IsNullOrEmpty(library))
            return null;
        // In the library, only when the copy there is this very file: same size and same bytes.
        var made = IoPath.Combine(library, stem, stem + ".md");
        var copy = IoPath.Combine(library, stem, IoPath.GetFileName(path));
        try
        {
            return IoFile.Exists(made) && IoFile.Exists(copy) && SameBytes(path, copy) ? made : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool SameBytes(string a, string b)
    {
        using var x = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
        using var y = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
        if (x.Length != y.Length)
            return false;
        var p = new byte[1 << 16];
        var q = new byte[1 << 16];
        int n;
        while ((n = x.ReadAtLeast(p, p.Length, throwOnEndOfStream: false)) > 0)
        {
            if (y.ReadAtLeast(q.AsSpan(0, n), n, throwOnEndOfStream: false) != n || !p.AsSpan(0, n).SequenceEqual(q.AsSpan(0, n)))
                return false;
        }
        return true;
    }

    /// <summary>
    /// For a converted item: the whole library, newest first. For any other file: what lies beside it, by name.
    /// The opened file is always in the list, also when the list is cut.
    /// </summary>
    public static ReaderFiles ListFiles(string markdownPath, int max = MaxFiles)
    {
        try
        {
            var dir = IoPath.GetDirectoryName(markdownPath) ?? "";
            var stem = IoPath.GetFileNameWithoutExtension(markdownPath);
            var root = IoPath.GetDirectoryName(dir);
            if (!string.IsNullOrEmpty(root) && string.Equals(IoPath.GetFileName(dir), stem, StringComparison.OrdinalIgnoreCase))
            {
                var items = new DirectoryInfo(root).EnumerateDirectories()
                    .Where(d => d.Name.Length > 0 && d.Name[0] is not ('.' or '_'))
                    .OrderByDescending(d => d.LastWriteTimeUtc)
                    .Select(d => (d.Name, Md: IoPath.Combine(d.FullName, d.Name + ".md")))
                    .Where(d => IoFile.Exists(d.Md))
                    .Select(d => new ReaderFile(d.Name, d.Md, "", Same(d.Md, markdownPath)))
                    .ToList();
                if (items.Count > 1)
                    return Cut(items, true, max);
            }
            var beside = new DirectoryInfo(dir).EnumerateFiles()
                .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && f.Name[0] != '.')
                .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(f => new ReaderFile(f.Name, f.FullName, f.Extension.TrimStart('.').ToUpperInvariant(), Same(f.FullName, markdownPath)))
                .ToList();
            return Cut(beside, false, max);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return ReaderFiles.None;
        }
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static ReaderFiles Cut(List<ReaderFile> items, bool library, int max)
    {
        if (items.Count <= max)
            return new(items, library, 0);
        var at = Math.Max(0, items.FindIndex(f => f.Current));
        var from = Math.Clamp(at - max / 2, 0, items.Count - max);
        return new(items.GetRange(from, max), library, items.Count - max);
    }

    /// <summary>Lines of <c>report.issues.txt</c>: what DropConvert could not read. Never hidden.</summary>
    public static IReadOnlyList<string> ReadIssues(string markdownPath)
    {
        try
        {
            var file = IoPath.ChangeExtension(markdownPath, ".issues.txt");
            return IoFile.Exists(file) ? IoFile.ReadLines(file).Where(l => l.Trim().Length > 0).Take(500).ToList() : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ["The conversion notes could not be read."];
        }
    }
}

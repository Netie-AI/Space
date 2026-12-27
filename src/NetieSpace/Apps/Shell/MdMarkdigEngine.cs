using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using NetieSpace.Apps.Md;

namespace NetieSpace.Apps.Shell;

/// <summary>
/// The Markdig side of Netie MD. It lives here, in the exe only, so the Markdown-free parts under Apps/Md
/// stay testable without the package. Raw HTML is disabled: a tag written in a document is shown as text.
/// HTML comments are the exception: every Markdown viewer hides them, so they are dropped, never shown.
/// Only the extensions the viewer shows are on (GitHub tables, task lists, footnotes and "> [!NOTE]" alerts); generic attributes, math and media links are not.
/// </summary>
public sealed class MdMarkdigEngine : IMdEngine
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseGridTables()
        .UseTaskLists()
        .UseAutoLinks()
        .UseEmphasisExtras()
        .UseDefinitionLists()
        .UseFootnotes()
        .UseAlertBlocks()
        .UseListExtras()
        .DisableHtml()
        .Build();

    // Same extensions with HTML parsing on. Used only to find where comments are, never to render, so a
    // comment inside a code block or a code span is told apart from a real one.
    private static readonly MarkdownPipeline CommentLocator = new MarkdownPipelineBuilder()
        .UsePipeTables()
        .UseGridTables()
        .UseTaskLists()
        .UseAutoLinks()
        .UseEmphasisExtras()
        .UseDefinitionLists()
        .UseFootnotes()
        .UseListExtras()
        .Build();

    private static readonly Regex Comment = new("<!--.*?-->", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    public string ToHtml(string markdown) => Markdown.ToHtml(WithoutComments(markdown), Pipeline);

    /// <summary>The source with every HTML comment outside code removed. Code blocks and code spans keep theirs.</summary>
    public static string WithoutComments(string markdown)
    {
        if (string.IsNullOrEmpty(markdown) || !markdown.Contains("<!--", StringComparison.Ordinal))
            return markdown;

        var cuts = new List<(int Start, int End)>();
        foreach (var node in Markdown.Parse(markdown, CommentLocator).Descendants())
        {
            switch (node)
            {
                // A comment block runs to the end of the line holding "-->": cut only the comments in it,
                // so text after the comment on that line is still shown.
                case HtmlBlock { Type: HtmlBlockType.Comment } block:
                    var from = Math.Max(0, block.Span.Start);
                    var length = Math.Min(markdown.Length, block.Span.End + 1) - from;
                    foreach (Match m in Comment.Matches(markdown.Substring(from, length)))
                        cuts.Add((from + m.Index, from + m.Index + m.Length));
                    break;
                case HtmlInline inline when inline.Tag.StartsWith("<!--", StringComparison.Ordinal):
                    cuts.Add((inline.Span.Start, inline.Span.End + 1));
                    break;
            }
        }
        if (cuts.Count == 0)
            return markdown;

        var sb = new System.Text.StringBuilder(markdown.Length);
        var at = 0;
        foreach (var (start, end) in cuts.OrderBy(c => c.Start))
        {
            if (start < at || end > markdown.Length)
                continue;
            sb.Append(markdown, at, start - at);
            at = end;
        }
        sb.Append(markdown, at, markdown.Length - at);
        return sb.ToString();
    }
}

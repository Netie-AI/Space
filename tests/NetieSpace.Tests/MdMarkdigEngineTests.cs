using NetieSpace.Apps.Shell;

namespace NetieSpace.Tests;

/// <summary>Netie MD: HTML comments are hidden like every Markdown viewer does; raw HTML stays shown as text.</summary>
public class MdMarkdigEngineTests
{
    private static string Html(string md) => new MdMarkdigEngine().ToHtml(md);

    [Fact]
    public void A_comment_block_is_not_shown()
    {
        var html = Html("# Title\n\n<!-- NETIE:BEGIN - generated, do not hand-edit -->\n\nBody text.\n");
        Assert.DoesNotContain("NETIE:BEGIN", html);
        Assert.DoesNotContain("&lt;!--", html);
        Assert.Contains("Body text.", html);
    }

    [Fact]
    public void A_comment_over_several_lines_is_not_shown()
    {
        var html = Html("Before\n\n<!--\nline one\nline two\n-->\n\nAfter\n");
        Assert.DoesNotContain("line one", html);
        Assert.Contains("Before", html);
        Assert.Contains("After", html);
    }

    [Fact]
    public void An_inline_comment_is_not_shown_and_the_sentence_around_it_is()
    {
        var html = Html("Keep this <!-- drop this --> and this.\n");
        Assert.DoesNotContain("drop this", html);
        Assert.Contains("Keep this", html);
        Assert.Contains("and this.", html);
    }

    [Fact]
    public void Text_after_a_comment_on_the_same_line_is_still_shown()
    {
        var html = Html("<!-- note --> visible tail\n");
        Assert.DoesNotContain("note", html);
        Assert.Contains("visible tail", html);
    }

    [Fact]
    public void A_comment_inside_a_code_block_or_code_span_is_kept()
    {
        var html = Html("```html\n<!-- shown in code -->\n```\n\nUse `<!-- inline code -->` here.\n");
        Assert.Contains("&lt;!-- shown in code --&gt;", html);
        Assert.Contains("&lt;!-- inline code --&gt;", html);
    }

    [Fact]
    public void Raw_html_is_still_escaped_not_run()
    {
        var html = Html("<script>alert(1)</script>\n\n<img src=x onerror=alert(1)>\n");
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<img", html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Fact]
    public void A_document_without_comments_is_returned_unchanged()
    {
        const string md = "# A\n\nplain `code` and **bold**\n";
        Assert.Same(md, MdMarkdigEngine.WithoutComments(md));
    }
}

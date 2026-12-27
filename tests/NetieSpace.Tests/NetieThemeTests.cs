using System.Globalization;
using NetieSpace.Helpers;
using Xunit;

namespace NetieSpace.Tests;

public class NetieThemeTests
{
    [Theory]
    [InlineData("dark", true, true)]
    [InlineData(" Dark ", true, true)]
    [InlineData("light", false, false)]
    [InlineData("system", false, true)]
    [InlineData("system", true, false)]
    [InlineData(null, false, true)]
    [InlineData("", null, false)]
    [InlineData("purple", null, false)]
    public void Choice_wins_then_the_system_then_light(string? choice, bool? systemLight, bool expectDark)
    {
        Assert.Equal(expectDark, NetieTheme.Resolve(choice, systemLight).Dark);
    }

    [Fact]
    public void Both_palettes_name_the_same_colours_in_valid_hex()
    {
        var light = NetieTheme.Colours(NetieTheme.Light);
        var dark = NetieTheme.Colours(NetieTheme.Dark);
        Assert.Equal(light.Select(c => c.Name), dark.Select(c => c.Name));
        Assert.Equal(light.Count, light.Select(c => c.Name).Distinct().Count());
        foreach (var (_, hex) in light.Concat(dark))
            Assert.Matches("^#([0-9A-F]{6}|[0-9A-F]{8})$", hex);
        Assert.False(NetieTheme.Light.Dark);
        Assert.True(NetieTheme.Dark.Dark);
    }

    [Fact]
    public void The_look_is_flat_and_warm_like_the_claude_app()
    {
        var p = NetieTheme.Light;
        Assert.Equal("#FAF9F5", p.Paper);
        Assert.Equal("#F2F0E9", p.Sidebar);
        Assert.Equal("#1F1E1D", p.Ink);
        Assert.Equal("#262624", NetieTheme.Dark.Paper);
        Assert.Equal("#5EC4B8", p.Accent);
        Assert.Equal(p.Accent, NetieTheme.Dark.Accent);
        Assert.StartsWith("'Segoe UI Variable Text'", NetieTheme.TextFont);
        Assert.Contains("Cascadia", NetieTheme.CodeFont);
        // Flat: the old glass colours are solid paper in both themes, so nothing is see-through.
        foreach (var t in new[] { NetieTheme.Light, NetieTheme.Dark })
            foreach (var glass in new[] { t.GlassTop, t.GlassMid, t.GlassBottom, t.GlassFill, t.ContentWell, t.Popup, t.Float })
                Assert.StartsWith("#FF", glass);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Text_reads_on_every_paper(bool dark)
    {
        var p = dark ? NetieTheme.Dark : NetieTheme.Light;
        foreach (var bg in new[] { p.Paper, p.Sidebar, p.Surface, p.Hover, p.Code })
        {
            Assert.True(Contrast(p.Ink, bg) >= 7, $"ink on {bg}: {Contrast(p.Ink, bg):0.0}");
            Assert.True(Contrast(p.Primary, bg) >= 4.5, $"primary on {bg}: {Contrast(p.Primary, bg):0.0}");
        }
        foreach (var bg in new[] { p.Paper, p.Sidebar, p.Surface, p.Code })
            Assert.True(Contrast(p.Muted, bg) >= 4.5, $"muted on {bg}: {Contrast(p.Muted, bg):0.0}");
        Assert.True(Contrast(p.OnPrimary, p.Primary) >= 4.5, "text on primary");
        Assert.True(Contrast(p.OnPrimary, p.PrimaryHover) >= 4.5, "text on primary hover");
        Assert.True(Contrast(p.Ink, p.Tint) >= 7, "ink on tint");
        Assert.True(Contrast(p.Danger, p.Paper) >= 4.5, "danger on paper");
    }

    [Fact]
    public void Css_gives_pages_both_themes_and_lets_the_html_class_force_one()
    {
        var css = NetieTheme.Css;
        Assert.StartsWith(":root{", css);
        Assert.Contains("--n-paper:#faf9f5;", css);
        Assert.Contains("--n-paper:#262624;", css);
        Assert.Contains("@media (prefers-color-scheme: dark){:root:not(.light){", css);
        Assert.Contains(":root.dark{", css);
        Assert.Contains(":root.light{", css);
        Assert.Contains("--n-font:'Segoe UI Variable Text'", css);
        Assert.Contains("--n-radius:8px;", css);
        Assert.DoesNotContain("<", css);
        Assert.Equal(css.Count(c => c == '{'), css.Count(c => c == '}'));
        Assert.Equal("rgba(0,0,0,0.122)", NetieTheme.CssColor("#1F000000"));
        Assert.Equal("#5ec4b8", NetieTheme.CssColor("#5EC4B8"));
    }

    [Theory]
    [InlineData("code-viewer", "json-viewer.html")]
    [InlineData("markdown", "md-editor.html")]
    [InlineData("markdown", "csv-editor.html")]
    [InlineData("pdfjs", "netie-viewer.html")]
    public void Web_pages_read_theme_variables_and_keep_their_style_block_whole(string folder, string page)
    {
        var html = IoFile.ReadAllText(IoPath.Combine(AssetsDir(), folder, page));
        Assert.Contains("var(--n-", html);
        // A placeholder that becomes markup (the JSON viewer puts a <style> element in __NETIE_HL_CSS__) must
        // not sit inside a style block, or its closing tag ends the block early and the CSS shows as text.
        foreach (System.Text.RegularExpressions.Match style in System.Text.RegularExpressions.Regex.Matches(
                     html, "<style[^>]*>(.*?)</style>", System.Text.RegularExpressions.RegexOptions.Singleline))
        {
            foreach (var markup in new[] { "__NETIE_HL_CSS__", "__NETIE_HL_JS__", "__NETIE_TRUNC__", "__NETIE_SOURCE__" })
                Assert.DoesNotContain(markup, style.Groups[1].Value);
        }
        // No fixed dark page colour left from the old dark-only look.
        Assert.DoesNotContain("#10141c", html, StringComparison.OrdinalIgnoreCase);
    }

    private static string AssetsDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !IoFile.Exists(IoPath.Combine(dir.FullName, "NetieSpace.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return IoPath.Combine(dir!.FullName, "src", "NetieSpace", "Assets");
    }

    private static double Contrast(string a, string b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(string hex)
    {
        var h = hex.TrimStart('#');
        if (h.Length == 8)
            h = h[2..];
        static double Lin(string part)
        {
            var v = int.Parse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(h[..2]) + 0.7152 * Lin(h.Substring(2, 2)) + 0.0722 * Lin(h.Substring(4, 2));
    }
}

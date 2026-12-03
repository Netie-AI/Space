using System.Globalization;
using System.Text;

namespace NetieSpace.Helpers;

/// <summary>
/// One set of colours for every Netie surface, light or dark. Hex is #RRGGBB or #AARRGGBB.
/// </summary>
/// <remarks>
/// Glass, Chip, ChipHover, Wash, Field, Popup, PopupLine, Float and FloatLine are see-through layers drawn
/// over the frosted peek window; on the dark theme they are white veils, on the light theme dark ones.
/// </remarks>
public sealed record NetiePalette(
    bool Dark,
    string Paper, string Sidebar, string Surface, string Canvas,
    string Ink, string Muted, string Line, string LineSoft, string Hover, string Press,
    string Accent, string Primary, string PrimaryHover, string PrimaryPress, string OnPrimary,
    string Tint, string TintStrong, string Danger, string Code, string Selection,
    string Thumb, string ThumbHover,
    string GlassTop, string GlassMid, string GlassBottom, string GlassFill, string GlassBorder, string GlassHighlight,
    string ContentWell, string Chip, string ChipHover, string Wash, string Field,
    string Popup, string PopupLine, string Float, string FloatLine,
    string SynKeyword, string SynString, string SynNumber, string SynComment, string SynTitle, string SynAttr,
    uint AcrylicTintAbgr);

/// <summary>
/// The shared Netie look: flat warm paper, a warm grey sidebar and near-black ink (after the Claude app), teal
/// <c>#5EC4B8</c> as the one accent, Segoe UI Variable for text and Cascadia only for code. WPF resources
/// (see NetieThemeWpf) and every web page (<see cref="Css"/>) are built from this file, so the screens
/// cannot drift apart. The theme follows the Windows app theme unless NETIE_THEME says light or dark.
/// </summary>
public static class NetieTheme
{
    public const string TextFont = "'Segoe UI Variable Text', 'Segoe UI', system-ui, -apple-system, Helvetica, Arial, sans-serif";
    public const string DisplayFont = "'Segoe UI Variable Display', 'Segoe UI', system-ui, -apple-system, Helvetica, Arial, sans-serif";
    public const string CodeFont = "'Cascadia Mono', 'Cascadia Code', Consolas, 'Courier New', monospace";
    public const int RadiusControl = 8;
    public const int RadiusCard = 12;

    /// <summary>The preference key and environment variable: system (default), light or dark.</summary>
    public const string ChoiceKey = "NETIE_THEME";

    // Flat and warm, after the Claude desktop app: off-white paper, warm grey sidebar, near-black ink,
    // hairline borders. The Glass* names are kept for the XAML that reads them, but they are solid paper now:
    // nothing is frosted or see-through, so every surface reads the same on any desktop.
    public static readonly NetiePalette Light = new(
        Dark: false,
        Paper: "#FAF9F5", Sidebar: "#F2F0E9", Surface: "#FFFFFF", Canvas: "#ECEAE3",
        Ink: "#1F1E1D", Muted: "#696862", Line: "#DEDBD1", LineSoft: "#E9E6DE", Hover: "#ECEAE2", Press: "#E3E0D7",
        Accent: "#5EC4B8", Primary: "#0B746B", PrimaryHover: "#09685F", PrimaryPress: "#07564F", OnPrimary: "#FFFFFF",
        Tint: "#E2F0EC", TintStrong: "#C9E4DE", Danger: "#B3261E", Code: "#F2F0E9", Selection: "#CDEBE5",
        Thumb: "#CDCAC0", ThumbHover: "#A8A59B",
        GlassTop: "#FFFAF9F5", GlassMid: "#FFFAF9F5", GlassBottom: "#FFFAF9F5",
        GlassFill: "#FFFAF9F5", GlassBorder: "#1F1F1E1D", GlassHighlight: "#001F1E1D",
        ContentWell: "#FFFAF9F5", Chip: "#0D1F1E1D", ChipHover: "#171F1E1D", Wash: "#081F1E1D", Field: "#FFFFFFFF",
        Popup: "#FFFFFFFF", PopupLine: "#1F1F1E1D", Float: "#FFFFFFFF", FloatLine: "#1F1F1E1D",
        SynKeyword: "#CF222E", SynString: "#0A3069", SynNumber: "#0550AE", SynComment: "#6E7781",
        SynTitle: "#8250DF", SynAttr: "#953800",
        AcrylicTintAbgr: 0xFFF5F9FA);

    public static readonly NetiePalette Dark = new(
        Dark: true,
        Paper: "#262624", Sidebar: "#1F1E1D", Surface: "#30302E", Canvas: "#1A1918",
        Ink: "#F5F4EF", Muted: "#A6A39A", Line: "#3E3D39", LineSoft: "#33322F", Hover: "#353431", Press: "#403F3B",
        Accent: "#5EC4B8", Primary: "#5EC4B8", PrimaryHover: "#7AD4C8", PrimaryPress: "#4AB0A4", OnPrimary: "#1F1E1D",
        Tint: "#1F3B38", TintStrong: "#275049", Danger: "#F2B8B5", Code: "#1F1E1D", Selection: "#2A524D",
        Thumb: "#4A4944", ThumbHover: "#605E58",
        GlassTop: "#FF262624", GlassMid: "#FF262624", GlassBottom: "#FF262624",
        GlassFill: "#FF262624", GlassBorder: "#26FFFFFF", GlassHighlight: "#00FFFFFF",
        ContentWell: "#FF262624", Chip: "#14FFFFFF", ChipHover: "#24FFFFFF", Wash: "#0FFFFFFF", Field: "#FF30302E",
        Popup: "#FF30302E", PopupLine: "#26FFFFFF", Float: "#FF30302E", FloatLine: "#26FFFFFF",
        SynKeyword: "#FF7B72", SynString: "#A5D6FF", SynNumber: "#79C0FF", SynComment: "#8B949E",
        SynTitle: "#D2A8FF", SynAttr: "#FFA657",
        AcrylicTintAbgr: 0xFF242626);
    private static NetiePalette? _current;

    /// <summary>The palette of this process: chosen once, from NETIE_THEME or the Windows app theme.</summary>
    public static NetiePalette Current => _current ??= Resolve(Environment.GetEnvironmentVariable(ChoiceKey), SystemPrefersLight());

    public static bool IsDark => Current.Dark;

    /// <summary>Fixes the palette for this process (startup reads the saved preference first).</summary>
    public static void Use(NetiePalette palette) => _current = palette;

    /// <summary>"light" or "dark" win; anything else follows the system, and an unknown system is light.</summary>
    public static NetiePalette Resolve(string? choice, bool? systemPrefersLight) =>
        (choice ?? "").Trim().ToLowerInvariant() switch
        {
            "dark" => Dark,
            "light" => Light,
            _ => systemPrefersLight == false ? Dark : Light,
        };

    /// <summary>The Windows "app mode" setting; null off Windows or when it cannot be read.</summary>
    public static bool? SystemPrefersLight()
    {
        if (!OperatingSystem.IsWindows())
            return null;
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value ? value != 0 : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>The class a generated page puts on &lt;html&gt; so it shows this process's theme.</summary>
    public static string HtmlClass => IsDark ? "dark" : "light";

    /// <summary>
    /// The CSS custom properties of both palettes. Light by default, dark under prefers-color-scheme: dark,
    /// and the class "light" or "dark" on &lt;html&gt; forces one.
    /// </summary>
    public static string Css { get; } = BuildCss();

    /// <summary>CSS colour for a #RRGGBB or #AARRGGBB hex (CSS wants the alpha last).</summary>
    public static string CssColor(string hex)
    {
        var h = hex.TrimStart('#');
        if (h.Length != 8)
            return "#" + h.ToLowerInvariant();
        var a = int.Parse(h[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
        var r = int.Parse(h.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var g = int.Parse(h.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var b = int.Parse(h.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return string.Create(CultureInfo.InvariantCulture, $"rgba({r},{g},{b},{a:0.###})");
    }

    /// <summary>Name and hex of every colour, in declaration order (record members after Dark).</summary>
    public static IReadOnlyList<(string Name, string Hex)> Colours(NetiePalette p) => new[]
    {
        ("paper", p.Paper), ("sidebar", p.Sidebar), ("surface", p.Surface), ("canvas", p.Canvas),
        ("ink", p.Ink), ("muted", p.Muted), ("line", p.Line), ("line-soft", p.LineSoft), ("hover", p.Hover), ("press", p.Press),
        ("accent", p.Accent), ("primary", p.Primary), ("primary-hover", p.PrimaryHover), ("primary-press", p.PrimaryPress),
        ("on-primary", p.OnPrimary), ("tint", p.Tint), ("tint-strong", p.TintStrong), ("danger", p.Danger),
        ("code", p.Code), ("selection", p.Selection), ("thumb", p.Thumb), ("thumb-hover", p.ThumbHover),
        ("chip", p.Chip), ("chip-hover", p.ChipHover), ("wash", p.Wash), ("field", p.Field),
        ("popup", p.Popup), ("popup-line", p.PopupLine),
        ("syn-keyword", p.SynKeyword), ("syn-string", p.SynString), ("syn-number", p.SynNumber),
        ("syn-comment", p.SynComment), ("syn-title", p.SynTitle), ("syn-attr", p.SynAttr),
    };

    /// <summary>
    /// The reading style of the Netie MD app for rendered Markdown under <paramref name="s"/> (a CSS
    /// selector such as ".md"), in --n-* colours. The peek preview and the MD app share it.
    /// </summary>
    public static string ProseCss(string s) =>
        $"{s}{{overflow-wrap:anywhere}}" +
        $"{s} h1,{s} h2,{s} h3,{s} h4,{s} h5,{s} h6{{font-family:var(--n-font-display);color:var(--n-ink);line-height:1.25;margin:1.6em 0 .6em;scroll-margin-top:16px}}" +
        $"{s} h1{{font-size:2em;border-bottom:1px solid var(--n-line);padding-bottom:.3em;margin-top:.2em}}" +
        $"{s} h2{{font-size:1.5em;border-bottom:1px solid var(--n-line-soft);padding-bottom:.25em}}" +
        $"{s} h3{{font-size:1.25em}}{s} h4{{font-size:1.05em}}{s} h5,{s} h6{{font-size:.95em;color:var(--n-muted)}}" +
        $"{s} p,{s} ul,{s} ol,{s} blockquote,{s} pre,{s} table,{s} dl{{margin:0 0 1em}}" +
        $"{s} a{{color:var(--n-primary);text-decoration:underline;text-underline-offset:2px}}" +
        $"{s} img{{max-width:100%;height:auto;border-radius:4px}}" +
        $"{s} ul,{s} ol{{padding-left:1.8em}}{s} li+li{{margin-top:.25em}}" +
        $"{s} ul.contains-task-list{{list-style:none;padding-left:.4em}}" +
        $"{s} li.task-list-item input{{margin:0 .5em 0 0;vertical-align:-1px;accent-color:var(--n-accent)}}" +
        $"{s} blockquote{{margin-left:0;padding:.2em 1em;border-left:3px solid var(--n-accent);background:var(--n-sidebar);color:var(--n-ink)}}" +
        $"{s} blockquote>:last-child{{margin-bottom:0}}" +
        $"{s} code{{font:.9em var(--n-font-code);background:var(--n-code);border:1px solid var(--n-line-soft);border-radius:4px;padding:.1em .35em}}" +
        $"{s} pre{{background:var(--n-code);border:1px solid var(--n-line);border-radius:var(--n-radius);padding:12px 14px;overflow:auto}}" +
        $"{s} pre code{{background:none;border:0;padding:0;font-size:.88em;white-space:pre}}" +
        $"{s} table{{border-collapse:collapse;display:block;max-width:100%;overflow:auto}}" +
        $"{s} th,{s} td{{border:1px solid var(--n-line);padding:6px 12px;text-align:left}}" +
        $"{s} th{{background:var(--n-sidebar);font-weight:600}}" +
        $"{s} hr{{border:0;border-top:1px solid var(--n-line);margin:1.8em 0}}" +
        $"{s} mark{{background:var(--n-selection);color:inherit;padding:0 3px;border-radius:3px}}" +
        $"{s} del,{s} s{{opacity:.8}}";

    /// <summary>Syntax colours for highlight.js output, in --n-syn-* colours (light and dark).</summary>
    public const string CodeCss =
        ".hljs{color:var(--n-ink);background:transparent}" +
        ".hljs-doctag,.hljs-keyword,.hljs-meta .hljs-keyword,.hljs-template-tag,.hljs-template-variable,.hljs-type,.hljs-variable.language_,.hljs-selector-tag,.hljs-name{color:var(--n-syn-keyword)}" +
        ".hljs-title,.hljs-title.class_,.hljs-title.function_,.hljs-title.class_.inherited__{color:var(--n-syn-title)}" +
        ".hljs-attr,.hljs-attribute,.hljs-literal,.hljs-meta,.hljs-number,.hljs-operator,.hljs-variable,.hljs-selector-attr,.hljs-selector-class,.hljs-selector-id,.hljs-section{color:var(--n-syn-number)}" +
        ".hljs-regexp,.hljs-string,.hljs-meta .hljs-string,.hljs-quote{color:var(--n-syn-string)}" +
        ".hljs-built_in,.hljs-symbol,.hljs-bullet,.hljs-params{color:var(--n-syn-attr)}" +
        ".hljs-comment,.hljs-code,.hljs-formula{color:var(--n-syn-comment)}" +
        ".hljs-section,.hljs-strong{font-weight:700}.hljs-emphasis{font-style:italic}";

    /// <summary>Thin rounded scrollbars in the theme's thumb colour.</summary>
    public const string ScrollbarCss =
        "*::-webkit-scrollbar{width:8px;height:8px}*::-webkit-scrollbar-button{display:none;width:0;height:0}" +
        "*::-webkit-scrollbar-corner,*::-webkit-scrollbar-track{background:transparent}" +
        "*::-webkit-scrollbar-thumb{background:var(--n-thumb,rgba(128,128,128,.4));border-radius:999px;border:2px solid transparent;background-clip:content-box}" +
        "*::-webkit-scrollbar-thumb:hover{background:var(--n-thumb-hover,rgba(128,128,128,.6));background-clip:content-box}" +
        "*{scrollbar-width:thin;scrollbar-color:var(--n-thumb,rgba(128,128,128,.4)) transparent}";

    private static string Vars(NetiePalette p)
    {
        var sb = new StringBuilder();
        sb.Append("color-scheme:").Append(p.Dark ? "dark" : "light").Append(';');
        foreach (var (name, hex) in Colours(p))
            sb.Append("--n-").Append(name).Append(':').Append(CssColor(hex)).Append(';');
        return sb.ToString();
    }

    private static string BuildCss()
    {
        var shared = $"--n-font:{TextFont};--n-font-display:{DisplayFont};--n-font-code:{CodeFont};" +
                     $"--n-radius:{RadiusControl}px;--n-radius-card:{RadiusCard}px;";
        var light = Vars(Light);
        var dark = Vars(Dark);
        return $":root{{{shared}{light}}}" +
               $"@media (prefers-color-scheme: dark){{:root:not(.light){{{dark}}}}}" +
               $":root.dark{{{dark}}}:root.light{{{light}}}";
    }
}

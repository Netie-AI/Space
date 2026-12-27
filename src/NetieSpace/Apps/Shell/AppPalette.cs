namespace NetieSpace.Apps.Shell;

/// <summary>
/// The app accents. Every app shares one family now (one design across Netie PDF, Image, Video and MD):
/// the Netie teal for fills, a warm neutral for the selected sidebar row and the tool icon tiles, near-black
/// icons. Colours as #RRGGBB; the WPF side turns them into the Shell* accent brushes. <see cref="Ink"/> is the
/// text colour on <see cref="Accent"/>, <see cref="Strong"/> the colour for icons and links on <see cref="Tint"/>
/// or the paper. The key stays per app so the window, the recents and the jump list still know which app it is.
/// </summary>
public sealed record AppPalette(string Key, string Accent, string Hover, string Press, string Tint, string Strong, string Ink)
{
    private static AppPalette Family(string key) => new(key, "#0B746B", "#09685F", "#07564F", "#ECEAE2", "#3D3C38", "#FFFFFF");

    public static readonly AppPalette Pdf = Family("pdf");
    public static readonly AppPalette Image = Family("image");
    public static readonly AppPalette Video = Family("video");
    public static readonly AppPalette Md = Family("md");

    public static IReadOnlyList<AppPalette> All { get; } = new[] { Pdf, Image, Video, Md };

    // One design across the four apps: dark keeps the fills and swaps the neutral tint and the icon colour for
    // ones that sit on the dark paper.
    /// <summary>This palette as it is drawn on the dark shell paper.</summary>
    public AppPalette ForDark() => this with { Tint = "#353431", Strong = "#E8E6DE" };

    public static readonly AppPalette PdfDark = Pdf.ForDark();
    public static readonly AppPalette ImageDark = Image.ForDark();
    public static readonly AppPalette VideoDark = Video.ForDark();
    public static readonly AppPalette MdDark = Md.ForDark();

    public static IReadOnlyList<AppPalette> DarkAll { get; } = new[] { PdfDark, ImageDark, VideoDark, MdDark };

    /// <summary>The palette of an app key; the Image palette (the family default) for anything else.</summary>
    public static AppPalette For(string? key) => For(key, dark: false);

    /// <summary>The light or dark palette of an app key.</summary>
    public static AppPalette For(string? key, bool dark) =>
        (dark ? DarkAll : All).FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase))
        ?? (dark ? ImageDark : Image);
}

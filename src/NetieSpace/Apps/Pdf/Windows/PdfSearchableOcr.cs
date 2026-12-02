using System.Globalization;
using System.Text;
using PdfSharpCore.Pdf;
using PdfSharpCore.Pdf.Advanced;

namespace NetieSpace.Apps.Pdf.WinRt;

/// <summary>
/// Append an invisible (PDF rendering mode 3) text layer without modifying embedded images.
/// </summary>
internal static class PdfSearchableOcr
{
    private const string FontResourceName = "NetieOcrFt0";

    internal readonly record struct OcrGlyph(
        string Text, double PixelX, double PixelY, double PixelW, double PixelH);

    public static void AppendInvisibleWords(
        PdfPage page,
        double renderWidth,
        double renderHeight,
        IReadOnlyList<OcrGlyph> glyphs)
    {
        if (glyphs.Count == 0 || renderWidth <= 0 || renderHeight <= 0)
            return;

        EnsureType1Font(page);
        var pageW = page.Width.Point;
        var pageH = page.Height.Point;
        var sb = new StringBuilder();
        sb.AppendLine("q");
        foreach (var g in glyphs)
        {
            if (string.IsNullOrWhiteSpace(g.Text))
                continue;
            var wPt = Math.Max(1.0, g.PixelW / renderWidth * pageW);
            var hPt = Math.Max(4.0, g.PixelH / renderHeight * pageH);
            var xPt = g.PixelX / renderWidth * pageW;
            var yTopPt = g.PixelY / renderHeight * pageH;
            var yFromBottom = pageH - yTopPt - hPt;
            var baseline = yFromBottom + hPt * 0.12;
            var fontPt = Math.Clamp(hPt * 0.85, 4.0, 72.0);
            var escaped = EscapePdfLiteral(WinAnsiSafe(g.Text));
            if (escaped.Length == 0)
                continue;
            sb.AppendLine("BT");
            sb.Append(CultureInfo.InvariantCulture, $"/{FontResourceName} {fontPt:0.###} Tf ");
            sb.AppendLine("3 Tr");
            sb.Append(CultureInfo.InvariantCulture, $"1 0 0 1 {xPt:0.###} {baseline:0.###} Tm ");
            sb.Append('(').Append(escaped).AppendLine(") Tj");
            sb.AppendLine("ET");
        }
        sb.AppendLine("Q");
        AppendContentStream(page, sb.ToString());
    }

    private static void EnsureType1Font(PdfPage page)
    {
        var resKey = "/" + FontResourceName;
        var fonts = FontDictionary(page);
        if (fonts.Elements.ContainsKey(resKey))
            return;

        var font = new PdfDictionary(page.Owner);
        font.Elements.SetName("/Type", "/Font");
        font.Elements.SetName("/Subtype", "/Type1");
        font.Elements.SetName("/BaseFont", "/Helvetica");
        font.Elements.SetName("/Encoding", "/WinAnsiEncoding");
        page.Owner.Internals.AddObject(font);
        fonts.Elements[resKey] = font.Reference!;
    }

    private static PdfDictionary FontDictionary(PdfPage page)
    {
        if (page.Resources.Elements.ContainsKey("/Font"))
        {
            return page.Resources.Elements["/Font"] switch
            {
                PdfDictionary d => d,
                PdfReference r when r.Value is PdfDictionary d => d,
                _ => CreateFontDictionary(page),
            };
        }
        return CreateFontDictionary(page);
    }

    private static PdfDictionary CreateFontDictionary(PdfPage page)
    {
        var fonts = new PdfDictionary(page.Owner);
        page.Owner.Internals.AddObject(fonts);
        page.Resources.Elements.SetObject("/Font", fonts);
        return fonts;
    }

    private static void AppendContentStream(PdfPage page, string operators)
    {
        var bytes = Encoding.ASCII.GetBytes(operators);
        var stream = new PdfDictionary(page.Owner);
        stream.CreateStream(bytes);
        page.Owner.Internals.AddObject(stream);
        page.Contents.Elements.Add(stream.Reference!);
    }

    private static string WinAnsiSafe(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (ch is '\r' or '\n' or '\t')
            {
                sb.Append(' ');
                continue;
            }
            try
            {
                Encoding.GetEncoding(1252).GetBytes(new[] { ch });
                sb.Append(ch);
            }
            catch
            {
                // WinAnsi cannot represent the glyph; skip rather than corrupt the content stream.
            }
        }
        return sb.ToString().Trim();
    }

    private static string EscapePdfLiteral(string text) =>
        text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
}
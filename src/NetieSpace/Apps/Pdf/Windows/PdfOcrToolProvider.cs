using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NetieSpace.Apps.Tools;
using PdfSharpCore.Pdf.IO;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace NetieSpace.Apps.Pdf.WinRt;

/// <summary>
/// pdf-ocr on the Windows OCR engine: each page is rendered at 300 dpi, recognised, and an invisible
/// text layer (PDF rendering mode 3) is appended over the original page content. Compiled only for Windows.
/// </summary>
public sealed class PdfOcrToolProvider : IToolProvider
{
    public const int OcrDpi = 300;

    public ToolApp App => ToolApp.Pdf;

    public IEnumerable<(string ToolId, ToolRunnerDelegate Run)> Runners()
    {
        yield return ("pdf-ocr", RunAsync);
    }

    /// <summary>OCR languages installed on this PC, as BCP-47 tags.</summary>
    public static IReadOnlyList<string> InstalledLanguages() =>
        OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToList();

    /// <summary>
    /// Creates the recogniser. Throws a message naming the missing language pack when there is none,
    /// either for the asked tag or for every language of the Windows user profile.
    /// </summary>
    public static OcrEngine CreateEngine(string? languageTag)
    {
        var installed = InstalledLanguages();
        var installedText = installed.Count == 0 ? "none" : string.Join(", ", installed);

        if (!string.IsNullOrWhiteSpace(languageTag))
        {
            var tag = languageTag.Trim();
            if (!Language.IsWellFormed(tag))
                throw new ArgumentException("option 'language': '" + tag + "' is not a language tag such as en-US");
            var language = new Language(tag);
            if (!OcrEngine.IsLanguageSupported(language))
                throw new InvalidOperationException(
                    "no OCR language pack is installed for " + tag + " (installed: " + installedText + ")");
            return OcrEngine.TryCreateFromLanguage(language)
                ?? throw new InvalidOperationException("the OCR engine for " + tag + " could not be created");
        }

        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is null)
        {
            var wanted = Windows.System.UserProfile.GlobalizationPreferences.Languages;
            throw new InvalidOperationException(
                "no OCR language pack is installed for the Windows languages of this user ("
                + string.Join(", ", wanted) + "); installed OCR languages: " + installedText);
        }
        return engine;
    }

    private static async Task<IReadOnlyList<string>> RunAsync(
        ToolRequest request, IProgress<ToolProgress>? progress, CancellationToken ct)
    {
        request.Options.TryGetValue("language", out var languageTag);
        var engine = CreateEngine(languageTag);

        var outputs = new List<string>();
        var workPaths = new List<string>();
        try
        {
            for (var f = 0; f < request.Files.Count; f++)
            {
                var input = IoPath.GetFullPath(request.Files[f]);
                var document = await WinPdfRender.OpenAsync(input, ct);
                var total = (int)document.PageCount;
                if (total == 0)
                    throw new InvalidOperationException("no pages in " + input);

                var stem = IoPath.GetFileNameWithoutExtension(input);
                var outPath = WinPdfRender.FreePath(request.OutDir, stem + "-ocr", ".pdf", outputs);
                outputs.Add(outPath);
                workPaths.Add(outPath);

                IoFile.Copy(input, outPath, overwrite: true);
                using (var pdf = PdfReader.Open(outPath, PdfDocumentOpenMode.Modify))
                {
                    var recognised = 0;
                    for (var i = 0; i < total; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        var (pageText, width, height, glyphs) =
                            await RecognisePageAsync(document, i, input, engine, ct);
                        recognised += pageText.Count(c => !char.IsWhiteSpace(c));
                        if (i < pdf.PageCount)
                            PdfSearchableOcr.AppendInvisibleWords(pdf.Pages[i], width, height, glyphs);
                        progress?.Report(new ToolProgress(
                            (int)((f + (i + 1) / (double)total) * 100 / request.Files.Count),
                            $"page {i + 1} of {total}"));
                    }

                    if (recognised == 0)
                        throw new InvalidOperationException(
                            "no text recognised on any page of " + input + " (language "
                            + engine.RecognizerLanguage.LanguageTag + ")");

                    pdf.Save(outPath);
                }
            }
        }
        catch
        {
            WinPdfRender.DeleteQuietly(workPaths);
            throw;
        }
        return outputs;
    }

    private static async Task<(string Text, double RenderWidth, double RenderHeight, List<PdfSearchableOcr.OcrGlyph> Glyphs)>
        RecognisePageAsync(
            Windows.Data.Pdf.PdfDocument document, int index, string input, OcrEngine engine, CancellationToken ct)
    {
        using var page = document.GetPage((uint)index);

        var scale = 1.0;
        var longest = Math.Max(page.Size.Width, page.Size.Height) / WinPdfRender.PageUnitsPerInch * OcrDpi;
        if (longest > OcrEngine.MaxImageDimension)
            scale = OcrEngine.MaxImageDimension / longest;
        var width = (uint)Math.Max(1, Math.Round(page.Size.Width / WinPdfRender.PageUnitsPerInch * OcrDpi * scale));
        var height = (uint)Math.Max(1, Math.Round(page.Size.Height / WinPdfRender.PageUnitsPerInch * OcrDpi * scale));

        using var stream = await WinPdfRender.RenderAsync(
            page, width, height, BitmapEncoder.PngEncoderId, index + 1, input, ct);
        var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(ct);
        using var bitmap = await decoder
            .GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied).AsTask(ct);
        var result = await engine.RecognizeAsync(bitmap).AsTask(ct);

        var glyphs = new List<PdfSearchableOcr.OcrGlyph>();
        foreach (var line in result.Lines)
        {
            foreach (var word in line.Words)
            {
                var r = word.BoundingRect;
                if (r.Width <= 0 || r.Height <= 0 || string.IsNullOrWhiteSpace(word.Text))
                    continue;
                glyphs.Add(new PdfSearchableOcr.OcrGlyph(
                    word.Text.Trim(),
                    r.X, r.Y, r.Width, r.Height));
            }
        }

        var text = string.Join("\r\n", result.Lines.Select(l => l.Text));
        return (text, width, height, glyphs);
    }
}
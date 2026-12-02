// pdf-ocr runs on Windows.Media.Ocr, so these tests exist only in the Windows shape.
// A machine with no OCR language pack must FAIL them, with a message that says so.
#if WINDOWS
using NetieSpace.Apps.Pdf.WinRt;
using UglyToad.PdfPig;

namespace NetieSpace.Tests;

public class WinToolPdfOcrTests
{
    private const string NoLanguage =
        "no OCR language pack is installed on this machine, so pdf-ocr cannot run; add an OCR language in Windows language settings";

    [Fact]
    public void An_ocr_language_is_installed_on_this_machine()
    {
        var installed = PdfOcrToolProvider.InstalledLanguages();
        Assert.True(installed.Count > 0, NoLanguage);
        var engine = Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages();
        Assert.True(engine is not null,
            "no OCR language matches the Windows languages of this user (installed OCR languages: "
            + string.Join(", ", installed) + ")");
    }

    [Fact]
    public void Pdf_ocr_is_registered_and_available_on_windows()
    {
        var tool = NetieSpace.Apps.Tools.ToolRegistry.Default.Find("pdf-ocr");
        Assert.NotNull(tool);
        Assert.NotNull(tool!.Runner);
        Assert.True(tool.Availability.Available, tool.Availability.Text);
    }

    private static List<byte[]> PageImageRawBytesOrdered(string path, int pageNumber)
    {
        using var doc = PdfDocument.Open(path);
        return doc.GetPage(pageNumber)
            .GetImages()
            .Select(i => i.RawBytes.ToArray())
            .OrderBy(b => b.Length)
            .ThenBy(b => Convert.ToHexString(b.AsSpan(0, Math.Min(16, b.Length))))
            .ToList();
    }

    [Fact]
    public void Ocr_output_is_searchable_pdf_with_matching_images_and_recognised_words()
    {
        Assert.True(PdfOcrToolProvider.InstalledLanguages().Count > 0, NoLanguage);

        var input = WinToolSupport.Fixture("Q3_Report.pdf");
        List<string> words;
        using (var doc = PdfDocument.Open(input))
        {
            words = doc.GetPage(1).GetWords()
                .Select(w => w.Text.Trim())
                .Where(t => t.Length >= 7 && t.All(char.IsLetter))
                .GroupBy(t => t.ToLowerInvariant())
                .Select(g => g.First())
                .OrderByDescending(t => t.Length)
                .Take(8)
                .ToList();
        }
        Assert.True(words.Count >= 4, "the fixture's first page has only " + words.Count + " long words to compare");

        var inImages = PageImageRawBytesOrdered(input, 1);

        var outDir = IoPath.Combine(WinToolSupport.NewDir(), "not yet there");
        var (code, stdout, stderr) = WinToolSupport.Cli("--tool", "pdf-ocr", "--in", input, "--out", outDir);
        Assert.True(code == 0, stderr);

        var pdfOut = IoPath.Combine(outDir, "Q3_Report-ocr.pdf");
        Assert.True(IoFile.Exists(pdfOut), "expected " + pdfOut);
        Assert.EndsWith(".pdf", pdfOut, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".txt", pdfOut, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(pdfOut, stdout);

        var outImages = PageImageRawBytesOrdered(pdfOut, 1);
        Assert.Equal(inImages.Count, outImages.Count);
        for (var i = 0; i < inImages.Count; i++)
            Assert.True(inImages[i].SequenceEqual(outImages[i]), "embedded image stream " + i + " changed");

        List<string> ocrWords;
        using (var outDoc = PdfDocument.Open(pdfOut))
        {
            ocrWords = outDoc.GetPage(1).GetWords()
                .Select(w => w.Text.Trim())
                .Where(t => t.Length > 0)
                .ToList();
        }

        var ocrBlob = string.Join(" ", ocrWords);
        var missing = words.Where(w => ocrBlob.IndexOf(w, StringComparison.OrdinalIgnoreCase) < 0).ToList();
        var need = (int)Math.Ceiling(words.Count * 0.75);
        Assert.True(words.Count - missing.Count >= need,
            "OCR page 1 missed " + string.Join(", ", missing) + " of " + string.Join(", ", words)
            + "\nextracted: " + ocrBlob);
    }

    [Fact]
    public void Second_run_keeps_the_first_runs_pdf()
    {
        Assert.True(PdfOcrToolProvider.InstalledLanguages().Count > 0, NoLanguage);
        var input = WinToolSupport.Fixture("Q3_Report.pdf");
        var outDir = WinToolSupport.NewDir();
        var first = WinToolSupport.Cli("--tool", "pdf-ocr", "--in", input, "--out", outDir);
        var second = WinToolSupport.Cli("--tool", "pdf-ocr", "--in", input, "--out", outDir);
        Assert.True(first.Code == 0, first.Err);
        Assert.True(second.Code == 0, second.Err);
        Assert.Equal(2, IoDirectory.GetFiles(outDir, "*-ocr*.pdf").Length);
    }

    [Fact]
    public void A_language_that_is_not_installed_fails_and_names_the_option()
    {
        var outDir = IoPath.Combine(WinToolSupport.NewDir(), "none");
        var (code, _, stderr) = WinToolSupport.Cli(
            "--tool", "pdf-ocr", "--in", WinToolSupport.Fixture("sample.pdf"), "--out", outDir, "--opt", "language=tlh");
        Assert.NotEqual(0, code);
        Assert.Contains("language", stderr);
        Assert.False(WinToolSupport.HasFiles(outDir));
    }

    [Fact]
    public void A_file_that_is_not_a_pdf_fails_and_leaves_nothing()
    {
        Assert.True(PdfOcrToolProvider.InstalledLanguages().Count > 0, NoLanguage);
        var dir = WinToolSupport.NewDir();
        var bad = IoPath.Combine(dir, "bad.pdf");
        IoFile.WriteAllText(bad, "this is not a pdf");
        var outDir = IoPath.Combine(dir, "out");
        var (code, _, stderr) = WinToolSupport.Cli("--tool", "pdf-ocr", "--in", bad, "--out", outDir);
        Assert.NotEqual(0, code);
        Assert.Contains("cannot open", stderr);
        Assert.False(WinToolSupport.HasFiles(outDir));
    }
}
#endif
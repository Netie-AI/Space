// pdf-from-word / pdf-from-excel / pdf-from-powerpoint run on the installed Office apps (COM), so these
// tests exist only in the Windows shape. GitHub's Windows runner has no Office: there each tool must stay
// registered and report "engine missing" by name, never claim a result. Where Office is installed the
// conversion must produce a real PDF carrying the document's text.
#if WINDOWS
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using UglyToad.PdfPig;
using W = DocumentFormat.OpenXml.Wordprocessing;
using X = DocumentFormat.OpenXml.Spreadsheet;

namespace NetieSpace.Tests;

public class WinToolOfficeTests
{
    private const string Marker = "NetieOfficeProof";

    private static bool Installed(string progId) => Type.GetTypeFromProgID(progId) is not null;

    private static string Docx(string dir)
    {
        var path = IoPath.Combine(dir, "proof.docx");
        using var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        var main = doc.AddMainDocumentPart();
        main.Document = new W.Document(new W.Body(new W.Paragraph(new W.Run(new W.Text(Marker + " word 42")))));
        return path;
    }

    private static string Xlsx(string dir)
    {
        var path = IoPath.Combine(dir, "proof.xlsx");
        using var doc = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook);
        var wb = doc.AddWorkbookPart();
        wb.Workbook = new X.Workbook();
        var ws = wb.AddNewPart<WorksheetPart>();
        ws.Worksheet = new X.Worksheet(new X.SheetData(new X.Row(new X.Cell
        {
            CellReference = "A1",
            DataType = X.CellValues.InlineString,
            InlineString = new X.InlineString(new X.Text(Marker + "Sheet")),
        })));
        wb.Workbook.AppendChild(new X.Sheets(new X.Sheet { Id = wb.GetIdOfPart(ws), SheetId = 1, Name = "S" }));
        return path;
    }

    private static string PdfText(string pdf)
    {
        using var doc = PdfDocument.Open(pdf);
        return string.Concat(doc.GetPages().Select(p => p.Text));
    }

    [Theory]
    [InlineData("pdf-from-word", "Word.Application", "Word COM")]
    [InlineData("pdf-from-excel", "Excel.Application", "Excel COM")]
    [InlineData("pdf-from-powerpoint", "PowerPoint.Application", "PowerPoint COM")]
    public void Office_tools_have_a_runner_and_say_whether_office_is_there(string id, string progId, string engine)
    {
        var tool = NetieSpace.Apps.Tools.ToolRegistry.Default.Find(id);
        Assert.NotNull(tool);
        Assert.NotNull(tool!.Runner);
        if (Installed(progId))
            Assert.True(tool.Availability.Available, id + ": " + tool.Availability.Text);
        else
            Assert.Contains(engine, tool.Availability.Text);
    }

    [Fact]
    public void Word_to_pdf_writes_a_pdf_with_the_document_text()
    {
        var dir = WinToolSupport.NewDir();
        var outDir = IoPath.Combine(dir, "out");
        var (code, stdout, stderr) = WinToolSupport.Cli("--tool", "pdf-from-word", "--in", Docx(dir), "--out", outDir);
        if (!Installed("Word.Application"))
        {
            Assert.NotEqual(0, code);
            Assert.False(WinToolSupport.HasFiles(outDir), "no output may be written without Word");
            return;
        }
        Assert.True(code == 0, stderr);
        var pdf = IoPath.Combine(outDir, "proof.pdf");
        Assert.True(IoFile.Exists(pdf), "expected " + pdf + "\n" + stdout);
        Assert.Contains(Marker, PdfText(pdf));
        Assert.Single(IoDirectory.GetFiles(outDir));
    }

    [Fact]
    public void Excel_to_pdf_writes_a_pdf_with_the_sheet_text()
    {
        var dir = WinToolSupport.NewDir();
        var outDir = IoPath.Combine(dir, "out");
        var (code, stdout, stderr) = WinToolSupport.Cli("--tool", "pdf-from-excel", "--in", Xlsx(dir), "--out", outDir);
        if (!Installed("Excel.Application"))
        {
            Assert.NotEqual(0, code);
            Assert.False(WinToolSupport.HasFiles(outDir), "no output may be written without Excel");
            return;
        }
        Assert.True(code == 0, stderr);
        var pdf = IoPath.Combine(outDir, "proof.pdf");
        Assert.True(IoFile.Exists(pdf), "expected " + pdf + "\n" + stdout);
        Assert.Contains(Marker + "Sheet", PdfText(pdf));
        Assert.Single(IoDirectory.GetFiles(outDir));
    }

    [Fact]
    public void A_file_of_the_wrong_kind_is_refused_and_nothing_is_written()
    {
        var dir = WinToolSupport.NewDir();
        var txt = IoPath.Combine(dir, "notes.txt");
        IoFile.WriteAllText(txt, "plain text");
        var outDir = IoPath.Combine(dir, "out");
        var (code, _, _) = WinToolSupport.Cli("--tool", "pdf-from-word", "--in", txt, "--out", outDir);
        Assert.NotEqual(0, code);
        Assert.False(WinToolSupport.HasFiles(outDir));
    }
}
#endif

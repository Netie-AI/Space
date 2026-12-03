using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Presentation;
using DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;
using P = DocumentFormat.OpenXml.Presentation;
using A = DocumentFormat.OpenXml.Drawing;

namespace NetieSpace.Tests;

public class PdfFromOfficeTests
{
    internal static string MakeDocx(string dir)
    {
        var path = IoPath.Combine(dir, "memo.docx");
        using var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        var main = doc.AddMainDocumentPart();
        main.Document = new W.Document(new W.Body(
            new W.Paragraph(
                new W.ParagraphProperties(new W.ParagraphStyleId { Val = "Heading1" }),
                new W.Run(new W.Text("Budget review"))),
            new W.Paragraph(new W.Run(new W.Text("Quarterly figures below."))),
            new W.Table(
                new W.TableRow(
                    new W.TableCell(new W.Paragraph(new W.Run(new W.Text("Item")))),
                    new W.TableCell(new W.Paragraph(new W.Run(new W.Text("Cost"))))),
                new W.TableRow(
                    new W.TableCell(new W.Paragraph(new W.Run(new W.Text("Paper")))),
                    new W.TableCell(new W.Paragraph(new W.Run(new W.Text("12"))))))));
        main.Document.Save();
        return path;
    }

    internal static string MakeXlsx(string dir)
    {
        var path = IoPath.Combine(dir, "budget.xlsx");
        using var doc = SpreadsheetDocument.Create(path, SpreadsheetDocumentType.Workbook);
        var wb = doc.AddWorkbookPart();
        wb.Workbook = new Workbook(new Sheets());
        var wsPart = wb.AddNewPart<WorksheetPart>();
        wsPart.Worksheet = new Worksheet(new SheetData(
            new Row(new Cell { CellValue = new CellValue("Region"), DataType = CellValues.String },
                new Cell { CellValue = new CellValue("Units"), DataType = CellValues.String }),
            new Row(new Cell { CellValue = new CellValue("North"), DataType = CellValues.String },
                new Cell { CellValue = new CellValue("40"), DataType = CellValues.String }),
            new Row(new Cell { CellValue = new CellValue("South"), DataType = CellValues.String },
                new Cell { CellValue = new CellValue("25"), DataType = CellValues.String })));
        wsPart.Worksheet.Save();
        var rel = wb.GetIdOfPart(wsPart);
        wb.Workbook.Sheets!.Append(new Sheet { Id = rel, SheetId = 1, Name = "Sales" });
        wb.Workbook.Save();
        return path;
    }

    internal static string MakePptx(string dir, params string[] slideTitles)
    {
        var path = IoPath.Combine(dir, "deck.pptx");
        using var doc = PresentationDocument.Create(path, PresentationDocumentType.Presentation);
        var pres = doc.AddPresentationPart();
        pres.Presentation = new P.Presentation(
            new SlideIdList(),
            new SlideSize { Cx = 9144000, Cy = 5143500 },
            new NotesSize { Cx = 9144000, Cy = 5143500 });
        foreach (var (title, i) in slideTitles.Select((t, j) => (t, j + 1)))
        {
            var slide = pres.AddNewPart<SlidePart>();
            slide.Slide = new P.Slide(
                new CommonSlideData(
                    new P.ShapeTree(
                        new P.NonVisualGroupShapeProperties(
                            new P.NonVisualDrawingProperties { Id = 1U, Name = "" },
                            new P.NonVisualGroupShapeDrawingProperties(),
                            new P.ApplicationNonVisualDrawingProperties()),
                        new P.GroupShapeProperties(new A.TransformGroup()),
                        new P.Shape(
                            new P.NonVisualShapeProperties(
                                new P.NonVisualDrawingProperties { Id = (uint)(i + 1), Name = "Title" },
                                new P.NonVisualShapeDrawingProperties(),
                                new P.ApplicationNonVisualDrawingProperties()),
                            new P.ShapeProperties(),
                            new P.TextBody(
                                new A.BodyProperties(),
                                new A.ListStyle(),
                                new A.Paragraph(new A.Run(new A.Text(title))))))));
            slide.Slide.Save();
            pres.Presentation.SlideIdList!.Append(new SlideId { Id = (uint)(255 + i), RelationshipId = pres.GetIdOfPart(slide) });
        }
        pres.Presentation.Save();
        return path;
    }

    [Fact]
    public void Docx_with_heading_and_table_becomes_pdf_with_text_and_pages()
    {
        var dir = PdfKit.NewDir();
        var docx = MakeDocx(dir);
        var pdf = Assert.Single(PdfKit.RunOk("pdf-from-word", new[] { docx }, PdfKit.NewDir()));
        using var d = PdfKit.Open(pdf);
        Assert.True(d.NumberOfPages >= 1);
        var text = string.Join(" ", d.GetPages().Select(p => p.Text));
        Assert.Contains("Budget", text);
        Assert.Contains("Paper", text);
    }

    [Fact]
    public void Xlsx_sheet_rows_reach_pdf_with_sheet_name()
    {
        var dir = PdfKit.NewDir();
        var xlsx = MakeXlsx(dir);
        var pdf = Assert.Single(PdfKit.RunOk("pdf-from-excel", new[] { xlsx }, PdfKit.NewDir()));
        using var d = PdfKit.Open(pdf);
        Assert.Equal(1, d.NumberOfPages);
        var text = d.GetPage(1).Text;
        Assert.True(text.Contains("Sales") || text.Contains("Region"), "expected sheet title or grid header in: " + text);
        Assert.Contains("North", text);
    }

    [Fact]
    public void Pptx_two_slides_become_two_pdf_pages_with_titles()
    {
        var dir = PdfKit.NewDir();
        var pptx = MakePptx(dir, "Slide 1 headline", "Slide 2 headline");
        var pdf = Assert.Single(PdfKit.RunOk("pdf-from-powerpoint", new[] { pptx }, PdfKit.NewDir()));
        using var d = PdfKit.Open(pdf);
        Assert.Equal(2, d.NumberOfPages);
        Assert.Contains("Slide 1", d.GetPage(1).Text);
        Assert.Contains("Slide 2", d.GetPage(2).Text);
    }
}
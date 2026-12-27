using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Presentation;
using DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;
using NetieSpace.Apps.Tools;
using PdfSharpCore;
using PdfSharpCore.Drawing;
using PdfSharpCore.Pdf;
using A = DocumentFormat.OpenXml.Drawing;
using static NetieSpace.Apps.Pdf.PdfToolSupport;

namespace NetieSpace.Apps.Pdf;

/// <summary>Word, PowerPoint and Excel to PDF: Office COM when installed, otherwise Open XML + PdfSharpCore.</summary>
internal static class PdfFromOfficeTools
{
    private static readonly (double W, double H) A4Page = PdfPageSize(PdfSharpCore.PageSize.A4);

    private static (double W, double H) PdfPageSize(PdfSharpCore.PageSize s)
    {
        var z = PageSizeConverter.ToSize(s);
        return (z.Width, z.Height);
    }

    public static Task<IReadOnlyList<string>> FromWordAsync(ToolRequest req, IProgress<ToolProgress>? progress, CancellationToken ct) =>
        ConvertManyAsync(req, progress, ct, OfficeKind.Word, OpenXmlWord.ToPdf);

    public static Task<IReadOnlyList<string>> FromPowerPointAsync(ToolRequest req, IProgress<ToolProgress>? progress, CancellationToken ct) =>
        ConvertManyAsync(req, progress, ct, OfficeKind.PowerPoint, OpenXmlPowerPoint.ToPdf);

    public static Task<IReadOnlyList<string>> FromExcelAsync(ToolRequest req, IProgress<ToolProgress>? progress, CancellationToken ct) =>
        ConvertManyAsync(req, progress, ct, OfficeKind.Excel, OpenXmlExcel.ToPdf);

    private enum OfficeKind { Word, PowerPoint, Excel }

    private static Task<IReadOnlyList<string>> ConvertManyAsync(
        ToolRequest req, IProgress<ToolProgress>? progress, CancellationToken ct,
        OfficeKind kind, Action<string, string> openXml)
    {
        return Work(ct, () =>
        {
            var names = new OutputNamer(req.OutDir);
            var outputs = new List<string>();
            for (var i = 0; i < req.Files.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var input = req.Files[i];
                var ext = IoPath.GetExtension(input).ToLowerInvariant();
                var path = names.Next(Stem(input), ".pdf");
                if (!TryExport(kind, ext, input, path, openXml))
                    throw new InvalidOperationException(LegacyMessage(kind, ext));
                outputs.Add(path);
                Report(progress, i + 1, req.Files.Count, IoPath.GetFileName(input));
            }
            return outputs;
        });
    }

    private static bool TryExport(OfficeKind kind, string ext, string input, string output, Action<string, string> openXml)
    {
        var openXmlExt = kind switch
        {
            OfficeKind.Word => ".docx",
            OfficeKind.PowerPoint => ".pptx",
            OfficeKind.Excel => ".xlsx",
            _ => ""
        };
        if (ext == openXmlExt)
        {
            if (OperatingSystem.IsWindows() && OfficeComExport.Try(kind, input, output)) return true;
            openXml(input, output);
            return true;
        }
        if (OperatingSystem.IsWindows() && OfficeComExport.Try(kind, input, output)) return true;
        return false;
    }

    private static string LegacyMessage(OfficeKind kind, string ext) =>
        (kind, ext) switch
        {
            (OfficeKind.Word, ".doc") => "Legacy .doc requires Microsoft Word installed; convert .docx or install Office",
            (OfficeKind.PowerPoint, ".ppt") => "Legacy .ppt requires Microsoft PowerPoint installed; convert .pptx or install Office",
            (OfficeKind.Excel, ".xls") => "Legacy .xls requires Microsoft Excel installed; convert .xlsx or install Office",
            _ => "Could not convert " + ext + " to PDF"
        };

    /// <summary>
    /// Office COM. An Office app the person already had open is never closed, and a password-protected file
    /// fails instead of raising a password prompt behind the app.
    /// </summary>
    private static class OfficeComExport
    {
        // Passed as the open password: a file without one ignores it, a protected file fails instead of prompting.
        private const string NoPassword = "netie-no-password";

        private const int WdFormatPdf = 17;
        private const int PpSaveAsPdf = 32;
        private const int XlTypePdf = 0;

        public static bool Try(OfficeKind kind, string input, string output)
        {
            if (!OperatingSystem.IsWindows()) return false;
            var progId = kind switch
            {
                OfficeKind.Word => "Word.Application",
                OfficeKind.PowerPoint => "PowerPoint.Application",
                OfficeKind.Excel => "Excel.Application",
                _ => null
            };
            if (progId is null || Type.GetTypeFromProgID(progId) is null) return false;
            try
            {
                return kind switch
                {
                    OfficeKind.Word => Word(input, output),
                    OfficeKind.PowerPoint => PowerPoint(input, output),
                    OfficeKind.Excel => Excel(input, output),
                    _ => false
                };
            }
            catch
            {
                return false;
            }
        }

        private static bool Word(string input, string output)
        {
            object? app = null;
            object? doc = null;
            try
            {
                var t = Type.GetTypeFromProgID("Word.Application")!;
                app = Activator.CreateInstance(t)!;
                dynamic word = app;
                word.Visible = false;
                doc = word.Documents.Open(input, ReadOnly: true, Visible: false, PasswordDocument: NoPassword);
                ((dynamic)doc).ExportAsFixedFormat(output, WdFormatPdf);
                return IoFile.Exists(output) && new FileInfo(output).Length > 0;
            }
            finally
            {
                if (doc is not null) { try { ((dynamic)doc).Close(false); } catch { } Marshal.FinalReleaseComObject(doc); }
                if (app is not null) { try { if ((int)((dynamic)app).Documents.Count == 0) ((dynamic)app).Quit(); } catch { } Marshal.FinalReleaseComObject(app); }
            }
        }

        private static bool PowerPoint(string input, string output)
        {
            object? app = null;
            object? pres = null;
            // PowerPoint is single-instance: CreateInstance hands back the copy the person already has open.
            var wasRunning = System.Diagnostics.Process.GetProcessesByName("POWERPNT").Length > 0;
            try
            {
                var t = Type.GetTypeFromProgID("PowerPoint.Application")!;
                app = Activator.CreateInstance(t)!;
                dynamic ppt = app;
                // WithWindow false keeps it off screen; hiding the application itself is refused by PowerPoint.
                pres = ppt.Presentations.Open(input + "::" + NoPassword, WithWindow: 0);
                ((dynamic)pres).SaveAs(output, PpSaveAsPdf);
                return IoFile.Exists(output) && new FileInfo(output).Length > 0;
            }
            finally
            {
                if (pres is not null) { try { ((dynamic)pres).Close(); } catch { } Marshal.FinalReleaseComObject(pres); }
                if (app is not null) { try { if (!wasRunning && (int)((dynamic)app).Presentations.Count == 0) ((dynamic)app).Quit(); } catch { } Marshal.FinalReleaseComObject(app); }
            }
        }

        private static bool Excel(string input, string output)
        {
            object? app = null;
            object? wb = null;
            try
            {
                var t = Type.GetTypeFromProgID("Excel.Application")!;
                app = Activator.CreateInstance(t)!;
                dynamic excel = app;
                excel.Visible = false;
                wb = excel.Workbooks.Open(input, ReadOnly: true, Password: NoPassword);
                ((dynamic)wb).ExportAsFixedFormat(XlTypePdf, output);
                return IoFile.Exists(output) && new FileInfo(output).Length > 0;
            }
            finally
            {
                if (wb is not null) { try { ((dynamic)wb).Close(false); } catch { } Marshal.FinalReleaseComObject(wb); }
                if (app is not null) { try { if ((int)((dynamic)app).Workbooks.Count == 0) ((dynamic)app).Quit(); } catch { } Marshal.FinalReleaseComObject(app); }
            }
        }
    }

    private static class OpenXmlWord
    {
        private const double Margin = 50;
        private static readonly XFont Normal = new("Arial", 11);
        private static readonly XFont H1 = new("Arial", 20, XFontStyle.Bold);
        private static readonly XFont H2 = new("Arial", 16, XFontStyle.Bold);
        private static readonly XFont H3 = new("Arial", 13, XFontStyle.Bold);

        public static void ToPdf(string docx, string pdfPath)
        {
            using var doc = new PdfDocument();
            PdfPage? page = null;
            XGraphics? gfx = null;
            double y = 0;

            void NewPage()
            {
                page = doc.AddPage();
                page.Width = A4Page.W;
                page.Height = A4Page.H;
                gfx = XGraphics.FromPdfPage(page);
                y = Margin;
            }

            void EnsureSpace(double h)
            {
                if (page is null || y + h > A4Page.H - Margin) NewPage();
            }

            NewPage();
            using var wdoc = WordprocessingDocument.Open(docx, false);
            var main = wdoc.MainDocumentPart ?? throw new InvalidOperationException("empty .docx");
            var body = main.Document?.Body ?? throw new InvalidOperationException("empty .docx body");

            foreach (var el in body.Elements())
            {
                if (el is W.Paragraph para)
                    y = DrawParagraph(gfx!, main, para, y, EnsureSpace, A4Page.W - Margin * 2);
                else if (el is W.Table table)
                    y = DrawTable(gfx!, table, y, EnsureSpace, NewPage, A4Page.W - Margin * 2);
            }

            gfx!.Dispose();
            doc.Save(pdfPath);
        }

        private static double DrawParagraph(XGraphics gfx, MainDocumentPart main, W.Paragraph para, double y,
            Action<double> ensure, double maxW)
        {
            var style = para.ParagraphProperties?.ParagraphStyleId?.Val?.Value ?? "";
            var font = style.StartsWith("Heading1", StringComparison.OrdinalIgnoreCase) ? H1
                : style.StartsWith("Heading2", StringComparison.OrdinalIgnoreCase) ? H2
                : style.StartsWith("Heading3", StringComparison.OrdinalIgnoreCase) ? H3
                : Normal;
            var lines = new List<string>();
            foreach (var run in para.Elements<W.Run>())
            {
                var text = string.Concat(run.Elements<W.Text>().Select(t => t.Text));
                if (text.Length > 0) lines.Add(text);
            }
            var block = string.Join("", lines).Trim();
            if (block.Length == 0) return y + 6;
            var used = font;
            if (style.StartsWith("Heading", StringComparison.OrdinalIgnoreCase)) used = font;
            var h = used.GetHeight();
            ensure(h + 8);
            gfx.DrawString(block, used, XBrushes.Black, new XRect(Margin, y, maxW, h), XStringFormats.TopLeft);
            return y + h + 8;
        }

        private static double DrawTable(XGraphics gfx, W.Table table, double y, Action<double> ensure, Action newPage, double maxW)
        {
            var rows = table.Elements<W.TableRow>().ToList();
            if (rows.Count == 0) return y;
            var colCount = rows.Max(r => r.Elements<W.TableCell>().Count());
            if (colCount == 0) return y;
            var colW = maxW / colCount;
            const double rowH = 20;
            foreach (var row in rows)
            {
                ensure(rowH + 4);
                var cells = row.Elements<W.TableCell>().ToList();
                for (var c = 0; c < colCount; c++)
                {
                    var x = Margin + c * colW;
                    gfx.DrawRectangle(XPens.Black, x, y, colW, rowH);
                    var text = c < cells.Count
                        ? string.Concat(cells[c].Descendants<W.Text>().Select(t => t.Text)).Trim()
                        : "";
                    gfx.DrawString(text, Normal, XBrushes.Black, new XRect(x + 3, y + 3, colW - 6, rowH - 4), XStringFormats.TopLeft);
                }
                y += rowH;
            }
            return y + 10;
        }
    }

    private static class OpenXmlExcel
    {
        private const double Margin = 40;
        private const double RowH = 16;
        private const double ColW = 70;

        public static void ToPdf(string xlsx, string pdfPath)
        {
            using var doc = new PdfDocument();
            using var book = SpreadsheetDocument.Open(xlsx, false);
            var wb = book.WorkbookPart!;
            var sst = wb.SharedStringTablePart?.SharedStringTable;
            foreach (var sheet in wb.Workbook.Sheets!.Elements<Sheet>())
            {
                var ws = (WorksheetPart)wb.GetPartById(sheet.Id!);
                var page = doc.AddPage();
                page.Width = A4Page.W;
                page.Height = A4Page.H;
                using var gfx = XGraphics.FromPdfPage(page);
                var font = new XFont("Arial", 11, XFontStyle.Bold);
                var title = sheet.Name!.Value!;
                gfx.DrawString(title, font, XBrushes.Black, new XRect(Margin, Margin, page.Width - Margin * 2, 24), XStringFormats.TopLeft);
                var y = Margin + 28;
                var fontCell = new XFont("Arial", 10);
                foreach (var row in ws.Worksheet.Descendants<Row>())
                {
                    var col = 0;
                    foreach (var cell in row.Elements<Cell>())
                    {
                        var text = CellText(cell, sst);
                        var x = Margin + col * ColW;
                        gfx.DrawRectangle(XPens.Gray, x, y, ColW, RowH);
                        gfx.DrawString(text, fontCell, XBrushes.Black, new XRect(x + 2, y + 2, ColW - 4, RowH - 2), XStringFormats.TopLeft);
                        col++;
                    }
                    y += RowH;
                    if (y > page.Height - Margin)
                        break;
                }
            }
            if (doc.PageCount == 0)
            {
                var p = doc.AddPage();
                p.Width = A4Page.W;
                p.Height = A4Page.H;
            }
            doc.Save(pdfPath);
        }

        private static string CellText(Cell cell, SharedStringTable? sst)
        {
            if (cell.DataType?.Value == CellValues.SharedString && cell.CellValue?.Text is { } idx
                && sst is not null && int.TryParse(idx, out var i) && i < sst.ChildElements.Count)
                return sst.ChildElements[i].InnerText;
            if (cell.DataType?.Value == CellValues.InlineString)
                return cell.InlineString?.Text?.Text ?? "";
            return cell.CellValue?.Text ?? "";
        }
    }

    private static class OpenXmlPowerPoint
    {
        public static void ToPdf(string pptx, string pdfPath)
        {
            using var doc = new PdfDocument();
            using var pres = PresentationDocument.Open(pptx, false);
            var part = pres.PresentationPart!;
            var ids = part.Presentation.SlideIdList?.Elements<SlideId>().ToList() ?? new();
            if (ids.Count == 0) throw new InvalidOperationException("empty presentation");
            var size = part.Presentation.SlideSize;
            var wPt = size?.Cx?.Value is { } cx ? cx / 12700.0 : 720;
            var hPt = size?.Cy?.Value is { } cy ? cy / 12700.0 : 405;
            var font = new XFont("Arial", 18);
            foreach (var sid in ids)
            {
                var slide = (SlidePart)part.GetPartById(sid.RelationshipId!);
                var page = doc.AddPage();
                page.Width = wPt;
                page.Height = hPt;
                using var gfx = XGraphics.FromPdfPage(page);
                var y = 24.0;
                foreach (var text in slide.Slide!.Descendants<A.Text>())
                {
                    var t = text.Text?.Trim();
                    if (string.IsNullOrEmpty(t)) continue;
                    gfx.DrawString(t, font, XBrushes.Black, new XRect(24, y, wPt - 48, 40), XStringFormats.TopLeft);
                    y += 28;
                }
            }
            doc.Save(pdfPath);
        }
    }
}
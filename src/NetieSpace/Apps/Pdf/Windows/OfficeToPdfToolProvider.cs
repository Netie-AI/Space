using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NetieSpace.Apps.Tools;

namespace NetieSpace.Apps.Pdf.WinRt;

/// <summary>
/// pdf-from-word, pdf-from-excel, pdf-from-powerpoint: the installed Office app opens each file read-only,
/// hidden, and exports it with its own PDF writer (ExportAsFixedFormat / SaveAs PDF), so layout, fonts and
/// page breaks are Office's own. Late-bound COM on one STA thread; nothing is installed or downloaded.
/// A password-protected file fails with a reason instead of raising a password prompt. An Office app the
/// person already had open is never closed: the tool quits only an instance it started and left empty.
/// Compiled only for the Windows TFM.
/// </summary>
public sealed class OfficeToPdfToolProvider : IToolProvider
{
    public ToolApp App => ToolApp.Pdf;

    // Passed as the open password: a file without one ignores it, a protected file fails instead of prompting.
    private const string NoPassword = "netie-no-password";

    public IEnumerable<(string ToolId, ToolRunnerDelegate Run)> Runners()
    {
        yield return ("pdf-from-word", (r, p, ct) => RunAsync(r, p, ct, OfficeKind.Word));
        yield return ("pdf-from-excel", (r, p, ct) => RunAsync(r, p, ct, OfficeKind.Excel));
        yield return ("pdf-from-powerpoint", (r, p, ct) => RunAsync(r, p, ct, OfficeKind.PowerPoint));
    }

    private enum OfficeKind { Word, Excel, PowerPoint }

    private static readonly IReadOnlyDictionary<OfficeKind, string[]> Extensions = new Dictionary<OfficeKind, string[]>
    {
        [OfficeKind.Word] = new[] { ".doc", ".docx", ".docm", ".rtf", ".odt" },
        [OfficeKind.Excel] = new[] { ".xls", ".xlsx", ".xlsm", ".ods", ".csv" },
        [OfficeKind.PowerPoint] = new[] { ".ppt", ".pptx", ".pptm", ".odp" },
    };

    private static Task<IReadOnlyList<string>> RunAsync(
        ToolRequest request, IProgress<ToolProgress>? progress, CancellationToken ct, OfficeKind kind)
    {
        if (request.Files.Count == 0)
            throw new ArgumentException("no file to convert");
        var inputs = new List<string>();
        foreach (var f in request.Files)
        {
            var full = IoPath.GetFullPath(f);
            if (!IoFile.Exists(full))
                throw new System.IO.FileNotFoundException("no such file: " + full);
            if (Array.IndexOf(Extensions[kind], IoPath.GetExtension(full).ToLowerInvariant()) < 0)
                throw new ArgumentException(IoPath.GetFileName(full) + " is not a " + kind + " file");
            inputs.Add(full);
        }
        IoDirectory.CreateDirectory(request.OutDir);

        var done = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(Convert(kind, inputs, request.OutDir, progress, ct)); }
            catch (Exception ex) { done.SetException(ex); }
        })
        { IsBackground = true, Name = "office-to-pdf" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static IReadOnlyList<string> Convert(
        OfficeKind kind, List<string> inputs, string outDir, IProgress<ToolProgress>? progress, CancellationToken ct)
    {
        var progId = kind switch
        {
            OfficeKind.Word => "Word.Application",
            OfficeKind.Excel => "Excel.Application",
            _ => "PowerPoint.Application",
        };
        var type = Type.GetTypeFromProgID(progId)
            ?? throw new InvalidOperationException(kind + " is not installed on this PC");

        // PowerPoint is single-instance: CreateInstance hands back a copy the person already has open.
        var wasRunning = kind == OfficeKind.PowerPoint && Process.GetProcessesByName("POWERPNT").Length > 0;
        dynamic app = Activator.CreateInstance(type)
            ?? throw new InvalidOperationException(kind + " did not start");
        var outputs = new List<string>();
        try
        {
            if (kind == OfficeKind.Word) { app.Visible = false; app.DisplayAlerts = 0; }
            if (kind == OfficeKind.Excel) { app.Visible = false; app.DisplayAlerts = false; app.ScreenUpdating = false; }

            for (var i = 0; i < inputs.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var input = inputs[i];
                var name = IoPath.GetFileName(input);
                progress?.Report(new ToolProgress(5 + 90 * i / inputs.Count, "converting " + name));

                var final = WinPdfRender.FreePath(outDir, IoPath.GetFileNameWithoutExtension(input), ".pdf", outputs);
                var temp = IoPath.Combine(outDir, "netie-office-" + Guid.NewGuid().ToString("N") + ".pdf");
                outputs.Add(final);
                try
                {
                    ExportOne(kind, app, input, temp);
                    CheckPdf(temp, name);
                    IoFile.Move(temp, final);
                }
                catch (COMException ex)
                {
                    WinPdfRender.DeleteQuietly(new[] { temp });
                    throw new InvalidOperationException(kind + " could not convert " + name + ": " + Reason(ex), ex);
                }
                catch
                {
                    WinPdfRender.DeleteQuietly(new[] { temp });
                    throw;
                }
            }
            progress?.Report(new ToolProgress(100, "converted " + inputs.Count + " file" + (inputs.Count == 1 ? "" : "s")));
            return outputs;
        }
        catch
        {
            WinPdfRender.DeleteQuietly(outputs);
            throw;
        }
        finally
        {
            QuitIfOurs(kind, app, wasRunning);
            Marshal.FinalReleaseComObject(app);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }

    private static void ExportOne(OfficeKind kind, dynamic app, string input, string pdf)
    {
        dynamic? doc = null;
        try
        {
            switch (kind)
            {
                case OfficeKind.Word:
                    // FileName, ConfirmConversions, ReadOnly, AddToRecentFiles, PasswordDocument.
                    doc = app.Documents.Open(input, false, true, false, NoPassword);
                    doc.ExportAsFixedFormat(pdf, 17); // wdExportFormatPDF
                    doc.Close(0); // wdDoNotSaveChanges
                    break;
                case OfficeKind.Excel:
                    // Filename, UpdateLinks (never), ReadOnly, Format, Password.
                    doc = app.Workbooks.Open(input, 0, true, Type.Missing, NoPassword);
                    doc.ExportAsFixedFormat(0, pdf); // xlTypePDF
                    doc.Close(false);
                    break;
                default:
                    // FileName, ReadOnly (msoTrue), Untitled (msoFalse), WithWindow (msoFalse).
                    doc = app.Presentations.Open(input + "::" + NoPassword, -1, 0, 0);
                    doc.SaveAs(pdf, 32); // ppSaveAsPDF
                    doc.Close();
                    break;
            }
        }
        finally
        {
            if (doc is not null) Marshal.FinalReleaseComObject(doc);
        }
    }

    private static void QuitIfOurs(OfficeKind kind, dynamic app, bool wasRunning)
    {
        try
        {
            var open = kind switch
            {
                OfficeKind.Word => (int)app.Documents.Count,
                OfficeKind.Excel => (int)app.Workbooks.Count,
                _ => (int)app.Presentations.Count,
            };
            if (open > 0 || wasRunning) return;
            if (kind == OfficeKind.Word) app.Quit(0); else app.Quit();
        }
        catch (COMException) { }
    }

    private static void CheckPdf(string path, string name)
    {
        var info = new System.IO.FileInfo(path);
        if (!info.Exists || info.Length < 100)
            throw new InvalidOperationException("Office wrote no PDF for " + name);
        using var fs = IoFile.OpenRead(path);
        var head = new byte[5];
        if (fs.Read(head, 0, 5) != 5 || System.Text.Encoding.ASCII.GetString(head) != "%PDF-")
            throw new InvalidOperationException("Office wrote something that is not a PDF for " + name);
    }

    private static string Reason(COMException ex)
    {
        var m = ex.Message ?? "";
        if (m.Contains("password", StringComparison.OrdinalIgnoreCase))
            return "the file is password protected";
        return m.Trim().Length > 0 ? m.Trim() : "error 0x" + ex.HResult.ToString("X8");
    }
}

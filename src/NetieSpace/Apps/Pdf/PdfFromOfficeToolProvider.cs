using System.Collections.Generic;
using NetieSpace.Apps.Tools;

namespace NetieSpace.Apps.Pdf;

public sealed class PdfFromOfficeToolProvider : IToolProvider
{
    public ToolApp App => ToolApp.Pdf;

    public IEnumerable<(string ToolId, ToolRunnerDelegate Run)> Runners()
    {
        yield return ("pdf-from-word", PdfFromOfficeTools.FromWordAsync);
        yield return ("pdf-from-powerpoint", PdfFromOfficeTools.FromPowerPointAsync);
        yield return ("pdf-from-excel", PdfFromOfficeTools.FromExcelAsync);
    }
}
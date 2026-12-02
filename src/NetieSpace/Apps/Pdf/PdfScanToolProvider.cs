using System.Collections.Generic;
using NetieSpace.Apps.Tools;

namespace NetieSpace.Apps.Pdf;

public sealed class PdfScanToolProvider : IToolProvider
{
    public ToolApp App => ToolApp.Pdf;

    public IEnumerable<(string ToolId, ToolRunnerDelegate Run)> Runners()
    {
        yield return ("pdf-scan", PdfScanTool.RunAsync);
    }
}
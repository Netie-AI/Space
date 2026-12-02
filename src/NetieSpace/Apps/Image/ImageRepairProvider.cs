using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NetieSpace.Apps.Tools;

namespace NetieSpace.Apps.Image;

/// <summary>
/// img-repair runner. The bytes are finished in memory and written once, so a refusal leaves no file.
/// Discovered by <see cref="ToolRegistry"/> reflection.
/// </summary>
public sealed class ImageRepairProvider : IToolProvider
{
    public ToolApp App => ToolApp.Image;

    public IEnumerable<(string ToolId, ToolRunnerDelegate Run)> Runners()
    {
        yield return ("img-repair", (r, p, ct) => Task.Run(() => Run(r, p, ct), ct));
    }

    private static IReadOnlyList<string> Run(ToolRequest rq, IProgress<ToolProgress>? progress, CancellationToken ct)
    {
        var namer = new ImageIo.OutputNamer(rq.OutDir);
        var outputs = new List<string>();
        var total = rq.Files.Count;
        for (var i = 0; i < total; i++)
        {
            ct.ThrowIfCancellationRequested();
            var input = rq.Files[i];
            var file = ImageRepair.RepairFile(input, rq.Options);
            var path = namer.Reserve(input, file.Suffix, ImageIo.Extension(file.Kind));
            IoFile.WriteAllBytes(path, file.Bytes);
            outputs.Add(path);
            progress?.Report(new ToolProgress((i + 1) * 100 / Math.Max(1, total), "image " + (i + 1) + " of " + total));
        }
        return outputs;
    }
}

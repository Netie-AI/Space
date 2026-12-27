using System.IO;
using NetieSpace.Helpers;
using NetieSpace.Models;
using NetieSpace.Services;

namespace NetieSpace.Apps.Tools;

/// <summary>
/// <c>NetieSpace.exe --peek-kind PATH [PATH...]</c>. Headless: classify each file the same way
/// peek does, print <c>kind TAB name TAB bytes TAB shown|BLANK</c>, exit 1 if any pane would be blank.
/// Epic 359 ticket 6. Lives next to App.xaml.cs so the test suite (which does not link
/// ContentParserService) never compiles it.
/// </summary>
public static class PeekKindCli
{
    public const string Flag = "--peek-kind";

    public static bool Wants(string[] args) =>
        args.Any(a => string.Equals(a, Flag, StringComparison.OrdinalIgnoreCase));

    public static int Run(string[] args) => Run(args, Console.Out, Console.Error);

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        var paths = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], Flag, StringComparison.OrdinalIgnoreCase))
                continue;
            if (args[i].StartsWith("--", StringComparison.Ordinal))
            {
                stderr.WriteLine("bad arguments: " + Flag + " takes only file paths");
                return 2;
            }
            paths.Add(args[i].Trim().Trim('"'));
        }

        if (paths.Count == 0)
        {
            stderr.WriteLine("usage: " + Flag + " <PATH> [PATH...]");
            return 2;
        }

        var parser = new ContentParserService(new ConversionService());
        var failed = 0;
        foreach (var path in paths)
        {
            if (!IoFile.Exists(path) && !IoDirectory.Exists(path))
            {
                stderr.WriteLine("missing\t" + path);
                failed++;
                continue;
            }

            PreviewContent content;
            try
            {
                content = parser.ParseAsync(path, 512).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                stderr.WriteLine("error\t" + IoPath.GetFileName(path) + "\t" + ex.GetType().Name + ": " + ex.Message);
                failed++;
                continue;
            }

            var shown = HasContent(content);
            stdout.WriteLine(string.Join('\t',
                content.Kind.ToString(),
                content.FileName,
                content.FileSizeBytes.ToString(),
                shown ? "shown" : "BLANK"));
            if (!shown) failed++;
        }

        return failed == 0 ? 0 : 1;
    }

    /// <summary>A pane that would paint something a person can read or play. Never an empty glass.</summary>
    public static bool HasContent(PreviewContent content)
    {
        if (content.Kind is PreviewKind.Image or PreviewKind.Video or PreviewKind.Audio or PreviewKind.Pdf)
            return true;
        return !string.IsNullOrWhiteSpace(content.RawText)
               || !string.IsNullOrWhiteSpace(content.RenderedHtml)
               || !string.IsNullOrWhiteSpace(content.ImageBase64)
               || !string.IsNullOrWhiteSpace(content.HtmlFilePath);
    }
}

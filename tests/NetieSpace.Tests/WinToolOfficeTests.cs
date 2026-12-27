// pdf-from-word / pdf-from-excel / pdf-from-powerpoint (Apps/Pdf/PdfFromOfficeTools.cs). PdfFromOfficeTests
// covers the conversions; this keeps the Windows command-line refusal of a file of the wrong kind.
#if WINDOWS
namespace NetieSpace.Tests;

public class WinToolOfficeTests
{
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

using System.IO;

namespace NetieSpace.Apps.Md;

/// <summary>
/// Peek of DropConvert output. DropConvert (separate repo) writes <c>&lt;name&gt;\&lt;name&gt;.md</c>,
/// <c>&lt;name&gt;.assets\</c>, <c>&lt;name&gt;.tables.xlsx</c> and <c>&lt;name&gt;.figures.json</c>.
/// Pure: no WPF, no Markdig, no network. The file system is injected so the rules are testable.
/// <see cref="ReaderPage"/> draws it.
/// </summary>
public static class DropConvertOutput
{
    public const string AssetsSuffix = ".assets";

    /// <summary>Page policy when the reader's own page is missing beside the exe: nothing is fetched from anywhere.</summary>
    public const string ContentSecurityPolicy =
        "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; " +
        "style-src 'unsafe-inline'; script-src 'unsafe-inline'\"/>";

    /// <summary>
    /// The .md to show for a peeked path, or null when the path is not DropConvert output.
    /// A folder <c>X</c> holding <c>X.md</c> gives <c>X\X.md</c>. An .md file with a sibling
    /// <c>&lt;stem&gt;.assets</c> folder gives the file itself.
    /// </summary>
    public static string? FindMarkdown(string? path, Func<string, bool> fileExists, Func<string, bool> dirExists)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        var trimmed = path.TrimEnd(IoPath.DirectorySeparatorChar, IoPath.AltDirectorySeparatorChar);
        if (trimmed.Length == 0)
            return null;

        if (dirExists(trimmed))
        {
            var name = IoPath.GetFileName(trimmed);
            if (name.Length == 0)
                return null; // a drive root
            var md = IoPath.Combine(trimmed, name + ".md");
            return fileExists(md) ? md : null;
        }

        if (!string.Equals(IoPath.GetExtension(trimmed), ".md", StringComparison.OrdinalIgnoreCase))
            return null;
        if (!fileExists(trimmed))
            return null;
        return dirExists(AssetsFolderOf(trimmed)) ? trimmed : null;
    }

    /// <summary><c>dir\report.md</c> gives <c>dir\report.assets</c>.</summary>
    public static string AssetsFolderOf(string markdownPath)
    {
        var dir = IoPath.GetDirectoryName(markdownPath) ?? "";
        return IoPath.Combine(dir, IoPath.GetFileNameWithoutExtension(markdownPath) + AssetsSuffix);
    }

    /// <summary>Puts <see cref="ContentSecurityPolicy"/> first in the page head (or first in the page).</summary>
    public static string WithLocalOnlyPolicy(string page)
    {
        var head = page.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);
        return head >= 0
            ? page.Insert(head + "<head>".Length, ContentSecurityPolicy)
            : ContentSecurityPolicy + page;
    }
}

using System.IO;
using System.Net;
using System.Text.RegularExpressions;

namespace NetieSpace.Apps.Md;

/// <summary>Why a picture in a DropConvert document was not drawn. Shown in the page, never silent.</summary>
public enum DropConvertPictureNote { Shown, Remote, Missing, Blocked, TooLarge }

/// <summary>
/// Peek of DropConvert output. DropConvert (separate repo) writes <c>&lt;name&gt;\&lt;name&gt;.md</c>,
/// <c>&lt;name&gt;.assets\</c>, <c>&lt;name&gt;.tables.xlsx</c> and <c>&lt;name&gt;.figures.json</c>.
/// Pure: no WPF, no Markdig, no network. The file system is injected so the rules are testable.
/// The picture rule itself is <see cref="MdPictures.Resolve"/> (inside the .md folder only).
/// </summary>
public static class DropConvertOutput
{
    public const string AssetsSuffix = ".assets";

    /// <summary>One picture file larger than this is not embedded.</summary>
    public const long MaxPictureBytes = 8L * 1024 * 1024;

    /// <summary>All embedded pictures of one document together stay under this.</summary>
    public const long MaxTotalBytes = 32L * 1024 * 1024;

    /// <summary>Page policy for the peek: pictures from data: only, nothing fetched from anywhere.</summary>
    public const string ContentSecurityPolicy =
        "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; " +
        "style-src 'unsafe-inline'; script-src 'unsafe-inline'\"/>";

    private static readonly Regex ImgTag = new(
        "<img\\b[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SrcAttr = new(
        "\\bsrc\\s*=\\s*(?:\"(?<v>[^\"]*)\"|'(?<v>[^']*)')",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex AltAttr = new(
        "\\balt\\s*=\\s*(?:\"(?<v>[^\"]*)\"|'(?<v>[^']*)')",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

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

    /// <summary>
    /// The relative-path resolver. Every &lt;img&gt; in the rendered HTML is resolved against the
    /// folder of the .md with <see cref="MdPictures.Resolve"/>; a local file is embedded as a data: URI
    /// (the peek page is written to a cache folder, so a relative src would point at the cache).
    /// A picture that cannot be drawn becomes a visible note naming why. Remote pictures are never
    /// requested.
    /// </summary>
    /// <param name="html">Rendered Markdown body.</param>
    /// <param name="documentFolder">Folder of the .md file.</param>
    /// <param name="fileExists">Probe for a full path (the host also refuses links leading out of the folder).</param>
    /// <param name="fileLength">Size of a full path in bytes.</param>
    /// <param name="readBytes">Reads a full path.</param>
    /// <param name="notes">One entry per picture, in document order.</param>
    public static string ResolvePictures(
        string html,
        string documentFolder,
        Func<string, bool> fileExists,
        Func<string, long> fileLength,
        Func<string, byte[]> readBytes,
        out IReadOnlyList<DropConvertPictureNote> notes)
    {
        var list = new List<DropConvertPictureNote>();
        long total = 0;
        var result = ImgTag.Replace(html, tag =>
        {
            var src = SrcAttr.Match(tag.Value);
            if (!src.Success)
                return tag.Value;
            var reference = WebUtility.HtmlDecode(src.Groups["v"].Value);
            var picture = MdPictures.Resolve(reference, documentFolder, fileExists);
            switch (picture.Kind)
            {
                case MdPictureKind.Inline:
                    list.Add(DropConvertPictureNote.Shown);
                    return tag.Value;
                case MdPictureKind.Remote:
                    list.Add(DropConvertPictureNote.Remote);
                    return Note(tag.Value, "Remote picture not loaded (local files only)", reference);
                case MdPictureKind.Missing:
                    list.Add(DropConvertPictureNote.Missing);
                    return Note(tag.Value, "Missing picture", reference);
                case MdPictureKind.Blocked:
                    list.Add(DropConvertPictureNote.Blocked);
                    return Note(tag.Value, "Picture outside this folder or not a picture", reference);
            }

            long size;
            byte[] bytes;
            try
            {
                size = fileLength(picture.FullPath);
                if (size <= 0 || size > MaxPictureBytes || total + size > MaxTotalBytes)
                {
                    list.Add(DropConvertPictureNote.TooLarge);
                    return Note(tag.Value, "Picture too large for peek", reference);
                }
                bytes = readBytes(picture.FullPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                list.Add(DropConvertPictureNote.Missing);
                return Note(tag.Value, "Picture could not be read: " + ex.Message, reference);
            }
            total += bytes.LongLength;
            list.Add(DropConvertPictureNote.Shown);
            var data = "data:" + MimeOf(picture.FullPath) + ";base64," + Convert.ToBase64String(bytes);
            return tag.Value.Substring(0, src.Index) + "src=\"" + data + "\"" + tag.Value.Substring(src.Index + src.Length);
        });
        notes = list;
        return result;
    }

    /// <summary>Puts <see cref="ContentSecurityPolicy"/> first in the page head (or first in the page).</summary>
    public static string WithLocalOnlyPolicy(string page)
    {
        var head = page.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);
        return head >= 0
            ? page.Insert(head + "<head>".Length, ContentSecurityPolicy)
            : ContentSecurityPolicy + page;
    }

    public static string MimeOf(string path) => IoPath.GetExtension(path).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".bmp" => "image/bmp",
        ".webp" => "image/webp",
        ".ico" => "image/x-icon",
        ".svg" => "image/svg+xml",
        _ => "application/octet-stream",
    };

    private static string Note(string tag, string why, string reference)
    {
        var alt = AltAttr.Match(tag);
        var label = alt.Success && alt.Groups["v"].Value.Length > 0 ? WebUtility.HtmlDecode(alt.Groups["v"].Value) : reference;
        return "<span class=\"dc-pic\" style=\"display:inline-block;border:1px dashed #99a3b8;border-radius:4px;" +
               "padding:2px 8px;font-size:.9em;opacity:.8\" title=\"" + WebUtility.HtmlEncode(reference) + "\">" +
               WebUtility.HtmlEncode(why) + ": " + WebUtility.HtmlEncode(label) + "</span>";
    }
}

using System.Text;

namespace NetieSpace.Services;

/// <summary>Encoding-aware text IO plus find/replace on disk. No network.</summary>
public static class TextFindReplace
{
    public const int MaxEditBytes = 8 * 1024 * 1024;
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private static readonly HashSet<string> ShortcutExt =
    [
        ".lnk", ".url", ".website", ".appref-ms", ".library-ms", ".searchconnector-ms"
    ];

    private static readonly HashSet<string> BinaryExt =
    [
        ".exe", ".dll", ".sys", ".drv", ".scr", ".msi", ".msp", ".com", ".pif",
        ".bin", ".iso", ".img", ".dmg", ".vhd", ".vhdx",
        ".zip", ".7z", ".rar", ".gz", ".bz2", ".xz", ".tar", ".cab", ".lz",
        ".woff", ".woff2", ".ttf", ".otf", ".eot", ".pfb",
        ".pdb", ".lib", ".obj", ".o", ".a", ".so", ".dylib", ".wasm", ".pak",
        ".mp3", ".wav", ".flac", ".aac", ".ogg", ".wma", ".opus",
        ".sqlite", ".db", ".mdb", ".accdb"
    ];

    public static bool IsShortcutOrDesktopLink(string extension) =>
        ShortcutExt.Contains(extension);

    public static bool IsKnownBinary(string extension) =>
        BinaryExt.Contains(extension);

    public static bool LooksLikeText(string path, long size)
    {
        if (size == 0)
            return true;
        try
        {
            using var fs = File.OpenRead(path);
            var n = (int)Math.Min(8192, size);
            var buf = new byte[n];
            var got = fs.Read(buf, 0, n);
            if (got >= 3 && buf[0] == 0xEF && buf[1] == 0xBB && buf[2] == 0xBF)
                return true;
            if (got >= 2 && buf[0] == 0xFF && buf[1] == 0xFE)
                return true;
            if (got >= 2 && buf[0] == 0xFE && buf[1] == 0xFF)
                return true;

            var ctrl = 0;
            for (var i = 0; i < got; i++)
            {
                var b = buf[i];
                if (b == 0)
                    return false;
                if (b < 9 || (b > 13 && b < 32))
                    ctrl++;
            }

            return ctrl * 20 < got;
        }
        catch
        {
            return false;
        }
    }

    public static (string Text, Encoding Encoding) ReadAll(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var enc = Detect(bytes);
        return (enc.GetString(StripBom(bytes, enc)), enc);
    }

    public static void WriteAll(string path, string text, Encoding encoding) =>
        File.WriteAllText(path, text, encoding);

    public static int IndexOf(string haystack, string needle, int from, bool matchCase)
    {
        if (string.IsNullOrEmpty(needle) || from > haystack.Length)
            return -1;
        var cmp = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var i = haystack.IndexOf(needle, Math.Max(0, from), cmp);
        if (i >= 0)
            return i;
        if (from <= 0)
            return -1;
        return haystack.IndexOf(needle, 0, cmp);
    }

    public static (string Text, int NextFrom) ReplaceAt(
        string haystack, int index, int needleLength, string replacement)
    {
        var next = haystack.Remove(index, needleLength).Insert(index, replacement);
        return (next, index + replacement.Length);
    }

    public static (string Text, int Count) ReplaceAll(
        string haystack, string needle, string replacement, bool matchCase)
    {
        if (string.IsNullOrEmpty(needle))
            return (haystack, 0);

        if (matchCase)
        {
            var count = 0;
            var at = 0;
            while (true)
            {
                var i = haystack.IndexOf(needle, at, StringComparison.Ordinal);
                if (i < 0)
                    break;
                count++;
                at = i + needle.Length;
            }

            return (count == 0 ? haystack : haystack.Replace(needle, replacement, StringComparison.Ordinal), count);
        }

        var cmp = StringComparison.OrdinalIgnoreCase;
        var sb = new StringBuilder(haystack.Length);
        var from = 0;
        var n = 0;
        while (true)
        {
            var i = haystack.IndexOf(needle, from, cmp);
            if (i < 0)
            {
                sb.Append(haystack.AsSpan(from));
                break;
            }

            sb.Append(haystack.AsSpan(from, i - from));
            sb.Append(replacement);
            from = i + needle.Length;
            n++;
        }

        return (sb.ToString(), n);
    }

    private static Encoding Detect(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return new UTF8Encoding(true);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return Encoding.Unicode;
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return Encoding.BigEndianUnicode;
        return Utf8NoBom;
    }

    private static byte[] StripBom(byte[] bytes, Encoding enc)
    {
        if (enc is UTF8Encoding && bytes.Length >= 3 && bytes[0] == 0xEF)
            return bytes[3..];
        if (enc.CodePage is 1200 or 1201 && bytes.Length >= 2)
            return bytes[2..];
        return bytes;
    }
}

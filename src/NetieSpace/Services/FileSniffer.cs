using System.IO;
using System.Text;
using NetieSpace.Models;

namespace NetieSpace.Services;

/// <summary>
/// What a file is by its first bytes, for the cases where the extension lies or says nothing.
/// Pure: reads only, no WPF.
/// </summary>
public static class FileSniffer
{
    public const int SampleBytes = 8192;
    private const int MaxTextChars = 400_000;
    private const long MaxGifScan = 32L * 1024 * 1024;

    /// <summary>
    /// <c>.ts</c> is TypeScript and also MPEG transport stream. A stream has sync byte 0x47 at 0 and 188;
    /// one that starts mid-packet or uses 192-byte packets is still binary (NUL bytes and not UTF-8).
    /// </summary>
    public static bool IsTypeScriptSource(string path)
    {
        if (!IoPath.GetExtension(path).Equals(".ts", StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            using var file = Open(path);
            var sample = Head(file, SampleBytes);
            if (sample.Length > 188 && sample[0] == 0x47 && sample[188] == 0x47)
                return false;
            var cut = file.Length > sample.Length;
            return TextEncodingOf(sample, cut) is not null || Array.IndexOf(sample, (byte)0) < 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// The encoding of a text sample, or null for binary. UTF-16 needs its BOM; anything else must be
    /// valid UTF-8 with no NUL. With <paramref name="cut"/> the sample may end inside a character.
    /// </summary>
    public static Encoding? TextEncodingOf(ReadOnlySpan<byte> sample, bool cut)
    {
        if (sample.IsEmpty)
            return null;
        if (sample.Length >= 2 && ((sample[0] == 0xFF && sample[1] == 0xFE) || (sample[0] == 0xFE && sample[1] == 0xFF)))
        {
            var utf16 = sample[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode;
            var chars = utf16.GetString(sample[2..(sample.Length - sample.Length % 2)]);
            return chars.Contains('\0') ? null : utf16;
        }
        if (sample.Contains((byte)0))
            return null;
        try
        {
            // flush: false leaves a half character at the end pending instead of rejecting it.
            new UTF8Encoding(false, throwOnInvalidBytes: true).GetDecoder().GetCharCount(sample, flush: !cut);
            return Encoding.UTF8;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// A text file of an unknown type (or none), or null when it is not text. The kind is Html on
    /// purpose: the peek offers Edit and autosave for Text, so this can be read and never written.
    /// </summary>
    public static PreviewContent? TextPreview(string path, Func<string, bool, string> render, int maxChars = MaxTextChars)
    {
        try
        {
            if (!IoFile.Exists(path))
                return null;
            using var file = Open(path);
            var length = file.Length;
            var sample = Head(file, SampleBytes);
            var encoding = TextEncodingOf(sample, length > sample.Length);
            if (encoding is null)
                return null;

            file.Position = 0;
            var bytes = Head(file, (int)Math.Min(length, maxChars * 4L));
            using var reader = new StreamReader(new MemoryStream(bytes), encoding, detectEncodingFromByteOrderMarks: true);
            var text = reader.ReadToEnd();
            var truncated = length > bytes.Length || text.Length > maxChars;
            if (text.Length > maxChars)
                text = text[..maxChars];
            if (truncated)
                text = text.TrimEnd('\uFFFD');
            if (text.Length == 0)
                return null;

            return new PreviewContent
            {
                FilePath = path,
                FileName = IoPath.GetFileName(path),
                Kind = PreviewKind.Html,
                FileSizeBytes = length,
                RawText = truncated ? text + "\n\n/* … truncated for preview … */" : text,
                RenderedHtml = render(text, truncated)
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The text editor saves what the page shows over the file. That loses data when the page shows
    /// only the start of the file, or when bytes did not decode.
    /// </summary>
    public static bool SafeToEdit(string shownText, bool truncated) => !truncated && !shownText.Contains('\uFFFD');

    /// <summary>More than one image block in a GIF. WPF draws only the first, so these go to WebView2.</summary>
    public static bool IsAnimatedGif(string path)
    {
        try
        {
            using var file = Open(path);
            var header = Head(file, 13);
            if (header.Length < 13 || header[0] != 'G' || header[1] != 'I' || header[2] != 'F')
                return false;
            SkipColorTable(file, header[10]);
            var frames = 0;
            while (file.Position < file.Length)
            {
                // A first frame this large is rare; Chromium draws a still GIF just as well.
                if (file.Position > MaxGifScan)
                    return true;
                switch (file.ReadByte())
                {
                    case 0x21: // extension: label, then data blocks
                        file.ReadByte();
                        SkipBlocks(file);
                        break;
                    case 0x2C: // image
                        if (++frames > 1)
                            return true;
                        var descriptor = Head(file, 9);
                        if (descriptor.Length < 9)
                            return false;
                        SkipColorTable(file, descriptor[8]);
                        file.ReadByte(); // LZW code size
                        SkipBlocks(file);
                        break;
                    default:
                        return false;
                }
            }
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void SkipColorTable(Stream file, byte packed)
    {
        if ((packed & 0x80) != 0)
            file.Position += 3 * (2 << (packed & 7));
    }

    private static void SkipBlocks(Stream file)
    {
        for (var size = file.ReadByte(); size > 0; size = file.ReadByte())
            file.Position += size;
    }

    private static FileStream Open(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static byte[] Head(Stream stream, int max)
    {
        var buffer = new byte[max];
        var read = stream.ReadAtLeast(buffer, max, throwOnEndOfStream: false);
        return read == max ? buffer : buffer[..read];
    }
}

using NetieSpace.Models;

namespace NetieSpace.Services;

public sealed partial class ContentParserService
{
    /// <summary>
    /// Audio extensions peek as <see cref="PreviewKind.Audio"/>. Every other extension is
    /// <see cref="PreviewKind.Unknown"/> here; the parser decides the rest.
    /// </summary>
    public static PreviewKind KindForExtension(string? extension)
    {
        var ext = (extension ?? "").Trim().ToLowerInvariant();
        if (ext.Length > 0 && ext[0] != '.')
            ext = "." + ext;
        return ext switch
        {
            ".mp3" or ".wav" or ".m4a" or ".aac" or ".flac" or ".ogg" => PreviewKind.Audio,
            _ => PreviewKind.Unknown
        };
    }

    private static string AudioMime(string extension) => extension.ToLowerInvariant() switch
    {
        ".wav" => "audio/wav",
        ".m4a" => "audio/mp4",
        ".aac" => "audio/aac",
        ".flac" => "audio/flac",
        ".ogg" => "audio/ogg",
        _ => "audio/mpeg"
    };
}
